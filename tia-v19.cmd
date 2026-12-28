@echo off
chcp 65001 >nul
rem `tia-v19` CLI launcher (TIA Portal V19). For V20 use tia-v20.cmd; for V21 use tia.cmd.
rem Entrada CLI `tia-v19` (TIA Portal V19). Build from source with: scripts\Build-Server.ps1 -TiaVersion 19
set "EXE=%~dp0runtime\v19\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin-v19\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" (
  echo [ERROR] V19 engine exe not found. Build from source first:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 19
  echo [ERROR] No se encontro el ejecutable del motor V19. Compila desde el codigo fuente primero:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 19
  exit /b 2
)
"%EXE%" %*
exit /b %ERRORLEVEL%
