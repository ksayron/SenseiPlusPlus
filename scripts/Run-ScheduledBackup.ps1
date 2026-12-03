param([Parameter(Mandatory)][string]$ToolPath, [Parameter(Mandatory)][string]$ConfigPath)
$ErrorActionPreference = 'Stop'
& $ToolPath create --scheduled --config $ConfigPath --json
exit $LASTEXITCODE
