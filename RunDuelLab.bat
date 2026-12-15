@echo off
setlocal
pushd "%~dp0" || exit /b 1
rem A running server holds the assemblies open. Reuse it on a second double-click.
curl.exe --noproxy "*" --max-time 2 --silent --fail http://127.0.0.1:5187/calculator.js | findstr.exe /C:"openingLab" >nul
if not errorlevel 1 (
    echo Reopening Duel Lab. Stop the existing server before rebuilding.
    start "" "http://127.0.0.1:5187/#calculator"
    popd
    exit /b 0
)
dotnet build Tools\DuelBridge\DuelBridge.csproj -c Release --nologo
if errorlevel 1 goto failed
dotnet Tools\DuelBridge\bin\Release\net10.0\DuelBridge.dll board 5187 --open
if errorlevel 1 goto failed
popd
exit /b 0
:failed
echo Duel Lab could not start. Check the output above, the .NET 10 SDK and port 5187.
popd
pause
exit /b 1
