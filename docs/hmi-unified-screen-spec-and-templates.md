# WinCC Unified Screen Generation Spec

This specification governs WinCC Unified screen generation, tags, button actions, and dynamization bindings. Templates live in `templates/hmi/` as readable, editable, directly applicable `designJson` files.

> **Scope (read first)**: Full automation of screens, tags, and connections **applies only to WinCC Unified panels**. Classic / Basic / Comfort panels (KTP Basic, TP/KTP Comfort) **cannot** be fully automated via Openness (`CommunicationConnections` is not exposed). If end-to-end automation is needed, **choose a WinCC Unified panel** during hardware configuration (e.g., `MTP700 Unified Basic 6AV2 123-3GB32-0AW0`). See `docs/hmi-connection-driver-matrix.md`.

For **HMI ↔ PLC tag binding** (symbolic vs. absolute addressing and red-tag troubleshooting), see **`docs/hmi-plc-tag-binding-and-addressing.md`** (IDE-independent, applies to all MCP clients).

## Generation Order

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

## `designJson` Contract

- Top-level keys: `screen`, `items`.
- Color format: `0xAARRGGBB`.
- Common item fields: `type`, `name`, `left`, `top`, `width`, `height`.
- Common controls: `Rectangle`, `Text`, `Button`, `IOField`.
- **Text labels (titles, field labels, captions) must use `Text` (maps to `HmiText`).** `Rectangle` has **no `Text` property**; writing text to a rectangle **fails silently and leaves the label blank**. Use `Rectangle` only for status lamps, cards, or background blocks. `Button` and `IOField` carry their own text and do not need an extra `Text` overlay.
- Control names must be unique per screen.
- `EnsureUnifiedHmiScreen` `width`/`height` must match the template dimensions.

## Template Files

| File | Size | Description |
|---|---:|---|
| `unified_overview_1280x800.json` | 1280 × 800 | Overview, navigation, commands, status, process area, event summary |
| `unified_basic_dashboard_1024x768.json` | 1024 × 768 | Dashboard |
| `unified_control_strip_1024x768.json` | 1024 × 768 | Control strip |
| `unified_parameter_page_1024x768.json` | 1024 × 768 | Parameter page |
| `unified_trend_page_1024x768.json` | 1024 × 768 | Trend page |
| `unified_basic_tag_diagnostics_1024x768.json` | 1024 × 768 | Tag diagnostics |
| `unified_basic_event_log_1024x768.json` | 1024 × 768 | Event log |

## Button Actions

Verified high-level actions:

| Action | Event | Description |
|---|---|---|
| `set-bit` | `Down` | Set bit on press |
| `reset-bit` | `Up` | Reset bit on release |
| `toggle-bit` | `Down` or `Up` | Toggle bit |

Recommended commands:

| Button | HMI Tag |
|---|---|
| `Btn_Enable` / `Btn_Start` | `HMI_CmdEnable` |
| `Btn_Disable` / `Btn_Stop` | `HMI_CmdDisable` |
| `Btn_Reset` | `HMI_CmdReset` |
| `Btn_Apply` | `HMI_CmdApply` |

## Dynamization

| Control | Property | HMI Tag |
|---|---|---|
| `Lamp_Active` / `Lamp_Run` | `BackColor` | `HMI_StatusActive` |
| `Lamp_Error` / `Lamp_Fault` | `BackColor` | `HMI_StatusError` |
| `IO_Setpoint` | `ProcessValue` | `HMI_ValueSetpoint` |
| `IO_Actual` | `ProcessValue` | `HMI_ValueActual` |
| `IO_Output` | `ProcessValue` | `HMI_ValueOutput` |
| `IO_OutputMin` | `ProcessValue` | `HMI_OutputMin` |
| `IO_OutputMax` | `ProcessValue` | `HMI_OutputMax` |
| `IO_CounterPreset` | `ProcessValue` | `HMI_CounterPreset` |

## Visual Guidelines

- Use a dark header bar with white title text.
- Use a light grey main background with white cards.
- Use light grey card borders; avoid large highly saturated color blocks.
- Keep button heights >= 42 px (recommended >= 48 px for primary actions).
- Use soft green, red, and yellow fills for status lamps with dark text.

## Acceptance Criteria

- `ApplyUnifiedHmiScreenDesignJson` has no unexplained failures.
- Controls read back as present.
- HMI tag table exists and tags read back cleanly.
- Button actions pass `SyntaxCheck` (when enabled).
- Dynamization bindings read back or return explicit success status.
