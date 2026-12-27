"""Packs published builds: package.py linux-x64 | osx-arm64 | osx-x64. Run build.ps1 -Rid <rid> -SelfContained first."""
import io, pathlib, struct, sys, tarfile
root = pathlib.Path(__file__).resolve().parent.parent; rid = sys.argv[1]; src = root / 'dist' / rid; ver = '0.1.0'
if not (src / 'ModernTurboCpp').exists(): sys.exit('Build first: setup/build.ps1 -SelfContained -Rid ' + rid)
ico = (root / 'Mtc.Ide/icon.ico').read_bytes(); n = struct.unpack_from('<H', ico, 4)[0]; png = {}
for i in range(n):
    size, off = struct.unpack_from('<II', ico, 6 + i * 16 + 8); png[ico[6 + i * 16] or 256] = ico[off:off + size]
def add(t, name, data, exe=False):
    i = tarfile.TarInfo(name); i.size = len(data); i.mode = 0o755 if exe else 0o644; i.mtime = 1798300800; t.addfile(i, io.BytesIO(data))
def tree(t, prefix):
    for f in sorted(src.rglob('*')):
        if f.is_file() and f.suffix != '.pdb': add(t, prefix + f.relative_to(src).as_posix(), f.read_bytes(), f.name in ('ModernTurboCpp', 'mtc', 'createdump') or f.suffix in ('.so', '.dylib'))
text = lambda p: (root / p).read_bytes().replace(b'\r\n', b'\n'); readme = text('README.md')
out = root / 'dist' / f'modern-turbo-cpp-{ver}-{rid}.tar.gz'
with tarfile.open(out, 'w:gz', compresslevel=6) as t:
    if rid.startswith('linux'):
        top = f'modern-turbo-cpp-{ver}/'; tree(t, top + 'app/'); add(t, top + 'install.sh', text('setup/linux-install.sh'), True); add(t, top + 'uninstall.sh', text('setup/linux-uninstall.sh'), True)
        add(t, top + 'modern-turbo-cpp.png', png[256]); add(t, top + 'README.md', readme); add(t, top + 'LICENSE', text('LICENSE'))
    else:
        top = 'Modern Turbo C++.app/Contents/'; tree(t, top + 'MacOS/')
        icns = b''.join(k + struct.pack('>I', len(png[s]) + 8) + png[s] for k, s in ((b'ic11', 32), (b'ic12', 64), (b'ic07', 128), (b'ic08', 256)))
        add(t, top + 'Resources/icon.icns', b'icns' + struct.pack('>I', len(icns) + 8) + icns); add(t, 'README.md', readme); add(t, 'LICENSE', text('LICENSE'))
        add(t, top + 'Info.plist', f'''<?xml version="1.0" encoding="UTF-8"?>
<!DOCTYPE plist PUBLIC "-//Apple//DTD PLIST 1.0//EN" "http://www.apple.com/DTDs/PropertyList-1.0.dtd">
<plist version="1.0"><dict>
<key>CFBundleName</key><string>Modern Turbo C++</string><key>CFBundleDisplayName</key><string>Modern Turbo C++</string>
<key>CFBundleIdentifier</key><string>org.modernturbocpp.app</string><key>CFBundleExecutable</key><string>ModernTurboCpp</string>
<key>CFBundleIconFile</key><string>icon</string><key>CFBundlePackageType</key><string>APPL</string>
<key>CFBundleShortVersionString</key><string>{ver}</string><key>CFBundleVersion</key><string>{ver}</string>
<key>LSMinimumSystemVersion</key><string>14.0</string><key>NSHighResolutionCapable</key><true/>
<key>CFBundleDocumentTypes</key><array><dict><key>CFBundleTypeName</key><string>C or C++ source</string><key>CFBundleTypeRole</key><string>Editor</string>
<key>LSHandlerRank</key><string>Alternate</string><key>CFBundleTypeExtensions</key><array><string>cpp</string><string>c</string><string>h</string><string>CPP</string><string>C</string><string>H</string></array></dict></array>
</dict></plist>
'''.encode())
print(out, f'{out.stat().st_size / 1e6:.0f} MB')
