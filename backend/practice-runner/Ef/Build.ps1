# Run after building the standard local sensei-practice-runner:2 image.
# Requires the locked EF Core dependencies in the trusted NuGet package cache.
$ErrorActionPreference = 'Stop'
$stage = Join-Path ([IO.Path]::GetTempPath()) ('sensei-ef-' + [Guid]::NewGuid().ToString('N'))
$cache = if ($env:NUGET_PACKAGES) { $env:NUGET_PACKAGES } else { Join-Path $HOME '.nuget/packages' }
$project = Join-Path $PSScriptRoot 'EfHarness.csproj'
dotnet restore $project --locked-mode --source $cache -p:NuGetAudit=false
if ($LASTEXITCODE) { throw 'Restore the locked dependencies in your local cache first.' }
dotnet publish $project -c Release --no-restore -o (Join-Path $stage 'app')
if ($LASTEXITCODE) { throw 'Harness publish failed' }
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Dockerfile') -Destination $stage
Copy-Item -LiteralPath (Join-Path $PSScriptRoot 'Submission.csproj.template') -Destination (Join-Path $stage 'Submission.csproj')
docker build --network=none --pull=false -t sensei-practice-ef:1 $stage
if ($LASTEXITCODE) { throw 'EF image build failed' }
