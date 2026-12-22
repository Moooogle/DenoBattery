"""Prepare a verified portable release. Publishing always requires --publish."""
import argparse
import base64
import gzip
import hashlib
import io
import json
import os
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tempfile
import zipfile
import xml.etree.ElementTree as ET

from landing import render_landing
from update_delta import release_deltas

root = Path(__file__).resolve().parents[1]
os.chdir(root)
parser = argparse.ArgumentParser(description=__doc__)
parser.add_argument('--publish', action='store_true', help='deploy to the dedicated Cloudflare Pages project')
parser.add_argument('--metadata-only', action='store_true', help='announce the baseline without offering a download')
parser.add_argument('--no-restore', action='store_true')
parser.add_argument('--github-repo', default='', help='optional public Moooogle release mirror, repository name only')
args = parser.parse_args()
project = 'deno-updates-moooogle'
key = Path(os.environ.get('DENO_SIGNING_KEY', '~/.config/deno-battery/updates-rsa.pem')).expanduser().resolve()
if root in key.parents or not key.is_file() or (os.name != 'nt' and key.stat().st_mode & 0o077):
    sys.exit('Use a private signing key outside the project, readable by its owner only.')
modulus = subprocess.check_output(['openssl', 'rsa', '-in', key, '-modulus', '-noout']).decode().strip()
if bytes.fromhex(modulus.split('=')[1]) != base64.b64decode(Path('Updates/modulus.txt').read_bytes()):
    sys.exit('Signing key does not match the public key in the app.')
notes = json.loads(Path('Updates/notes.json').read_text('utf-8'))
version = ET.parse('DenoBattery.csproj').findtext('PropertyGroup/Version')
if notes['version'] != version or not re.fullmatch(r'(0|[1-9][0-9]*)(\.(0|[1-9][0-9]*)){2}', version):
    sys.exit('Update the project version and release notes together.')
if args.github_repo and (not re.fullmatch('[A-Za-z0-9_-]{1,100}', args.github_repo) or
                         args.github_repo.lower() == 'deno-feedback' or args.metadata_only):
    sys.exit('Invalid public mirror.')
flags = ['--no-restore'] if args.no_restore else []
subprocess.run([sys.executable, 'tools/package-win.py', *flags], check=True)
archive = root / 'release' / f'Deno-{version}-win-x64.zip'
data = b'' if args.metadata_only else archive.read_bytes()
deltas = list(release_deltas(root / 'release', version, data)) if data else []
patches = [{'from': source, 'size': len(patch), 'sha256': hashlib.sha256(patch).hexdigest()}
           for source, name, patch in deltas]
files, parts = [], {}
if data:
    with zipfile.ZipFile(io.BytesIO(data)) as package:
        for name in package.namelist():
            raw = package.read(name)
            packed = gzip.compress(raw, compresslevel=9, mtime=0)
            digest = hashlib.sha256(packed).hexdigest()
            files.append(dict(name=name, size=len(raw), sha256=hashlib.sha256(raw).hexdigest(),
                              packed=len(packed), digest=digest))
            parts[f'Deno-{version}-{digest}.part'] = packed
body = json.dumps(dict(product='DenoBattery-win-x64-v1', version=version,
                       size=len(data), sha256=hashlib.sha256(data).hexdigest() if data else '',
                       mirror=args.github_repo, zh=notes['zh'], en=notes['en'], patches=patches, files=files or None),
                  ensure_ascii=False, separators=(',', ':')).encode()
signature = subprocess.check_output(['openssl', 'dgst', '-sha256', '-sign', key], input=body)
signed = base64.b64encode(signature) + b'\n' + body
suffix = '-baseline' if args.metadata_only else ''
dest = root / 'release' / ('updates-' + version + suffix)
dest.mkdir(exist_ok=True)
with tempfile.TemporaryDirectory(dir=root/'obj') as temp:
    site = Path(temp)
    (site/'stable.txt').write_bytes(signed)
    (site/'_headers').write_text('/stable.txt\n  Cache-Control: no-store\n  X-Content-Type-Options: nosniff\n')
    (site/'404.html').write_text('Not found')
    if data:
        (site/archive.name).write_bytes(data)
        for name, packed in parts.items():
            (site/name).write_bytes(packed)
        for source, name, patch in deltas:
            (site/name).write_bytes(patch)
            print('Delta', name, len(patch), 'bytes', hashlib.sha256(patch).hexdigest(), flush=True)
        (site/'_redirects').write_text(f'/download /{archive.name} 302\n', encoding='utf-8')
        mirror = dict(name=archive.name, size=len(data), sha256=hashlib.sha256(data).hexdigest(), version=version)
        render_landing(site, '/download', mirror=mirror if args.github_repo == 'DenoBattery' else None)
    subprocess.run(['dotnet', 'build', 'tools/WidgetChecks', '-c', 'Release', *flags,
                    '-m:1', '-p:UseSharedCompilation=false'], check=True)
    subprocess.run(['dotnet', 'tools/WidgetChecks/bin/Release/net10.0/WidgetChecks.dll',
                    '--release', str(archive.parent/version), str(site)], check=True)
    for stale in [*dest.glob(f'Deno-*-to-{version}-win-x64.delta'), *dest.glob(f'Deno-{version}-*.part')]:
        if not (site/stale.name).exists():
            stale.unlink()
    for file in site.iterdir():
        shutil.copyfile(file, dest/file.name)
    print('Verified', dest, flush=True)
    if args.github_repo:
        print('GitHub Release assets:', ' '.join(['stable.txt', archive.name, *(name for _, name, _ in deltas), *parts]),
              flush=True)
    if args.publish:
        wrangler = os.environ.get('WRANGLER', 'wrangler')
        subprocess.run([wrangler, 'pages', 'deploy', str(site), '--project-name', project, '--branch', 'main'],
                       cwd=root/'Updates'/'landing' if data else temp, check=True)
        print('Published to https://' + project + '.pages.dev/stable.txt')
