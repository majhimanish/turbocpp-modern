"""Puts LICENSE and THIRD-PARTY-NOTICES.txt into a published build: notices.py <folder in dist>.
The list comes from the build's own .deps.json files, and the texts from the NuGet packages it was made from."""
import json, os, pathlib, re, shutil, sys
root = pathlib.Path(__file__).resolve().parent.parent; out = root / 'dist' / sys.argv[1]
nuget = pathlib.Path(os.environ.get('NUGET_PACKAGES') or pathlib.Path.home() / '.nuget/packages')
MIT = (root / 'LICENSE').read_text('utf-8').split('\n\n', 2)[2]
parts, texts = set(), {}
for f in out.glob('*.deps.json'): parts |= {k for k, v in json.loads(f.read_text('utf-8'))['libraries'].items() if v['type'] != 'project'}
if not parts: sys.exit('Build first: ' + str(out))
for part in sorted(parts, key=str.lower):
    name, ver = part.split('/'); folder = nuget / name.removeprefix('runtimepack.').lower() / ver
    if not folder.is_dir(): sys.exit(f'{part} is in the build, but its package was not found in {nuget}')
    spec = next(folder.glob('*.nuspec')).read_text('utf-8-sig'); files = [p for p in sorted(folder.iterdir()) if re.match(r'(license|third-party-notices)(\.txt)?$', p.name, re.I)]
    if files: found = [p.read_text('utf-8-sig', errors='replace').replace('\r\n', '\n').strip() for p in files]
    elif re.search(r'<license type="expression">MIT</license>', spec): found = ['MIT License\n\n' + re.search(r'<copyright>([^<]*)', spec)[1].strip() + '\n\n' + MIT.strip()]
    else: sys.exit(f'{part} has no licence text. Add it by hand.')
    for t in found: texts.setdefault(t, []).append(f'{name.removeprefix("runtimepack.")} {ver}')
line = '=' * 78
body = 'Modern Turbo C++ includes the parts listed here. Each keeps its own licence.\nDOSBox-X and Turbo C++ are not included.\n\n' + '\n\n'.join(f'{line}\n' + '\n'.join(n) + f'\n{line}\n\n{t}' for t, n in texts.items()) + '\n'
(out / 'THIRD-PARTY-NOTICES.txt').write_text(body, 'utf-8', newline='\r\n' if 'win' in sys.argv[1] else '\n'); shutil.copy(root / 'LICENSE', out / 'LICENSE')
print(sys.argv[1], len(parts), 'parts,', len(texts), 'texts,', len(body) // 1024, 'KB')
