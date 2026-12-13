@echo off
setlocal
pushd "%~dp0.." || exit /b 1

dotnet publish "ImageClassifier\ImageClassifier.csproj" -c Release
if errorlevel 1 goto :failed

set "toolDir=%CD%\Tools\ImageClassifier"
if not exist "%toolDir%\ImageClassifier.exe" goto :failed
start "" /d "%toolDir%" "%toolDir%\ImageClassifier.exe" --root "%CD%\Mods"
if errorlevel 1 goto :failed

popd
exit /b 0

:failed
echo Failed to build or launch ImageClassifier.
pause
popd
exit /b 1
