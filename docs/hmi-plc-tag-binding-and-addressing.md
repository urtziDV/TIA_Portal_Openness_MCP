# HMI ↔ PLC Tag Binding (Absolute Addressing by Default)

This package defaults to **absolute addressing** for WinCC Unified ↔ PLC tag bindings because:
- After handover, **absolute addresses are unique, readable, and easy to audit**;
- In MCP / Openness automation, **symbolic binding** is sensitive to optimized access, communication driver, and name resolution, leading to higher rates of red/unresolved tags;
- Absolute addressing requires a **Standard (non-optimized)** global DB on the PLC side, matching typical delivery conventions.

## 1. Prerequisites

| Item | Value |
|---|---|
| HMI interface DB | Name: `DB_HMI_Interface`, number: `200`, **`MemoryLayout = Standard` (non-optimized)** |
| Byte layout | See the `absoluteLayout` section of `templates/plc/plcbuild-json/db_hmi_interface.json` |
| Communication driver | See `docs/hmi-connection-driver-matrix.md` |
| Subnet | PLC PN port and HMI PN port on the same PROFINET subnet |
| Compile | PLC compile errors = 0; HMI compile errors = 0 |

## 1.1 MCP `EnsureUnifiedHmiTag` and Symbolic `DB_...` (fixed defect)

When `plcTag` was passed a **symbolic** name such as **`DB_HMI_Interface.CmdEnable`** (block name starting with a letter), older `TiaMcpServer` builds mistakenly treated any string starting with `DB` as an absolute address, setting access mode to **Absolute** and stuffing the full symbol into the **Address** field — causing red tags or stale values.

Correct rule: **symbolic** names look like `DB_MyBlock.Member`; **absolute** addresses look like `%DB200.DBX0.0` or `DB200.DBX0.0` (`DB` immediately followed by digits). Fixed in `Portal.cs` → `BindUnifiedHmiTagToPlcSymbol`; use a **current build** of `TiaMcpServer.exe`.

## 2. Absolute Address Map (matches blueprint)

| HMI Tag | Data Type | Absolute Address |
|---|---|---|
| `HMI_CmdEnable` | Bool | `%DB200.DBX0.0` |
| `HMI_CmdDisable` | Bool | `%DB200.DBX0.1` |
| `HMI_CmdReset` | Bool | `%DB200.DBX0.2` |
| `HMI_CmdApply` | Bool | `%DB200.DBX0.3` |
| `HMI_StatusActive` | Bool | `%DB200.DBX1.0` |
| `HMI_StatusError` | Bool | `%DB200.DBX1.1` |
| `HMI_StatusWarning` | Bool | `%DB200.DBX1.2` |
| `HMI_StepNo` | Int | `%DB200.DBW2` |
| `HMI_ValueSetpoint` | Real | `%DB200.DBD4` |
| `HMI_ValueActual` | Real | `%DB200.DBD8` |
| `HMI_ValueOutput` | Real | `%DB200.DBD12` |
| `HMI_OutputMin` | Real | `%DB200.DBD16` |
| `HMI_OutputMax` | Real | `%DB200.DBD20` |
| `HMI_CounterPreset` | DInt | `%DB200.DBD24` |
| `HMI_CounterValue` | DInt | `%DB200.DBD28` |

Layout rules:

- `Bool` values are bit-addressed within a byte (`.0` to `.7`).
- `Int` occupies 2 bytes, **word-aligned**; `Real` / `DInt` occupy 4 bytes, **double-word-aligned**.
- Add padding bits across sections where needed (the blueprint template already reserves `_pad1_0_4` through `_pad1_0_7`).

## 3. Creating Absolute-Address Tags via MCP

`EnsureUnifiedHmiTag` accepts a `plcTag` parameter. To force absolute addressing explicitly:

1. Call `EnsureUnifiedHmiTag` **without PLC binding**: supply only `hmiSoftwarePath`, `tagTableName`, `tagName`, `hmiDataType`, and `connectionName`.
2. Immediately set the HMI tag's `LogicalAddress` property via `InvokeObject` or `DescribeObject` to `%DBn.DBxx.x` / `%DBn.DBWnn` / `%DBn.DBDnn` from the table above.
3. Read back `LogicalAddress` with `DescribeHmiTag` to verify.

> Note: Property names can vary slightly across builds (e.g., `Address`, `LogicalAddress`, `PlcTagSymbolic`). Inspect via `DescribeObject(HmiTag)` and use the **writable** string property.

## 4. Troubleshooting

| Symptom | Action Order |
|---|---|
| Single tag red | Check width and byte alignment; verify DB is still Standard (non-optimized) |
| All tags red | Check `CommunicationDriver`, `Partner`, `Node`, subnet; confirm PLC is online |
| Switching to symbolic in TIA | Depends on site requirements; if using symbolic binding, keep DB and member names stable |

## 5. Relationship to Symbolic Binding

Symbolic binding is valid — it is just **not the default**. If your team requires symbolic binding (e.g., optimized DBs that track member renames):

- Verify PLC-side symbols compile cleanly in TIA;
- Ensure HMI `plcName` matches the PLC software node name from `GetProjectTree`;
- Confirm `DescribeHmiTag` reports resolved status with no red tags.

Even when using symbolic binding, keeping absolute addresses documented as a fallback reference simplifies commissioning audits.
