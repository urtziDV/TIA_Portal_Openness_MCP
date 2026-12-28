@echo off
chcp 65001 >nul
setlocal
rem Drag and drop a spec.yaml or spec.json onto this script to generate a TIA Portal project.
rem Arrastra un archivo spec.yaml o spec.json sobre este script para generar un proyecto de TIA Portal.
set "EXE=%~dp0..\runtime\v21\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0..\runtime\v20\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0..\runtime\v19\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin-v20\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin-v19\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" (
  echo [ERROR] TiaMcpServer.exe not found. Build from source with scripts\Build-Server.ps1
  echo [ERROR] No se encontro TiaMcpServer.exe. Compila desde el codigo fuente con scripts\Build-Server.ps1
  pause
  exit /b 2
)
if "%~1"=="" (
  echo Usage: drag a spec.yaml or spec.json onto this file, or run: generate-project.bat ^<spec-file^>
  echo Uso:   arrastra un spec.yaml o spec.json aqui, o ejecuta:       generate-project.bat ^<archivo-spec^>
  pause
  exit /b 2
)
"%EXE%" gen "%~1"
echo.
echo Exit code / Codigo de salida: %ERRORLEVEL%   ^(0=OK  1=failed steps / pasos fallidos  2=error^)
pause
