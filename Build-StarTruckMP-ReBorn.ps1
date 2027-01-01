param(
    [string]$GameDir = "E:\SteamLibrary\steamapps\common\Star Trucker",
    [switch]$CopyToGame,
    [switch]$PackageRelease,
    [ValidateSet("Debug", "Release")]
    [string]$Configuration = "Release"
)

$ErrorActionPreference = "Stop"
$root = $PSScriptRoot
$artifacts = Join-Path $root "artifacts"
$clientOut = Join-Path $artifacts "client"
$serverOut = Join-Path $artifacts "server"
$serverWinOut = Join-Path $artifacts "server-win"
$serverLinuxOut = Join-Path $artifacts "server-linux"
$serverDockerOut = Join-Path $artifacts "server-docker"
$releaseOut = Join-Path $artifacts "release"
$overlayProj = Join-Path $root "StarTruckMP.Overlay.Host\StarTruckMP.Overlay.Host.csproj"
$clientProj = Join-Path $root "StarTruckMP.Client\StarTruckMP.Client.csproj"
$serverProj = Join-Path $root "StarTruckMP.Server\StarTruckMP.Server.csproj"

New-Item -ItemType Directory -Force -Path $artifacts | Out-Null

Write-Host "Building overlay host..."
dotnet build $overlayProj -c $Configuration -r win-x64
if ($LASTEXITCODE -ne 0) { throw "Overlay host build failed." }

Write-Host "Publishing MelonLoader client..."
if (Test-Path $clientOut) { Remove-Item $clientOut -Recurse -Force }
dotnet publish $clientProj -c $Configuration -r win-x64 -p:EnableWindowsTargeting=true -p:GameDir="$GameDir" -o $clientOut
if ($LASTEXITCODE -ne 0) { throw "Client publish failed." }

Write-Host "Building overlay UI..."
Push-Location (Join-Path $root "StarTruckMP.Server\overlay-ui")
try {
    if (-not (Test-Path "node_modules")) { npm ci }
    npm run build
    if ($LASTEXITCODE -ne 0) { throw "Overlay UI build failed." }
}
finally {
    Pop-Location
}

Write-Host "Publishing dedicated server..."
if (Test-Path $serverOut) { Remove-Item $serverOut -Recurse -Force }
$serverObj = Join-Path $root "StarTruckMP.Server\obj"
$serverBin = Join-Path $root "StarTruckMP.Server\bin"
if (Test-Path $serverObj) { Remove-Item $serverObj -Recurse -Force }
if (Test-Path $serverBin) { Remove-Item $serverBin -Recurse -Force }
dotnet publish $serverProj -c $Configuration -r win-x64 --self-contained false -p:RunSvelteBuild=false -o $serverOut
if ($LASTEXITCODE -ne 0) { throw "Server publish failed." }

Copy-Item (Join-Path $root "README.md") (Join-Path $artifacts "README.md") -Force
Copy-Item (Join-Path $root "LICENSE") (Join-Path $artifacts "LICENSE") -Force
Copy-Item (Join-Path $root "manifest.json") (Join-Path $clientOut "manifest.json") -Force
Copy-Item (Join-Path $root "manifest.json") (Join-Path $artifacts "manifest.json") -Force

if ($CopyToGame) {
    $modsDir = Join-Path $GameDir "Mods\StarTruckMP-ReBorn"
    if (Test-Path $modsDir) { Remove-Item $modsDir -Recurse -Force }
    New-Item -ItemType Directory -Force -Path $modsDir | Out-Null
    Copy-Item (Join-Path $clientOut "*") $modsDir -Recurse -Force
    Write-Host "Copied client test install to $modsDir"
}

if ($PackageRelease) {
    Write-Host "Publishing release server packages..."
    foreach ($dir in @($serverWinOut, $serverLinuxOut, $serverDockerOut, $releaseOut)) {
        if (Test-Path $dir) { Remove-Item $dir -Recurse -Force }
        New-Item -ItemType Directory -Force -Path $dir | Out-Null
    }

    if (Test-Path $serverObj) { Remove-Item $serverObj -Recurse -Force }
    if (Test-Path $serverBin) { Remove-Item $serverBin -Recurse -Force }
    dotnet publish $serverProj -c $Configuration -r win-x64 --self-contained false -p:PublishSingleFile=true -p:RunSvelteBuild=false -o $serverWinOut
    if ($LASTEXITCODE -ne 0) { throw "Windows server publish failed." }

    if (Test-Path $serverObj) { Remove-Item $serverObj -Recurse -Force }
    if (Test-Path $serverBin) { Remove-Item $serverBin -Recurse -Force }
    dotnet publish $serverProj -c $Configuration -r linux-x64 --self-contained false -p:PublishSingleFile=true -p:RunSvelteBuild=false -o $serverLinuxOut
    if ($LASTEXITCODE -ne 0) { throw "Linux server publish failed." }

    if (Test-Path $serverObj) { Remove-Item $serverObj -Recurse -Force }
    if (Test-Path $serverBin) { Remove-Item $serverBin -Recurse -Force }
    dotnet publish $serverProj -c $Configuration --self-contained false -p:RunSvelteBuild=false -o $serverDockerOut
    if ($LASTEXITCODE -ne 0) { throw "Docker server publish failed." }
    Set-Content -Path (Join-Path $serverDockerOut "settings.json") -Value "{}" -Encoding utf8

    $clientStage = Join-Path $releaseOut "StarTruckMP-ReBorn"
    New-Item -ItemType Directory -Force -Path $clientStage | Out-Null
    Copy-Item (Join-Path $clientOut "*") $clientStage -Recurse -Force
    Copy-Item (Join-Path $root "README.md") (Join-Path $clientStage "README.md") -Force
    Copy-Item (Join-Path $root "LICENSE") (Join-Path $clientStage "LICENSE") -Force

    Compress-Archive -Path $clientStage -DestinationPath (Join-Path $releaseOut "StarTruckMP-melonloader-win-x64.zip") -Force
    Compress-Archive -Path $clientStage -DestinationPath (Join-Path $releaseOut "StarTruckMP-ReBorn.zip") -Force
    Compress-Archive -Path (Join-Path $serverWinOut "*") -DestinationPath (Join-Path $releaseOut "StarTruckMP-server-win-x64.zip") -Force
    Compress-Archive -Path (Join-Path $serverLinuxOut "*") -DestinationPath (Join-Path $releaseOut "StarTruckMP-server-linux-x64.zip") -Force
    Compress-Archive -Path (Join-Path $serverDockerOut "*") -DestinationPath (Join-Path $releaseOut "StarTruckMP-server-docker.zip") -Force
    Write-Host "Release packages: $releaseOut"
}

Write-Host "Build complete."
Write-Host "Client artifacts: $clientOut"
Write-Host "Server artifacts: $serverOut"
