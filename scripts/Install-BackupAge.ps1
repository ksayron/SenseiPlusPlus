#requires -Version 7.1
param([string]$Destination = (Join-Path ([Environment]::GetFolderPath('LocalApplicationData')) 'Sensei/Backup/age'), [switch]$BuildFromSource)
$ErrorActionPreference = 'Stop'
if ($BuildFromSource) {
    # Optional route for slow release-asset networks. Go also verifies each transitive module through its checksum database.
    $previousBin = $env:GOBIN
    $previousSumDb = $env:GOSUMDB
    try {
        $env:GOSUMDB = 'sum.golang.org'
        $module = (& go mod download -json filippo.io/age@v1.3.2) | ConvertFrom-Json
        if ($LASTEXITCODE -or $module.Sum -ne 'h1:r6RSZLFSMm6rzKepZ7ZAYkKCu14f3/Me8c7uKYh7C8c=') { throw 'age source checksum mismatch.' }
        New-Item -ItemType Directory -Force -Path $Destination | Out-Null
        $env:GOBIN = [IO.Path]::GetFullPath($Destination)
        & go install filippo.io/age/cmd/...@v1.3.2
        if ($LASTEXITCODE) { throw 'age source build failed.' }
        Write-Host "Installed age 1.3.2 from checksum-pinned Go source in $Destination."
        return
    }
    finally { $env:GOBIN = $previousBin; $env:GOSUMDB = $previousSumDb }
}
$platform = if ($IsWindows) { 'windows' } elseif ($IsLinux) { 'linux' } else { throw 'Supported platforms: Windows and Linux.' }
$architecture = [Runtime.InteropServices.RuntimeInformation]::OSArchitecture.ToString().ToLowerInvariant()
$arch = switch ($architecture) { 'x64' { 'amd64' } 'arm64' { 'arm64' } default { throw 'Supported architectures: x64 and arm64.' } }
$hashes = @{
    'windows-amd64' = 'f48d8f8f9ebe903ab5027ed067652f2cc1db94bc206976430133b905dcd8e8c7'
    'windows-arm64' = 'fae351336c8d5f30f93cc3ccdec16d1ed7851d68cdd6656d41955cc31a447c9d'
    'linux-amd64' = 'cbe24006683f8eb669266162894b9a522a1af52f2665fbc63a4bb032ed26ac10'
    'linux-arm64' = '6b8dc4333c53a5a57c9e5834e3a48f92605d7154014cd07269ff3327db5d37f4'
}
$extension = if ($IsWindows) { 'zip' } else { 'tar.gz' }
$asset = "age-v1.3.2-$platform-$arch.$extension"
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('sensei-age-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporary | Out-Null
try {
    $download = Join-Path $temporary $asset
    $url = "https://github.com/FiloSottile/age/releases/download/v1.3.2/$asset"
    if ($IsWindows) {
        # Retain TLS chain/hostname validation when the certificate revocation server is temporarily offline.
        # The independently pinned release digest below remains mandatory.
        & curl.exe --fail --silent --show-error --location --ssl-revoke-best-effort --connect-timeout 30 --max-time 120 --output $download $url
        if ($LASTEXITCODE) { throw 'age download failed.' }
    }
    else { Invoke-WebRequest -Uri $url -OutFile $download -ConnectionTimeoutSeconds 30 -OperationTimeoutSeconds 120 }
    if ((Get-FileHash -LiteralPath $download -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hashes["$platform-$arch"]) { throw 'age archive checksum mismatch.' }
    if ($IsWindows) { Expand-Archive -LiteralPath $download -DestinationPath $temporary }
    else { & tar -xzf $download -C $temporary; if ($LASTEXITCODE) { throw 'age extraction failed.' } }
    New-Item -ItemType Directory -Force -Path $Destination | Out-Null
    foreach ($name in @('age', 'age-keygen')) {
        $binary = if ($IsWindows) { "$name.exe" } else { $name }
        Copy-Item -LiteralPath (Join-Path $temporary "age/$binary") -Destination (Join-Path $Destination $binary)
        if (!$IsWindows) { & chmod 755 (Join-Path $Destination $binary) }
    }
    Write-Host "Installed age 1.3.2 in $Destination (verified SHA-256)."
}
finally {
    $resolvedTemporary = [IO.Path]::GetFullPath($temporary)
    $temporaryRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath())
    if (!$resolvedTemporary.StartsWith($temporaryRoot, [StringComparison]::OrdinalIgnoreCase) -or !(Split-Path $resolvedTemporary -Leaf).StartsWith('sensei-age-')) { throw 'Unexpected temporary path.' }
    Remove-Item -LiteralPath $resolvedTemporary -Recurse -Force
}
