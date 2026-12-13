@echo off
setlocal
pushd "%~dp0.." || exit /b 1

dotnet publish "ImageGenerator\ImageGenerator.csproj" -c Release
if errorlevel 1 goto :failed

set "toolDir=%CD%\Tools\ImageGenerator"
if not exist "%toolDir%\ImageGenerator.exe" goto :failed
start "" /d "%toolDir%" "%toolDir%\ImageGenerator.exe"
if errorlevel 1 goto :failed

popd
exit /b 0

:failed
echo Failed to build or launch ImageGenerator.
pause
popd
exit /b 1
