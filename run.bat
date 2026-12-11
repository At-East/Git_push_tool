@echo off
setlocal
cd /d "%~dp0"

if exist "dist\GitPushTool.exe" (
    start "" "dist\GitPushTool.exe"
    exit /b 0
)

where dotnet >nul 2>nul
if errorlevel 1 (
    echo .NET SDK or .NET Desktop Runtime was not found.
    echo Install the .NET 9 Desktop Runtime, or run build.bat to create dist.
    pause
    exit /b 1
)

dotnet run --project GitPushTool.csproj
if errorlevel 1 pause
