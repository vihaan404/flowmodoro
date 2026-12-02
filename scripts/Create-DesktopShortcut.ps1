$wshShell = New-Object -ComObject WScript.Shell
$desktopPath = [Environment]::GetFolderPath([Environment+SpecialFolder]::Desktop)
$shortcutPath = Join-Path $desktopPath "Flowmodoro.lnk"
$repoRoot = Split-Path -Parent $PSScriptRoot
$liveExe = Join-Path $env:LOCALAPPDATA "Flowmodoro\live\Flowmodoro.exe"
$fallbackExe = Join-Path $repoRoot "publish\Flowmodoro.exe"
$targetExe = if (Test-Path $liveExe) { $liveExe } else { $fallbackExe }
$workingDir = Split-Path $targetExe

$shortcut = $wshShell.CreateShortcut($shortcutPath)
$shortcut.TargetPath = $targetExe
$shortcut.WorkingDirectory = $workingDir
$shortcut.Description = "Flowmodoro - Native Floating Timer & Productivity App"
$shortcut.IconLocation = "$targetExe,0"
$shortcut.Save()

Write-Output "Created desktop shortcut at: $shortcutPath -> $targetExe"
