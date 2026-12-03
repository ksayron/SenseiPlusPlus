#requires -Version 7.1
[CmdletBinding()]
param([ValidateSet('Cpu', 'Gpu')][string]$Profile = 'Cpu', [int]$Threads = 6, [switch]$Stop)
$ErrorActionPreference = 'Stop'
$interviewRoot = Split-Path -Parent $PSScriptRoot
$interviewRuntime = Join-Path $interviewRoot '.local/interviews'
$interviewPidFile = Join-Path $interviewRuntime 'processes.json'

if ($Stop) {
    if (Test-Path -LiteralPath $interviewPidFile) {
        $savedProcesses = @(Get-Content -LiteralPath $interviewPidFile -Raw | ConvertFrom-Json)
        for ($processIndex = $savedProcesses.Count - 1; $processIndex -ge 0; $processIndex--) {
            $saved = $savedProcesses[$processIndex]
            $running = Get-Process -Id $saved.Id -ErrorAction SilentlyContinue
            # ConvertFrom-Json may deserialize ISO dates to DateTime. Compare instants, never a localized string.
            if ($running -and $running.StartTime.ToUniversalTime().Ticks -eq ([DateTimeOffset]$saved.StartTime).UtcTicks -and $running.Path -eq $saved.Path) { Stop-Process -Id $running.Id -ErrorAction SilentlyContinue }
        }
        Remove-Item -LiteralPath $interviewPidFile
    }
    Write-Host 'Stopped the recorded interview inference processes.'
    return
}
if ($Threads -lt 1 -or $Threads -gt 64) { throw 'Threads must be between 1 and 64.' }
$manifestPath = Join-Path $interviewRuntime "manifest-$($Profile.ToLowerInvariant()).json"
if (-not (Test-Path -LiteralPath $manifestPath)) { throw "Run scripts/Prepare-InterviewRuntime.ps1 -Profile $Profile first. This launcher never downloads models." }
$manifest = Get-Content -LiteralPath $manifestPath -Raw | ConvertFrom-Json
$transcriptionModel = if ($manifest.transcriptionModel) { $manifest.transcriptionModel } else { 'models/ggml-base.bin' }
if ($transcriptionModel -notin @('models/ggml-base.bin', 'models/ggml-small.bin')) { throw 'Unknown transcription model in local manifest.' }
foreach ($asset in $manifest.assets) {
    $path = [IO.Path]::GetFullPath((Join-Path $interviewRuntime $asset.path))
    if (-not $path.StartsWith([IO.Path]::GetFullPath($interviewRuntime) + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase)) { throw 'Runtime manifest path escapes its directory.' }
    if (-not (Test-Path -LiteralPath $path) -or (Get-Item -LiteralPath $path).Length -ne $asset.bytes) { throw "Missing or truncated runtime asset: $($asset.path). Rerun preparation." }
}
$llamaDirectory = Join-Path $interviewRuntime ('llama-' + $Profile.ToLowerInvariant())
if ($Profile -eq 'Cpu' -and -not (Test-Path -LiteralPath $llamaDirectory)) { $llamaDirectory = Join-Path $interviewRuntime 'llama' } # Compatible with the initially prepared CPU assets.
$llama = Get-ChildItem -LiteralPath $llamaDirectory -Recurse -Filter 'llama-server.exe' | Select-Object -First 1
$whisper = Get-ChildItem -LiteralPath (Join-Path $interviewRuntime 'whisper') -Recurse -Filter 'whisper-server.exe' | Select-Object -First 1
$voicePython = Join-Path $interviewRuntime 'venv/Scripts/python.exe'
if (-not $llama -or -not $whisper -or -not (Test-Path -LiteralPath $voicePython)) { throw 'Runtime executables are missing. Run Prepare-InterviewRuntime.ps1.' }
foreach ($port in @(8091, 8092, 8093)) {
    if (Get-NetTCPConnection -State Listen -LocalPort $port -ErrorAction SilentlyContinue) { throw "Port $port is already in use. Stop the existing interview runtime first; unrelated processes will not be stopped." }
}
$model = Join-Path $interviewRuntime $(if ($Profile -eq 'Gpu') { 'models/Qwen3-8B-Q4_K_M.gguf' } else { 'models/Qwen3-4B-Q4_K_M.gguf' })
$started = [System.Collections.Generic.List[object]]::new()
function Start-InterviewProcess([string]$Name, [string]$Executable, [string[]]$Arguments) {
    $p = Start-Process -FilePath $Executable -ArgumentList $Arguments -WorkingDirectory $interviewRoot -WindowStyle Hidden -PassThru -RedirectStandardOutput (Join-Path $interviewRuntime "$Name.out.log") -RedirectStandardError (Join-Path $interviewRuntime "$Name.err.log")
    $started.Add([pscustomobject]@{ Id = $p.Id; StartTime = $p.StartTime.ToUniversalTime().ToString('O'); Path = $p.Path })
}
try {
    Start-InterviewProcess 'llama' $llama.FullName @('-m', ('"' + $model + '"'), '--host', '127.0.0.1', '--port', '8091', '-c', '4096', '-t', "$Threads", '-ngl', $(if ($Profile -eq 'Gpu') { '99' } else { '0' }), '--parallel', '1', '--alias', ('sensei-interview-qwen3-' + $(if ($Profile -eq 'Gpu') { '8b' } else { '4b' })), '--jinja', '--log-disable')
    Start-InterviewProcess 'whisper' $whisper.FullName @('-m', ('"' + (Join-Path $interviewRuntime $transcriptionModel) + '"'), '--host', '127.0.0.1', '--port', '8092', '-t', "$Threads")
    Start-InterviewProcess 'piper' $voicePython @(('"' + (Join-Path $interviewRoot 'tools/interviews/voice_worker.py') + '"'), '--voices', ('"' + (Join-Path $interviewRuntime 'voices') + '"'), '--port', '8093')
    # Windows venv python is a redirector that starts the actual interpreter as a child.
    # Record descendants too, so stopping the redirector does not leave the voice worker running.
    Start-Sleep -Milliseconds 250
    $runtimeProcesses = @(Get-CimInstance Win32_Process)
    $recordedIds = [System.Collections.Generic.HashSet[int]]::new()
    foreach ($p in $started) { [void]$recordedIds.Add($p.Id) }
    do {
        $addedChild = $false
        foreach ($child in $runtimeProcesses) {
            if ($recordedIds.Contains([int]$child.ParentProcessId) -and -not $recordedIds.Contains([int]$child.ProcessId)) {
                $parent = $started | Where-Object Id -eq $child.ParentProcessId | Select-Object -First 1
                if ($child.CreationDate.ToUniversalTime().Ticks -ge ([DateTimeOffset]$parent.StartTime).UtcTicks) {
                    $childProcess = Get-Process -Id $child.ProcessId -ErrorAction SilentlyContinue
                    if ($childProcess) { $started.Add([pscustomobject]@{ Id = $childProcess.Id; StartTime = $childProcess.StartTime.ToUniversalTime().ToString('O'); Path = $childProcess.Path }); [void]$recordedIds.Add($childProcess.Id); $addedChild = $true }
                }
            }
        }
    } while ($addedChild)
    $started | ConvertTo-Json | Set-Content -LiteralPath $interviewPidFile -Encoding utf8
}
catch {
    foreach ($p in $started) { Stop-Process -Id $p.Id -ErrorAction SilentlyContinue }
    throw
}
Write-Host 'Started local inference processes. They may take a few seconds to load.'
Write-Host 'Language model: http://127.0.0.1:8091/health'
Write-Host 'Transcription:  http://127.0.0.1:8092/'
Write-Host 'Voice:          http://127.0.0.1:8093/health'
Write-Host 'Use scripts/Start-Local.ps1 to launch the backend and web client.'
Write-Host 'Stop these processes with scripts/Start-InterviewRuntime.ps1 -Stop.'
