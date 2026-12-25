$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
dotnet publish (Join-Path $root 'apps/desktop-windows/GroundPilot.csproj') -c Release -r win-x64 --self-contained false -o (Join-Path $root 'dist/GroundPilot-0.4.0-preview.1')
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
