param(
    [switch]$WithVoice,
    [switch]$NoRestore,
    [switch]$RequireClean
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$version = 'GroundPilot-0.9.0-preview.1'
$dist = Join-Path $root 'dist'
$final = Join-Path $dist $version
if (Test-Path -LiteralPath $final) { throw "Package already exists at $final." }
$source = (git -C $root rev-parse HEAD).Trim()
if ($LASTEXITCODE -ne 0) { throw 'Could not resolve the source commit.' }
$dirty = git -C $root status --porcelain --untracked-files=normal
if ($LASTEXITCODE -ne 0) { throw 'Could not inspect the source checkout.' }
if ($RequireClean -and $dirty) { throw 'Release packaging requires a clean Git checkout.' }
if ($env:GITHUB_ACTIONS -eq 'true' -and $source -ne $env:GITHUB_SHA) { throw 'CI checkout does not match GITHUB_SHA.' }
New-Item -ItemType Directory -Force -Path $dist | Out-Null
$destination = Join-Path $dist ('.stage-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $destination | Out-Null
try {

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

Copy-Item -LiteralPath (Join-Path $root 'docs/acceptance-v0.9.md'),(Join-Path $root 'docs/releasing.md'),(Join-Path $root 'docs/usability-preview.md') -Destination $docs
$checkout = if ($dirty) { 'working-tree' } else { 'clean' }
Set-Content -LiteralPath (Join-Path $destination 'SOURCE.txt') -Value "commit=$source","checkout=$checkout" -Encoding ascii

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
    'docs/acceptance-v0.8.md',
    'docs/acceptance-v0.9.md',
    'SOURCE.txt'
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
$proc = Start-Process (Join-Path $destination 'GroundPilot.exe') -ArgumentList '--smoke-test' -WindowStyle Hidden -Wait -PassThru
if ($proc.ExitCode -ne 0) { throw "GroundPilot smoke test failed with $($proc.ExitCode)." }
$archive = Join-Path $dist ('.stage-' + [guid]::NewGuid().ToString('N') + '.zip')
try {
    Compress-Archive -Path (Join-Path $destination '*') -DestinationPath $archive -CompressionLevel Optimal
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [IO.Compression.ZipFile]::OpenRead($archive)
    try {
        foreach ($line in $lines) {
            $hash, $name = $line -split '\s+', 2
            $entry = $zip.GetEntry($name)
            if ($null -eq $entry) { throw "ZIP is missing $name." }
            $stream = $entry.Open()
            try { $actual = (Get-FileHash -InputStream $stream -Algorithm SHA256).Hash.ToLowerInvariant() }
            finally { $stream.Dispose() }
            if ($actual -ne $hash) { throw "ZIP verification failed for $name." }
        }
        if ($null -eq $zip.GetEntry('SHA256SUMS.txt')) { throw 'ZIP is missing its manifest.' }
    } finally { $zip.Dispose() }
    $release = New-Item -ItemType Directory -Path (Join-Path $destination 'release')
    $zipName = "$version-win-x64.zip"
    $hash = (Get-FileHash -LiteralPath $archive -Algorithm SHA256).Hash.ToLowerInvariant()
    Move-Item -LiteralPath $archive -Destination (Join-Path $release.FullName $zipName)
    Set-Content -LiteralPath (Join-Path $release.FullName "$zipName.sha256") -Value "$hash  $zipName" -Encoding ascii
    Move-Item -LiteralPath $destination -Destination $final
    Write-Host "Published and verified $final ($($lines.Count) files)."
} finally {
    if (Test-Path -LiteralPath $archive -PathType Leaf) { Remove-Item -LiteralPath $archive }
}
} finally {
    if ((Test-Path -LiteralPath $destination -PathType Container) -and
        (Split-Path -Parent (Resolve-Path -LiteralPath $destination).Path) -eq (Resolve-Path -LiteralPath $dist).Path -and
        (Split-Path -Leaf $destination) -match '^\.stage-[a-f0-9]{32}$') {
        Remove-Item -LiteralPath $destination -Recurse -Force
    }
}
