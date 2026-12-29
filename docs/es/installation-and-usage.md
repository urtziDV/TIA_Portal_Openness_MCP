# Guía de Instalación y Uso (v2.8.3)

[English](../installation-and-usage.md) · **Español**

Guía paso a paso para auditar, compilar desde código fuente, configurar y utilizar con seguridad **TIA Portal Openness MCP Server** en Windows con **TIA Portal V19, V20 o V21**.

---

## 1. Requisitos previos

| Requisito | Notas |
| :--- | :--- |
| **Windows 10 / 11 (x64)** | Obligatorio para Siemens TIA Portal Openness |
| **.NET Framework 4.8** | Incluido en Windows 10 1903+ y Windows 11 |
| **.NET SDK 8.0 o superior** | Necesario para compilar desde fuente y ejecutar tests offline (`dotnet --version`) |
| **Siemens TIA Portal V19, V20 o V21** | Debe tener instalado el componente **Openness** |
| **Grupo local `Siemens TIA Openness`** | Tu usuario debe pertenecer a este grupo (**cerrar sesión y volver a entrar** tras añadirlo) |

---

## 2. Clonar el repositorio

No se distribuyen ejecutables precompilados en Git. Clona siempre el código fuente para auditarlo y compilarlo tú mismo:

```powershell
git clone https://github.com/urtziDV/TIA_Portal_Openness_MCP.git
cd TIA_Portal_Openness_MCP
```

---

## 3. Compilar desde código fuente (Reproducible, 100 % MIT por defecto)

Ejecuta `scripts\Build-Server.ps1` indicando tu versión principal de TIA Portal:

```powershell
# TIA Portal V21 (por defecto, MIT puro):
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21 -Lang es

# Autodetectar todas las versiones instaladas (V19/V20/V21) y compilar cada una en runtime\v<ver>\:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -Lang es

# O compilar una versión concreta:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21 -Lang es
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 20 -Lang es
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 19 -Lang es
```

> **Consejo (ruta de instalación personalizada):** añade `-TiaPortalLocation "D:\Siemens\Portal V21"`.
> **Consejo (`NuGet.Config` vacío):** `Build-Server.ps1` utiliza automáticamente `https://api.nuget.org/v3/index.json` si el equipo no tiene orígenes NuGet configurados.

La compilación se guarda en `runtime\v<versión>\` junto con el archivo `SHA256SUMS.txt`.

### Verificar checksums SHA-256

```powershell
Get-Content .\runtime\v21\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '\s+', 2
    $actual = (Get-FileHash -Algorithm SHA256 -Path (Join-Path .\runtime\v21 $name)).Hash.ToLower()
    if ($actual -ne $hash.ToLower()) { throw "HASH NO COINCIDE: $name" }
    Write-Host "[ OK ] $name"
}
```

### Módulo opcional LGPL-3.0 (`S7CommPlusDriver`)

Por defecto se compila con `IncludeS7CommPlus=false` (**100 % MIT**, sin LGPL-3.0 ni DLLs de OpenSSL).
Si necesitas lectura simbólica de DB optimizados en S7-1200/1500 (`ReadPlcSymbolsS7Plus`):

1. Coloca binarios verificados de OpenSSL 3.x x64 (`libcrypto-3-x64.dll`, `libssl-3-x64.dll`, Apache-2.0) en `tools\tiaportal-mcp\vendor\S7CommPlusDriver\src\S7CommPlusDriver\OpenSSL-dll-x64\`.
2. Recompila con `-IncludeS7CommPlus`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21 -IncludeS7CommPlus -Lang es
```

Consulta [../../third-party/NOTICE.md](../../third-party/NOTICE.md) y [safety-and-licensing.md](safety-and-licensing.md).

---

## 4. Verificar entorno y grupo `Siemens TIA Openness`

Usa el lanzador universal **`tia.cmd`** — elige automáticamente el motor compilado según `--tia-major-version 19|20|21`, la variable `TIA_MAJOR_VERSION`, la extensión `.ap19`/`.ap20`/`.ap21` del proyecto o la versión compilada más alta (`V21` -> `V20` -> `V19`):

```powershell
# Diagnóstico de solo lectura (autodetección):
.\tia.cmd doctor --lang es

# Elegir versión concreta si tienes varias instaladas:
.\tia.cmd doctor --tia-major-version 19 --lang es

# Añadir automáticamente tu usuario al grupo 'Siemens TIA Openness' (solicita UAC):
.\tia.cmd doctor --fix --lang es
```

> **Importante:** Tras añadir tu usuario a `Siemens TIA Openness`, **cierra sesión en Windows y vuelve a iniciarla** (o reinicia). Los cambios de grupo no se aplican en la sesión abierta.

---

## 5. Registrar el servidor MCP en tu cliente IA

Clientes configurados automáticamente: **Claude Desktop, Claude Code, Cursor, VS Code, Codex, Gemini CLI, Antigravity, DeepSeek Harness, Windsurf y Cline**.

**Opción A — Configurador visual (sin comandos):** Haz doble clic en **`setup-mcp.bat`** en la raíz del repositorio para abrir la interfaz gráfica nativa de Windows (`scripts\Setup-McpGui.ps1`). Desde ahí puedes compilar el motor, comprobar/añadir el grupo `Siemens TIA Openness`, elegir permisos de seguridad (Nivel 0 / Nivel 1 / Nivel 2), perfil (`lite`/`full`), idioma, auditoría y marcar en qué clientes IA registrarlo (además del botón **Copiar JSON / YAML** para cualquier otro cliente).

<p align="center">
  <img src="../assets/demo-wizard-setup.gif" alt="Demo del asistente visual en 4 pasos" width="88%" />
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="../assets/wizard-step2-permissions.png" alt="Paso 2: Permisos IA" width="100%" /><br /><sub><b>Paso 2 — Permisos de seguridad</b></sub></td>
    <td width="50%" align="center"><img src="../assets/wizard-step3-apps.png" alt="Paso 3: Aplicaciones compatibles" width="100%" /><br /><sub><b>Paso 3 — 10 aplicaciones IA compatibles</b></sub></td>
  </tr>
</table>

**Opción B — CLI / Automatización:** Pasa flags a `setup-mcp.bat` (p. ej. `--auto-build`, `--all`, `--print`, `--cli`) o ejecuta `tia.cmd config` directamente:

```powershell
# Multi-versión sin conflicto (crea tia-portal-v19, tia-portal-v20, ...):
.\setup-mcp.bat --all --lang es

# Modo seguro de solo lectura (POR DEFECTO — recomendado para inspeccionar proyectos):
.\tia.cmd config --lang es

# Activar Nivel 1 — escritura en proyecto offline (PLC real sigue bloqueado):
.\tia.cmd config --allow-write --lang es

# Activar Nivel 2 — descarga/escritura en PLC real (SOLO BANCOS DE PRUEBA):
.\tia.cmd config --allow-write --allow-plc-download --lang es

# Imprimir bloque JSON / TOML sin modificar ningún archivo de cliente:
.\tia.cmd config --print --lang es

# Configurar un único cliente:
.\tia.cmd config --host cursor --lang es
```

Los archivos existentes se respaldan como `*.bak` y se conservan tus demás servidores MCP. **Reinicia tu cliente IA** al terminar.

### ¿Qué hacer justo después de ejecutar `setup-mcp.bat`?

> **Importante — NO hace falta abrir `tia.cmd` ni `TiaMcpServer.exe` a mano.**
> Si haces doble clic en `tia.cmd` (o lo ejecutas sin subcomandos) y ves una ventana negra esperando con `transport reading messages...`, **ciérrala con `Ctrl+C`**. Un servidor MCP (`stdio`) **lo arranca automáticamente tu cliente de IA en segundo plano** cuando hablas con él.

1. **Cierra la ventana de `tia.cmd`** si la dejaste abierta.
2. **Reinicia tu cliente IA** (Cursor, Claude Desktop, Claude Code, VS Code, Windsurf, Cline, Codex…) para que cargue la configuración escrita por `setup-mcp.bat`.
   - Si tu cliente no se detectó automáticamente, ejecuta:
     ```powershell
     .\setup-mcp.bat --print --lang es
     ```
     y pega el bloque JSON/TOML en la configuración de servidores MCP de tu cliente.
3. *(Opcional, recomendado para la primera prueba)* **Abre un proyecto en TIA Portal** (V19, V20 o V21) como haces normalmente.
4. **Abre un chat en tu cliente IA y escríbele en español**, por ejemplo:
   > *"Ejecuta `Bootstrap`, conéctate a TIA Portal, adjúntate al proyecto abierto y muéstrame el árbol de dispositivos y los bloques del PLC."*
   - La primera conexión tarda **~10–25 segundos** mientras enlaza con Openness.
   - Si aparece el diálogo de seguridad de **TIA Portal Openness**, pulsa **Sí** o **Sí a todo**.
5. **Cuando quieras permitir cambios en el proyecto offline:** por defecto `setup-mcp.bat` registra el servidor en **modo seguro de solo lectura**. Para habilitar escritura offline (manteniendo bloqueada la descarga a un PLC real), ejecuta una vez:
   ```powershell
   .\setup-mcp.bat --allow-write --lang es
   ```
   y vuelve a reiniciar el cliente IA.

#### ¿Para qué sirve entonces `tia.cmd`?

Solo para **comandos directos desde terminal** (siempre con un subcomando detrás, sin cliente IA):

```powershell
.\tia.cmd doctor --lang es                                  # Diagnóstico del entorno
.\tia.cmd describe "C:\ruta\proyecto.ap19" --plc PLC_1      # Ver bloques y árbol del proyecto
.\tia.cmd compile  "C:\ruta\proyecto.ap19" --plc PLC_1      # Compilar desde consola
.\tia.cmd gen mi_proyecto.yaml                              # Generar proyecto desde YAML/JSON
.\tia.cmd patch cambios.yaml                                # Parchear un proyecto existente
.\tia.cmd schema --lang es                                  # Ver referencia de campos YAML/JSON
```

### Resumen de niveles de seguridad

| Modo | Opciones / Variables | Cambios proyecto offline | Descarga / Escritura PLC real |
| :--- | :--- | :---: | :---: |
| **Nivel 0 — Por defecto** | *(ninguna)* | Bloqueada | Bloqueada |
| **Bloqueo estricto** | `--read-only` / `TIA_MCP_READ_ONLY=1` | Bloqueada *(anula todo)* | Bloqueada *(anula todo)* |
| **Nivel 1 — Offline** | `--allow-write` / `TIA_MCP_ALLOW_WRITE=1` | Permitida | Bloqueada |
| **Nivel 2 — PLC real** | `--allow-plc-download` / `TIA_MCP_ALLOW_PLC_DOWNLOAD=1` | Requiere Nivel 1 | Permitida |

---

## 6. Ejemplos prácticos de uso

### A. Prompts en lenguaje natural desde tu cliente IA

1. **Primera sesión (recomendado empezar así):**
   > *"Ejecuta Bootstrap, conéctate a TIA Portal, adjunta al proyecto abierto (o ábrelo) y muéstrame el árbol del proyecto."*
2. **Búsqueda bilingüe de herramientas (`FindTools`):**
   - `FindTools("tabla de observación")` o `FindTools("watch table")`
   - `FindTools("referencias cruzadas")` o `FindTools("cross reference")`
   - `FindTools("leer DB optimizado")` o `FindTools("read optimized DB")`
   - `FindTools("evento de botón")` o `FindTools("button event")`
3. **Compilar y diagnosticar:**
   > *"Compila PLC_1 y resúmeme cada error y advertencia."*
4. **Llamar a herramientas fuera del perfil `lite`:**
   El perfil `lite` por defecto expone las herramientas principales junto con `FindTools` y `CallTool` para respetar límites como Copilot (128) o Windsurf (100). Pasa `--full` solo si tu cliente soporta las 239 herramientas.

### B. CLI declarativa (`tia`) — sin cliente IA

```powershell
# Opcional: mantener abierta una instancia headless (~1s por conexión posterior):
.\scripts\prewarm.bat

# Inspeccionar el árbol del proyecto y los bloques PLC:
.\tia.cmd describe "C:\Proyectos\MiLinea\MiLinea.ap21" --plc PLC_1 --lang es

# Compilar PLC (código de salida 0 = limpio, 1 = errores o ilegible):
.\tia.cmd compile "C:\Proyectos\MiLinea\MiLinea.ap21" --plc PLC_1 --lang es

# Validar en seco (dry-run) un blueprint de proyecto:
.\tia.cmd gen templates\project-blueprints\scaffold_spec_motor.json --dry-run

# Ver el esquema de campos YAML/JSON:
.\tia.cmd schema --lang es
```

### C. Consultar el registro de auditoría (`audit.jsonl`)

Toda llamada rechazada o de escritura queda registrada ocultando contraseñas, tokens y claves API (`***`):

```powershell
Get-Content "$env:LOCALAPPDATA\TiaPortalMcp\audit.jsonl" -Tail 20
```

Puedes cambiar la ruta con `--audit-log "C:\Logs\tia-audit.jsonl"` o desactivarlo con `--audit-log off`.

### D. Control de versiones con Git (VCI — V20 / V21)

En TIA Portal V20/V21 puedes mapear el proyecto a un workspace VCI y usar `tools/vci-watch/` para exportar automáticamente tras compilar. Consulta [version-control-git.md](version-control-git.md). *(En V19 las 5 herramientas VCI avisan que requieren V20/V21; usa exportación XML.)*

### E. Verificación local del repositorio (sin Python)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Run-LocalChecks.ps1
```

Ejecuta higiene (cero chino/promo/binarios), referencias muertas, `Validate-Bundle.ps1 -Strict` y los 801 tests unitarios offline.

---

## 7. Solución de problemas habituales

| Síntoma | Causa | Solución |
| :--- | :--- | :--- |
| `Grupo de usuarios Openness: FAIL` | El usuario no está en `Siemens TIA Openness` o no cerró sesión | Ejecuta `tia.cmd doctor --fix --lang es` y **cierra/abre sesión** |
| `Attach no respondió en 30s` | TIA Portal muestra un diálogo modal de confirmación Openness | Ve a la ventana de TIA Portal, pulsa **Sí / Sí a todo** y reintenta `Connect` |
| `NU1100` al ejecutar `dotnet build` | `NuGet.Config` sin orígenes activos | Usa `scripts\Build-Server.ps1` (añade `nuget.org`) o pasa `-NuGetSource` |
| Aviso `MOTW` / DLL bloqueada | La carpeta proviene de un ZIP descargado | Ejecuta `Get-ChildItem -Recurse . \| Unblock-File` en PowerShell |
| `ExportAsDocuments` falla en V19 | El formato S7DCL se introdujo en TIA V20 | Usa exportación/importación XML (`ExportBlock` / `ImportBlock`) en V19 |
| `ReadPlcSymbolsS7Plus` desactivada | Build por defecto 100 % MIT sin LGPL-3.0 | Usa `ReadPlcLiveValuesS7` / `ReadPlcLiveValuesOpcUa`, o recompila con `-IncludeS7CommPlus` |
| `MODO SOLO LECTURA` / `BLOQUEO DE SEGURIDAD PLC` | La política segura por defecto bloqueó la operación | Pasa `--allow-write` (offline) o `--allow-plc-download` (solo PLC de pruebas) |
