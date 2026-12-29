@echo off
chcp 65001 >nul
setlocal
rem Universal MCP configurator & registration script (TIA Portal V19 / V20 / V21).
rem Configurador visual y script universal de registro MCP (TIA Portal V19 / V20 / V21).
rem
rem Double-click (no arguments) opens the bilingual Windows GUI configurator (no commands needed!):
rem Haz doble clic (sin argumentos) para abrir el configurador visual bilingue (sin comandos):
rem   setup-mcp.bat                         Opens GUI configurator / Abre el configurador visual
rem   setup-mcp.bat --gui                   Opens GUI configurator explicitly
rem   setup-mcp.bat --cli                   Forces console/terminal mode
rem   setup-mcp.bat --auto-build            Builds automatically from source without prompting when no engine is found
rem   setup-mcp.bat --all                   Registers every built version side-by-side (tia-portal-v19, tia-portal-v20, ...)
rem   setup-mcp.bat --tia-major-version 19  Registers only V19 (use --versioned-name to register as tia-portal-v19)
rem   setup-mcp.bat --print                 Prints manual JSON/TOML/YAML snippets without writing files or pausing
rem Existing configs are merged and backed up as *.bak.

if "%~1"=="" goto :launch_gui
if /i "%~1"=="--gui" goto :launch_gui

set "REQ_VER="
set "FLAG_ALL=0"
set "FLAG_AUTO_BUILD=0"
set "FLAG_PRINT=0"
set "NO_PAUSE=0"
set "NEXT_IS_VER=0"
set "FWD_ARGS="

for %%A in (%*) do call :parse_arg "%%~A"
goto :after_parse

:launch_gui
start "" /min powershell.exe -NoProfile -STA -WindowStyle Hidden -ExecutionPolicy Bypass -File "%~dp0scripts\Setup-McpGui.ps1"
exit /b 0

:cli_defaults
set "REQ_VER="
set "FLAG_ALL=0"
set "FLAG_AUTO_BUILD=0"
set "FLAG_PRINT=0"
set "NO_PAUSE=0"
set "NEXT_IS_VER=0"
set "FWD_ARGS="

:after_parse

if "%FLAG_PRINT%"=="1" set "NO_PAUSE=1"

call :detect_engines

if "%BUILT_COUNT%"=="0" (
  if "%FLAG_AUTO_BUILD%"=="1" (
    call :run_build
    if errorlevel 1 (
      if "%NO_PAUSE%"=="0" pause
      exit /b 1
    )
    call :detect_engines
  ) else if "%NO_PAUSE%"=="0" if "%FLAG_PRINT%"=="0" (
    echo [INFO] No compiled TiaMcpServer.exe found yet.
    echo [INFO] Aun no hay un ejecutable TiaMcpServer.exe compilado.
    echo.
    set "DO_BUILD=Y"
    set /p "DO_BUILD=Build automatically now from source? / Compilar ahora automaticamente? [Y/n]: "
    if /i "%DO_BUILD%"=="Y" (
      call :run_build
      if errorlevel 1 (
        pause
        exit /b 1
      )
      call :detect_engines
    ) else if /i "%DO_BUILD%"=="S" (
      call :run_build
      if errorlevel 1 (
        pause
        exit /b 1
      )
      call :detect_engines
    )
  )
)

if "%BUILT_COUNT%"=="0" (
  echo [ERROR] No TiaMcpServer.exe engine found. Build from source first:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1"
  echo [ERROR] No se encontro ningun motor TiaMcpServer.exe. Compilalo primero desde el codigo fuente:
  echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1"
  if "%NO_PAUSE%"=="0" pause
  exit /b 1
)

set "RC=0"

if defined REQ_VER (
  set "EXE="
  if "%REQ_VER%"=="21" set "EXE=%EXE_21%"
  if "%REQ_VER%"=="20" set "EXE=%EXE_20%"
  if "%REQ_VER%"=="19" set "EXE=%EXE_19%"
  if not defined EXE (
    echo [ERROR] TIA Portal V%REQ_VER% engine exe is not built locally. Build it first:
    echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion %REQ_VER%
    echo [ERROR] El motor para TIA Portal V%REQ_VER% no esta compilado. Compilalo primero:
    echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion %REQ_VER%
    if "%NO_PAUSE%"=="0" pause
    exit /b 1
  )
  echo Registering TIA Portal MCP ^(V%REQ_VER%^) into detected AI clients...
  echo Registrando TIA Portal MCP ^(V%REQ_VER%^) en los clientes IA detectados...
  echo.
  "%EXE%" config --tia-major-version %REQ_VER% %FWD_ARGS%
  set "RC=%ERRORLEVEL%"
  goto :summary
)

if "%BUILT_COUNT%"=="1" (
  echo Registering TIA Portal MCP ^(V%ONLY_VER%^) into detected AI clients...
  echo Registrando TIA Portal MCP ^(V%ONLY_VER%^) en los clientes IA detectados...
  echo.
  "%ONLY_EXE%" config --tia-major-version %ONLY_VER% %FWD_ARGS%
  set "RC=%ERRORLEVEL%"
  goto :summary
)

rem Multiple TIA Portal engines are built on this machine (e.g. V19 + V20 + V21).
if "%FLAG_ALL%"=="1" goto :register_all
if "%FLAG_PRINT%"=="1" goto :register_all

echo Multiple TIA Portal engines detected / Varios motores TIA Portal detectados: %BUILT_LIST%
echo.
echo   [A] Register ALL side-by-side without conflict (tia-portal-v21 / v20 / v19) [default]
echo       Registrar TODOS a la vez sin conflicto (tia-portal-v21 / v20 / v19) [por defecto]
if defined EXE_21 echo   [21] Register only V21 as tia-portal / Registrar solo V21
if defined EXE_20 echo   [20] Register only V20 as tia-portal / Registrar solo V20
if defined EXE_19 echo   [19] Register only V19 as tia-portal / Registrar solo V19
echo.
set "PICK=A"
set /p "PICK=Choice / Opcion [A]: "
if /i "%PICK%"=="A" goto :register_all
if "%PICK%"=="21" if defined EXE_21 (set "ONE_VER=21" & set "ONE_EXE=%EXE_21%" & goto :register_one)
if "%PICK%"=="20" if defined EXE_20 (set "ONE_VER=20" & set "ONE_EXE=%EXE_20%" & goto :register_one)
if "%PICK%"=="19" if defined EXE_19 (set "ONE_VER=19" & set "ONE_EXE=%EXE_19%" & goto :register_one)
echo [ERROR] Invalid selection: %PICK% / Seleccion no valida: %PICK%
if "%NO_PAUSE%"=="0" pause
exit /b 1

:register_one
echo.
echo Registering TIA Portal MCP ^(V%ONE_VER%^) as tia-portal...
"%ONE_EXE%" config --tia-major-version %ONE_VER% %FWD_ARGS%
set "RC=%ERRORLEVEL%"
goto :summary

:register_all
echo Registering all built TIA Portal engines side-by-side (%BUILT_LIST%)...
echo Registrando todos los motores TIA Portal compilados sin conflicto (%BUILT_LIST%)...
echo.
if defined EXE_21 (
  echo --- TIA Portal V21 (tia-portal-v21) ---
  "%EXE_21%" config --tia-major-version 21 --versioned-name %FWD_ARGS%
  if errorlevel 1 set "RC=%ERRORLEVEL%"
  echo.
)
if defined EXE_20 (
  echo --- TIA Portal V20 (tia-portal-v20) ---
  "%EXE_20%" config --tia-major-version 20 --versioned-name %FWD_ARGS%
  if errorlevel 1 set "RC=%ERRORLEVEL%"
  echo.
)
if defined EXE_19 (
  echo --- TIA Portal V19 (tia-portal-v19) ---
  "%EXE_19%" config --tia-major-version 19 --versioned-name %FWD_ARGS%
  if errorlevel 1 set "RC=%ERRORLEVEL%"
  echo.
)

:summary
if "%FLAG_PRINT%"=="1" exit /b %RC%
echo.
echo Restart your AI client after registration. / Reinicia tu cliente IA al terminar.
echo EN: Safe read-only mode is enabled by default. Add --allow-write (offline project) and/or --allow-plc-download (live PLC) only when needed.
echo ES: El modo seguro de solo lectura esta activo por defecto. Usa --allow-write (proyecto offline) y/o --allow-plc-download (PLC real) solo cuando sea necesario.
echo EN: Multi-version: use --all (side-by-side) or --tia-major-version 19^|20^|21. Auto-build: --auto-build.
echo ES: Multi-version: usa --all (sin conflicto) o --tia-major-version 19^|20^|21. Autocompilar: --auto-build.
echo EN: Lite profile lists core tools; use --full for all tools (note: VS Code/Copilot cap is 128, Windsurf 100).
echo ES: El perfil lite lista las herramientas principales; usa --full para todas (limite VS Code/Copilot: 128, Windsurf 100).
echo EN/ES: Diagnostics / Diagnostico: tia.cmd doctor [--fix]  ^|  Manual snippet: setup-mcp.bat --print
if "%NO_PAUSE%"=="0" pause
exit /b %RC%

:detect_engines
set "EXE_21=%~dp0runtime\v21\TiaMcpServer.exe"
if not exist "%EXE_21%" set "EXE_21=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_21%" set "EXE_21="

set "EXE_20=%~dp0runtime\v20\TiaMcpServer.exe"
if not exist "%EXE_20%" set "EXE_20=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin-v20\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_20%" set "EXE_20="

set "EXE_19=%~dp0runtime\v19\TiaMcpServer.exe"
if not exist "%EXE_19%" set "EXE_19=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin-v19\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_19%" set "EXE_19="

set "BUILT_COUNT=0"
set "ONLY_VER="
set "ONLY_EXE="
set "BUILT_LIST="

if defined EXE_21 (set /a BUILT_COUNT+=1 & set "ONLY_VER=21" & set "ONLY_EXE=%EXE_21%" & set "BUILT_LIST=V21")
if defined EXE_20 (set /a BUILT_COUNT+=1 & set "ONLY_VER=20" & set "ONLY_EXE=%EXE_20%" & if defined BUILT_LIST (set "BUILT_LIST=%BUILT_LIST%, V20") else (set "BUILT_LIST=V20"))
if defined EXE_19 (set /a BUILT_COUNT+=1 & set "ONLY_VER=19" & set "ONLY_EXE=%EXE_19%" & if defined BUILT_LIST (set "BUILT_LIST=%BUILT_LIST%, V19") else (set "BUILT_LIST=V19"))
goto :eof

:run_build
echo.
if defined REQ_VER (
  echo [BUILD] Running scripts\Build-Server.ps1 -TiaVersion %REQ_VER% ...
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion %REQ_VER%
) else (
  echo [BUILD] Running scripts\Build-Server.ps1 ...
  powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1"
)
echo.
exit /b %ERRORLEVEL%

:parse_arg
set "ARG=%~1"
if "%NEXT_IS_VER%"=="1" (
  set "REQ_VER=%ARG%"
  set "NEXT_IS_VER=0"
  goto :eof
)
if /i "%ARG%"=="--tia-major-version" (set "NEXT_IS_VER=1" & goto :eof)
if /i "%ARG%"=="-tia-major-version" (set "NEXT_IS_VER=1" & goto :eof)
if /i "%ARG%"=="--cli" goto :eof
if /i "%ARG%"=="--all" (set "FLAG_ALL=1" & goto :eof)
if /i "%ARG%"=="--auto-build" (set "FLAG_AUTO_BUILD=1" & goto :eof)
if /i "%ARG%"=="--no-pause" (set "NO_PAUSE=1" & goto :eof)
if /i "%ARG%"=="--print" set "FLAG_PRINT=1"
if defined FWD_ARGS (set "FWD_ARGS=%FWD_ARGS% "%~1"") else (set "FWD_ARGS="%~1"")
goto :eof
