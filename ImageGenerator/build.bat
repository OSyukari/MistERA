@echo off
rem Publishes ImageGenerator.exe (and generator.py, defaults.json, anima.json, mistera_action_selector) to Tools\ImageGenerator.
cd /d "%~dp0"

tasklist /FI "IMAGENAME eq ImageGenerator.exe" | find /I "ImageGenerator.exe" >nul
if not errorlevel 1 (
    echo ImageGenerator.exe is running. Close it, then press a key to build.
    pause >nul
)

dotnet publish -c Release
if errorlevel 1 (
    echo.
    echo BUILD FAILED
    pause
    exit /b 1
)

echo.
echo Built to %~dp0..\Tools\ImageGenerator
pause
