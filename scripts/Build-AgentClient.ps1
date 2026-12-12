param(
    [string]$OutputDirectory = '',
    [switch]$SkipInstall
)
$ErrorActionPreference = 'Stop'
$projectRoot = Split-Path $PSScriptRoot -Parent
if (!$OutputDirectory) { $OutputDirectory = Join-Path $projectRoot '.local/agent-ui/win-x64' }
$OutputDirectory = [IO.Path]::GetFullPath($OutputDirectory)
Push-Location (Join-Path $projectRoot 'agent-client')
try {
    if (!$SkipInstall) { & "$PSScriptRoot/Invoke-Dev.ps1" { & npm.cmd ci --ignore-scripts --no-audit }; if ($LASTEXITCODE) { throw 'Agent client dependency restore failed.' } }
    & "$PSScriptRoot/Invoke-Dev.ps1" { & npm.cmd run build }
    if ($LASTEXITCODE) { throw 'Agent client build failed.' }
} finally { Pop-Location }
& "$PSScriptRoot/Invoke-Dev.ps1" { & dotnet publish (Join-Path $projectRoot 'agent-spp/src/Sensei.LocalAgent.Cli') -c Release -r win-x64 --self-contained true -p:RuntimeFrameworkVersion=10.0.12 -p:PublishTrimmed=false -p:NuGetLockFilePath=packages.win-x64.lock.json -p:RestoreLockedMode=true -o $OutputDirectory }
if ($LASTEXITCODE) { throw 'Windows agent publish failed.' }
if (!(Test-Path -LiteralPath (Join-Path $OutputDirectory 'agent-ui/index.html'))) { throw 'Published React client is missing.' }
Write-Output "Windows agent: $OutputDirectory"
Write-Output 'Run sensei-agent.exe ui --repository PATH. Keep the terminal open; Ctrl+C stops the host.'
