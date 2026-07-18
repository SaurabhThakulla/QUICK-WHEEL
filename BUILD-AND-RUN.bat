@echo off
setlocal
cd /d "%~dp0"

echo Building QuickWheel as your normal Windows user...
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0build-and-run.ps1"
if errorlevel 1 (
    echo.
    echo The build did not complete. Read the error above.
    pause
)
endlocal
