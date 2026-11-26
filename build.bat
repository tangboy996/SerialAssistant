@echo off
setlocal enabledelayedexpansion
cd /d "%~dp0"
title SerialAssistant build

rem Build script for SerialAssistant (WPF, .NET Framework 4.8, x64 single exe)
rem Usage: build.bat [Release|Debug] [rebuild] [nopause]
rem   Double-click: keeps the window open when finished.
rem   From a console: exits immediately, so it can be used in scripts.

rem Detect "double-click" (Explorer runs: cmd /c ""<full path to this bat>" "...)
rem Uses pure string substitution so it works even without System32 on PATH.
set "PAUSE_END="
set "BATPATH=%~f0"
set "CMDLINE=%cmdcmdline%"
if not "!CMDLINE!"=="!CMDLINE:%BATPATH%=!" set "PAUSE_END=1"
if /i "%~3"=="nopause" set "PAUSE_END="
if /i "%~2"=="nopause" set "PAUSE_END="

set "CONFIG=Release"
if /i "%~1"=="Debug" set "CONFIG=Debug"
if /i "%~1"=="Release" set "CONFIG=Release"
set "REBUILD="
if /i "%~2"=="rebuild" set "REBUILD=/t:Rebuild"

echo ============================================
echo  SerialAssistant build  ^(configuration: %CONFIG%^|x64^)
echo ============================================

rem ---------- 1. locate MSBuild ----------
set "MSBUILD="
set "VSWHERE=%ProgramFiles(x86)%\Microsoft Visual Studio\Installer\vswhere.exe"
if not exist "%VSWHERE%" goto :msbuild_fixed
for /f "usebackq delims=" %%i in (`"%VSWHERE%" -latest -products * -requires Microsoft.Component.MSBuild -find MSBuild\**\Bin\MSBuild.exe`) do set "MSBUILD=%%i"

:msbuild_fixed
if defined MSBUILD goto :msbuild_check
if exist "C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe" set "MSBUILD=C:\Program Files\Microsoft Visual Studio\2022\Community\MSBuild\Current\Bin\MSBuild.exe"
if defined MSBUILD goto :msbuild_check
if exist "C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe" set "MSBUILD=C:\Program Files\Microsoft Visual Studio\2022\Professional\MSBuild\Current\Bin\MSBuild.exe"
if defined MSBUILD goto :msbuild_check
if exist "C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe" set "MSBUILD=C:\Program Files\Microsoft Visual Studio\2022\Enterprise\MSBuild\Current\Bin\MSBuild.exe"
if defined MSBUILD goto :msbuild_check
if exist "C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\MSBuild\Current\Bin\MSBuild.exe" set "MSBUILD=C:\Program Files (x86)\Microsoft Visual Studio\2019\BuildTools\MSBuild\Current\Bin\MSBuild.exe"

:msbuild_check
if not defined MSBUILD goto :no_msbuild
echo MSBuild: "%MSBUILD%"

rem ---------- 2. make sure .NET Framework 4.8 reference assemblies exist ----------
set "REFARG="
set "REFPACK=%ProgramFiles(x86)%\Reference Assemblies\Microsoft\Framework\.NETFramework\v4.8"
if exist "%REFPACK%\mscorlib.dll" goto :ref_ready

set "REFROOT=%~dp0tools\refasm\pkg\build"
if exist "%REFROOT%\.NETFramework\v4.8\mscorlib.dll" goto :ref_found

set "REFROOT=%TEMP%\refasm\pkg\build"
if exist "%REFROOT%\.NETFramework\v4.8\mscorlib.dll" goto :ref_found

echo Reference assemblies for .NET Framework 4.8 not found, downloading Microsoft.NETFramework.ReferenceAssemblies.net48 ...
powershell -NoProfile -ExecutionPolicy Bypass -Command "$ErrorActionPreference='Stop'; $dir='%~dp0tools'; if(!(Test-Path $dir)){New-Item -ItemType Directory -Force -Path $dir | Out-Null}; $zip=Join-Path $dir 'net48.nupkg'; Invoke-WebRequest -Uri 'https://www.nuget.org/api/v2/package/Microsoft.NETFramework.ReferenceAssemblies.net48' -OutFile $zip -UseBasicParsing; $out=Join-Path $dir 'refasm'; if(Test-Path $out){Remove-Item -Recurse -Force $out}; Expand-Archive -LiteralPath $zip -DestinationPath $out -Force; Remove-Item -LiteralPath $zip -Force"
if errorlevel 1 goto :no_ref
set "REFROOT=%~dp0tools\refasm\pkg\build"
if not exist "%REFROOT%\.NETFramework\v4.8\mscorlib.dll" goto :no_ref

:ref_found
set "REFARG=/p:TargetFrameworkRootPath=%REFROOT%"
echo Reference assemblies: "%REFROOT%"

:ref_ready
rem ---------- 3. build ----------
echo Building ...
"%MSBUILD%" "SerialAssistant.csproj" /nologo /v:m /p:Configuration=%CONFIG% /p:Platform=x64 %REBUILD% %REFARG%
if errorlevel 1 goto :build_failed

if exist "bin\%CONFIG%\*.pdb" del /q "bin\%CONFIG%\*.pdb" >nul 2>nul

echo.
echo Build succeeded. Output:
for %%f in ("bin\%CONFIG%\*.exe") do echo   %%~f  ^(%%~zf bytes^)
set "RC=0"
goto :finish

:no_msbuild
echo.
echo [ERROR] MSBuild not found.
echo         Install Visual Studio 2022 with the ".NET desktop development" workload.
set "RC=1"
goto :finish

:no_ref
echo.
echo [ERROR] Cannot get .NET Framework 4.8 reference assemblies.
echo         Install the ".NET Framework 4.8 targeting pack" or check the network.
set "RC=1"
goto :finish

:build_failed
echo.
echo [ERROR] Build failed. See the messages above.
set "RC=1"
goto :finish

:finish
echo.
if defined PAUSE_END (
    echo Press any key to close this window . . .
    pause >nul
)
exit /b %RC%
