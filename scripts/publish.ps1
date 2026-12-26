param(
    [switch]$WithVoice,
    [switch]$NoRestore
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$destination = Join-Path $root 'dist/GroundPilot-0.8.0-preview.1'
if (Test-Path $destination) { Remove-Item -Recurse -Force $destination }

if ($NoRestore) {
    dotnet publish (Join-Path $root 'apps/desktop-windows/GroundPilot.csproj') -c Release -r win-x64 --self-contained false -o $destination --no-restore
} else {
    dotnet publish (Join-Path $root 'apps/desktop-windows/GroundPilot.csproj') -c Release -r win-x64 --self-contained false -o $destination
}
if ($LASTEXITCODE -ne 0) { throw 'GroundPilot publish failed.' }

$fixtureOut = Join-Path $destination 'fixture'
if ($NoRestore) {
    dotnet publish (Join-Path $root 'apps/test-fixture/GroundPilot.TestFixture.csproj') -c Release -o $fixtureOut --no-restore
} else {
    dotnet publish (Join-Path $root 'apps/test-fixture/GroundPilot.TestFixture.csproj') -c Release -o $fixtureOut
}
if ($LASTEXITCODE -ne 0) { throw 'Fixture publish failed.' }

Copy-Item -LiteralPath (Join-Path $root 'THIRD_PARTY_NOTICES.md'),(Join-Path $root 'README.md'),(Join-Path $root 'LICENSE') -Destination $destination
$docs = Join-Path $destination 'docs'
New-Item -ItemType Directory -Force -Path $docs | Out-Null
foreach ($file in 'SECURITY.md','PRIVACY.md','ARCHITECTURE.md','CHANGELOG.md','ROADMAP.md') {
    Copy-Item -LiteralPath (Join-Path $root $file) -Destination $destination
}
Copy-Item -LiteralPath (Join-Path $root 'docs/acceptance-v0.5.md'),(Join-Path $root 'docs/TESTING.md'),(Join-Path $root 'docs/acceptance-v0.6.md'),(Join-Path $root 'docs/acceptance-v0.7.md'),(Join-Path $root 'docs/acceptance-v0.8.md') -Destination $docs

if ($WithVoice) {
    & (Join-Path $root 'scripts/install-voice.ps1') -Destination $destination
    if ($LASTEXITCODE -ne 0) { throw 'Voice pack installation failed.' }
}

$required = @(
    'GroundPilot.exe',
    'GroundPilot.dll',
    'GroundPilot.Core.dll',
    'fixture/GroundPilot.TestFixture.exe',
    'fixture/GroundPilot.TestFixture.dll',
    'README.md',
    'LICENSE',
    'docs/TESTING.md',
    'docs/acceptance-v0.7.md',
    'docs/acceptance-v0.8.md'
)
foreach ($rel in $required) {
    $full = Join-Path $destination $rel
    if (-not (Test-Path -LiteralPath $full)) {
        throw "Incomplete package: missing $rel"
    }
}

$checksumFile = Join-Path $destination 'SHA256SUMS.txt'
$targets = Get-ChildItem -Path $destination -File -Recurse | Where-Object { $_.Name -ne 'SHA256SUMS.txt' } | Sort-Object FullName
$lines = foreach ($item in $targets) {
    $hash = (Get-FileHash -LiteralPath $item.FullName -Algorithm SHA256).Hash.ToLowerInvariant()
    $relPath = $item.FullName.Substring($destination.Length + 1).Replace('\', '/')
    "$hash  $relPath"
}
Set-Content -LiteralPath $checksumFile -Value $lines -Encoding ascii

# Verify generated checksums
foreach ($line in Get-Content -LiteralPath $checksumFile) {
    $parts = $line -split '\s+', 2
    $expected = $parts[0]
    $file = Join-Path $destination ($parts[1].Replace('/', '\'))
    $actual = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($actual -ne $expected) {
        throw "Checksum verification failed for $($parts[1])"
    }
}
Write-Host "Published and verified $destination ($($lines.Count) files)."
