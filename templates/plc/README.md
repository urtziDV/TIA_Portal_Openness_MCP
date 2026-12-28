# PLC Template Library

This directory provides generic PLC templates for TIA Portal project generation, covering tag tables, UDTs, global DBs, SCL FC/FB blocks, LAD call recipes, and external SCL source examples. Templates do not contain site-specific process logic.

## Directory Layout

| Path | Purpose |
|---|---|
| `instruction-recipes/basic_plc_instruction_recipes.json` | Instruction and syntax recipes |
| `plcbuild-json/*.json` | `PlcBuildAndImport` input templates (tagtable/udt/globaldb only) |
| `lad-recipes/lad_call_recipes.json` | `BuildFlgNetCallXml` LAD call-network recipes |
| `scl-examples/*.scl` | External SCL sources: FC/FB blocks + instruction examples |

## PLC Build Templates (DSL: tagtable / udt / globaldb)

| File | Type | Contents |
|---|---|---|
| `tagtable_basic_signals.json` | tagtable | Basic command, status, and process-value tags |
| `udt_basic_status.json` | udt | Basic status, numeric, and counter structure |
| `db_basic_status.json` | globaldb | Basic status DB |
| `db_hmi_interface.json` | globaldb | HMI command, status, parameter, and display-value interface DB |

## FC/FB Function Blocks (External SCL, not DSL)

FC/FB blocks containing arithmetic, comparisons, function calls, or `CASE` exceed the single-variable `PlcBuildAndImport` DSL; import them using native `.scl` files via `ImportPlcExternalSource` + `GenerateBlocksFromExternalSource`.

| File | Type | Contents |
|---|---|---|
| `scl-examples/FC_BasicScaleLimit.scl` | fc | Linear scaling and LIMIT clamping |
| `scl-examples/FC_MathCompareDemo.scl` | fc | ABS, comparisons, error, and clamped output |
| `scl-examples/FB_BasicLatch.scl` | fb | Boolean latch and reset |
| `scl-examples/FB_TimerCounterDemo.scl` | fb | TON timer, rising-edge counter, and reset |
| `scl-examples/FB_StepSequenceDemo.scl` | fb | CASE step-sequence state machine |
| `scl-examples/FC_InstructionGallery.scl` | fc | SCL instruction reference example |

> Legacy `plcbuild-json/fc_*.json` and `fb_*.json` files are marked `_deprecated`; do not use their expression syntax.

## Call Sequence

1. `Bootstrap`
2. `Connect`
3. `GetProjectTree`
4. `ValidateAutomationContext`
5. Run `PlcBuildAndImport(dryRun=true)` for each template
6. Run `PlcBuildAndImport(dryRun=false)` in dependency order
7. `CompileAndDiagnosePlc`
8. Read back blocks, tag tables, or compile diagnostics
9. `SaveProject`

Recommended import order: TagTable -> UDT -> GlobalDB -> External SCL (FC/FB) -> LAD/XML samples.

## Notes

- All `softwarePath`, group path, and device path values must come from TIA readback.
- The `json` parameter of `PlcBuildAndImport` is a string; serialize the template's `json` field before calling.
- External `.scl` sources should be saved as UTF-8 with BOM before import; when unsure, prefer `PlcBuildAndImport` to generate XML.
- Complex LAD/FBD networks should use TIA-exported verified XML or `BuildFlgNetCallXml` for call networks.
