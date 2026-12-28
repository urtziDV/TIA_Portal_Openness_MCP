# Full Project Generation Runbook

This runbook describes the complete workflow for generating a PLC + WinCC Unified project from an empty project. All referenced files are included in this repository/bundle.

## 0. Bundle Self-Check (recommended first)

Run from the root directory (does not require TIA Portal):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Validate-Bundle.ps1
```

Connect to MCP after this passes; `-Strict` is optional.

## Input Files

| File | Purpose |
|---|---|
| `tools/tiaportal-mcp/skill/SKILL.md` | Tool invocation rules |
| `templates/project-blueprints/full_plc_hmi_project.json` | Project blueprint |
| `templates/plc/README.md` | PLC template index |
| `templates/hmi/README.md` | HMI template index |
| `docs/basic-plc-template-library.md` | PLC instruction guide |
| `docs/hmi-unified-screen-spec-and-templates.md` | HMI screen specification |
| `docs/hmi-plc-tag-binding-and-addressing.md` | HMI↔PLC symbolic/absolute addressing and red-tag troubleshooting |
| `docs/mcp-ide-and-tool-visibility.md` | IDE-independence and authoritative tool list source |
| `docs/optional-reference-materials.md` | Working with an external `reference` folder |
| `docs/plc-network-patterns-expanded.md` | Extended PLC network and instruction patterns |

## 1. Environment Check

```text
Bootstrap
Connect
GetState
```

Check:

- TIA Portal is reachable.
- The user has Openness permissions.
- PublicAPI matches the installed TIA version.
- The current session has no unhandled errors.

## 2. Create Project and Hardware

```text
CreateProject
AddDeviceWithFallback
AddHardwareCatalogDeviceWithProbe
ConnectDeviceNodesToProfinetSubnet
GetProjectTree
ValidateAutomationContext
```

Requirements:

- CPU and HMI instances are created successfully.
- PROFINET connection has readback evidence.
- PLC software path, HMI software path, and PLC name all come from `GetProjectTree`.

## 3. Generate PLC

Import order:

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

Template sources:

```text
templates/plc/plcbuild-json/*.json
templates/plc/lad-recipes/lad_call_recipes.json
templates/plc/scl-examples/FC_InstructionGallery.scl
```

Execution rules:

1. Run `PlcBuildAndImport(dryRun=true)` for each `plcbuild-json` template first.
2. Only run `dryRun=false` after dry-run succeeds.
3. Run `CompileAndDiagnosePlc` after real imports.
4. Proceed to HMI generation only after compile errors reach 0.

## 4. Generate HMI

Screens:

```text
Overview
Dashboard
ControlStrip
Parameters
Trend
TagDiagnostics
Events
```

Execution order:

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

Requirements:

- HMI connection must use the actual PLC software node returned by `GetProjectTree`, not a hand-typed display name; the tool infers the S7-1200/1500/300/400 driver from the PLC device's `TypeIdentifier` and writes `Partner`, `Station`, and `Node`.
- Pass both `plcTag` and `address` from blueprint `tags[]`: `plcTag` documents the symbol for readback diagnostics, and `address` binds to the standard-access absolute address in `DB_HMI_Interface` (e.g., `%DB200.DBX0.0`).
- `DB_HMI_Interface` must be imported and compiled first with `MemoryLayout=Standard` and `dbNumber=200`; otherwise HMI tags cannot bind reliably to PLC data.
- Screen dimensions match the template.
- Button actions use `Down` / `Up`.
- Apply dynamization bindings after controls are created.

## 5. Acceptance Criteria

Must verify:

- `GetProjectTree` reads back both PLC and HMI.
- PLC compile error count is 0.
- HMI screens are created successfully.
- HMI connection readback `CommunicationDriver` matches the actual PLC family, and at least one of `Partner`/`Station`/`Node` shows an explainable PLC/PN interface value.
- HMI tag readback shows `Connection=HMI_Connection_1`, and `Address` or `LogicalAddress` equals the `%DB200...` address in the blueprint.
- `ApplyUnifiedHmiScreenDesignJson` has no unexplained failures.
- Button actions pass `SyntaxCheck` (when enabled).
- Dynamization bindings report success or read back cleanly.
- `SaveProject` succeeds.

## 6. Failure Handling

| Symptom | Action |
|---|---|
| Software path not found | Re-run `GetProjectTree`; do not guess paths |
| PLC import failed | Inspect dry-run output, generated XML, and import kind |
| HMI control not found | Apply screen template before binding actions and dynamization |
| HMI tag shows red | Check connection, PLC symbol, DB member, and compile state |
| Compile errors | Export diagnostics, fix PLC template or import order |
