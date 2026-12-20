[CmdletBinding()]
param([string]$Cache = 'D:/temp/sensei-practice-lab-v2')
$ErrorActionPreference = 'Stop'
New-Item -ItemType Directory -Force -Path $Cache | Out-Null
$env:DOTNET_CLI_HOME = $Cache
$env:DOTNET_CLI_TELEMETRY_OPTOUT = '1'
$env:DOTNET_GENERATE_ASPNET_CERTIFICATE = 'false'
$env:TEMP = $Cache
$env:TMP = $Cache
$artifacts = Join-Path $Cache 'artifacts'
dotnet build (Join-Path $PSScriptRoot 'PracticeLab.csproj') --artifacts-path $artifacts -c Release -m:1
if ($LASTEXITCODE) { exit $LASTEXITCODE }
$dll = Join-Path $artifacts 'bin/PracticeLab/release/PracticeLab.dll'
dotnet $dll --self-test
if ($LASTEXITCODE) { exit $LASTEXITCODE }
Write-Output "Staged engine: $dll"
