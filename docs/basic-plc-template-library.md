# PLC Instructions and Templates Guide

This guide accompanies `templates/plc/` for generating common PLC program structures. The templates cover SCL, LAD call networks, tag tables, UDTs, global DBs, FCs, FBs, and an HMI interface DB.

## Coverage

| Category | Contents |
|---|---|
| Boolean logic | `AND`, `OR`, `NOT`, assignment, latch, reset |
| Branching | `IF / ELSIF / ELSE`, `CASE` |
| Timers | `TON` call pattern, delay-done bit |
| Counters | Rising-edge detection, accumulation, reset, preset-reached |
| Arithmetic | Add, subtract, multiply, divide, error, absolute value |
| Comparison | `=`, `<>`, `>`, `>=`, `<`, `<=` |
| Limiting | `LIMIT`, range checks |
| Type conversion | `INT_TO_DINT`, `DINT_TO_REAL`, `REAL_TO_DINT`, `BOOL_TO_DINT` |
| Loops | `FOR` |
| Data structures | Tag table, UDT, Global DB, HMI interface DB |
| LAD | `BuildFlgNetCallXml` call-network recipes and verified XML samples |

## Recommended Import Order

```text
tagtable_basic_signals.json          (PlcBuildAndImport, tagtable)
udt_basic_status.json                (PlcBuildAndImport, udt)
db_basic_status.json                 (PlcBuildAndImport, globaldb)
db_hmi_interface.json                (PlcBuildAndImport, globaldb)
lad-recipes/lad_call_recipes.json    (BuildFlgNetCallXml)
scl-examples/FC_InstructionGallery.scl   (external SCL import)
scl-examples/FC_BasicScaleLimit.scl      (external SCL import)
scl-examples/FC_MathCompareDemo.scl      (external SCL import)
scl-examples/FB_BasicLatch.scl           (external SCL import)
scl-examples/FB_TimerCounterDemo.scl     (external SCL import)
scl-examples/FB_StepSequenceDemo.scl     (external SCL import)
```

> **Always import FCs/FBs via external SCL, not the DSL.** The `PlcBuildAndImport(kind=fc|fb)` DSL only accepts
> single-variable `condition`/`source` tokens and cannot parse expressions like `Setpoint - Actual`, `Disable OR FaultLatch`,
> `ABS(...)`, or `CASE` (they fail compilation with `Tag not defined`). Therefore FCs/FBs containing arithmetic, comparisons,
> functions, or `CASE` use native `scl-examples/*.scl` sources imported via `ImportPlcExternalSource` +
> `GenerateBlocksFromExternalSource`. The older `plcbuild-json/fc_*.json` and `fb_*.json` files are deprecated
> (kept on disk and marked `_deprecated` — do not use their expression syntax).

Each `plcbuild-json/*.json` file (tagtable/udt/globaldb only) has the shape:

```json
{
  "kind": "globaldb",
  "tool": "PlcBuildAndImport",
  "json": {}
}
```

When calling `PlcBuildAndImport`, serialize the `json` field as a string. Import `.scl` files for FCs/FBs directly as external sources without serializing them into JSON.

## Acceptance Criteria

- Run every template with `dryRun=true` first.
- Run `CompileAndDiagnosePlc` after real imports.
- Save only after compile errors reach 0.
- Bind HMI tags to PLC tags or `DB_HMI_Interface` members.
- Use LAD call networks to organize calls rather than hand-authoring complex network trees.

## Further Reading

- **`docs/plc-network-patterns-expanded.md`**: Multi-network segmentation, timer/edge placement rules, and SCL vs. LAD separation of responsibilities to scale blocks from demo-size to production-grade.
