@echo off
chcp 65001 >nul
setlocal
rem Keep a headless TIA Portal instance open so subsequent `tia` commands attach in ~1s.
rem Mantiene una instancia headless de TIA Portal abierta para que los comandos `tia` siguientes conecten en ~1s.
rem Press Ctrl+C to stop and dispose it. / Pulsa Ctrl+C para detener y cerrar la instancia.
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
echo Starting headless TIA Portal and keeping it warm. Press Ctrl+C to stop...
echo Iniciando TIA Portal headless en modo espera. Pulsa Ctrl+C para detener...
"%EXE%" prewarm
