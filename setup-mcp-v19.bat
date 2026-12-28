@echo off
chcp 65001 >nul
rem Register this MCP server in detected AI hosts for TIA Portal V19. For V20 use setup-mcp-v20.bat; for V21 use setup-mcp.bat.
rem Registra este servidor MCP en los clientes IA detectados para TIA Portal V19.
rem Existing configs are merged and backed up as *.bak.
set "EXE=%~dp0runtime\v19\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin-v19\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" (
  echo [ERROR] V19 engine exe not found. Build it from source first:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 19
  echo [ERROR] No se encontro el motor V19. Compilalo primero desde el codigo fuente:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 19
  pause
  exit /b 1
)
echo Registering TIA Portal MCP (V19) into detected AI clients...
echo Registrando TIA Portal MCP (V19) en los clientes IA detectados...
echo.
"%EXE%" config --tia-major-version 19 %*
echo.
echo Restart your AI client after registration. / Reinicia tu cliente IA al terminar.
echo EN: Safe read-only mode is enabled by default. Add --allow-write (offline project) and/or --allow-plc-download (live PLC) only when needed.
echo ES: El modo seguro de solo lectura esta activo por defecto. Usa --allow-write (proyecto offline) y/o --allow-plc-download (PLC real) solo cuando sea necesario.
echo EN/ES: Diagnostics / Diagnostico: tia-v19.cmd doctor [--fix]  ^|  Manual snippet: setup-mcp-v19.bat --print
pause
