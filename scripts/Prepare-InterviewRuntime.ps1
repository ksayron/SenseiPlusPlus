param([ValidateSet('Cpu', 'Gpu')][string]$Profile = 'Cpu', [ValidateSet('Base', 'Small')][string]$SpeechModel = 'Base', [switch]$ModelsOnly)
$ErrorActionPreference = 'Stop'
$interviewRoot = Split-Path -Parent $PSScriptRoot
$interviewRuntime = Join-Path $interviewRoot '.local/interviews'
Push-Location $interviewRoot
try {
    & python -u tools/interviews/prepare.py --profile $Profile.ToLowerInvariant() --speech-model $SpeechModel.ToLowerInvariant()
    if ($LASTEXITCODE -ne 0) { throw 'Model preparation failed. Partial files are retained; rerun this command to resume.' }
    if (-not $ModelsOnly) {
        $interviewPython = Join-Path $interviewRuntime 'venv/Scripts/python.exe'
        if (-not (Test-Path -LiteralPath $interviewPython)) {
            & python -m venv (Join-Path $interviewRuntime 'venv')
            if ($LASTEXITCODE -ne 0) { throw 'Could not create the voice runtime virtual environment.' }
        }
        & $interviewPython -m pip install --timeout 120 --retries 3 -r tools/interviews/requirements.txt
        if ($LASTEXITCODE -ne 0) { throw 'Voice package installation failed. Rerun preparation or install the pinned wheels from a local cache.' }
    }
    Write-Host 'Prepared local interview assets. Start them with scripts/Start-InterviewRuntime.ps1.'
}
finally { Pop-Location }
