# Builds the app and the mtc command-line tool. Example: build.ps1 -Rid win-x64 -SelfContained
param([string]$Rid = 'win-x64', [switch]$SelfContained, [string]$Name = $Rid)
$ErrorActionPreference = 'Stop'
$root = Split-Path $PSScriptRoot; $out = "$root\dist\$Name"; $sc = if ($SelfContained) { 'true' } else { 'false' }
foreach ($p in 'Mtc.Cli', 'Mtc.Ide') { dotnet publish "$root\$p" -c Release -r $Rid --self-contained $sc -o $out -v q --nologo; if ($LASTEXITCODE) { throw "Build failed: $p" } }
python "$PSScriptRoot\notices.py" $Name; if ($LASTEXITCODE) { throw 'Licence notices failed' }
