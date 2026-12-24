@echo off
rem Combat page without Unity. Builds again by itself when a file of the engine changes
cd /d "%~dp0"
start "" http://127.0.0.1:5187/
dotnet watch --no-hot-reload --non-interactive run
pause
