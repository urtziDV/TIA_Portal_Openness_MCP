# Inicio Rápido — TIA Portal MCP (Edición Paquete)

[English](../quickstart.md) · **Español**

Este documento coincide con el **`README.es.md`** raíz (y **`README.md`** en inglés): los paquetes precompilados incluyen **`TiaMcpServer.exe`**, por lo que normalmente **no** necesitas ejecutar `dotnet build` salvo que desarrolles o modifiques el servidor desde el código fuente.

---

## 1. Requisitos Previos

- **Windows**, **.NET Framework 4.8**
- **TIA Portal** (**V21** recomendado; otras versiones principales dependen de ensamblados PublicAPI coincidentes)
- El usuario pertenece al grupo de Windows **`Siemens TIA Openness`**: `whoami /groups | findstr Openness`
- Variable de entorno **`TiaPortalLocation`** apuntando a la raíz de instalación de Portal, p. ej.:
  `D:\app\TIA21\Portal V21` o `C:\Program Files\Siemens\Automation\Portal V21`
- Aprobar el diálogo de acceso de **Openness** en TIA Portal en la primera conexión

---

## 2. Verificación del paquete (offline)

Desde la raíz del repositorio / paquete (carpeta que contiene `README.md`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Validate-Bundle.ps1
```

---

## 3. Conectar MCP — **stdio recomendado**

Copia `cursor-mcp.example.json` a la configuración de tu cliente. Establece `command` a la **ruta absoluta** de:

`tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe` (o `runtime\v21\TiaMcpServer.exe` en un clon de git)

Reinicia el cliente. Primeras llamadas de automatización: **`Bootstrap`** → **`Connect`** → **`GetProjectTree`**.

**Documentos estáticos incluidos en este paquete:**

- `manifest/tools-list.json` — nombres / capas de herramientas
- `docs/tool-capability-matrix.md` — matriz de capacidades

Cuando el servidor está en ejecución, **`tools/list`** (o el selector de herramientas de tu cliente) es la lista en tiempo de ejecución **autoritativa** — los recuentos pueden variar ligeramente entre compilaciones.

---

## 4. Transporte HTTP (avanzado)

```powershell
TiaMcpServer.exe --transport http --http-prefix http://127.0.0.1:8765/ --http-api-key <secret>
```

- **`GET /mcp/health`** — solo comprobación de vida (liveness)
- **`POST /mcp`** — **sesión MCP JSON-RPC completa** (no un simple `tools/call` aislado). Los scripts personalizados deben implementar el protocolo MCP (initialize, sesión/SSE según corresponda). Consulta **`tools/tiaportal-mcp/skill/SKILL.md`** §2.

---

## 5. Primeras comprobaciones dentro de la sesión TIA

Pide a tu asistente que ejecute:

1. `RunCapabilitySelfTest` — prueba rápida de entorno
2. Con un proyecto abierto: `Connect` → `AttachToOpenProject` o crear con `CreateProject` → `GetProjectTree`

---

## 6. Qué no puede hacer Openness

Lectura/escritura de RUN/STOP de la CPU, búfer de diagnóstico y borrado selectivo de forzados como operaciones discretas en tiempo de ejecución — consulta **`openness-limitations.md`**. Prefiere **OPC UA** para datos en tiempo de ejecución.

---

## 7. Resolución de problemas

| Síntoma | Solución |
|---|---|
| `TIA Portal not running` | Inicia TIA primero |
| Árbol vacío | Abre un proyecto o usa `CreateProject` / `AttachToOpenProject` |
| Openness denegado | Grupo de Windows + diálogo de autorización en TIA |
| MCP HTTP se queda colgado | No hagas POST sueltos; usa un cliente stdio o un cliente MCP completo |

Más información: **`error-model.md`**. Recetas en lenguaje natural: **`TIA_NL_INTENT_RECIPES.md`**.
