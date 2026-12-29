@echo off
chcp 65001 >nul
setlocal
rem Universal `tia` CLI launcher (TIA Portal V19 / V20 / V21).
rem Lanzador CLI universal `tia` (TIA Portal V19 / V20 / V21).
rem
rem Version resolution order / Orden de seleccion de version:
rem   1. Explicit CLI flag: --tia-major-version 19|20|21
rem   2. Environment variable: TIA_MAJOR_VERSION=19|20|21
rem   3. Project file extension in arguments: .ap19 / .ap20 / .ap21
rem   4. Highest built engine on this machine: V21 -> V20 -> V19
rem
rem Build from source first with: powershell -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1

set "EXE_21=%~dp0runtime\v21\TiaMcpServer.exe"
if not exist "%EXE_21%" set "EXE_21=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_21%" set "EXE_21="

set "EXE_20=%~dp0runtime\v20\TiaMcpServer.exe"
if not exist "%EXE_20%" set "EXE_20=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin-v20\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_20%" set "EXE_20="

set "EXE_19=%~dp0runtime\v19\TiaMcpServer.exe"
if not exist "%EXE_19%" set "EXE_19=%~dp0tools\tiaportal-mcp\src\TiaMcpServer\bin-v19\Release\net48\TiaMcpServer.exe"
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

if not defined REQ_VER (
  for %%A in (%*) do call :detect_ext "%%~xA"
)

set "EXE="
if defined REQ_VER (
  if "%REQ_VER%"=="21" set "EXE=%EXE_21%"
  if "%REQ_VER%"=="20" set "EXE=%EXE_20%"
  if "%REQ_VER%"=="19" set "EXE=%EXE_19%"
  if not defined EXE (
    echo [ERROR] TIA Portal V%REQ_VER% engine exe was requested, but is not built locally.
    echo         Build it from source first ^(never falls back to another version^):
    echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion %REQ_VER%
    echo [ERROR] Se solicito el motor para TIA Portal V%REQ_VER%, pero no esta compilado en este equipo.
    echo         Compilalo primero desde el codigo fuente ^(no cambia silenciosamente a otra version^):
    echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1" -TiaVersion %REQ_VER%
    exit /b 2
  )
) else (
  if defined EXE_21 (set "EXE=%EXE_21%") else if defined EXE_20 (set "EXE=%EXE_20%") else if defined EXE_19 (set "EXE=%EXE_19%")
  if not defined EXE (
    echo [ERROR] No TiaMcpServer.exe engine found. Build from source first:
    echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1"
    echo [ERROR] No se encontro ningun ejecutable TiaMcpServer.exe. Compila desde el codigo fuente primero:
    echo         powershell -ExecutionPolicy Bypass -File "%~dp0scripts\Build-Server.ps1"
    exit /b 2
  )
)

set "EXTRA_VER_ARGS="
if defined REQ_VER (
  if "%HAS_VER_ARG%"=="0" set "EXTRA_VER_ARGS=--tia-major-version %REQ_VER%"
)

endlocal & "%EXE%" %EXTRA_VER_ARGS% %*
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

:detect_ext
if defined REQ_VER goto :eof
set "EXT=%~1"
if /i "%EXT%"==".ap21" set "REQ_VER=21"
if /i "%EXT%"==".ap20" set "REQ_VER=20"
if /i "%EXT%"==".ap19" set "REQ_VER=19"
goto :eof
