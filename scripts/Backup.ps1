#requires -Version 7.1
[CmdletBinding()]
param([Parameter(ValueFromRemainingArguments)][string[]]$BackupArguments)
$ErrorActionPreference = 'Stop'
$tool = Join-Path $env:LOCALAPPDATA 'Sensei/Backup/tool/Sensei.Backup.exe'
if (!(Test-Path -LiteralPath $tool)) { throw 'Run scripts/Publish-Backup.ps1 first.' }
& $tool @BackupArguments
if ($LASTEXITCODE -ne 0) { throw "Backup command failed with exit code $LASTEXITCODE." }
