<div align="center">

<img src="docs/assets/hero-banner.jpg" alt="TIA Portal Openness MCP v2.8.2" width="100%" />

# Servidor MCP para TIA Portal Openness

**Controla Siemens TIA Portal V20 y V21 desde cualquier cliente IA o CLI declarativa — bilingüe, compilado desde código fuente, MIT y seguro por defecto.**

[English](README.md) · **Español**

<p>
  <a href="CHANGELOG.md"><img src="https://img.shields.io/badge/Versión-v2.8.2-009999?style=for-the-badge" alt="Versión v2.8.2" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/Licencia-MIT_(LGPL--3.0_opcional)-10B981?style=for-the-badge" alt="Licencia MIT" /></a>
  <img src="https://img.shields.io/badge/TIA_Portal-V19_%7C_V20_%7C_V21-0F766E?style=for-the-badge" alt="TIA Portal V19, V20 y V21" />
  <img src="https://img.shields.io/badge/Idiomas-Español_%7C_English-3B82F6?style=for-the-badge" alt="Español e Inglés" />
</p>

<p>
  <a href="https://github.com/urtziDV/TIA_Portal_Openness_MCP/actions/workflows/validate.yml"><img src="https://github.com/urtziDV/TIA_Portal_Openness_MCP/actions/workflows/validate.yml/badge.svg" alt="validate-bundle" /></a>
  <a href="https://github.com/urtziDV/TIA_Portal_Openness_MCP/actions/workflows/offline-checks.yml"><img src="https://github.com/urtziDV/TIA_Portal_Openness_MCP/actions/workflows/offline-checks.yml/badge.svg" alt="offline-checks" /></a>
  <img src="https://img.shields.io/badge/C%23-.NET_4.8_%26_8+-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt="C# .NET" />
  <img src="https://img.shields.io/badge/PowerShell-5.1_%26_7+-5391FE?style=flat-square&logo=powershell&logoColor=white" alt="PowerShell" />
  <img src="https://img.shields.io/badge/Python-3.x-3776AB?style=flat-square&logo=python&logoColor=white" alt="Python 3" />
  <img src="https://img.shields.io/badge/PLC-SCL_%7C_LAD_%7C_S7DCL-F59E0B?style=flat-square" alt="SCL LAD S7DCL" />
  <img src="https://img.shields.io/badge/Cadena-Solo_Código_Fuente-0EA5E9?style=flat-square" alt="Solo Código Fuente" />
</p>

<p>
  <a href="#-demos-en-vivo">Demos</a> ·
  <a href="#-capturas-y-arquitectura">Capturas</a> ·
  <a href="#-inicio-rápido">Inicio Rápido</a> ·
  <a href="#-seguridad-en-dos-niveles-y-auditoría">Seguridad</a> ·
  <a href="#-stack-y-lenguajes">Tecnologías</a> ·
  <a href="#-mapa-de-documentación">Documentación</a>
</p>

</div>

---

> **Libre, código abierto y solo código fuente (`MIT`).** Sin clave de licencia, sin telemetría, sin envoltorios comerciales y **sin ejecutables precompilados en Git**. Audita y compila localmente desde el código fuente con `scripts\Build-Server.ps1`.

Controla **Siemens TIA Portal V19, V20 o V21** desde **Cursor, VS Code, Claude Desktop, Claude Code, Codex, Gemini CLI, Windsurf, Cline**, cualquier cliente MCP HTTP o directamente mediante la CLI declarativa **`tia`** (`tia gen spec.yaml`).

---

## Demos en vivo

| Compilar desde fuente y ejecutar `doctor` (`--lang es`) | `FindTools` bilingüe, bloqueo PLC y `audit.jsonl` |
| :---: | :---: |
| <img src="docs/assets/demo-build-doctor.gif" alt="Demo de compilación y diagnóstico en español" width="100%" /> | <img src="docs/assets/demo-mcp-safety.gif" alt="Demo de búsqueda bilingüe, bloqueo PLC y auditoría" width="100%" /> |
| *Compilación 100 % MIT reproducible + `SHA256SUMS.txt` + verificación en español.* | *Búsqueda en español, bloqueo de Nivel 2 ante descarga a PLC y auditoría con secretos redactados.* |

---

## Capturas y arquitectura

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/assets/screenshot-ide-mcp.jpg" alt="IDE con bloque SCL y asistente MCP" width="100%" /><br />
      <sub><b>Integración IDE:</b> Edita bloques SCL/LAD junto a llamadas MCP bilingües en modo seguro de solo lectura.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/assets/screenshot-safety-dashboard.jpg" alt="Seguridad operacional en dos niveles y auditoría" width="100%" /><br />
      <sub><b>Seguridad en dos niveles:</b> Solo lectura por defecto; activación explícita para escritura offline y PLC real.</sub>
    </td>
  </tr>
</table>

<p align="center">
  <img src="docs/assets/architecture.svg" alt="Arquitectura de TIA Portal Openness MCP v2.8.2" width="100%" />
</p>

---

## Aspectos destacados

- **Bilingüe Español e Inglés (`--lang es|en`):**
  - Precedencia: `--lang` en CLI → variable `TIA_MCP_LANG` → cultura del SO (inglés por defecto).
  - `FindTools` admite búsquedas en **español e inglés** (con o sin tildes, p. ej. `"referencias cruzadas"`, `"tabla de observación"`, `"leer DB optimizado"`, `"evento de botón"`).
  - La cultura de texto HMI por defecto prefiere `es-ES` con `--lang es` y `en-US` con `--lang en`.
  - Detección de diagnósticos de referencias cruzadas de TIA Portal en **español, inglés y alemán**.
  - Cero caracteres o rutas en chino en todo el repositorio (controlado en CI con `scripts/Check-NoChinese.py`).
- **Cadena de suministro auditable:**
  - Los ejecutables de `runtime/` y las DLLs de OpenSSL no se incluyen en Git.
  - [`scripts/Build-Server.ps1`](scripts/Build-Server.ps1) compila localmente y genera `SHA256SUMS.txt` para cada binario.
- **239 herramientas entre PLC, hardware, HMI y monitorización online:**
  - [**239 herramientas**](manifest/tools-list.json) organizadas en `[L0]`/`[L1]`/`[L2]`. El perfil `lite` por defecto expone las esenciales más `FindTools`/`CallTool` para respetar los límites de clientes como Copilot (128) o Windsurf (100).
  - Soporte triple para **TIA Portal V19**, **V20** (`Siemens.Engineering.dll` monolítica) y **V21** (DLLs modulares).
  - Formato textual **S7DCL** (`.s7dcl` + `.s7res`) y sincronización Git mediante **VCI** (`tools/vci-watch/`).
- **CI honesta:**
  - GitHub Actions ejecuta pruebas offline (`791` aserciones), comprobación de referencias muertas, validación de paquete y puerta cero-chino/cero-binarios.
  - Las pruebas reales contra TIA Portal se ejecutan manualmente con runner propio Windows ([`.github/workflows/self-hosted-tia-e2e.yml`](.github/workflows/self-hosted-tia-e2e.yml)).

---

## Stack y lenguajes

| Lenguaje / Formato | Archivos | Rol en el repositorio |
| :--- | ---: | :--- |
| **C# (.NET Framework 4.8 / .NET 8+)** | 240 | Servidor MCP, integración Siemens Openness, CLI y suite de tests offline |
| **Markdown (ES / EN)** | 64 | Documentación bilingüe, manuales, runbooks y especificaciones |
| **JSON / YAML** | 33 | Manifiesto de herramientas, blueprints, plantillas HMI/PLC y workflows CI |
| **SCL / S7DCL / S7Res / SimaticML XML** | 23 | Ejemplos PLC, recetas LAD y plantillas XML/SD |
| **Python 3** | 7 | Controles de higiene CI (`Check-NoChinese.py`, `Check-DeadToolReferences.py`) y vigilante VCI |
| **PowerShell (5.1 / 7+)** | 6 | Compilación reproducible (`Build-Server.ps1`), validación y tareas programadas |
| **Batch / CMD** | 4 | Lanzadores bilingües universales (`tia.cmd`, `setup-mcp.bat`, `prewarm.bat`, `generate-project.bat`) |

---

## Inicio rápido

### Requisitos
- Windows 10/11 (x64) + **.NET Framework 4.8** + **.NET SDK 8.0+**
- **TIA Portal V19, V20 o V21** instalado **con el componente Openness**
- Usuario actual de Windows añadido al grupo local **`Siemens TIA Openness`** (cerrar sesión y volver a entrar)

### 1. Compilar desde código fuente (obligatorio)

```powershell
# Autodetecta cada TIA Portal instalado (V19/V20/V21) y compila cada uno en runtime\v<ver>\ (MIT puro):
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1

# O compila una versión concreta:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 19

# Opcional: incluir S7CommPlusDriver LGPL-3.0 (requiere DLLs OpenSSL 3.x x64 aportadas por el usuario):
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -IncludeS7CommPlus
```

Detalles y verificación SHA-256: [docs/es/build-from-source.md](docs/es/build-from-source.md).

### 2. Comprobar el entorno

```powershell
.\tia.cmd doctor --lang es        # Diagnóstico en español
.\tia.cmd doctor --fix --lang es  # Añade el usuario al grupo Siemens TIA Openness (UAC)
```

### 3. Registrar en tu cliente IA

Ejecuta el lanzador universal `setup-mcp.bat` (autocompila desde código fuente si falta, autodetecta V19/V20/V21 y configura Claude Desktop/Code, Cursor, VS Code, Codex, Gemini CLI, **Antigravity**, **DeepSeek Harness**, Windsurf y Cline; si tienes varias versiones instaladas usa `--all` para registrar `tia-portal-v19` / `tia-portal-v20` / `tia-portal-v21` sin conflicto), o usa la CLI:

```powershell
# Modo seguro de solo lectura (por defecto):
.\tia.cmd config --lang es

# Habilitar escritura en proyecto offline (PLC real sigue bloqueado):
.\tia.cmd config --allow-write --lang es

# Habilitar descarga/escritura en PLC real (SOLO BANCOS DE PRUEBA):
.\tia.cmd config --allow-write --allow-plc-download --lang es

# Imprimir bloque manual sin modificar archivos del cliente:
.\tia.cmd config --print --lang es
```

---

## Seguridad en dos niveles y auditoría

| Nivel | Opciones / Variables | Escritura proyecto offline | Descarga / Escritura PLC real |
| :--- | :--- | :---: | :---: |
| **Nivel 0 — Por defecto** | *(ninguna)* | Bloqueada | Bloqueada |
| **Bloqueo estricto** | `--read-only` / `TIA_MCP_READ_ONLY=1` | Bloqueada *(anula todo)* | Bloqueada *(anula todo)* |
| **Nivel 1 — Offline** | `--allow-write` / `TIA_MCP_ALLOW_WRITE=1` | Permitida | Bloqueada |
| **Nivel 2 — PLC real** | `--allow-plc-download` / `TIA_MCP_ALLOW_PLC_DOWNLOAD=1` | Requiere Nivel 1 | Permitida *(DownloadToPlc, GoOnline, WatchTable)* |

Toda llamada rechazada o de escritura se registra en `%LOCALAPPDATA%\TiaPortalMcp\audit.jsonl` (configurable con `--audit-log <ruta|off>`). Las claves sensibles (`password`, `token`, `apiKey`, `secret`, etc.) se ocultan automáticamente como `***`. Consulta [docs/es/safety-and-licensing.md](docs/es/safety-and-licensing.md).

## Licencias: MIT puro por defecto vs LGPL-3.0 opcional

- **Compilación por defecto (`-p:IncludeS7CommPlus=false`):** **100 % MIT** — sin dependencias LGPL-3.0 ni OpenSSL. Siguen disponibles `ReadPlcLiveValuesS7` y `ReadPlcLiveValuesOpcUa`.
- **Compilación opcional (`-p:IncludeS7CommPlus=true`):** enlaza `S7CommPlusDriver.dll` (**GNU LGPL-3.0**) como ensamblado separado y reemplazable para lectura simbólica de DB optimizados S7-1200/1500 (`ReadPlcSymbolsS7Plus`). Consulta [third-party/NOTICE.md](third-party/NOTICE.md).

<details>
<summary><b>Vía rápida CLI y comandos de verificación offline</b></summary>

```powershell
# Precalentar instancia headless (~1s por conexión posterior):
.\scripts\prewarm.bat

# Generar proyecto desde una plantilla existente:
.\tia.cmd gen templates\project-blueprints\scaffold_spec_motor.json --dry-run

# Suite de regresión offline (ejecutable de consola — usar `dotnet run`, NO `dotnet test`):
dotnet run --project tools/tiaportal-mcp/tests/TiaMcpServer.Tests/TiaMcpServer.Tests.csproj -c Release

# Validación estricta de paquete y coherencia de versiones:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Validate-Bundle.ps1 -Strict

# Ejecutar las 4 puertas locales en un solo comando (sin requerir Python):
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Run-LocalChecks.ps1

# Generar SBOM CycloneDX 1.5 que verifica compilación por defecto 100 % MIT:
python3 scripts/Generate-Sbom.py --out sbom-mit-default.cdx.json

# Comprobación de referencias muertas e higiene cero-chino/cero-binarios:
python3 scripts/Check-DeadToolReferences.py
python3 scripts/Check-NoChinese.py
```

</details>

---

## Mapa de documentación

| Ruta | Descripción |
| :--- | :--- |
| [README.md](README.md) | README en inglés |
| [docs/es/installation-and-usage.md](docs/es/installation-and-usage.md) | **Guía completa de instalación y uso (V19/V20/V21)** |
| [docs/es/build-from-source.md](docs/es/build-from-source.md) | Compilación desde fuente, SHA-256 y CI en runner propio |
| [docs/es/safety-and-licensing.md](docs/es/safety-and-licensing.md) | Seguridad en dos niveles, `audit.jsonl` y MIT vs LGPL-3.0 |
| [docs/es/CLI_quickstart.md](docs/es/CLI_quickstart.md) | Guía rápida de la CLI declarativa `tia` |
| [docs/es/overview-and-usage.md](docs/es/overview-and-usage.md) | Descripción general y guía de uso |
| [docs/es/online-live-read-guide.md](docs/es/online-live-read-guide.md) | Monitorización online de solo lectura (S7 / OPC UA / S7CommPlus opcional) |
| [docs/es/version-control-git.md](docs/es/version-control-git.md) | Flujo de trabajo Git + Version Control Interface (VCI) |
| [docs/es/hmi-unified-screen-spec-and-templates.md](docs/es/hmi-unified-screen-spec-and-templates.md) | Especificación y plantillas WinCC Unified |
| [docs/es/full-project-generation-runbook.md](docs/es/full-project-generation-runbook.md) | Runbook de generación completa de proyecto |
| [tools/tiaportal-mcp/skill/SKILL.md](tools/tiaportal-mcp/skill/SKILL.md) | Especificación principal de herramientas MCP |
| [manifest/tools-list.json](manifest/tools-list.json) | Lista estática de las 239 herramientas |
| [manual/es/quickstart.md](manual/es/quickstart.md) | Manual de inicio rápido |
| [manual/es/openness-limitations.md](manual/es/openness-limitations.md) | Limitaciones conocidas de Siemens Openness |
| [manual/es/error-model.md](manual/es/error-model.md) | Modelo de errores y recuperación |
| [manual/es/TIA_NL_INTENT_RECIPES.md](manual/es/TIA_NL_INTENT_RECIPES.md) | Recetas de intención en lenguaje natural |
| [third-party/NOTICE.md](third-party/NOTICE.md) | Licencias de terceros y aviso LGPL-3.0 (EN / ES) |
| [SECURITY.es.md](SECURITY.es.md) | Política de seguridad y advertencias operacionales |

---

<div align="center">
  <sub>
    Basado en el motor open-source <code>TIA_Portal_Openness_MCP</code> bajo licencia MIT (ver <a href="LICENSE">LICENSE</a>).<br />
    Siemens, TIA Portal, SIMATIC, STEP 7 y WinCC son marcas registradas de Siemens AG. Este proyecto es una herramienta independiente de código abierto sin afiliación ni autorización de Siemens AG.
  </sub>
</div>
