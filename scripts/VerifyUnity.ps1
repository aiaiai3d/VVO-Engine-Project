param(
    [string]$EditorPath = 'F:\unitydata\6000.6.10f1\Editor\Unity.exe',
    [ValidateRange(1, 3600)][int]$TimeoutSeconds = 300
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root 'Unity/VVO.Unity'
$logs = Join-Path $root 'artifacts/logs'
New-Item -ItemType Directory -Force -Path $logs | Out-Null
$log = Join-Path $logs 'unity-setup.log'
$baseline = Join-Path $root 'artifacts/audio/diagnostic-220hz.wav'
$actual = Join-Path $root 'artifacts/audio/unity-diagnostic-220hz.wav'
if (!(Test-Path -LiteralPath $baseline)) { throw 'Run scripts/Build.ps1 first.' }
if (!(Test-Path -LiteralPath $EditorPath)) { throw "Editor not found: $EditorPath" }
# Preserve earlier results while ensuring that stale output cannot pass this run.
$stamp = [DateTime]::UtcNow.ToString('yyyyMMdd-HHmmss-fffffff')
foreach ($path in @($log, $actual)) {
    if (Test-Path -LiteralPath $path) { Move-Item -LiteralPath $path -Destination "$path.$stamp.bak" }
}
& unity run $project --editor-path $EditorPath --timeout $TimeoutSeconds --log-file $log --no-tail --format json --non-interactive -- -nographics -executeMethod VVO.Editor.VvoWorkbench.VerifyImport
if ($LASTEXITCODE -ne 0) { throw "Unity verification failed (exit $LASTEXITCODE). See $log" }
if (!(Test-Path -LiteralPath $log) -or !(Select-String -LiteralPath $log -SimpleMatch 'VVO_SETUP_OK' -Quiet)) {
    throw 'Unity did not report VVO_SETUP_OK.'
}
if (!(Test-Path -LiteralPath $actual)) { throw 'Unity did not export the diagnostic WAV.' }
$expectedHash = (Get-FileHash -LiteralPath $baseline -Algorithm SHA256).Hash
$actualHash = (Get-FileHash -LiteralPath $actual -Algorithm SHA256).Hash
if ($expectedHash -ne $actualHash) { throw "Unity/.NET WAV mismatch: $expectedHash != $actualHash" }
Write-Host "VVO_UNITY_OK: import and WAV SHA-256 verified ($actualHash)."
