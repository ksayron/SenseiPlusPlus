# Scope cache locations to this developer command and the processes it launches.
# No opt-in on a new checkout. Never read local settings on a CI worker.
param([Parameter(Mandatory, Position = 0)][scriptblock]$Command)

if ($env:OS -ne 'Windows_NT' -or $env:CI -or $env:GITHUB_ACTIONS) {
    & $Command
    return
}

$senseiStoragePath = $env:SENSEI_DEV_STORAGE
$senseiStorageFile = Join-Path $PSScriptRoot '../.local/developer-storage.txt'
if (!$senseiStoragePath -and (Test-Path -LiteralPath $senseiStorageFile -PathType Leaf)) {
    $senseiStoragePath = [IO.File]::ReadAllText($senseiStorageFile).Trim()
}
if (!$senseiStoragePath) {
    & $Command
    return
}
if ($senseiStoragePath -notmatch '^[A-Za-z]:[\\/]') {
    throw 'Sensei developer storage requires an absolute local drive path.'
}
$senseiStoragePath = [IO.Path]::GetFullPath($senseiStoragePath)
$senseiStoragePaths = @{
    TEMP = 'tmp'
    TMP = 'tmp'
    TMPDIR = 'tmp'
    npm_config_cache = 'npm-cache'
    NUGET_PACKAGES = 'packages'
    NUGET_HTTP_CACHE_PATH = 'nuget-http'
    NUGET_SCRATCH = 'nuget-scratch'
    NUGET_PLUGINS_CACHE_PATH = 'nuget-plugins'
}
# A new storage location must not hide an existing Playwright installation.
# To opt in, provision the browser directory first (see README).
if (!$env:PLAYWRIGHT_BROWSERS_PATH -and (Test-Path -LiteralPath (Join-Path $senseiStoragePath 'ms-playwright') -PathType Container)) {
    $senseiStoragePaths.PLAYWRIGHT_BROWSERS_PATH = 'ms-playwright'
}
$senseiPreviousPaths = @{}
try {
    foreach ($senseiKey in $senseiStoragePaths.Keys) {
        $senseiDirectory = Join-Path $senseiStoragePath $senseiStoragePaths[$senseiKey]
        [void][IO.Directory]::CreateDirectory($senseiDirectory)
        $senseiPreviousPaths[$senseiKey] = [Environment]::GetEnvironmentVariable($senseiKey, 'Process')
        [Environment]::SetEnvironmentVariable($senseiKey, $senseiDirectory, 'Process')
    }
    & $Command
}
finally {
    foreach ($senseiKey in $senseiPreviousPaths.Keys) {
        if ($null -eq $senseiPreviousPaths[$senseiKey]) {
            # Newer PowerShell/.NET combinations otherwise retain an empty variable.
            Remove-Item -LiteralPath "Env:$senseiKey" -ErrorAction SilentlyContinue
        }
        else {
            [Environment]::SetEnvironmentVariable($senseiKey, $senseiPreviousPaths[$senseiKey], 'Process')
        }
    }
}
