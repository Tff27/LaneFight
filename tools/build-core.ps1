[CmdletBinding()]
param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$unityProject = Join-Path $root "src\LaneFight.Client.Unity"
$steamThirdParty = Join-Path $root "third_party\facepunch"

if (-not (Test-Path $steamThirdParty)) {
    throw "Missing $steamThirdParty. See third_party/facepunch/README.md."
}

if (Test-Path $unityProject) {
    $pluginDir = Join-Path $unityProject "Assets\Plugins\LaneFight"
}
else {
    $pluginDir = Join-Path $root "artifacts\unity-plugins\LaneFight"
    Write-Warning "Unity project not found at $unityProject; writing plugins to $pluginDir instead."
}

New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null

# Remove files from the old flat Steam layout so a stale Win64 plugin cannot be
# imported alongside the per-platform folders.
$staleSteamFiles = @(
    "Facepunch.Steamworks.Win64.dll",
    "Facepunch.Steamworks.Posix.dll",
    "LaneFight.Steam.dll",
    "LaneFight.Steam.pdb",
    "steam_api64.dll",
    "libsteam_api.so",
    "libsteam_api.dylib"
)
foreach ($stale in $staleSteamFiles) {
    $path = Join-Path $pluginDir $stale
    if (Test-Path $path) {
        Remove-Item $path -Force
    }
}

# Engine-agnostic assemblies are identical on every platform.
$sharedProjects = @("LaneFight.Core", "LaneFight.Net", "LaneFight.Host")
foreach ($project in $sharedProjects) {
    $projectPath = Join-Path $root "src\$project\$project.csproj"
    dotnet build $projectPath -c $Configuration --nologo
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed for $project."
    }

    $outputDir = Join-Path $root "src\$project\bin\$Configuration\netstandard2.1"
    Copy-Item (Join-Path $outputDir "$project.dll") $pluginDir -Force

    $pdb = Join-Path $outputDir "$project.pdb"
    if (Test-Path $pdb) {
        Copy-Item $pdb $pluginDir -Force
    }
}

$netOutputDir = Join-Path $root "src\LaneFight.Net\bin\$Configuration\netstandard2.1"
$liteNetLib = Join-Path $netOutputDir "LiteNetLib.dll"
if (Test-Path $liteNetLib) {
    Copy-Item $liteNetLib $pluginDir -Force
}
else {
    Write-Warning "LiteNetLib.dll was not found in $netOutputDir; import it into Unity separately."
}

$steamProject = Join-Path $root "src\LaneFight.Steam\LaneFight.Steam.csproj"
$steamOutputDir = Join-Path $root "src\LaneFight.Steam\bin\$Configuration\netstandard2.1"

# LaneFight.Steam references the platform-specific Facepunch assembly, so it is
# built twice. Each platform folder gets a LaneFight.Steam.dll whose assembly
# reference matches the managed wrapper and native library beside it.
$platforms = @(
    @{ Name = "win-x64";   Build = "Win64"; Managed = "Facepunch.Steamworks.Win64.dll"; Natives = @("win-x64\steam_api64.dll") },
    @{ Name = "linux-x64"; Build = "Posix"; Managed = "Facepunch.Steamworks.Posix.dll"; Natives = @("linux-x64\libsteam_api.so") },
    @{ Name = "osx";       Build = "Posix"; Managed = "Facepunch.Steamworks.Posix.dll"; Natives = @("osx\libsteam_api.dylib") }
)

foreach ($platform in $platforms) {
    dotnet build $steamProject -c $Configuration --nologo "-p:LaneFightSteamPlatform=$($platform.Build)"
    if ($LASTEXITCODE -ne 0) {
        throw "Build failed for LaneFight.Steam ($($platform.Build))."
    }

    $targetDir = Join-Path $pluginDir $platform.Name
    New-Item -ItemType Directory -Force -Path $targetDir | Out-Null

    Copy-Item (Join-Path $steamOutputDir "LaneFight.Steam.dll") $targetDir -Force
    $steamPdb = Join-Path $steamOutputDir "LaneFight.Steam.pdb"
    if (Test-Path $steamPdb) {
        Copy-Item $steamPdb $targetDir -Force
    }

    Copy-Item (Join-Path $steamThirdParty $platform.Managed) $targetDir -Force

    foreach ($native in $platform.Natives) {
        $source = Join-Path $steamThirdParty "native\$native"
        if (-not (Test-Path $source)) {
            throw "Missing native library $source."
        }

        Copy-Item $source $targetDir -Force
    }
}

$appIdFile = Join-Path $root "steam_appid.txt"
if (Test-Path $appIdFile) {
    if (Test-Path $unityProject) {
        # The Unity editor's working directory is the project root, so the
        # development app id has to sit there. Player builds get their own copy
        # beside the executable; never ship this file in a release.
        Copy-Item $appIdFile $unityProject -Force
    }
}

Write-Host "Shared DLLs written to $pluginDir"
Write-Host "Steam plugins: win-x64, linux-x64, osx"
