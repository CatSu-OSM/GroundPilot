param([Parameter(Mandatory)][string]$Destination)
$ErrorActionPreference = 'Stop'
$cache = Join-Path (Split-Path $PSScriptRoot -Parent) '.local/whisper'
$voice = Join-Path $Destination 'voice'
$release = Join-Path $voice 'Release'
New-Item -ItemType Directory -Force -Path $cache,$release | Out-Null
function Get-VerifiedVoiceFile([string]$Name,[string]$Url,[string]$Digest) {
    $path = Join-Path $cache $Name
    if (!(Test-Path -LiteralPath $path)) { Invoke-WebRequest -Uri $Url -OutFile $path }
    if ((Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash -ne $Digest) { throw "Digest mismatch for $Name" }
    return $path
}
$zip = Get-VerifiedVoiceFile 'whisper-bin-x64.zip' 'https://github.com/ggml-org/whisper.cpp/releases/download/v1.8.6/whisper-bin-x64.zip' 'B07EA0B1B4115A38E1A7B07DEBF581F0B77D999925F8ACB8F39D322B0BA0A822'
$unpacked = Join-Path $cache 'v1.8.6'
Expand-Archive -LiteralPath $zip -DestinationPath $unpacked -Force
foreach ($file in 'whisper-cli.exe','whisper.dll','ggml-base.dll','ggml-cpu.dll','ggml.dll') {
    Copy-Item -LiteralPath (Join-Path $unpacked "Release/$file") -Destination $release
}
$source = 'https://huggingface.co/ggerganov/whisper.cpp/resolve/main'
$files = @(
    Get-VerifiedVoiceFile 'ggml-tiny.en.bin' "$source/ggml-tiny.en.bin" '921E4CF8686FDD993DCD081A5DA5B6C365BFDE1162E72B08D75AC75289920B1F'
    Get-VerifiedVoiceFile 'ggml-small.en-q5_1.bin' "$source/ggml-small.en-q5_1.bin" 'BFDFF4894DCB76BBF647D56263EA2A96645423F1669176F4844A1BF8E478AD30'
    Get-VerifiedVoiceFile 'ggml-org-LICENSE.txt' 'https://raw.githubusercontent.com/ggml-org/whisper.cpp/v1.8.6/LICENSE' '94F29BBED6A22C35B992C5C6EBF0E7C92F13B836B90F36F461C9CF2F0F1D010D'
    Get-VerifiedVoiceFile 'openai-LICENSE.txt' 'https://raw.githubusercontent.com/openai/whisper/main/LICENSE' 'B5D65A59060E68C4FF940E1EDDFA6F94B2D68FDF58ED7F4DD57721C997E35E9D'
)
Copy-Item -LiteralPath $files -Destination $voice
