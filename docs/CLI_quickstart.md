# `tia` CLI — 5-Minute Quickstart

Starting with v2.0, the **same executable** in the bundle is both the MCP server and the `tia` command-line tool.
No MCP client or programming required: **any AI writes a spec, and you run one command.**

## Make the `tia` Command Available (one-time)

A single universal wrapper sits in the repository root:

- **`tia.cmd`** (TIA Portal **V19 / V20 / V21**) — resolves version automatically in this order:
  1. Explicit `--tia-major-version 19|20|21` flag (never falls back to another version if missing)
  2. `TIA_MAJOR_VERSION` environment variable
  3. Project file extension (`.ap19` / `.ap20` / `.ap21`) passed as an argument
  4. Highest built engine present locally (`V21` -> `V20` -> `V19`)

Two ways to use it:

1. **Call directly**: from the root folder, run `tia gen spec.yaml`.
2. **Add the root folder to `PATH`** (recommended) so you can run `tia gen ...` from any directory.

> `tia.cmd` simply forwards arguments to the matching engine executable
> (`runtime\v21\`, `runtime\v20\`, `runtime\v19\`, or source build `bin*\Release\net48\`) and passes the exit code through.
> You can also invoke the executable directly by full path with the same effect.

---

## Three Ways to Use It (from lowest to highest effort)

### 1. Simplest: drag & drop onto a `.bat`
- Drag a `spec.yaml` or `spec.json` onto **`scripts\generate-project.bat`** to generate a project automatically.
- For faster connection times: double-click **`scripts\prewarm.bat`** first (leave it open); subsequent project runs connect in ~1 second.

### 2. One command
```
tia gen  project.yaml            # Build a complete project from a spec
tia gen  project.yaml --dry-run  # Validate spec offline without connecting to TIA or creating files
tia patch changes.yaml           # Incrementally merge a spec into an existing project (set projectPath in spec)
tia compile  D:\proj\X.ap21 --plc PLC_1
tia describe D:\proj\X.ap21 --plc PLC_1
tia prewarm                      # Keep a headless instance warm; subsequent commands connect in ~1s
tia doctor                       # Health check: TIA install, exe version match, Openness group, host setup (--fix adds group)
tia config                       # Register MCP into Claude Desktop/Claude Code/Cursor/VS Code (--lite = 42-tool core roster)
tia schema                       # Print documentation for all spec fields
```
Exit codes: **0 = success, 1 = failed step(s), 2 = error** (friendly for scripts/CI).
Add `--json` for machine-readable output so an AI can inspect errors and self-correct.

### 3. Let an AI generate the spec
Paste the prompt from `docs/AI_spec_prompt.md` + the output of `tia schema` into any AI,
describe the project you want, let the AI produce `spec.yaml`, then run option 1 or 2.

---

## What a Spec Looks Like

Minimal example (YAML):
```yaml
projectName: MyLine
plcName: PLC_1
plcFamily: S7-1500
udt:
  - name: UDT_Status
    members:
      - { name: Active, datatype: Bool, commentZhCn: Running }
tagTable:
  - tableName: IO
    tags:
      - { name: Start, dataTypeName: Bool, logicalAddress: "%I0.0" }
compile: true
save: true
```
Run `tia schema` for the full field list, and see `templates/project-blueprints/` for ready-to-use templates (start/stop and motor, both compile with 0 errors).
Those two templates work **out of the box** — they reference `.scl`/`.s7dcl` paths using `__BUNDLE__\...`,
which `tia` automatically resolves to the bundle root. Just run `tia gen scaffold_spec_motor.json` with no manual path edits.
(This works from any working directory as long as `tia` remains in the bundle.)

Tips:
- `tia gen` creates from scratch; `tia patch` modifies an existing project (add `projectPath: D:\...\X.ap21` to the spec).
- Set HMI screen `width`/`height` to the panel's native resolution to avoid clipping.
- Use absolute addresses (`%M..`) in `hmiTags` for reliable readback verification.
- JSON is preferred (unambiguous and most reliable for AI output); YAML is convenient for human editing.

---

## FAQ

- **Why is it slow?** Cold-starting headless TIA on the first connection takes ~10–28s; after `tia prewarm`, connects take ~1s. `CreateProject`/`AddDevice`/`Save` duration is inherent to Openness.
- **Garbled non-ASCII characters?** Output is forced to UTF-8; save `.scl` files as UTF-8 with BOM.
- **Multiple TIA versions (V19 / V20 / V21)?** Run `scripts\Build-Server.ps1` with no flags to build each installed version into its own `runtime\v<ver>\` folder. Universal `tia.cmd` picks the right engine from `--tia-major-version 19|20|21`, `TIA_MAJOR_VERSION`, or the `.ap19`/`.ap20`/`.ap21` file extension — and never silently falls back to the wrong version.
- **Want to see the GUI?** Add `--with-ui` to launch full TIA Portal UI (slower).
- **Can project paths be relative?** Yes — `tia describe/compile/export/import` and `tia patch` resolve project paths relative to your current working directory (fixed in v2.0; previously resolved against the exe directory and failed with `Projects.Open failed`).
- **How do I stop `tia prewarm`?** Press `Ctrl+C` in its console window for a graceful shutdown. If launched via background/double-click, `tia prewarm --stop` only closes the headless TIA instance; terminate the prewarm host process (`TiaMcpServer.exe`) manually in Task Manager.
