#requires -Version 7.1
param([string]$OutputDirectory = (Join-Path $env:LOCALAPPDATA 'Sensei/Backup/tool'))
$ErrorActionPreference = 'Stop'
$senseiRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
& dotnet publish (Join-Path $senseiRoot 'backend/tools/Sensei.Backup/Sensei.Backup.csproj') -c Release --no-self-contained -o $OutputDirectory -m:1
if ($LASTEXITCODE) { throw 'Backup publish failed.' }
Set-Content -LiteralPath (Join-Path $OutputDirectory 'backup-published.marker') -Value 'Sensei.Backup published tool v1' -Encoding utf8
