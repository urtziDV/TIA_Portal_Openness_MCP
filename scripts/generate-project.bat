@echo off
chcp 65001 >nul
setlocal
rem Drag and drop a spec.yaml or spec.json onto this script to generate a TIA Portal project.
rem Arrastra un archivo spec.yaml o spec.json sobre este script para generar un proyecto de TIA Portal.
rem Supports --tia-major-version 19|20|21, TIA_MAJOR_VERSION env var, and .ap19/.ap20/.ap21 detection.

set "EXE_21=%~dp0..\runtime\v21\TiaMcpServer.exe"
if not exist "%EXE_21%" set "EXE_21=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_21%" set "EXE_21="

set "EXE_20=%~dp0..\runtime\v20\TiaMcpServer.exe"
if not exist "%EXE_20%" set "EXE_20=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin-v20\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_20%" set "EXE_20="

set "EXE_19=%~dp0..\runtime\v19\TiaMcpServer.exe"
if not exist "%EXE_19%" set "EXE_19=%~dp0..\tools\tiaportal-mcp\src\TiaMcpServer\bin-v19\Release\net48\TiaMcpServer.exe"
if not exist "%EXE_19%" set "EXE_19="

if "%~1"=="" (
  echo Usage: drag a spec.yaml or spec.json onto this file, or run: generate-project.bat ^<spec-file^> [--tia-major-version 19^|20^|21]
  echo Uso:   arrastra un spec.yaml o spec.json aqui, o ejecuta:       generate-project.bat ^<archivo-spec^> [--tia-major-version 19^|20^|21]
  pause
  exit /b 2
)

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

"%EXE%" gen %EXTRA_VER_ARGS% %*
set "RC=%ERRORLEVEL%"
echo.
echo Exit code / Codigo de salida: %RC%   ^(0=OK  1=failed steps / pasos fallidos  2=error^)
pause
exit /b %RC%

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
