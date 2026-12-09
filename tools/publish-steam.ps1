[CmdletBinding()]
param(
    [ValidateSet("win-x64", "linux-x64", "osx-x64", "osx-arm64")]
    [string]$Runtime = "win-x64",
    [string]$Configuration = "Release",
    [string]$OutputRoot = "",
    [switch]$NoClean
)

# Produces self-contained Steam host/client folders that run without the .NET SDK
# on the second machine. Use -Runtime for the Posix flavors:
#   .\tools\publish-steam.ps1
#   .\tools\publish-steam.ps1 -Runtime linux-x64
#   .\tools\publish-steam.ps1 -Runtime osx-arm64
$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
if (-not $OutputRoot) {
    $OutputRoot = Join-Path $root "artifacts\publish"
}

$platform = if ($Runtime -like "win-*") { "Win64" } else { "Posix" }

# Facepunch ships one managed wrapper per native library name, and the Posix
# project copies both Posix natives, so each target keeps only its own.
$targets = @{
    "win-x64" = @{
        Managed = "Facepunch.Steamworks.Win64.dll"
        Native = "steam_api64.dll"
        ServerExe = "LaneFight.Server.exe"
        ClientExe = "LaneFight.Client.Console.exe"
        Prune = @("libsteam_api.so", "libsteam_api.dylib", "Facepunch.Steamworks.Posix.dll")
    }
    "linux-x64" = @{
        Managed = "Facepunch.Steamworks.Posix.dll"
        Native = "libsteam_api.so"
        ServerExe = "LaneFight.Server"
        ClientExe = "LaneFight.Client.Console"
        Prune = @("steam_api64.dll", "libsteam_api.dylib", "Facepunch.Steamworks.Win64.dll")
    }
    "osx-x64" = @{
        Managed = "Facepunch.Steamworks.Posix.dll"
        Native = "libsteam_api.dylib"
        ServerExe = "LaneFight.Server"
        ClientExe = "LaneFight.Client.Console"
        Prune = @("steam_api64.dll", "libsteam_api.so", "Facepunch.Steamworks.Win64.dll")
    }
    "osx-arm64" = @{
        Managed = "Facepunch.Steamworks.Posix.dll"
        Native = "libsteam_api.dylib"
        ServerExe = "LaneFight.Server"
        ClientExe = "LaneFight.Client.Console"
        Prune = @("steam_api64.dll", "libsteam_api.so", "Facepunch.Steamworks.Win64.dll")
    }
}

$target = $targets[$Runtime]
$targetRoot = Join-Path $OutputRoot $Runtime
$appIdFile = Join-Path $root "steam_appid.txt"

$jobs = @(
    @{
        Name = "server"
        Project = Join-Path $root "src\LaneFight.Server\LaneFight.Server.csproj"
        Destination = Join-Path $targetRoot "server"
        Executable = $target.ServerExe
    },
    @{
        Name = "client"
        Project = Join-Path $root "src\LaneFight.Client.Console\LaneFight.Client.Console.csproj"
        Destination = Join-Path $targetRoot "client"
        Executable = $target.ClientExe
    }
)

function Publish-Project([hashtable]$Job) {
    if (-not $NoClean -and (Test-Path $Job.Destination)) {
        Remove-Item $Job.Destination -Recurse -Force
    }

    New-Item -ItemType Directory -Force -Path $Job.Destination | Out-Null

    Write-Host "Publishing $($Job.Name) ($Runtime, self-contained) ..."

    $publishArgs = @(
        "publish", $Job.Project,
        "-c", $Configuration,
        "-r", $Runtime,
        "--self-contained", "true",
        "-o", $Job.Destination,
        "--nologo",
        "-p:LaneFightSteamPlatform=$platform"
    )

    $output = & dotnet @publishArgs 2>&1
    if ($LASTEXITCODE -ne 0) {
        $output | Select-Object -Last 40 | ForEach-Object { Write-Host $_ }
        throw "dotnet publish failed for $($Job.Name)."
    }

    # Warnings are errors in the build, so anything here means a stale artifact.
    $output | Select-String -Pattern "\bwarning\b" | ForEach-Object { Write-Warning $_.Line }

    foreach ($stale in $target.Prune) {
        $path = Join-Path $Job.Destination $stale
        if (Test-Path $path) {
            Remove-Item $path -Force
        }
    }
}

foreach ($job in $jobs) {
    Publish-Project $job
}

if (-not (Test-Path $appIdFile)) {
    throw "Missing $appIdFile. Steam needs the development app id (480) beside each executable."
}

$appId = (Get-Content $appIdFile -Raw).Trim()
if (-not $appId) {
    throw "$appIdFile is empty."
}

foreach ($job in $jobs) {
    # steam_appid.txt is gitignored, so it is not reliably part of the publish
    # output. Put it beside the executable where Steam reads it.
    Copy-Item $appIdFile $job.Destination -Force

    $required = @(
        $job.Executable,
        "LaneFight.Steam.dll",
        "LaneFight.Host.dll",
        $target.Managed,
        $target.Native,
        "steam_appid.txt"
    )

    $missing = $required | Where-Object { -not (Test-Path (Join-Path $job.Destination $_)) }
    if ($missing) {
        throw "$($job.Name) publish is missing: $($missing -join ', ')."
    }
}

$serverSize = (Get-ChildItem $jobs[0].Destination -Recurse | Measure-Object Length -Sum).Sum
$clientSize = (Get-ChildItem $jobs[1].Destination -Recurse | Measure-Object Length -Sum).Sum

Write-Host ""
Write-Host "Steam folders written to $targetRoot (app id $appId)"
Write-Host ("  server {0:N1} MB: {1}" -f ($serverSize / 1MB), (Join-Path $targetRoot "server\$($target.ServerExe)"))
Write-Host ("  client {0:N1} MB: {1}" -f ($clientSize / 1MB), (Join-Path $targetRoot "client\$($target.ClientExe)"))
Write-Host ""
Write-Host "Copy each folder as a whole to its machine, then run:"
Write-Host "  host:   $($target.ServerExe) --steam-host --lobby-name `"Manual test`""
Write-Host "  client: $($target.ClientExe) --steam-join <lobbyId> --seconds 60"
Write-Host ""
Write-Host "Steam must be running and signed in on both machines, with App ID $appId available."
if ($platform -eq "Posix") {
    Write-Host "Cross-published Posix binaries lose the executable bit when copied from Windows:"
    Write-Host "  chmod +x $($target.ServerExe) $($target.ClientExe)"
}
