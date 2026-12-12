param([switch]$Full, [string]$WavDirectory)
$ErrorActionPreference = 'Stop'
$interviewRoot = Split-Path -Parent $PSScriptRoot
$arguments = @('run', '--project', (Join-Path $interviewRoot 'backend/tools/Sensei.Interview.Pilot'), '--', '--output', (Join-Path $interviewRoot '.local/interviews/probe.json'))
if ($Full) { $arguments += '--full' }
if ($WavDirectory) { $arguments += @('--wav-directory', [IO.Path]::GetFullPath($WavDirectory)) }
Push-Location $interviewRoot
try { & "$PSScriptRoot/Invoke-Dev.ps1" { & dotnet @arguments }; if ($LASTEXITCODE -ne 0) { throw 'One or more component probes failed. Inspect .local/interviews/probe.json and runtime health.' } }
finally { Pop-Location }
