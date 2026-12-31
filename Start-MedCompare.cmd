@echo off
setlocal
cd /d "%~dp0"
set "DOTNET=dotnet"
if exist "%~dp0.dotnet\dotnet.exe" set "DOTNET=%~dp0.dotnet\dotnet.exe"
"%DOTNET%" run --project "%~dp0tools\MedCompare.Launcher" -c Release -- Desktop --root "%~dp0."
if errorlevel 1 (
  echo.
  echo Nie udalo sie uruchomic kopii. Szczegoly sa powyzej.
  pause
  exit /b 1
)
