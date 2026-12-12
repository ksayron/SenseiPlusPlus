param(
    [ValidateSet('Build', 'Register', 'Unregister')][string]$Action = 'Build',
    [ValidateSet('Chrome', 'Edge')][string]$Browser = 'Chrome'
)
$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path $PSScriptRoot -Parent
$spikeRoot = Join-Path $repoRoot '.local/foreground-spike'
$manifestPath = Join-Path $spikeRoot 'native-host.json'
$vendor = if ($Browser -eq 'Edge') { 'Microsoft/Edge' } else { 'Google/Chrome' }
$registryPath = "HKCU:\Software\$vendor\NativeMessagingHosts\com.sensei.foreground_spike"
if ($Action -eq 'Unregister') {
    if (Test-Path -LiteralPath $registryPath) {
        if ((Get-Item -LiteralPath $registryPath).GetValue('') -ne $manifestPath) { throw 'Registration belongs to another installation.' }
        Remove-Item -LiteralPath $registryPath
    }
    return
}
$projectPath = Join-Path $repoRoot 'agent-spp/tools/Sensei.ForegroundSpike/Sensei.ForegroundSpike.csproj'
Push-Location (Join-Path $repoRoot 'agent-spp')
try { & "$PSScriptRoot/Invoke-Dev.ps1" { dotnet build $projectPath -c Release }; if ($LASTEXITCODE) { throw 'Foreground spike build failed.' } }
finally { Pop-Location }
$extensionPath = Join-Path $spikeRoot 'extension'
New-Item -ItemType Directory -Path $extensionPath -Force | Out-Null
Copy-Item -Path (Join-Path $repoRoot 'extensions/foreground-spike/*') -Destination $extensionPath -Recurse -Force
$catalogText = Get-Content -LiteralPath (Join-Path $repoRoot 'agent-spp/tools/Sensei.ForegroundSpike/catalog.json') -Raw
Set-Content -LiteralPath (Join-Path $extensionPath 'catalog.js') -Value "export const catalog = $catalogText;" -Encoding utf8NoBOM
$manifest = Get-Content -LiteralPath (Join-Path $extensionPath 'manifest.json') -Raw | ConvertFrom-Json
$bytes = [Convert]::FromBase64String($manifest.key)
$digest = [Security.Cryptography.SHA256]::HashData($bytes)
$extensionId = -join ($digest[0..15] | ForEach-Object { [char](97 + ($_ -shr 4)); [char](97 + ($_ -band 15)) })
$executable = Join-Path $repoRoot 'agent-spp/tools/Sensei.ForegroundSpike/bin/Release/net10.0-windows/Sensei.ForegroundSpike.exe'
@{ name = 'com.sensei.foreground_spike'; description = 'Local foreground observation experiment'; path = $executable;
    type = 'stdio'; allowed_origins = @("chrome-extension://$extensionId/") } | ConvertTo-Json | Set-Content -LiteralPath $manifestPath -Encoding utf8NoBOM
if ($Action -eq 'Register') {
    if ((Test-Path -LiteralPath $registryPath) -and (Get-Item -LiteralPath $registryPath).GetValue('') -ne $manifestPath) { throw 'Registration belongs to another installation.' }
    New-Item -Path $registryPath -Force | Out-Null
    Set-Item -LiteralPath $registryPath -Value $manifestPath
}
@{ executable = $executable; extensionPath = $extensionPath; extensionId = $extensionId; registered = ($Action -eq 'Register'); browser = $Browser } | ConvertTo-Json
