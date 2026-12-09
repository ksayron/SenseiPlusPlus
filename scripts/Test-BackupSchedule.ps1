#requires -Version 7.1
param([Parameter(Mandatory)][string]$ToolDirectory, [string]$ReportPath)
$ErrorActionPreference = 'Stop'
$taskName = 'SenseiBackup-test-' + [guid]::NewGuid().ToString('N')
$temporary = Join-Path ([IO.Path]::GetTempPath()) ('sensei-backup-schedule-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $temporary | Out-Null
$config = Join-Path $temporary 'configuration with spaces.json'
'{}' | Set-Content -LiteralPath $config -Encoding utf8
$schedule = Join-Path $ToolDirectory 'Backup-Schedule.ps1'
try {
    # Disabled: real Windows registration, without starting a backup or touching a database.
    $installed = (& $schedule -Action install -ToolPath (Join-Path $ToolDirectory 'Sensei.Backup.exe') -ConfigPath $config -TaskName $taskName -Disabled) | ConvertFrom-Json
    if (!$installed.installed) { throw 'Task was not installed.' }
    [xml]$xml = Export-ScheduledTask -TaskName $taskName -TaskPath '\Sensei\'
    $ns = [Xml.XmlNamespaceManager]::new($xml.NameTable); $ns.AddNamespace('t', $xml.DocumentElement.NamespaceURI)
    function Text([string]$xpath) { $xml.SelectSingleNode($xpath, $ns).InnerText }
    # Windows omits the default LeastPrivilege element when exporting XML.
    $principal = (Get-ScheduledTask -TaskName $taskName -TaskPath '\Sensei\').Principal
    if ((Text '//t:LogonType') -ne 'InteractiveToken' -or $principal.RunLevel -ne 'Limited') { throw 'Unexpected task credentials.' }
    if ((Text '//t:StartWhenAvailable') -ne 'true' -or (Text '//t:MultipleInstancesPolicy') -ne 'IgnoreNew') { throw 'Unexpected overlap settings.' }
    if ((Text '//t:RestartOnFailure/t:Count') -ne '3' -or (Text '//t:RestartOnFailure/t:Interval') -ne 'PT30M') { throw 'Unexpected retry policy.' }
    # Task Scheduler may export the same instant in UTC rather than the input offset.
    $boundary = Text '//t:CalendarTrigger/t:StartBoundary'
    if ($boundary -notmatch '(Z|[+-]\d{2}:\d{2})$') { throw "Missing time zone in StartBoundary: $boundary" }
    $instant = [Xml.XmlConvert]::ToDateTimeOffset($boundary)
    if ($instant.ToOffset([TimeSpan]::FromHours(3)).TimeOfDay -ne [TimeSpan]::FromHours(20) -or (Text '//t:ScheduleByDay/t:DaysInterval') -ne '1') { throw "Unexpected Minsk schedule: $boundary" }
    if ((Text '//t:Arguments') -notlike '*-WindowStyle Hidden*') { throw 'Task window is not hidden.' }
    $removed = (& $schedule -Action remove -ToolPath (Join-Path $ToolDirectory 'Sensei.Backup.exe') -ConfigPath $config -TaskName $taskName) | ConvertFrom-Json
    if ($removed.installed) { throw 'Task was not removed.' }
    if ($ReportPath) {
        New-Item -ItemType Directory -Force -Path (Split-Path ([IO.Path]::GetFullPath($ReportPath))) | Out-Null
        @{ ok = $true; installed = $true; removed = $true; interactiveUser = $true; elevated = $false; minskTime = '20:00+03:00'; retries = 3 } | ConvertTo-Json | Set-Content -LiteralPath $ReportPath -Encoding utf8
    }
    Write-Host 'Windows backup schedule registration/removal checks passed.'
}
finally {
    & $schedule -Action remove -ToolPath (Join-Path $ToolDirectory 'Sensei.Backup.exe') -ConfigPath $config -TaskName $taskName | Out-Null
    $resolved = [IO.Path]::GetFullPath($temporary)
    if (!$resolved.StartsWith([IO.Path]::GetFullPath([IO.Path]::GetTempPath()), [StringComparison]::OrdinalIgnoreCase) -or !(Split-Path $resolved -Leaf).StartsWith('sensei-backup-schedule-')) { throw 'Unexpected temporary path.' }
    Remove-Item -LiteralPath $resolved -Force -Recurse
}
