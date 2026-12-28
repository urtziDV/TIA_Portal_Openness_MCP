# Runbook de Generación Completa de Proyecto

[English](../full-project-generation-runbook.md) · **Español**

Este runbook describe el flujo completo para generar un proyecto PLC + WinCC Unified desde un proyecto vacío. Todos los archivos referenciados están incluidos en este repositorio/paquete.

## 0. Autocomprobación del Paquete (recomendado primero)

Ejecútalo desde el directorio raíz (no requiere TIA Portal):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Validate-Bundle.ps1
```

Conéctate a MCP cuando esta comprobación pase; `-Strict` es opcional.

## Archivos de Entrada

| Archivo | Propósito |
|---|---|
| `tools/tiaportal-mcp/skill/SKILL.md` | Reglas de invocación de herramientas |
| `templates/project-blueprints/full_plc_hmi_project.json` | Blueprint del proyecto |
| `templates/plc/README.md` | Índice de plantillas PLC |
| `templates/hmi/README.md` | Índice de plantillas HMI |
| `docs/basic-plc-template-library.md` | Guía de instrucciones PLC |
| `docs/es/hmi-unified-screen-spec-and-templates.md` | Especificación de pantallas HMI |
| `docs/hmi-plc-tag-binding-and-addressing.md` | Direccionamiento simbólico/absoluto HMI↔PLC y resolución de etiquetas en rojo |
| `docs/mcp-ide-and-tool-visibility.md` | Independencia del IDE y fuente autoritativa de la lista de herramientas |
| `docs/optional-reference-materials.md` | Trabajo con una carpeta externa `reference` |
| `docs/plc-network-patterns-expanded.md` | Patrones ampliados de redes e instrucciones PLC |

## 1. Comprobación del Entorno

```text
Bootstrap
Connect
GetState
```

Comprueba que:

- TIA Portal es accesible.
- El usuario tiene permisos de Openness.
- PublicAPI coincide con la versión de TIA instalada.
- La sesión actual no tiene errores sin gestionar.

## 2. Crear Proyecto y Hardware

```text
CreateProject
AddDeviceWithFallback
AddHardwareCatalogDeviceWithProbe
ConnectDeviceNodesToProfinetSubnet
GetProjectTree
ValidateAutomationContext
```

Requisitos:

- Las instancias de CPU y HMI se han creado correctamente.
- La conexión PROFINET tiene evidencia de lectura (`readback`).
- La ruta de software PLC, la ruta de software HMI y el nombre del PLC proceden de `GetProjectTree`.

## 3. Generar PLC

Orden de importación:

```text
tagtable
udt
globaldb
fc
fb
ladRecipe
externalSclExample
compile
```

Orígenes de plantillas:

```text
templates/plc/plcbuild-json/*.json
templates/plc/lad-recipes/lad_call_recipes.json
templates/plc/scl-examples/FC_InstructionGallery.scl
```

Reglas de ejecución:

1. Ejecuta primero `PlcBuildAndImport(dryRun=true)` para cada plantilla `plcbuild-json`.
2. Solo ejecuta `dryRun=false` cuando el dry-run tenga éxito.
3. Ejecuta `CompileAndDiagnosePlc` tras las importaciones reales.
4. Avanza a la generación HMI solo cuando los errores de compilación lleguen a 0.

## 4. Generar HMI

Pantallas:

```text
Overview
Dashboard
ControlStrip
Parameters
Trend
TagDiagnostics
Events
```

Orden de ejecución:

```text
GetHmiProgramInfo
EnsureUnifiedHmiConnection
EnsureUnifiedHmiTagTable
EnsureUnifiedHmiTag
EnsureUnifiedHmiScreen
ApplyUnifiedHmiScreenDesignJson
BindUnifiedHmiTagDynamization
EnsureUnifiedHmiButtonAction
```

Requisitos:

- La conexión HMI debe usar el nodo de software PLC real devuelto por `GetProjectTree`, no un nombre visible escrito a mano; la herramienta deduce el controlador S7-1200/1500/300/400 desde el `TypeIdentifier` del dispositivo PLC y escribe `Partner`, `Station` y `Node`.
- Pasa tanto `plcTag` como `address` desde `tags[]` del blueprint: `plcTag` documenta el símbolo para diagnósticos de lectura y `address` enlaza con la dirección absoluta de acceso estándar en `DB_HMI_Interface` (p. ej., `%DB200.DBX0.0`).
- `DB_HMI_Interface` debe importarse y compilarse primero con `MemoryLayout=Standard` y `dbNumber=200`; de lo contrario las variables HMI no pueden enlazarse de forma fiable con los datos del PLC.
- Las dimensiones de las pantallas coinciden con la plantilla.
- Las acciones de botón usan `Down` / `Up`.
- Aplica los enlaces de dinamización después de crear los controles.

## 5. Criterios de Aceptación

Debe verificarse:

- `GetProjectTree` lee de vuelta tanto PLC como HMI.
- El recuento de errores de compilación del PLC es 0.
- Las pantallas HMI se han creado correctamente.
- La lectura de la conexión HMI muestra un `CommunicationDriver` que coincide con la familia PLC real, y al menos uno de `Partner`/`Station`/`Node` refleja un valor explicable de interfaz PLC/PN.
- La lectura de las variables HMI muestra `Connection=HMI_Connection_1`, y `Address` o `LogicalAddress` equivale a la dirección `%DB200...` del blueprint.
- `ApplyUnifiedHmiScreenDesignJson` no tiene fallos sin explicar.
- Las acciones de botón superan `SyntaxCheck` (cuando está habilitado).
- Los enlaces de dinamización informan éxito o se leen correctamente.
- `SaveProject` tiene éxito.

## 6. Gestión de Fallos

| Síntoma | Acción |
|---|---|
| No se encuentra la ruta de software | Vuelve a ejecutar `GetProjectTree`; no adivines rutas |
| Falló la importación del PLC | Inspecciona la salida del dry-run, el XML generado y el tipo de importación |
| No se encuentra el control HMI | Aplica la plantilla de pantalla antes de enlazar acciones y dinamizaciones |
| La variable HMI aparece en rojo | Comprueba la conexión, el símbolo PLC, el miembro del DB y el estado de compilación |
| Errores de compilación | Exporta diagnósticos, corrige la plantilla PLC o el orden de importación |
