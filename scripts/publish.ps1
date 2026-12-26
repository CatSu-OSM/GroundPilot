param([switch]$WithVoice)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
dotnet publish (Join-Path $root 'apps/desktop-windows/GroundPilot.csproj') -c Release -r win-x64 --self-contained false -o (Join-Path $root 'dist/GroundPilot-0.5.0-preview.1')
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
$destination = Join-Path $root 'dist/GroundPilot-0.5.0-preview.1'
Copy-Item -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md'),(Join-Path $root 'README.md'),(Join-Path $root 'LICENSE') -Destination $destination
if ($WithVoice) {
    & (Join-Path $root 'scripts/install-voice.ps1') -Destination $destination
}
