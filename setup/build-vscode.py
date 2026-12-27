"""Packs the VS Code extension into dist/modern-turbo-cpp-<version>.vsix. Needs only Python."""
import json, pathlib, struct, zipfile
root = pathlib.Path(__file__).resolve().parent.parent; src = root / 'vscode'; out = root / 'dist'; out.mkdir(exist_ok=True)
ico = (root / 'Mtc.Ide/icon.ico').read_bytes(); n = struct.unpack_from('<H', ico, 4)[0]; size, off = struct.unpack_from('<II', ico, 6 + (n - 1) * 16 + 8)
(src / 'icon.png').write_bytes(ico[off:off + size])
p = json.loads((src / 'package.json').read_text('utf-8'))
manifest = f'''<?xml version="1.0" encoding="utf-8"?>
<PackageManifest Version="2.0.0" xmlns="http://schemas.microsoft.com/developer/vsx-schema/2011">
<Metadata><Identity Language="en-US" Id="{p['name']}" Version="{p['version']}" Publisher="{p['publisher']}"/><DisplayName>{p['displayName']}</DisplayName><Description xml:space="preserve">{p['description']}</Description><Categories>Programming Languages</Categories><License>extension/LICENSE.txt</License><Icon>extension/icon.png</Icon>
<Properties><Property Id="Microsoft.VisualStudio.Code.Engine" Value="{p['engines']['vscode']}"/></Properties></Metadata>
<Installation><InstallationTarget Id="Microsoft.VisualStudio.Code"/></Installation><Dependencies/>
<Assets><Asset Type="Microsoft.VisualStudio.Code.Manifest" Path="extension/package.json" Addressable="true"/><Asset Type="Microsoft.VisualStudio.Services.Content.Details" Path="extension/README.md" Addressable="true"/><Asset Type="Microsoft.VisualStudio.Services.Content.License" Path="extension/LICENSE.txt" Addressable="true"/><Asset Type="Microsoft.VisualStudio.Services.Icons.Default" Path="extension/icon.png" Addressable="true"/></Assets></PackageManifest>'''
types_xml = '<?xml version="1.0" encoding="utf-8"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types">' + ''.join(f'<Default Extension="{e}" ContentType="{t}"/>' for e, t in [('json', 'application/json'), ('js', 'application/javascript'), ('md', 'text/markdown'), ('txt', 'text/plain'), ('png', 'image/png'), ('vsixmanifest', 'text/xml')]) + '</Types>'
target = out / f"{p['name']}-{p['version']}.vsix"
with zipfile.ZipFile(target, 'w', zipfile.ZIP_DEFLATED) as z:
    z.writestr('[Content_Types].xml', types_xml); z.writestr('extension.vsixmanifest', manifest)
    for f in ('package.json', 'extension.js', 'README.md', 'icon.png'): z.write(src / f, 'extension/' + f)
    z.write(root / 'LICENSE', 'extension/LICENSE.txt')
print(target)
