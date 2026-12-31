@echo off
setlocal
cd /d "%~dp0"
set "DOTNET=dotnet"
if exist "%~dp0.dotnet\dotnet.exe" set "DOTNET=%~dp0.dotnet\dotnet.exe"
"%DOTNET%" run --project "%~dp0tools\MedCompare.Launcher" -c Release -- Backend --root "%~dp0."
if errorlevel 1 (
  echo.
  echo Sprawdz Docker Desktop i konfiguracje kopii. Szczegoly sa powyzej.
  pause
  exit /b 1
)
