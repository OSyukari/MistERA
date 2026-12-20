@echo off
rem Builds ocgcore.dll (patched ygopro-core + Lua 5.4.7) with MSVC into .\build
rem Compiler paths come from msvcenv.cmd (vcvars64.bat fails on this machine: vswhere not found).
rem The build id (get_core_build_id) is a hash of the sources + flags, computed by build_id.ps1.
call "%~dp0msvcenv.cmd"
cd /d "%~dp0"
set LUAFLAGS=/O2 /MT /EHsc /TP /utf-8 /D_CRT_SECURE_NO_WARNINGS
set COREFLAGS=/O2 /MT /EHsc /std:c++17 /utf-8 /D_CRT_SECURE_NO_WARNINGS /DOCGCORE_EXPORT_FUNCTIONS
for /f %%h in ('powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0build_id.ps1" -Flags "%LUAFLAGS%|%COREFLAGS%"') do set BUILD_ID=%%h
if "%BUILD_ID%"=="" (echo build id failed & exit /b 1)
echo build id %BUILD_ID%
set "OUTDIR=%~dp0build"
if /I "%~1"=="isolated" set "OUTDIR=%~dp0..\..\..\MistEra_workspace\OcgInspectionBuild"
if not exist "%OUTDIR%" mkdir "%OUTDIR%" || exit /b 1
cd /d "%OUTDIR%" || exit /b 1
set LUAFILES=
for %%f in ("%~dp0lua\*.c") do (
  if /I not "%%~nf"=="lua" if /I not "%%~nf"=="luac" if /I not "%%~nf"=="linit" if /I not "%%~nf"=="onelua" call set LUAFILES=%%LUAFILES%% "%%f"
)
cl /nologo /c %LUAFLAGS% /FI"%~dp0lua_det.h" %LUAFILES% || exit /b 1
lib /nologo /OUT:lua.lib l*.obj || exit /b 1
cl /nologo %COREFLAGS% /DOCGCORE_BUILD_ID=\"%BUILD_ID%\" /I"%~dp0lua" "%~dp0core\*.cpp" lua.lib /LD /Fe:ocgcore.dll /link /NOLOGO || exit /b 1
echo %BUILD_ID%> build_id.txt
echo BUILD_OK
if /I "%~1"=="isolated" exit /b 0
rem Deploy to the Unity project (not tracked by git). Fails while the editor has the old DLL loaded.
set PLUGIN=%~dp0..\..\Assets\Plugins\x86_64
if not exist "%PLUGIN%" mkdir "%PLUGIN%"
copy /y ocgcore.dll "%PLUGIN%\ocgcore.dll" >nul && echo DEPLOYED %PLUGIN%\ocgcore.dll || echo DEPLOY FAILED: close Unity and rerun

