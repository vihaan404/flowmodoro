param(
    [string]$LiveDir = (Join-Path $env:LOCALAPPDATA "Flowmodoro\live")
)

$ErrorActionPreference = "Stop"
$backupDir = "$LiveDir.bak"

Write-Host "=========================================" -ForegroundColor Yellow
Write-Host " Flowmodoro: Rollback Live Daily Driver" -ForegroundColor Yellow
Write-Host " Target: $LiveDir" -ForegroundColor DarkGray
Write-Host "=========================================" -ForegroundColor Yellow

if (-not (Test-Path $backupDir)) {
    Write-Error "No backup directory found at $backupDir. Cannot rollback."
    exit 1
}

# 1. Close running live instance
$liveProcesses = Get-Process -Name "Flowmodoro" -ErrorAction SilentlyContinue
if ($liveProcesses) {
    Write-Host "Stopping running live instance..." -ForegroundColor Yellow
    try {
        $closeEvent = [System.Threading.EventWaitHandle]::OpenExisting("Flowmodoro-Close-Event-34ee8457")
        $closeEvent.Set() | Out-Null
        $closeEvent.Dispose()
    } catch { }
    Start-Sleep -Seconds 1
    $stillRunning = Get-Process -Name "Flowmodoro" -ErrorAction SilentlyContinue
    if ($stillRunning) {
        $stillRunning | Stop-Process -Force
        Start-Sleep -Milliseconds 300
    }
}

# 2. Swap backup back to live
Write-Host "Restoring backup to $LiveDir..." -ForegroundColor Green
if (Test-Path $LiveDir) {
    Remove-Item -Path $LiveDir -Recurse -Force
}
Copy-Item -Path $backupDir -Destination $LiveDir -Recurse -Force

# 3. Relaunch
$targetLiveExe = Join-Path $LiveDir "Flowmodoro.exe"
Write-Host "Relaunching restored Live Daily Driver..." -ForegroundColor Green
try {
    Invoke-WmiMethod -Class Win32_Process -Name Create -ArgumentList "`"$targetLiveExe`"" | Out-Null
} catch {
    Start-Process -FilePath $targetLiveExe -WorkingDirectory $LiveDir
}

Write-Host "`nRollback complete! Restored previous build successfully." -ForegroundColor Green
