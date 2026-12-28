@echo off
chcp 65001 >nul
rem Register this MCP server in detected AI hosts for TIA Portal V20. For V21 use setup-mcp.bat.
rem Registra este servidor MCP en los clientes IA detectados para TIA Portal V20. Para V21 usa setup-mcp.bat.
rem Existing configs are merged and backed up as *.bak.
set "EXE=%~dp0runtime\v20\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin-v20\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" (
  echo [ERROR] V20 engine exe not found. Build it from source first:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 20
  echo [ERROR] No se encontro el motor V20. Compilalo primero desde el codigo fuente:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 20
  pause
  exit /b 1
)
echo Registering TIA Portal MCP (V20) into detected AI clients...
echo Registrando TIA Portal MCP (V20) en los clientes IA detectados...
echo.
"%EXE%" config --tia-major-version 20 %*
echo.
echo Restart your AI client after registration. / Reinicia tu cliente IA al terminar.
echo EN: Safe read-only mode is enabled by default. Add --allow-write (offline project) and/or --allow-plc-download (live PLC) only when needed.
echo ES: El modo seguro de solo lectura esta activo por defecto. Usa --allow-write (proyecto offline) y/o --allow-plc-download (PLC real) solo cuando sea necesario.
echo EN/ES: Diagnostics / Diagnostico: tia-v20.cmd doctor [--fix]  ^|  Manual snippet: setup-mcp-v20.bat --print
pause
