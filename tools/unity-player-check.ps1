[CmdletBinding()]
param(
    [string]$UnityPath = "",
    [string]$Configuration = "Release",
    [switch]$SkipPluginStaging
)

# Headless Unity verification: stage the shared plugins, build a Windows player
# and run the in-player loopback self-test. Requires an activated Unity license.
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$project = Join-Path $root "src\LaneFight.Client.Unity"
$artifacts = Join-Path $root "artifacts"
$buildLog = Join-Path $artifacts "unity-build.log"
$selfTestLog = Join-Path $artifacts "unity-selftest.log"
$player = Join-Path $artifacts "unity-build\LaneFight.exe"

if (-not (Test-Path $project)) {
    throw "Missing Unity project at $project."
}

New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

if (-not $SkipPluginStaging) {
    & (Join-Path $PSScriptRoot "build-core.ps1") -Configuration $Configuration
}

if (-not $UnityPath) {
    $candidates = Get-ChildItem (Join-Path $env:ProgramFiles "Unity\Hub\Editor") -Directory -ErrorAction SilentlyContinue |
        Sort-Object Name -Descending |
        ForEach-Object { Join-Path $_.FullName "Editor\Unity.exe" } |
        Where-Object { Test-Path $_ }

    $UnityPath = $candidates | Select-Object -First 1
}

if (-not $UnityPath -or -not (Test-Path $UnityPath)) {
    throw "Unity.exe not found. Pass -UnityPath or install a Unity 6 editor via Unity Hub."
}

Write-Host "Using $UnityPath"

$buildArgs = @(
    "-batchmode",
    "-nographics",
    "-quit",
    "-projectPath", $project,
    "-executeMethod", "LaneFight.UnityClient.EditorTools.LaneFightBuild.BuildWindows64FromCommandLine",
    "-logFile", $buildLog
)

$build = Start-Process -FilePath $UnityPath -ArgumentList $buildArgs -PassThru -Wait
if ($build.ExitCode -ne 0 -or -not (Test-Path $player)) {
    throw "Unity player build failed (exit $($build.ExitCode)). See $buildLog."
}

$selfTestArgs = @(
    "-batchmode",
    "-nographics",
    "-lanefight-selftest",
    "-logFile", $selfTestLog
)

$selfTest = Start-Process -FilePath $player -ArgumentList $selfTestArgs -PassThru -Wait
if ($selfTest.ExitCode -ne 0) {
    throw "Unity self-test failed (exit $($selfTest.ExitCode)). See $selfTestLog."
}

if (-not (Select-String -Path $selfTestLog -Pattern "LaneFight self-test OK" -Quiet)) {
    throw "Self-test log is missing the success line. See $selfTestLog."
}

Write-Host "Unity player check OK: $player"
