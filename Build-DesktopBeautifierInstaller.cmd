@echo off
setlocal

set "NO_PAUSE="
if /I "%~1"=="--no-pause" (
    set "NO_PAUSE=1"
    shift /1
)

pushd "%~dp0"
echo Building Desktop Beautifier x64 installer...
echo.

powershell.exe -NoProfile -ExecutionPolicy Bypass -File ".\scripts\Publish-DesktopBeautifierInstaller.ps1" -OpenOutputFolder %*
set "EXIT_CODE=%ERRORLEVEL%"

echo.
if "%EXIT_CODE%"=="0" (
    echo Installer build completed.
) else (
    echo Installer build failed. Exit code: %EXIT_CODE%
)

popd
echo.
if not defined NO_PAUSE pause
exit /b %EXIT_CODE%
