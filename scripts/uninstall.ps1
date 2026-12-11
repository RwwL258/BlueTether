param(
    [string]$TaskName = 'BlueTether'
)
$ErrorActionPreference = 'SilentlyContinue'
$root = Split-Path -Parent $PSScriptRoot
$exe = Join-Path $root 'BlueTether.exe'

if (Test-Path $exe) {
    & $exe --stop
    Start-Sleep -Milliseconds 600
}
Get-Process BlueTether | Stop-Process -Force
Unregister-ScheduledTask -TaskName $TaskName -Confirm:$false
Write-Host "Stopped daemon and removed Scheduled Task '$TaskName'." -ForegroundColor Yellow
