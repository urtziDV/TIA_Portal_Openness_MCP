# Especificación de Generación de Pantallas WinCC Unified

[English](../hmi-unified-screen-spec-and-templates.md) · **Español**

Esta especificación rige la generación de pantallas WinCC Unified, variables, acciones de botón y enlaces de dinamización. Las plantillas están en `templates/hmi/` como archivos `designJson` legibles, editables y aplicables directamente.

> **Alcance (leer primero)**: La automatización completa de pantallas, variables y conexiones **aplica únicamente a paneles WinCC Unified**. Los paneles Classic / Basic / Comfort (KTP Basic, TP/KTP Comfort) **no pueden** automatizarse por completo mediante Openness (`CommunicationConnections` no está expuesto). Si necesitas automatización de extremo a extremo, **elige un panel WinCC Unified** durante la configuración de hardware (p. ej., `MTP700 Unified Basic 6AV2 123-3GB32-0AW0`). Consulta `docs/hmi-connection-driver-matrix.md`.

Para el **enlace de variables HMI ↔ PLC** (direccionamiento simbólico frente a absoluto y resolución de etiquetas en rojo), consulta **`docs/hmi-plc-tag-binding-and-addressing.md`** (independiente del IDE, aplicable a todos los clientes MCP).

## Orden de Generación

```text
GetProjectTree
GetHmiProgramInfo
EnsureUnifiedHmiConnection
EnsureUnifiedHmiTagTable
EnsureUnifiedHmiTag
EnsureUnifiedHmiScreen
ApplyUnifiedHmiScreenDesignJson
BindUnifiedHmiTagDynamization
EnsureUnifiedHmiButtonAction
SaveProject
```

## Contrato `designJson`

- Claves de nivel superior: `screen`, `items`.
- Formato de color: `0xAARRGGBB`.
- Campos comunes por elemento: `type`, `name`, `left`, `top`, `width`, `height`.
- Controles comunes: `Rectangle`, `Text`, `Button`, `IOField`.
- **Las etiquetas de texto (títulos, etiquetas de campo, rótulos) deben usar `Text` (se mapea a `HmiText`).** `Rectangle` **no tiene propiedad `Text`**; escribir texto en un rectángulo **falla silenciosamente y deja la etiqueta en blanco**. Usa `Rectangle` solo para lámparas de estado, tarjetas o bloques de fondo. `Button` e `IOField` tienen su propio texto y no necesitan una capa `Text` extra.
- Los nombres de los controles deben ser únicos dentro de cada pantalla.
- `width`/`height` de `EnsureUnifiedHmiScreen` deben coincidir con las dimensiones de la plantilla.

## Archivos de Plantilla

| Archivo | Tamaño | Descripción |
|---|---:|---|
| `unified_overview_1280x800.json` | 1280 × 800 | Vista general, navegación, comandos, estado, área de proceso, resumen de eventos |
| `unified_basic_dashboard_1024x768.json` | 1024 × 768 | Panel de control (Dashboard) |
| `unified_control_strip_1024x768.json` | 1024 × 768 | Barra de control |
| `unified_parameter_page_1024x768.json` | 1024 × 768 | Página de parámetros |
| `unified_trend_page_1024x768.json` | 1024 × 768 | Página de tendencias |
| `unified_basic_tag_diagnostics_1024x768.json` | 1024 × 768 | Diagnóstico de variables |
| `unified_basic_event_log_1024x768.json` | 1024 × 768 | Registro de eventos |

## Acciones de Botón

Acciones de alto nivel verificadas:

| Acción | Evento | Descripción |
|---|---|---|
| `set-bit` | `Down` | Poner bit a 1 al pulsar |
| `reset-bit` | `Up` | Poner bit a 0 al soltar |
| `toggle-bit` | `Down` o `Up` | Invertir bit |

Comandos recomendados:

| Botón | Variable HMI |
|---|---|
| `Btn_Enable` / `Btn_Start` | `HMI_CmdEnable` |
| `Btn_Disable` / `Btn_Stop` | `HMI_CmdDisable` |
| `Btn_Reset` | `HMI_CmdReset` |
| `Btn_Apply` | `HMI_CmdApply` |

## Dinamización

| Control | Propiedad | Variable HMI |
|---|---|---|
| `Lamp_Active` / `Lamp_Run` | `BackColor` | `HMI_StatusActive` |
| `Lamp_Error` / `Lamp_Fault` | `BackColor` | `HMI_StatusError` |
| `IO_Setpoint` | `ProcessValue` | `HMI_ValueSetpoint` |
| `IO_Actual` | `ProcessValue` | `HMI_ValueActual` |
| `IO_Output` | `ProcessValue` | `HMI_ValueOutput` |
| `IO_OutputMin` | `ProcessValue` | `HMI_OutputMin` |
| `IO_OutputMax` | `ProcessValue` | `HMI_OutputMax` |
| `IO_CounterPreset` | `ProcessValue` | `HMI_CounterPreset` |

## Directrices Visuales

- Usa una barra de cabecera oscura con texto de título blanco.
- Usa un fondo principal gris claro con tarjetas blancas.
- Usa bordes gris claro en las tarjetas; evita grandes bloques de color muy saturados.
- Mantén alturas de botón >= 42 px (recomendado >= 48 px para acciones principales).
- Usa rellenos suaves en verde, rojo y amarillo para lámparas de estado con texto oscuro.

## Criterios de Aceptación

- `ApplyUnifiedHmiScreenDesignJson` no tiene fallos sin explicar.
- Los controles se leen de vuelta como presentes.
- La tabla de variables HMI existe y las variables se leen correctamente.
- Las acciones de botón superan `SyntaxCheck` (cuando está habilitado).
- Los enlaces de dinamización se leen de vuelta o devuelven estado explícito de éxito.
