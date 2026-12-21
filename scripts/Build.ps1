param([string]$AudioOutputDirectory = 'artifacts/audio')
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
if (-not [System.IO.Path]::IsPathRooted($AudioOutputDirectory)) {
    $AudioOutputDirectory = Join-Path $root $AudioOutputDirectory
}
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_SKIP_FIRST_TIME_EXPERIENCE = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:DOTNET_ADD_GLOBAL_TOOLS_TO_PATH = 'false'
$env:DOTNET_CLI_HOME = Join-Path $root '.local/dotnet'
$env:MSBUILDDISABLENODEREUSE = '1'
Push-Location $root
try {
    & dotnet build VVO.slnx -c Release --disable-build-servers -p:UseSharedCompilation=false -m:1
    if ($LASTEXITCODE -ne 0) { throw 'Release build failed.' }
    & dotnet 'tests/VVO.Checks/bin/Release/net11.0/VVO.Checks.dll'
    if ($LASTEXITCODE -ne 0) { throw 'Audio infrastructure checks failed.' }
    & dotnet 'tools/VVO.Render/bin/Release/net11.0/VVO.Render.dll' $AudioOutputDirectory
    if ($LASTEXITCODE -ne 0) { throw 'Diagnostic rendering failed.' }
    $plugins = Join-Path $root 'Unity/VVO.Unity/Assets/Plugins'
    New-Item -ItemType Directory -Force -Path $plugins | Out-Null
    Copy-Item -LiteralPath 'src/VVO.Core/bin/Release/netstandard2.1/VVO.Core.dll' -Destination $plugins -Force
    Write-Host 'VVO_BUILD_OK: Release build, checks, WAV export and Unity DLL sync completed.'
} finally { Pop-Location }
