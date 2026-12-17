"""Render the download page from the same metadata as the Windows update."""
import base64
import hashlib
from html import escape
import json
from pathlib import Path
from string import Template

ROOT = Path(__file__).resolve().parents[1]
SOURCE = ROOT / 'Updates' / 'landing'


def render_landing(site, archive, *, standalone=False):
    values = {'download': escape(archive, quote=True)}
    motion = SOURCE / 'motion'
    dist = motion / 'dist'
    images = [SOURCE / name for name in ('deno.png', 'window.webp', 'portrait.webp',
              'mouse.webp', 'keyboard.webp', 'headset.webp', 'skyline.webp')]
    images.extend(SOURCE / f'{lang}-{state}{suffix}.webp'
               for lang in ('zh', 'en') for state in ('Normal', 'Low', 'Recovered')
               for suffix in ('', '-panel') if state != 'Normal' or suffix)
    for asset in (*images, motion / 'Deno.riv', dist / 'rive.wasm'):
        key = asset.stem.replace('-', '_')
        if standalone:
            mime = {'.riv': 'application/octet-stream', '.wasm': 'application/wasm',
                    '.png': 'image/png', '.webp': 'image/webp'}[asset.suffix]
            content = base64.b64encode(asset.read_bytes()).decode('ascii')
            values[key] = f'data:{mime};base64,{content}'
        else:
            (site / asset.name).write_bytes(asset.read_bytes())
            values[key] = asset.name
    values['css'] = (SOURCE / 'landing.css').read_text('utf-8')
    if standalone:
        values['motion'] = '<script>' + (dist / 'motion.js').read_text('utf-8') + '</script>'
    else:
        (site / 'motion.js').write_bytes((dist / 'motion.js').read_bytes())
        values['motion'] = '<script src="motion.js" defer></script>'
    page = Template((SOURCE / 'index.html').read_text('utf-8')).substitute(values)
    (site / 'index.html').write_text(page, encoding='utf-8')


if __name__ == '__main__':
    # Local design preview only. Never rebuild, sign or upload a release.
    notes = json.loads((ROOT / 'Updates/notes.json').read_text('utf-8'))
    site = ROOT / 'release' / ('updates-' + notes['version'])
    feed = json.loads((site / 'stable.txt').read_bytes().split(b'\n', 1)[1])
    archive = f"Deno-{notes['version']}-win-x64.zip"
    data = (site / archive).read_bytes()
    if (feed['version'] != notes['version'] or feed['size'] != len(data)
            or feed['sha256'] != hashlib.sha256(data).hexdigest()):
        raise SystemExit('The local ZIP does not match the release metadata.')
    render_landing(site, '/download')
    preview = ROOT / 'design' / 'landing'
    preview.mkdir(exist_ok=True)
    render_landing(preview, 'https://deno-updates-moooogle.pages.dev/download', standalone=True)
    print(preview / 'index.html')
