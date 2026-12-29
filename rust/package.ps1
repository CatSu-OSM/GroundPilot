[CmdletBinding()]
param(
    [ValidateSet('x86_64-pc-windows-msvc', 'x86_64-pc-windows-gnu')]
    [string]$Target = 'x86_64-pc-windows-msvc'
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
Push-Location $PSScriptRoot
try {
    cargo build --locked --release --target $Target
    if ($LASTEXITCODE -ne 0) { throw 'Cargo release build failed.' }

    $metadataJson = cargo metadata --locked --format-version 1 --filter-platform $Target
    if ($LASTEXITCODE -ne 0) { throw 'Cargo dependency inventory failed.' }
    $metadata = $metadataJson | ConvertFrom-Json
    $commit = git rev-parse HEAD
    if ($LASTEXITCODE -ne 0) { throw 'Git commit lookup failed.' }
    $workingChanges = git status --porcelain
    if ($LASTEXITCODE -ne 0) { throw 'Git status lookup failed.' }
    $checkout = if ($workingChanges) { 'modified' } else { 'clean' }

    $dist = Join-Path $root 'dist/rust'
    $stage = Join-Path $dist ([guid]::NewGuid().ToString('N'))
    $notices = Join-Path $stage 'licenses'
    New-Item -ItemType Directory -Path $notices -Force | Out-Null
    $exe = Join-Path $metadata.target_directory "$Target/release/groundpilot.exe"
    Copy-Item -LiteralPath $exe -Destination (Join-Path $stage 'GroundPilot.exe')
    Copy-Item -LiteralPath (Join-Path $root 'LICENSE') -Destination $stage
    Copy-Item -LiteralPath (Join-Path $root 'docs/RUST-BUILD.md') -Destination $stage
    "commit=$commit","checkout=$checkout","target=$Target" | Set-Content (Join-Path $stage 'SOURCE.txt')

    $resolved = $metadata.resolve.nodes.id
    $inventory = foreach ($package in $metadata.packages | Sort-Object name, version) {
        if (!$package.source -or $package.id -notin $resolved) { continue }
        $directory = Split-Path -Parent $package.manifest_path
        $destination = Join-Path $notices "$($package.name)-$($package.version)"
        $files = Get-ChildItem -LiteralPath $directory -File |
            Where-Object Name -Match '^(LICENSE|LICENCE|COPYING|COPYRIGHT|NOTICE|OFL|UNLICENSE)([._-]|$)'
        if ($package.name -eq 'epaint_default_fonts') {
            $files = @($files) + @(Get-ChildItem -LiteralPath $directory -Recurse -File |
                Where-Object Name -In 'emoji-icon-font-mit-license.txt','Hack-Regular.txt','OFL.txt','UFL.txt')
        }
        if ($package.license_file) {
            $files = @($files) + (Get-Item -LiteralPath (Join-Path $directory $package.license_file))
        }
        if ($files) {
            New-Item -ItemType Directory -Path $destination -Force | Out-Null
            $files | Sort-Object FullName -Unique | ForEach-Object {
                Copy-Item -LiteralPath $_.FullName -Destination $destination
            }
        }
        "$($package.name) $($package.version) | $($package.license) | $($package.repository)"
    }
    $inventory | Set-Content (Join-Path $notices 'DEPENDENCIES.txt')

    $zip = Join-Path $dist "GroundPilot-rust-$Target.zip"
    Compress-Archive -Path (Join-Path $stage '*') -DestinationPath $zip -Force
    $hash = (Get-FileHash -LiteralPath $zip -Algorithm SHA256).Hash.ToLowerInvariant()
    "$hash  $([IO.Path]::GetFileName($zip))" | Set-Content -LiteralPath "$zip.sha256" -Encoding ascii
    Write-Output $zip
    Write-Output "$zip.sha256"
}
finally {
    Pop-Location
}
