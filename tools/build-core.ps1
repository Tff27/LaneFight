[CmdletBinding()]
param(
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $PSScriptRoot
$unityProject = Join-Path $root "src\LaneFight.Client.Unity"

if (Test-Path $unityProject) {
    $pluginDir = Join-Path $unityProject "Assets\Plugins\LaneFight"
}
else {
    $pluginDir = Join-Path $root "artifacts\unity-plugins\LaneFight"
    Write-Warning "Unity project not found at $unityProject; writing plugins to $pluginDir instead."
}

New-Item -ItemType Directory -Force -Path $pluginDir | Out-Null

$projects = @("LaneFight.Core", "LaneFight.Net", "LaneFight.Host", "LaneFight.Steam")
foreach ($project in $projects) {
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

$steamOutputDir = Join-Path $root "src\LaneFight.Steam\bin\$Configuration\netstandard2.1"
foreach ($file in @("Facepunch.Steamworks.Win64.dll", "steam_api64.dll")) {
    $path = Join-Path $steamOutputDir $file
    if (Test-Path $path) {
        Copy-Item $path $pluginDir -Force
    }
    else {
        Write-Warning "$file was not found in $steamOutputDir; Steam support needs it beside the Unity player."
    }
}

$appIdFile = Join-Path $root "steam_appid.txt"
if (Test-Path $appIdFile) {
    Copy-Item $appIdFile $pluginDir -Force
}

Write-Host "Shared DLLs written to $pluginDir"
