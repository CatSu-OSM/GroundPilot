param([switch]$WithVoice)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$destination = Join-Path $root 'dist/GroundPilot-0.7.0-preview.1'
dotnet publish (Join-Path $root 'apps/desktop-windows/GroundPilot.csproj') -c Release -r win-x64 --self-contained false -o $destination --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Publish failed.' }
dotnet publish (Join-Path $root 'apps/test-fixture/GroundPilot.TestFixture.csproj') -c Release -o (Join-Path $destination 'fixture') --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Fixture publish failed.' }
Copy-Item -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md'),(Join-Path $root 'README.md'),(Join-Path $root 'LICENSE') -Destination $destination
$docs = Join-Path $destination 'docs'
New-Item -ItemType Directory -Force -Path $docs | Out-Null
foreach ($file in 'SECURITY.md','PRIVACY.md','ARCHITECTURE.md','CHANGELOG.md','ROADMAP.md') {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $destination
}
Copy-Item -LiteralPath (Join-Path $root 'docs/acceptance-v0.5.md'),(Join-Path $root 'docs/TESTING.md'),(Join-Path $root 'docs/acceptance-v0.6.md'),(Join-Path $root 'docs/acceptance-v0.7.md') -Destination $docs
if ($WithVoice) {
    & (Join-Path $root 'scripts/install-voice.ps1') -Destination $destination
}
