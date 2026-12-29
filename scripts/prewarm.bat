@echo off
chcp 65001 >nul
setlocal
rem Keep a headless TIA Portal instance open so subsequent `tia` commands attach in ~1s.
rem Mantiene una instancia headless de TIA Portal abierta para que los comandos `tia` siguientes conecten en ~1s.
rem Press Ctrl+C to stop and dispose it. / Pulsa Ctrl+C para detener y cerrar la instancia.
rem Optional: pass --tia-major-version 19|20|21 (or set TIA_MAJOR_VERSION).

set "EXE_21=%~dp0..\runtime\v21\TiaMcpServer.exe"
if not exist "%EXE_21%" set "EXE_21=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_21%" set "EXE_21="

set "EXE_20=%~dp0..\runtime\v20\TiaMcpServer.exe"
if not exist "%EXE_20%" set "EXE_20=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin-v20\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_20%" set "EXE_20="

set "EXE_19=%~dp0..\runtime\v19\TiaMcpServer.exe"
if not exist "%EXE_19%" set "EXE_19=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin-v19\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_19%" set "EXE_19="

set "REQ_VER="
set "HAS_VER_ARG=0"
set "NEXT_IS_VER=0"
for %%A in (%*) do call :parse_arg "%%~A"
if not defined REQ_VER (
  if "%TIA_MAJOR_VERSION%"=="21" set "REQ_VER=21"
  if "%TIA_MAJOR_VERSION%"=="20" set "REQ_VER=20"
  if "%TIA_MAJOR_VERSION%"=="19" set "REQ_VER=19"
)

set "EXE="
if defined REQ_VER (
  if "%REQ_VER%"=="21" set "EXE=%EXE_21%"
  if "%REQ_VER%"=="20" set "EXE=%EXE_20%"
  if "%REQ_VER%"=="19" set "EXE=%EXE_19%"
) else (
  if defined EXE_21 (set "EXE=%EXE_21%") else if defined EXE_20 (set "EXE=%EXE_20%") else if defined EXE_19 (set "EXE=%EXE_19%")
)

if not defined EXE (
  echo [ERROR] TiaMcpServer.exe not found. Build from source with scripts\Build-Server.ps1
  echo [ERROR] No se encontro TiaMcpServer.exe. Compila desde el codigo fuente con scripts\Build-Server.ps1
  pause
  exit /b 2
)

set "EXTRA_VER_ARGS="
if defined REQ_VER if "%HAS_VER_ARG%"=="0" set "EXTRA_VER_ARGS=--tia-major-version %REQ_VER%"

echo Starting headless TIA Portal and keeping it warm. Press Ctrl+C to stop...
echo Iniciando TIA Portal headless en modo espera. Pulsa Ctrl+C para detener...
endlocal & "%EXE%" prewarm %EXTRA_VER_ARGS% %*
exit /b %ERRORLEVEL%

:parse_arg
set "ARG=%~1"
if "%NEXT_IS_VER%"=="1" (
  set "REQ_VER=%ARG%"
  set "HAS_VER_ARG=1"
  set "NEXT_IS_VER=0"
  goto :eof
)
if /i "%ARG%"=="--tia-major-version" set "NEXT_IS_VER=1"
if /i "%ARG%"=="-tia-major-version" set "NEXT_IS_VER=1"
goto :eof
