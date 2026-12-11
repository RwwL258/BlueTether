param(
    [string]$Device = '',
    [string]$Adapter = '',
    [switch]$ClashVergeSync,
    [string]$TaskName = 'BlueTether'
)
$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'BlueTether.exe'
$cfgPath = Join-Path $root 'config.ini'

if (-not $Device) {
    $paired = @(Get-PnpDevice -Class Bluetooth -ErrorAction SilentlyContinue |
        Where-Object { $_.InstanceId -like 'BTHENUM\DEV_*' -and $_.FriendlyName } |
        Select-Object -ExpandProperty FriendlyName -Unique)
    if ($paired.Count -gt 0) {
        Write-Host 'Paired Classic Bluetooth devices:' -ForegroundColor Cyan
        for ($i = 0; $i -lt $paired.Count; $i++) { Write-Host ("  [{0}] {1}" -f ($i + 1), $paired[$i]) }
        $pick = Read-Host 'Enter device number or exact/partial Bluetooth name'
        $idx = 0
        if ([int]::TryParse($pick, [ref]$idx) -and $idx -ge 1 -and $idx -le $paired.Count) {
            $Device = $paired[$idx - 1]
        } else { $Device = $pick.Trim() }
    } else {
        $Device = (Read-Host 'Enter your paired phone Bluetooth name').Trim()
    }
}
if (-not $Device) { throw 'Device name cannot be empty.' }

if (Test-Path $exe) {
    & $exe --stop 2>$null
    Start-Sleep -Milliseconds 600
    Get-Process BlueTether -ErrorAction SilentlyContinue | Stop-Process -Force -ErrorAction SilentlyContinue
}

& (Join-Path $PSScriptRoot 'build.ps1') -OutDir $root

$cfg = @(
    "device=$Device",
    "adapter=$Adapter",
    'rfcomm_trigger=true',
    'automate_delay_sec=3',
    'retry_delay_sec=3',
    'skip_when_usb_tether=true',
    ("clash_verge_sync=" + ($(if ($ClashVergeSync) { 'true' } else { 'false' })))
) -join "`r`n"
[IO.File]::WriteAllText($cfgPath, $cfg + "`r`n", (New-Object Text.UTF8Encoding($false)))

$action = New-ScheduledTaskAction -Execute $exe -WorkingDirectory $root
$trigger = New-ScheduledTaskTrigger -AtLogOn -User $env:USERNAME
$trigger.Delay = 'PT5S'
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries `
    -StartWhenAvailable -ExecutionTimeLimit (New-TimeSpan -Seconds 0) `
    -RestartCount 3 -RestartInterval (New-TimeSpan -Minutes 1) -MultipleInstances IgnoreNew
Register-ScheduledTask -TaskName $TaskName -Action $action -Trigger $trigger -Settings $settings `
    -Description 'Auto-connect Windows Bluetooth PAN to paired phone on startup' -Force | Out-Null
Start-ScheduledTask -TaskName $TaskName
Write-Host "Installed & started task '$TaskName' for device '$Device'." -ForegroundColor Green
