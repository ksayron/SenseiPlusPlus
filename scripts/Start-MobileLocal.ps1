#requires -Version 7.1
[CmdletBinding()]
param([ValidateSet('Backend', 'Client', 'Migrate')][string]$Service = 'Backend', [string]$EnvFile = (Join-Path $PSScriptRoot '../.env'))
$ErrorActionPreference = 'Stop'
# Process-only overrides: never rewrite the existing local deployment configuration.
$env:Authentication__External__PublicOrigin = 'http://localhost:5173/'
$env:AgentOAuth__AllowInsecureLoopback = 'true'
$env:SENSEI_BACKEND_URL = 'http://localhost:5062'
& (Join-Path $PSScriptRoot 'Start-Local.ps1') -Service $Service -EnvFile $EnvFile -MobileDevelopment
