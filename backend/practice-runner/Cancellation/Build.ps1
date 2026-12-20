# Requires the existing local DI image. No user source enters the build.
$ErrorActionPreference = 'Stop'
$stage = Join-Path ([IO.Path]::GetTempPath()) ('sensei-cancel-' + [Guid]::NewGuid().ToString('N'))
$project = Join-Path $PSScriptRoot 'CancellationHarness.csproj'
dotnet publish $project -c Release -o (Join-Path $stage 'app') -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'Harness publish failed' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Dockerfile') -Destination $stage
docker build --network=none --pull=false -t sensei-practice-cancel:1 $stage
if ($LASTEXITCODE) { throw 'Cancellation image build failed' }
