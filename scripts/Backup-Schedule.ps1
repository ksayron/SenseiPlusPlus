param(
    [Parameter(Mandatory)][ValidateSet('install', 'status', 'remove')][string]$Action,
    [Parameter(Mandatory)][string]$ConfigPath,
    [Parameter(Mandatory)][string]$ToolPath,
    [ValidatePattern('^SenseiBackup(?:-[A-Za-z0-9_-]{1,64})?$')][string]$TaskName = 'SenseiBackup',
    [switch]$Disabled
)
$ErrorActionPreference = 'Stop'
$taskPath = '\Sensei\'
$existing = Get-ScheduledTask -TaskPath $taskPath -TaskName $TaskName -ErrorAction SilentlyContinue
if ($Action -eq 'remove') {
    if ($existing) { Unregister-ScheduledTask -InputObject $existing -Confirm:$false }
    @{ task = $TaskName; installed = $false } | ConvertTo-Json -Compress
    exit 0
}
if ($Action -eq 'install') {
    if (!(Test-Path -LiteralPath $ToolPath) -or !(Test-Path -LiteralPath $ConfigPath)) { throw 'Configuration or published tool missing.' }
    $userSid = [Security.Principal.WindowsIdentity]::GetCurrent().User.Value
    $scheduler = New-Object -ComObject 'Schedule.Service'
    $scheduler.Connect()
    try { $null = $scheduler.GetFolder($taskPath.TrimEnd('\')) }
    catch { $null = $scheduler.GetFolder('\').CreateFolder('Sensei') }
    $minsk = [DateTimeOffset]::UtcNow.ToOffset([TimeSpan]::FromHours(3))
    $boundary = $minsk.ToString('yyyy-MM-dd') + 'T20:00:00+03:00'
    function Xml([string]$value) { [Security.SecurityElement]::Escape($value) }
    $runner = Join-Path $PSScriptRoot 'Run-ScheduledBackup.ps1'
    # Windows paths cannot contain quotes. No interpolation of file contents or shell expressions.
    foreach ($path in @($ToolPath, $ConfigPath, $runner)) { if ($path.Contains('"') -or $path.Contains("`r") -or $path.Contains("`n")) { throw 'Invalid path.' } }
    $arguments = '-NoProfile -NonInteractive -WindowStyle Hidden -ExecutionPolicy Bypass -File "' + $runner + '" -ToolPath "' + $ToolPath + '" -ConfigPath "' + $ConfigPath + '"'
    $powershell = Join-Path $env:SystemRoot 'System32\WindowsPowerShell\v1.0\powershell.exe'
    $xml = @"
<?xml version="1.0" encoding="UTF-16"?>
<Task version="1.4" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
  <RegistrationInfo><Description>Sensei encrypted PostgreSQL backup; 20:00 Europe/Minsk; public encryption key only.</Description></RegistrationInfo>
  <Triggers><CalendarTrigger><StartBoundary>$boundary</StartBoundary><Enabled>true</Enabled><ScheduleByDay><DaysInterval>1</DaysInterval></ScheduleByDay></CalendarTrigger></Triggers>
  <Principals><Principal id="Owner"><UserId>$userSid</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
  <Settings><MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy><DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries><StopIfGoingOnBatteries>false</StopIfGoingOnBatteries><StartWhenAvailable>true</StartWhenAvailable><Enabled>$((!$Disabled).ToString().ToLowerInvariant())</Enabled><ExecutionTimeLimit>PT2H</ExecutionTimeLimit><RestartOnFailure><Interval>PT30M</Interval><Count>3</Count></RestartOnFailure></Settings>
  <Actions Context="Owner"><Exec><Command>$(Xml $powershell)</Command><Arguments>$(Xml $arguments)</Arguments></Exec></Actions>
</Task>
"@
    Register-ScheduledTask -TaskName $TaskName -TaskPath $taskPath -Xml $xml -Force | Out-Null
    $existing = Get-ScheduledTask -TaskPath $taskPath -TaskName $TaskName
}
if (!$existing) { @{ task = $TaskName; installed = $false } | ConvertTo-Json -Compress; exit 0 }
$info = Get-ScheduledTaskInfo -InputObject $existing
@{ task = $TaskName; installed = $true; state = $existing.State.ToString(); lastResult = $info.LastTaskResult; nextRun = $info.NextRunTime.ToString('o') } | ConvertTo-Json -Compress
