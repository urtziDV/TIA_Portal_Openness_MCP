# WinCC Unified Screen Template Library

This directory provides WinCC Unified `designJson` templates that can be passed directly to `ApplyUnifiedHmiScreenDesignJson`. Templates use a standard industrial layout structure: header bar, navigation, cards, status lamps, parameter inputs, trend placeholders, event lists, and diagnostic tables.

## Visual Style & Reference Material

- The JSON files in this directory use a **script-friendly** flat layout. To match the look and feel of the Siemens **HMI Template Suite**, open the sample in TIA Portal under the repository `reference` folder (see `docs/optional-reference-materials.md`) and copy color values, spacing, and layering back into `designJson`.
- `unified_overview_1280x800.json` includes lightweight polish such as a **header accent color, sidebar stripe, and card shadow layer**. Other pages can use the same technique: a base shadow `Rectangle` with a white card layer on top.

## Template Overview

| File | Suggested Size | Contents |
|---|---:|---|
| `unified_overview_1280x800.json` | 1280 x 800 | Overview page: navigation, commands, status, process area, event summary |
| `unified_basic_dashboard_1024x768.json` | 1024 x 768 | Dashboard: status, process values, Enable/Disable/Reset |
| `unified_control_strip_1024x768.json` | 1024 x 768 | Control strip: commands, status lamps, setpoint |
| `unified_parameter_page_1024x768.json` | 1024 x 768 | Parameter page: setpoint, min/max limits, time, counter preset |
| `unified_trend_page_1024x768.json` | 1024 x 768 | Trend page: trend area, legend, live values |
| `unified_basic_tag_diagnostics_1024x768.json` | 1024 x 768 | Tag diagnostics: Bool indicators, Real IOField |
| `hmi_tag_binding_snippets.json` | (Human-readable) Symbolic / absolute addressing examples, paired with `docs/hmi-plc-tag-binding-and-addressing.md` |

1. `EnsureUnifiedHmiConnection`
2. `EnsureUnifiedHmiTagTable`
3. `EnsureUnifiedHmiTag`
4. `EnsureUnifiedHmiScreen`
5. `ApplyUnifiedHmiScreenDesignJson`
6. `BindUnifiedHmiTagDynamization`
7. `EnsureUnifiedHmiButtonAction`
8. Read back to verify, then save

## Common Control Bindings

| Control | Suggested Binding |
|---|---|
| `Btn_Enable` / `Btn_Start` | `Down=set-bit`, `Up=reset-bit` |
| `Btn_Disable` / `Btn_Stop` | `Down=set-bit`, `Up=reset-bit` |
| `Btn_Reset` | `Down=set-bit`, `Up=reset-bit` |
| `Btn_Apply` | `Down=set-bit`, `Up=reset-bit` |
| `Lamp_Active` / `Lamp_Run` | Bool status |
| `Lamp_Error` / `Lamp_Fault` | Bool fault or error status |
| `IO_Setpoint` / `IO_Actual` / `IO_Output` | Real process value |
| `IO_OutputMin` / `IO_OutputMax` | Real parameter |
| `IO_CounterPreset` | DInt parameter |

## Screen Conventions

- Use `0xAARRGGBB` for colors.
- Top-level keys are `screen` and `items`.
- Prefer `Rectangle`, `Text`, `Button`, and `IOField` control types.
- Page dimensions must match the `width`/`height` passed to `EnsureUnifiedHmiScreen`.
- Bind actions only after the screen controls have been created.
