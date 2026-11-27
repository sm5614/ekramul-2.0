@echo off
setlocal EnableExtensions
title Minimalist Video Player - Build Installer
cd /d "%~dp0"

echo ============================================================
echo   Minimalist Video Player - one-click installer builder
echo ============================================================
echo.
echo This needs an internet connection the first time.
echo It may take 10-20 minutes. Please do not close this window.
echo.

set "DOTNET=dotnet"
set "MAJOR=0"
for /f "tokens=1 delims=." %%a in ('dotnet --version 2^>nul') do set "MAJOR=%%a"
if %MAJOR% LSS 8 (
    echo [1/4] Installing the .NET SDK ...
    winget install --id Microsoft.DotNet.SDK.8 -e --accept-package-agreements --accept-source-agreements
    if exist "%ProgramFiles%\dotnet\dotnet.exe" set "DOTNET=%ProgramFiles%\dotnet\dotnet.exe"
) else (
    echo [1/4] .NET SDK found.
)
"%DOTNET%" --version >nul 2>nul
if errorlevel 1 (
    echo.
    echo ERROR: The .NET SDK could not be installed automatically.
    echo Please install ".NET SDK 8" from https://dotnet.microsoft.com/download and run this file again.
    goto :fail
)

echo.
echo [2/4] Building the player (downloads LibVLC the first time) ...
if exist publish rmdir /s /q publish
"%DOTNET%" publish MinimalistVideoPlayer.csproj -c Release -r win-x64 --self-contained true -p:PublishReadyToRun=true -o publish
if errorlevel 1 (
    echo.
    echo Retrying without the startup optimisation ...
    "%DOTNET%" publish MinimalistVideoPlayer.csproj -c Release -r win-x64 --self-contained true -o publish
    if errorlevel 1 goto :fail
)
if not exist "publish\libvlc\win-x64\libvlc.dll" (
    echo.
    echo ERROR: The video engine files (libvlc) are missing from the build output.
    goto :fail
)

echo.
echo [3/4] Looking for Inno Setup (installer maker) ...
set "ISCC="
if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
if not defined ISCC (
    echo Installing Inno Setup ...
    winget install --id JRSoftware.InnoSetup -e --accept-package-agreements --accept-source-agreements
    if exist "%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe" set "ISCC=%LOCALAPPDATA%\Programs\Inno Setup 6\ISCC.exe"
    if exist "%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles(x86)%\Inno Setup 6\ISCC.exe"
    if exist "%ProgramFiles%\Inno Setup 6\ISCC.exe" set "ISCC=%ProgramFiles%\Inno Setup 6\ISCC.exe"
)
if not defined ISCC (
    echo.
    echo Inno Setup could not be found. The program itself was built successfully in the "publish" folder
    echo and can be run from there: publish\MinimalistVideoPlayer.exe
    echo To make an installer, install Inno Setup from https://jrsoftware.org/isdl.php and run this file again.
    goto :fail
)

echo.
echo [4/4] Creating the installer ...
"%ISCC%" installer\Setup.iss
if errorlevel 1 goto :fail

echo.
echo ============================================================
echo   DONE!  Your installer is here:
echo   %~dp0installer-output\MinimalistVideoPlayer-Setup.exe
echo ============================================================
start "" "%~dp0installer-output"
pause
exit /b 0

:fail
echo.
echo The build did not finish. Please read the messages above.
pause
exit /b 1
