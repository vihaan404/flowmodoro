param(
    [switch]$SkipSnapshots,
    [switch]$SkipTests
)

$ErrorActionPreference = "Stop"
$sw = [System.Diagnostics.Stopwatch]::StartNew()

$repoRoot = Resolve-Path (Join-Path $PSScriptRoot "..")
$releaseDir = Join-Path $repoRoot "dist\release"
$projectPath = Join-Path $repoRoot "src\Flowmodoro\Flowmodoro.csproj"
$testsPath = Join-Path $repoRoot "tests\Flowmodoro.Tests\Flowmodoro.Tests.csproj"

# Resolve dotnet executable (prefers user-local SDK if present)
$dotnetCmd = "dotnet"
$userLocalDotnet = Join-Path $env:LOCALAPPDATA "Microsoft\dotnet\dotnet.exe"
if (Test-Path $userLocalDotnet) {
    $dotnetCmd = $userLocalDotnet
}

Write-Host "=========================================" -ForegroundColor Cyan
Write-Host " Flowmodoro: Release Build Pipeline" -ForegroundColor Cyan
Write-Host " Target: $releaseDir" -ForegroundColor DarkGray
Write-Host "=========================================" -ForegroundColor Cyan

New-Item -ItemType Directory -Path $releaseDir -Force | Out-Null

# 1. Publish Release
Write-Host "`n[1/3] Publishing Release build to dist\release..." -ForegroundColor Green
& $dotnetCmd publish $projectPath -c Release -o $releaseDir --nologo
if ($LASTEXITCODE -ne 0) {
    Write-Error "Publish failed with exit code $LASTEXITCODE"
    exit $LASTEXITCODE
}

# 2. Run Unit Tests
if (-not $SkipTests) {
    Write-Host "`n[2/3] Running Unit Test Suite..." -ForegroundColor Green
    & $dotnetCmd test $testsPath -c Release --nologo
    if ($LASTEXITCODE -ne 0) {
        Write-Error "Unit tests failed!"
        exit $LASTEXITCODE
    }
} else {
    Write-Host "`n[2/3] Skipping Unit Tests (-SkipTests passed)" -ForegroundColor DarkGray
}

# 3. Generate Visual Snapshot Suite
$releaseExe = Join-Path $releaseDir "Flowmodoro.exe"
if (-not $SkipSnapshots -and (Test-Path $releaseExe)) {
    Write-Host "`n[3/3] Generating High-DPI Visual Snapshots..." -ForegroundColor Green
    & $releaseExe --snapshot-all | Out-Default
} else {
    Write-Host "`n[3/3] Skipping Visual Snapshots" -ForegroundColor DarkGray
}

$sw.Stop()
Write-Host "`n-----------------------------------------" -ForegroundColor Cyan
Write-Host ("Release build ready in {0:N1}s at: {1}" -f $sw.Elapsed.TotalSeconds, $releaseDir) -ForegroundColor Green
Write-Host "Run .\scripts\Deploy.ps1 to update and relaunch your installed Flowmodoro app." -ForegroundColor DarkCyan
Write-Host "-----------------------------------------" -ForegroundColor Cyan
