$ErrorActionPreference = "Stop"

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
Set-Location $root

Write-Host "Closing an older QuickWheel copy..." -ForegroundColor Cyan
$running = Get-Process QuickWheel -ErrorAction SilentlyContinue
if ($running) {
    try {
        $running | Stop-Process -Force -ErrorAction Stop
        Start-Sleep -Milliseconds 500
    }
    catch {
        Write-Host "Windows would not close the older QuickWheel process." -ForegroundColor Yellow
        Write-Host "Open Task Manager and end QuickWheel.exe, or restart Windows once, then run this file again." -ForegroundColor Yellow
        throw
    }
}

& "$root\build.ps1"
if ($LASTEXITCODE -ne 0) {
    throw "QuickWheel build failed."
}

$executable = Join-Path $root "publish\QuickWheel.exe"
if (-not (Test-Path $executable)) {
    throw "QuickWheel.exe was not created."
}

Start-Process $executable
Write-Host "QuickWheel v1.5 started. The Control Center should now be visible." -ForegroundColor Green
