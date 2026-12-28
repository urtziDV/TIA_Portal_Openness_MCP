@echo off
chcp 65001 >nul
rem Register this MCP server in detected AI hosts (Claude Desktop / Claude Code / Cursor / VS Code / Codex / Gemini CLI / Windsurf / Cline) for TIA Portal V21.
rem Registra este servidor MCP en los clientes IA detectados para TIA Portal V21. Para V20 usa setup-mcp-v20.bat.
rem Existing configs are merged and backed up as *.bak.
set "EXE=%~dp0runtime\v21\TiaMcpServer.exe"
if not exist "%EXE%" set "EXE=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe"
if not exist "%EXE%" (
  echo [ERROR] V21 engine exe not found. Build it from source first:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 21
  echo [ERROR] No se encontro el motor V21. Compilalo primero desde el codigo fuente:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion 21
  pause
  exit /b 1
)
echo Registering TIA Portal MCP (V21) into detected AI clients...
echo Registrando TIA Portal MCP (V21) en los clientes IA detectados...
echo.
"%EXE%" config %*
echo.
echo Restart your AI client after registration. / Reinicia tu cliente IA al terminar.
echo EN: Safe read-only mode is enabled by default. Add --allow-write (offline project) and/or --allow-plc-download (live PLC) only when needed.
echo ES: El modo seguro de solo lectura esta activo por defecto. Usa --allow-write (proyecto offline) y/o --allow-plc-download (PLC real) solo cuando sea necesario.
echo EN: Lite profile lists core tools; use --full for all tools (note: VS Code/Copilot cap is 128, Windsurf 100).
echo ES: El perfil lite lista las herramientas principales; usa --full para todas (limite VS Code/Copilot: 128, Windsurf: 100).
echo EN/ES: Diagnostics / Diagnostico: tia.cmd doctor [--fix]  ^|  Manual snippet: setup-mcp.bat --print
pause
