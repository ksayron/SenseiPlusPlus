[CmdletBinding()]
param(
    [ValidateSet('Client', 'ClientOld')]
    [string]$Frontend = 'Client'
)
$ErrorActionPreference = 'Stop'
$senseiRoot = Split-Path -Parent $PSScriptRoot
$senseiLogs = Join-Path $senseiRoot '.tmp/code-demo-services'
New-Item -ItemType Directory -Path $senseiLogs -Force | Out-Null

docker info --format '{{.ServerVersion}}' 2>$null | Out-Null
if ($LASTEXITCODE -ne 0) {
    docker desktop start
    if ($LASTEXITCODE -ne 0) { throw 'Docker Desktop could not start.' }
}
$senseiDockerReady = $false
for ($attempt = 0; $attempt -lt 30; $attempt++) {
    docker info --format '{{.ServerVersion}}' 2>$null | Out-Null
    if ($LASTEXITCODE -eq 0) { $senseiDockerReady = $true; break }
    Start-Sleep -Seconds 1
}
if (-not $senseiDockerReady) { throw 'Docker Desktop is not ready; retry after startup completes.' }
Push-Location $senseiRoot
try {
    docker compose up -d postgres
    if ($LASTEXITCODE -ne 0) { throw 'PostgreSQL could not start.' }
    for ($attempt = 0; $attempt -lt 30; $attempt++) {
        docker exec sensei-postgres-1 pg_isready -U sensei -d sensei 2>$null | Out-Null
        if ($LASTEXITCODE -eq 0) { break }
        Start-Sleep -Seconds 1
    }
    & (Join-Path $PSScriptRoot 'Start-Local.ps1') -Service Migrate
    foreach ($service in @(@{ Name='Backend'; Port=7082 }, @{ Name=$Frontend; Port=5173 })) {
        if (Get-NetTCPConnection -State Listen -LocalPort $service.Port -ErrorAction SilentlyContinue) {
            # An HTTP Vite instance on the same port cannot serve the agent's HTTPS issuer.
            $senseiHealthUrl = 'https://localhost:{0}/health' -f $service.Port
            try {
                $senseiHealth = Invoke-RestMethod -Uri $senseiHealthUrl -TimeoutSec 5
                if ($senseiHealth.status -ne 'healthy') { throw 'Service is not healthy.' }
            }
            catch {
                throw "$($service.Name): port $($service.Port) is occupied, but $senseiHealthUrl is unavailable. Stop the conflicting process and rerun scripts/Start-CodeDemo.ps1."
            }
            if ($service.Name -in @('Client', 'ClientOld')) {
                $folder = if ($service.Name -eq 'ClientOld') { 'client-old' } else { 'client' }
                $expected = [regex]::Match([IO.File]::ReadAllText((Join-Path $senseiRoot "$folder/index.html")), '<title>[^<]+</title>').Value
                $served = (Invoke-WebRequest -Uri "https://localhost:$($service.Port)/" -TimeoutSec 5).Content
                if (-not $expected -or -not $served.Contains($expected)) {
                    throw "A different frontend is serving port $($service.Port). Stop that frontend before switching to $Frontend."
                }
            }
            Write-Output "$($service.Name): port $($service.Port) is already listening."
            continue
        }
        $launcher = Join-Path $PSScriptRoot 'Start-Local.ps1'
        $arguments = '-NoProfile -File "{0}" -Service {1}' -f $launcher, $service.Name
        $started = Start-Process -FilePath 'pwsh' -ArgumentList $arguments -WorkingDirectory $senseiRoot -WindowStyle Hidden -PassThru `
            -RedirectStandardOutput (Join-Path $senseiLogs "$($service.Name).out.log") -RedirectStandardError (Join-Path $senseiLogs "$($service.Name).err.log")
        Write-Output "$($service.Name): started process $($started.Id); logs in $senseiLogs."
    }
    Write-Output 'Web: https://localhost:5173/learn/code-checks'
    $extension = Get-Content -LiteralPath (Join-Path $senseiRoot 'extensions/vscode/package.json') -Raw | ConvertFrom-Json
    $vsix = 'extensions/vscode/artifacts/{0}-{1}-win32-x64.vsix' -f $extension.name, $extension.version
    if (Test-Path -LiteralPath (Join-Path $senseiRoot $vsix) -PathType Leaf) {
        Write-Output "VSIX: $vsix"
    }
    else {
        Write-Output "VSIX not built. Run npm --prefix extensions/vscode run package, then install $vsix."
    }
}
finally { Pop-Location }
