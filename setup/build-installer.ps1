# Builds dist\ModernTurboCpp-Setup-<version>.exe. Needs Inno Setup 6 and Python.
$ErrorActionPreference = 'Stop'
$iscc = "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe", "${env:ProgramFiles(x86)}\Inno Setup 6\ISCC.exe" | Where-Object { Test-Path $_ } | Select-Object -First 1
if (-not $iscc) { throw 'Inno Setup 6 was not found: https://jrsoftware.org/isinfo.php' }
& "$PSScriptRoot\build.ps1" -Rid win-x64 -SelfContained -Name win-x64-full
python "$PSScriptRoot\build-vscode.py"; if ($LASTEXITCODE) { throw 'Extension build failed' }
& $iscc /Qp "$PSScriptRoot\windows.iss"; if ($LASTEXITCODE) { throw 'Setup build failed' }
