"""Build and check a portable folder for Windows with system .NET Framework."""
from pathlib import Path
import json
import os
import subprocess
import sys
import tempfile
import zipfile
import xml.etree.ElementTree as ET

root = Path(__file__).resolve().parents[1]
os.chdir(root)
build = ET.parse('DenoBattery.csproj').findtext('PropertyGroup/Version')
out = root / 'release' / build
out.mkdir(exist_ok=True, parents=True)
command = ['dotnet', 'publish', 'DenoBattery.csproj', '-f', 'net48', '-c', 'Release',
           '-m:1', '-p:UseSharedCompilation=false', '-o', str(out)]
if '--no-restore' in sys.argv:
    command.append('--no-restore')
subprocess.run(command, check=True)
assets = json.loads(Path('obj/project.assets.json').read_text())
packages = list(map(Path, assets['packageFolders']))
libs = assets['targets'].get('net48') or assets['targets']['.NETFramework,Version=v4.8']
def package(name):
    key = next(k for k in libs if k.split('/')[0] == name)
    relative = assets['libraries'][key]['path']
    return next(p/relative for p in packages if (p/relative).is_dir())

system = ['System.Memory', 'System.Buffers', 'System.Numerics.Vectors',
          'System.Runtime.CompilerServices.Unsafe']
names = ['DenoBattery.exe', 'DenoBattery.exe.config', 'SkiaSharp.dll', 'libSkiaSharp.dll',
         *(name+'.dll' for name in system)]
if '.NETFramework,Version=v4.8' not in (out/names[1]).read_text():
    raise ValueError('Expected .NET Framework 4.8')
native = package('SkiaSharp.NativeAssets.Win32') / 'runtimes/win-x64/native/libSkiaSharp.dll'
if native.read_bytes() != (out/'libSkiaSharp.dll').read_bytes():
    raise ValueError('Expected the x64 Skia library')
(out/'Demo.cmd').write_bytes(b'@echo off\r\nstart "" "%~dp0DenoBattery.exe" --demo\r\n')
(out/'QUICKSTART.txt').write_text(Path('QUICKSTART.txt').read_text(),encoding='utf-8-sig')
for file in ['LICENSE', 'THIRD-PARTY-NOTICES']:
    texts = {}
    for name in ['SkiaSharp', 'SkiaSharp.NativeAssets.Win32', *system]:
        src = next(p for p in package(name).iterdir() if p.name.upper()==file+'.TXT')
        texts.setdefault(src.read_text(encoding='utf-8-sig'), []).append(name)
    body = '\n\n'.join(', '.join(packages)+'\n\n'+content for content,packages in texts.items())
    (out/(file+'.txt')).write_text(body, encoding='utf-8')
(out/'Check-USB.cmd').write_bytes(
    b'@echo off\r\npushd "%~dp0" || exit /b 1\r\n'
    b'echo Checking USB battery support...\r\n'
    b'start "" /wait "%~dp0DenoBattery.exe" --check-usb\r\n'
    b'if errorlevel 1 (echo Could not write Deno-USB.txt. & pause) else (start "" notepad.exe "Deno-USB.txt")\r\n'
    b'popd\r\n')
names += ['Check-USB.cmd','Demo.cmd','QUICKSTART.txt','LICENSE.txt','THIRD-PARTY-NOTICES.txt']
(out/'Support').mkdir(exist_ok=True)
check = 'Support/Check-Startup.cmd'
(out/check).write_bytes((root/'tools/Check-Startup.cmd').read_text().replace('\n', '\r\n').encode('ascii'))
names.append(check)
archive = out.parent / f'Deno-{build}-win-x64.zip'
with zipfile.ZipFile(archive,'w',zipfile.ZIP_DEFLATED,compresslevel=9) as z:
    for name in names:
        # Keep repeated builds of identical binaries byte-for-byte reproducible.
        info = zipfile.ZipInfo(name, date_time=(2026, 1, 1, 0, 0, 0))
        info.create_system = 0
        info.external_attr = 0x20
        z.writestr(info, (out/name).read_bytes(), compress_type=zipfile.ZIP_DEFLATED, compresslevel=9)
with zipfile.ZipFile(archive) as z, tempfile.TemporaryDirectory() as tmp:
    z.extractall(tmp)
    for name in names:
        if (Path(tmp)/name).read_bytes() != (out/name).read_bytes():
            raise ValueError('Package mismatch in '+name)
print(archive,archive.stat().st_size,'bytes')
