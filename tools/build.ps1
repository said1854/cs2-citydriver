# Builds the mod. With -Deploy, also copies it into the game's local Mods folder.
param([switch]$Deploy)
$ErrorActionPreference = 'Stop'

$root = Split-Path $PSScriptRoot -Parent
$dotnet = Join-Path $env:LOCALAPPDATA 'Microsoft\dotnet\dotnet.exe'
if (-not (Test-Path $dotnet)) { $dotnet = (Get-Command dotnet).Source }
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_NOLOGO = '1'

$out = Join-Path $root 'build'
& $dotnet build (Join-Path $root 'src\CityDriver\CityDriver.csproj') -c Release -o $out
if ($LASTEXITCODE -ne 0) { throw "Build failed (exit $LASTEXITCODE)" }

if ($Deploy) {
    if (Get-Process Cities2 -ErrorAction SilentlyContinue) { throw 'Close the game before deploying.' }
    $target = Join-Path $env:USERPROFILE 'AppData\LocalLow\Colossal Order\Cities Skylines II\Mods\CityDriver'
    New-Item -ItemType Directory -Force $target | Out-Null
    Copy-Item (Join-Path $out 'CityDriver.dll'), (Join-Path $root 'NOTICE.md') $target -Force
    Remove-Item (Join-Path $target 'CityDriver.pdb') -ErrorAction SilentlyContinue
    "Deployed to $target"
}
