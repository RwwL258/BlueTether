param(
    [string]$AdbPath = '',
    [switch]$HideRecentsCard,
    [switch]$TcpipOnly
)
$ErrorActionPreference = 'Stop'
if (-not $AdbPath) {
    $cmd = Get-Command adb -ErrorAction SilentlyContinue
    if ($cmd) { $AdbPath = $cmd.Source }
}
if (-not $AdbPath -or -not (Test-Path $AdbPath)) {
    throw 'adb.exe not found in PATH. Install Android Platform-Tools or pass -AdbPath <path-to-adb.exe>.'
}

Write-Host '[1/3] Enabling ADB TCP/IP port 5555 (for Wi-Fi-free Automate privileged service)...' -ForegroundColor Cyan
& $AdbPath tcpip 5555
Start-Sleep -Seconds 2
$port = (& $AdbPath shell getprop service.adb.tcp.port).Trim()
Write-Host "  service.adb.tcp.port = $port" -ForegroundColor Green

if (-not $TcpipOnly) {
    Write-Host '[2/3] Granting persistent permissions & background exemptions to Automate...' -ForegroundColor Cyan
    & $AdbPath shell 'pm grant com.llamalab.automate android.permission.WRITE_SECURE_SETTINGS'
    & $AdbPath shell 'dumpsys deviceidle whitelist +com.llamalab.automate'
    & $AdbPath shell 'appops set com.llamalab.automate RUN_IN_BACKGROUND allow'
    & $AdbPath shell 'appops set com.llamalab.automate RUN_ANY_IN_BACKGROUND allow'
    & $AdbPath shell 'appops set com.llamalab.automate START_FOREGROUND allow'
    & $AdbPath shell 'am set-standby-bucket com.llamalab.automate active'
}

if ($HideRecentsCard) {
    Write-Host '[3/3] Removing Automate UI card from Recents without stopping background service...' -ForegroundColor Cyan
    $recents = & $AdbPath shell 'dumpsys activity recents'
    $m = [regex]::Match($recents, 'Recent #\d+: Task\{[^\}]*#(\d+)[^\}]*com\.llamalab\.automate')
    if ($m.Success) {
        $tid = $m.Groups[1].Value
        & $AdbPath shell "am stack remove $tid"
        Write-Host "  Removed UI task #$tid (AutomateService remains running)." -ForegroundColor Green
    } else {
        Write-Host '  No Automate card found in Recents.' -ForegroundColor Yellow
    }
}
Write-Host 'Done!' -ForegroundColor Green
