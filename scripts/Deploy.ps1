param(
    [string]$LiveDir = (Join-Path $env:LOCALAPPDATA "Flowmodoro\live"),
    [switch]$SkipTests,
    [switch]$SkipSnapshots
)

$ErrorActionPreference = "Stop"
$sw = [System.Diagnostics.Stopwatch]::StartNew()

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$releaseDir = Join-Path $repoRoot "dist\release"
$releaseExe = Join-Path $releaseDir "Flowmodoro.exe"
$backupDir = "$LiveDir.bak"

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host " Flowmodoro: Build & Deploy" -ForegroundColor Cyan
Write-Host " Target: $LiveDir" -ForegroundColor DarkGray
Write-Host "=========================================" -ForegroundColor Cyan

# 1. Build fresh Release binary
$buildParams = @{}
if ($SkipTests) { $buildParams["SkipTests"] = $true }
if ($SkipSnapshots) { $buildParams["SkipSnapshots"] = $true }
& (Join-Path $PSScriptRoot "Build.ps1") @buildParams
if (-not (Test-Path $releaseExe)) {
    Write-Error "Failed to produce Release build."
    exit 1
}

# 2. Gracefully close running Flowmodoro instance (saving active session state)
$liveProcesses = Get-Process -Name "Flowmodoro" -ErrorAction SilentlyContinue
if ($liveProcesses) {
    Write-Host "`n[1/5] Gracefully stopping running Flowmodoro instance (saving state)..." -ForegroundColor Yellow

    try {
        $closeEvent = [System.Threading.EventWaitHandle]::OpenExisting("Flowmodoro-Close-Event-34ee8457")
        $closeEvent.Set() | Out-Null
        $closeEvent.Dispose()
    } catch { }

    $waitStart = [System.Diagnostics.Stopwatch]::StartNew()
    while ($waitStart.ElapsedMilliseconds -lt 3500) {
        if (-not (Get-Process -Name "Flowmodoro" -ErrorAction SilentlyContinue)) { break }
        Start-Sleep -Milliseconds 150
    }

    $remaining = Get-Process -Name "Flowmodoro" -ErrorAction SilentlyContinue
    if ($remaining) {
        Write-Host "Force-closing remaining instance..." -ForegroundColor Yellow
        $remaining | Stop-Process -Force
        Start-Sleep -Milliseconds 300
    }
} else {
    Write-Host "`n[1/5] No active Flowmodoro instance currently running." -ForegroundColor DarkGray
}

# 3. Create Rollback Backup
Write-Host "`n[2/5] Creating rollback backup..." -ForegroundColor Green
if (Test-Path $LiveDir) {
    if (Test-Path $backupDir) {
        Remove-Item -Path $backupDir -Recurse -Force -ErrorAction SilentlyContinue
    }
    Copy-Item -Path $LiveDir -Destination $backupDir -Recurse -Force
    Write-Host "Backup saved at: $backupDir" -ForegroundColor DarkGray
}

# 4. Copy Release binaries to Live directory
Write-Host "`n[3/5] Deploying binaries to $LiveDir..." -ForegroundColor Green
if (-not (Test-Path $LiveDir)) {
    New-Item -ItemType Directory -Path $LiveDir -Force | Out-Null
}
Copy-Item -Path (Join-Path $releaseDir "*") -Destination $LiveDir -Recurse -Force

# 5. Update Desktop Shortcut and Startup Registry
Write-Host "`n[4/5] Updating Desktop shortcut & Startup configuration..." -ForegroundColor Green
$targetLiveExe = Join-Path $LiveDir "Flowmodoro.exe"
try {
    $wshShell = New-Object -ComObject WScript.Shell
    $desktopPath = [Environment]::GetFolderPath([Environment+SpecialFolder]::Desktop)
    $shortcutPath = Join-Path $desktopPath "Flowmodoro.lnk"
    $shortcut = $wshShell.CreateShortcut($shortcutPath)
    $shortcut.TargetPath = $targetLiveExe
    $shortcut.WorkingDirectory = $LiveDir
    $shortcut.Description = "Flowmodoro - Native Floating Timer & Productivity App"
    $shortcut.IconLocation = "$targetLiveExe,0"
    $shortcut.Save()
    Write-Host "Desktop shortcut updated -> $targetLiveExe" -ForegroundColor DarkGray
} catch {
    Write-Warning "Failed to update desktop shortcut: $_"
}

try {
    $regPath = "HKCU:\Software\Microsoft\Windows\CurrentVersion\Run"
    $currentVal = (Get-ItemProperty -Path $regPath -Name "Flowmodoro" -ErrorAction SilentlyContinue).Flowmodoro
    if ($currentVal) {
        Set-ItemProperty -Path $regPath -Name "Flowmodoro" -Value "`"$targetLiveExe`""
        Write-Host "Startup registry updated -> `"$targetLiveExe`"" -ForegroundColor DarkGray
    }
} catch { }

try {
    $ce = [System.Threading.EventWaitHandle]::OpenExisting("Flowmodoro-Close-Event-34ee8457")
    $ce.Reset() | Out-Null
    $ce.Dispose()
} catch { }

# 6. Relaunch Flowmodoro
Write-Host "`n[5/5] Relaunching Flowmodoro..." -ForegroundColor Green
try {
    Invoke-WmiMethod -Class Win32_Process -Name Create -ArgumentList "`"$targetLiveExe`"" | Out-Null
} catch {
    Start-Process -FilePath $targetLiveExe -WorkingDirectory $LiveDir
}

$sw.Stop()
Write-Host "`n=========================================" -ForegroundColor Green
Write-Host ("Successfully deployed Flowmodoro in {0:N1}s!" -f $sw.Elapsed.TotalSeconds) -ForegroundColor Green
Write-Host "App: $targetLiveExe" -ForegroundColor Cyan
Write-Host "Data Store: %APPDATA%\Flowmodoro (Preserved)" -ForegroundColor DarkGray
Write-Host "Rollback available: .\scripts\Rollback-Live.ps1" -ForegroundColor DarkGray
Write-Host "=========================================" -ForegroundColor Green
