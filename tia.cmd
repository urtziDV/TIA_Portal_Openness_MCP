@echo off
chcp 65001 >nul
rem `tia` CLI launcher (TIA Portal V21). Add repo root to PATH to run: tia gen spec.yaml
rem Entrada CLI `tia` (TIA Portal V21). For V20 use tia-v20.cmd.
rem Build from source first with: powershell -File .\scripts\Build-Server.ps1 -TiaVersion 21
set "EXE=%~dp0runtime\v21\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" (
  echo [ERROR] Engine exe not found. Build from source first:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 21
  echo [ERROR] No se encontro el ejecutable del motor. Compila desde el codigo fuente primero:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 21
  exit /b 2
)
"%EXE%" %*
exit /b %ERRORLEVEL%
