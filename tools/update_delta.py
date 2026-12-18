"""Build a delta between the *extracted* files of two portable releases."""
import gzip
import hashlib
import io
import json
import re
import struct
import zipfile

FIRST_DELTA_CLIENT = (1, 2, 0)


def instructions(old, new):
    # Anchor every 256 bytes of the old file. Scan the new file byte by byte
    # between matches so inserted code doesn't invalidate the embedded artwork.
    if old == new:
        yield struct.pack('<ii', 0, len(new))
        return
    block = 256
    index = {old[i:i+32]: i for i in range(0, len(old)-block+1, block)}
    pos = literal = 0
    while pos + block <= len(new):
        offset = index.get(new[pos:pos+32])
        if offset is None or old[offset:offset+block] != new[pos:pos+block]:
            pos += 1
            continue
        if literal < pos:
            yield struct.pack('<ii', -1, pos-literal) + new[literal:pos]
        length = block
        limit = min(len(old)-offset, len(new)-pos)
        for step in (16384, block, 1):
            while (length + step <= limit and
                   old[offset+length:offset+length+step] == new[pos+length:pos+length+step]):
                length += step
        yield struct.pack('<ii', offset, length)
        pos += length
        literal = pos
    if literal < len(new):
        yield struct.pack('<ii', -1, len(new)-literal) + new[literal:]


def build_delta(previous, current):
    # DND1 uses the ordinal order of PortableUpdate.Files. No paths in a patch.
    payload = bytearray(b'DND1')
    with zipfile.ZipFile(io.BytesIO(previous)) as before, zipfile.ZipFile(io.BytesIO(current)) as after:
        if sorted(before.namelist()) != sorted(after.namelist()):
            return None
        for archive in (before, after):
            if sum(entry.file_size for entry in archive.infolist()) > 96 * 1024 * 1024:
                raise ValueError('Oversized update input')
        for name in sorted(after.namelist()):
            old, new = before.read(name), after.read(name)
            payload.extend(struct.pack('<ii', len(old), len(new)))
            payload.extend(hashlib.sha256(old).digest())
            payload.extend(hashlib.sha256(new).digest())
            for instruction in instructions(old, new):
                payload.extend(instruction)
    return gzip.compress(payload, compresslevel=9, mtime=0)


def release_deltas(release, version, data):
    """Use at most three archived releases. WidgetChecks verifies their signatures."""
    versions = {}
    target = tuple(map(int, version.split('.')))
    for site in release.glob('updates-*'):
        match = re.fullmatch(r'updates-([0-9]+\.[0-9]+\.[0-9]+)', site.name)
        if match and (site / 'stable.txt').is_file():
            number = tuple(map(int, match[1].split('.')))
            # Exercise the whole delivery path on the first rollout using
            # the last pre-delta archive. The old client itself still uses ZIP.
            bootstrap_check = target == FIRST_DELTA_CLIENT and number == (1, 1, 3)
            if bootstrap_check or FIRST_DELTA_CLIENT <= number < target:
                versions[number] = (site, match[1])
    for number in sorted(versions, reverse=True)[:3]:
        site, source = versions[number]
        previous = (site / f'Deno-{source}-win-x64.zip').read_bytes()
        feed = json.loads((site / 'stable.txt').read_bytes().split(b'\n', 1)[1])
        if (feed['version'] != source or feed['size'] != len(previous) or
                feed['sha256'] != hashlib.sha256(previous).hexdigest()):
            raise ValueError(f'Archived ZIP does not match its manifest: {source}')
        delta = build_delta(previous, data)
        if delta and len(delta) < len(data):
            yield source, f'Deno-{source}-to-{version}-win-x64.delta', delta
