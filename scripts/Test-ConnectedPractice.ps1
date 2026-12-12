#requires -Version 7.1
[CmdletBinding()]
param(
    [string]$EnvFile = (Join-Path $PSScriptRoot '../.env'),
    [ValidatePattern('^sensei_practice_[a-z0-9_]+$')]
    [string]$DatabaseName = 'sensei_practice_verify'
)
$ErrorActionPreference = 'Stop'
$senseiRoot = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$senseiValues = @{}
foreach ($line in [IO.File]::ReadAllLines([IO.Path]::GetFullPath($EnvFile))) {
    if ($line -match '^(SENSEI_POSTGRES_(?:USER|PASSWORD|PORT))=(.*)$') {
        $senseiValues[$Matches[1]] = $Matches[2].Trim().Trim('"').Trim("'")
    }
}
$senseiTestConnection = [System.Data.Common.DbConnectionStringBuilder]::new()
$senseiTestConnection['Host'] = 'localhost'
$senseiTestConnection['Port'] = if ($senseiValues['SENSEI_POSTGRES_PORT']) { $senseiValues['SENSEI_POSTGRES_PORT'] } else { '5432' }
$senseiTestConnection['Database'] = $DatabaseName
$senseiTestConnection['Username'] = $senseiValues['SENSEI_POSTGRES_USER']
$senseiTestConnection['Password'] = $senseiValues['SENSEI_POSTGRES_PASSWORD']
$env:SENSEI_TEST_POSTGRES = $senseiTestConnection.ConnectionString
$env:SENSEI_PRACTICE_TEST_CONNECTION = $senseiTestConnection.ConnectionString
$senseiPinnedNode = Join-Path $senseiRoot '.tmp/node-v24.21.0-win-x64'
if (Test-Path (Join-Path $senseiPinnedNode 'node.exe')) { $env:PATH = $senseiPinnedNode + [IO.Path]::PathSeparator + $env:PATH }
Push-Location $senseiRoot
try {
    # The API fixture creates/migrates this separate DB and installs the three scenario concepts.
    & "$PSScriptRoot/Invoke-Dev.ps1" { & dotnet test backend/tests/Sensei.Api.IntegrationTests --no-restore --filter FullyQualifiedName~PracticeScenarioIntegrationTests -v:quiet -m:1 -nr:false }
    if ($LASTEXITCODE -ne 0) { throw 'Practice API prerequisites failed.' }
    Set-Location (Join-Path $senseiRoot 'client')
    & "$PSScriptRoot/Invoke-Dev.ps1" { & npx playwright test --config playwright.practice.config.ts }
    if ($LASTEXITCODE -ne 0) { throw 'Connected practice acceptance failed.' }
}
finally { Pop-Location }
