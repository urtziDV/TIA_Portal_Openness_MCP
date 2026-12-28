@echo off
chcp 65001 >nul
rem `tia-v20` CLI launcher (TIA Portal V20). For V21 use tia.cmd.
rem Entrada CLI `tia-v20` (TIA Portal V20). Build from source with: scripts\Build-Server.ps1 -TiaVersion 20
set "EXE=%~dp0runtime\v20\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin-v20\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" (
  echo [ERROR] V20 engine exe not found. Build from source first:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 20
  echo [ERROR] No se encontro el ejecutable del motor V20. Compila desde el codigo fuente primero:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 20
  exit /b 2
)
"%EXE%" %*
exit /b %ERRORLEVEL%
