# Inicio Rápido — Manual de Usuario TIA Portal MCP (v2.8.3)

[English](../quickstart.md) · **Español**

Este manual resume cómo compilar, registrar y empezar a usar **TIA Portal Openness MCP** con **TIA Portal V19, V20 o V21** usando los lanzadores universales `setup-mcp.bat` y `tia.cmd`. Para la guía completa paso a paso, consulta [`docs/es/installation-and-usage.md`](../../docs/es/installation-and-usage.md).

---

## 1. Requisitos Previos

- **Windows 10/11 (x64)**, **.NET Framework 4.8** y **.NET SDK 8.0+**
- **TIA Portal V19, V20 o V21** instalado **con el componente Openness**
- Usuario actual de Windows dentro del grupo local **`Siemens TIA Openness`**:
  `whoami /groups | findstr Openness` *(tras añadirte, cierra sesión en Windows y vuelve a entrar)*
- Aprobar el diálogo de seguridad de **Openness** en TIA Portal la primera vez que se conecte

---

## 2. Compilar y Verificar (desde código fuente)

Este repositorio **no distribuye binarios precompilados**. Compila localmente con autodetección (compila cada versión instalada V19/V20/V21 en su propia carpeta `runtime\v<ver>\` con `SHA256SUMS.txt`, 100 % MIT por defecto):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1
.\tia.cmd doctor --lang es
```

Para añadir tu usuario al grupo `Siemens TIA Openness` automáticamente (solicita UAC):

```powershell
.\tia.cmd doctor --fix --lang es
```

---

## 3. Registrar en tu Cliente IA — **stdio recomendado**

Haz doble clic en **`setup-mcp.bat`** en la raíz del repositorio para abrir el **configurador visual bilingüe** (sin escribir comandos): elige versiones de TIA (única o en paralelo), permisos de seguridad (solo lectura / escritura offline / PLC real), perfil (`lite`/`full`), auditoría y qué clientes IA configurar de los 10 soportados. También puedes pasar flags CLI (`--all`, `--auto-build`, `--allow-write`, `--print`, `--cli`) desde consola:

<p align="center">
  <img src="../../docs/assets/demo-wizard-setup.gif" alt="Demo del asistente visual en 4 pasos" width="88%" />
</p>

- Si tienes **1 versión compilada**, la registra automáticamente como `tia-portal`.
- Si tienes **2 o más versiones compiladas**, te permite registrar **todas en paralelo sin conflicto** (`tia-portal-v19`, `tia-portal-v20`, `tia-portal-v21`) o ejecutar directamente `.\setup-mcp.bat --all --lang es`.
- Por defecto registra el servidor en **modo seguro de solo lectura**.

---

## 4. Después de ejecutar `setup-mcp.bat`: ¿qué hay que hacer?

> **Importante — NO hace falta abrir `tia.cmd` ni `TiaMcpServer.exe` a mano.**
> Si haces doble clic en `tia.cmd` (o lo ejecutas sin argumentos) y ves una ventana negra parada en `transport reading messages...`, **ciérrala con `Ctrl+C`**. El servidor MCP (`stdio`) **lo arranca automáticamente tu cliente de IA en segundo plano** cada vez que hablas con él.

1. **Cierra** la ventana de `tia.cmd` si la dejaste abierta.
2. **Reinicia tu cliente de IA** (Cursor, Claude Desktop, Claude Code, VS Code, Windsurf, Cline, Codex…) para que cargue la configuración escrita por `setup-mcp.bat`.
   - Si tu cliente no salió en la lista de autodetección, ejecuta:
     ```powershell
     .\setup-mcp.bat --print --lang es
     ```
     y pega el bloque JSON/TOML en la configuración de servidores MCP de tu cliente.
3. *(Opcional, recomendado para la primera prueba)* **Abre tu proyecto en TIA Portal** (V19, V20 o V21) como haces normalmente.
4. **Abre un chat en tu cliente IA y escríbele en español**, por ejemplo:
   > *"Ejecuta `Bootstrap`, conéctate a TIA Portal, adjúntate al proyecto abierto y muéstrame el árbol de dispositivos y los bloques del PLC."*
   - La primera conexión tarda unos **10–25 segundos** mientras enlaza con Openness.
   - Si aparece el diálogo de acceso de **TIA Portal Openness**, pulsa **Sí** o **Sí a todo**.
5. **Cuando quieras permitir cambios en el proyecto offline:** vuelve a ejecutar:
   ```powershell
   .\setup-mcp.bat --allow-write --lang es
   ```
   y reinicia tu cliente IA *(la descarga a un PLC real sigue bloqueada salvo que añadas explícitamente `--allow-plc-download`)*.

### ¿Para qué sirve entonces `tia.cmd`?

Solo para **comandos directos desde terminal** (siempre con un subcomando detrás, sin necesidad de cliente IA):

```powershell
.\tia.cmd doctor --lang es                                  # Diagnóstico del entorno
.\tia.cmd describe "C:\ruta\proyecto.ap19" --plc PLC_1      # Ver bloques y árbol del proyecto
.\tia.cmd compile  "C:\ruta\proyecto.ap19" --plc PLC_1      # Compilar desde consola
.\tia.cmd gen mi_proyecto.yaml                              # Generar proyecto desde YAML/JSON
.\tia.cmd patch cambios.yaml                                # Parchear un proyecto existente
.\tia.cmd schema --lang es                                  # Ver referencia de campos YAML/JSON
```

**Documentos estáticos incluidos en este repositorio:**

- `manifest/tools-list.json` — nombres / capas de herramientas
- `docs/tool-capability-matrix.md` — matriz de capacidades

Cuando el servidor está en ejecución, **`tools/list`** (o el selector de herramientas de tu cliente) es la lista en tiempo de ejecución **autoritativa** — los recuentos pueden variar según perfil (`lite` vs `--full`).

---

## 5. Transporte HTTP (avanzado)

```powershell
.\runtime\v19\TiaMcpServer.exe --transport http --http-prefix http://127.0.0.1:8765/ --http-api-key <secret>
```

- **`GET /mcp/health`** — solo comprobación de vida (liveness)
- **`POST /mcp`** — **sesión MCP JSON-RPC completa** (no un simple `tools/call` aislado). Los scripts personalizados deben implementar el protocolo MCP (initialize, sesión/SSE según corresponda). Consulta **`tools/tiaportal-mcp/skill/SKILL.md`** §2.

---

## 6. Primeras comprobaciones dentro de la sesión TIA

Pide a tu asistente que ejecute:

1. `RunCapabilitySelfTest` — prueba rápida de entorno
2. Con un proyecto abierto: `Connect` → `AttachToOpenProject` o crear con `CreateProject` → `GetProjectTree`
3. Ejemplo de inspección: *"Explícame qué hace el bloque `Main` o `FB_Motor`."* / *"Compila `PLC_1` y dime si hay errores o avisos."*

---

## 7. Qué no puede hacer Openness

Lectura/escritura de RUN/STOP de la CPU, búfer de diagnóstico y borrado selectivo de forzados como operaciones discretas en tiempo de ejecución — consulta **`openness-limitations.md`**. Prefiere **OPC UA** para datos en tiempo de ejecución.

---

## 8. Resolución de problemas

| Síntoma | Solución |
|---|---|
| Ventana negra parada en `transport reading messages...` | Es normal si abriste `tia.cmd` sin subcomando: ciérrala con `Ctrl+C` y deja que tu cliente IA lo arranque solo |
| `TIA Portal not running` | Inicia TIA primero (o deja que Openness lo lance en modo headless) |
| Árbol vacío | Abre un proyecto o usa `CreateProject` / `AttachToOpenProject` |
| Openness denegado | Grupo `Siemens TIA Openness` + cerrar/abrir sesión + diálogo de autorización en TIA |
| Herramienta bloqueada por solo lectura | Vuelve a ejecutar `.\setup-mcp.bat --allow-write --lang es` y reinicia tu cliente IA |
| MCP HTTP se queda colgado | No hagas POST sueltos; usa un cliente stdio o un cliente MCP completo |

Más información: **`error-model.md`**. Recetas en lenguaje natural: **`TIA_NL_INTENT_RECIPES.md`**.
