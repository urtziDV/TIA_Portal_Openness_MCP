# LAD Instruction Library (Neutral Reference)

This document summarizes common LAD (Ladder Diagram) instructions, pins, operands, and wiring patterns to accompany the verified `Part Name` registry in `tools/tiaportal-mcp/skill/SKILL.md`. All examples use generic syntax and are not tied to a specific machine or process.

## 1. Network Segmentation Principles

One `CompileUnit` typically maps to one network. Split networks by responsibility:

| Section Type | Purpose |
|---|---|
| Enable & interlock | E-stop, operating mode, permissive conditions |
| Input conditioning | Analog scaling, filtering |
| Command handling | Start/stop commands, latch/reset |
| Main process logic | Step sequence, timers, counters |
| Output mapping | Command outputs, alarm outputs |
| Diagnostics | Status words, error codes |

## 2. Contacts and Coils

| Name | Part Name | Pins |
|---|---|---|
| Normally open contact | `Contact` | `in`, `out`, `operand` |
| Normally closed contact | `Contact` + `<Negated Name="operand"/>` | same |
| Output coil | `Coil` | `in`, `operand` |
| Set coil | `SCoil` | `in`, `operand` |
| Reset coil | `RCoil` | `in`, `operand` |
| Parallel branch (OR) | `O` (TemplateValue `Card=2`) | `in1`/`in2`/.../`out` |

## 3. Edge Detection

| Name | Part Name | Notes |
|---|---|---|
| Rising edge | `PBox` | Requires two `IdentCon` references to the same operand (two `Access`/`UId` entries) |
| Falling edge | `NBox` | same |

## 4. Comparison

| Name | Part Name | Template Values | Pins |
|---|---|---|---|
| Equal | `Eq` | `SrcType=Int/DInt/Real/...` | `pre`, `in1`, `in2`, `out` |
| Not equal | `Ne` | same | same |
| Greater than | `Gt` | same | same |
| Greater or equal | `Ge` | same | same |
| Less than | `Lt` | same | same |
| Less or equal | `Le` | same | same |

## 5. Arithmetic

| Name | Part Name | Template Values | Pins |
|---|---|---|---|
| Add | `Add` | `SrcType` + `Card` | `en`, `eno`, `in1`, `in2`, `out` |
| Subtract | `Sub` | same (recommend `DisabledENO="true"`) | same |
| Multiply | `Mul` | `SrcType` + `Card=2` | same |
| Divide | `Div` | same | same |
| Modulo | `Mod` | `SrcType=Int/DInt` | same |
| Absolute value | `Abs` | `SrcType=Int/DInt/Real` | `en`, `eno`, `in`, `out` |
| Negate | `Neg` | same | same |

## 6. Data Move and Conversion

| Name | Part Name | Notes |
|---|---|---|
| Move | `Move` | TemplateValue `Card=1` |
| Data type conversion | `Convert` | TemplateValue `SrcType`, `DestType` |
| Serialize / Deserialize | `Serialize` / `Deserialize` | Byte-level |
| Scatter / Gather | `SCATTER` / `GATHER` | Bit / field level |

## 7. Timers (IEC)

| Name | Part Name |
|---|---|
| On-delay | `TON` |
| Off-delay | `TOF` |
| Pulse | `TP` |

Timers require an instance:

- Recommended: declare in the **FB Static section** using `TON_TIME` / `TOF_TIME` / `TP_TIME`;
- Alternative: use a **dedicated global DB** referenced in LAD via `<Instance Scope="GlobalVariable">`;
- F-CPU standard-side FC `Temp` sections **must not** hold IEC timer instances directly.

## 8. Counters (IEC)

| Name | Part Name |
|---|---|
| Count up | `CTU` |
| Count down | `CTD` |
| Count up/down | `CTUD` |

## 9. Expression Box `Calc`

`Calc` evaluates multi-operand mixed expressions inside a single block:

- Template values: `Card` (operand count), `SrcType`, `<Equation>...</Equation>`;
- More compact than chaining `Add`/`Sub`/`Mul`/`Div` in dense networks.

## 10. XML Notes

See `tools/tiaportal-mcp/skill/SKILL.md` §9–§11:

- `UId` values inside `<FlgNet>` must be decimal;
- Remove all `<!-- -->` XML comments;
- Escape `&`, `<`, and `>` inside `<Text>` and comments;
- `<ProgrammingLanguage>` must appear both at the **block level** and inside **each `CompileUnit`**;
- On import failure, inspect the tail of the exception chain returned by `Portal.cs::UnwrapImportError`.

## 11. Templates and Examples

| File | Contents |
|---|---|
| `tools/tiaportal-mcp/skill/lad-cookbook/MCPVerify_FC_LAD.xml` | Basic contacts, coils, comparisons, moves |
| `tools/tiaportal-mcp/skill/lad-cookbook/MCPVerify_FC_LAD_v2.xml` | Arithmetic, conversion, negated contacts |
| `tools/tiaportal-mcp/skill/lad-cookbook/MCPVerify_FC_LAD_v3.xml` | Comparison networks inside an FC |
| `tools/tiaportal-mcp/skill/lad-cookbook/MCPVerify_FB_LAD_v3.xml` | IEC timer instances inside an FB |
