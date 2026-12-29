# TIA Portal Openness Tool — Overview & Usage (v2.0)

## 1. What This Is

An automation tool that drives **Siemens TIA Portal**: connect, create projects, add hardware (PLC / WinCC Unified HMI), generate PLC programs (UDTs / global DBs / tag tables / SCL / ladder), generate HMI screens and tags, compile diagnostics, and save — all drivable by an AI assistant or a single CLI command.

Under the hood it uses Siemens' official public API, **Openness**, supporting **TIA Portal V20 and V21** (one executable per major version).

### Is it "just an MCP server"? — No

Starting with **v2.0**, the **same executable supports two modes** sharing the same engine:

| Mode | Who uses it | How it is invoked | Typical use case |
|---|---|---|---|
| **MCP Server** | MCP-capable AI clients (Cursor / Claude / VS Code...) | Launched without subcommands; driven via MCP protocol | Conversational development inside an IDE |
| **`tia` CLI** | Humans, or **any** AI (MCP support not required) | Subcommands like `tia gen spec.yaml` | One-command project build/patch, batch scripts, `.bat` drag-and-drop, CI |

> In short: **MCP fits interactive conversations; the CLI fits "one spec, one command."** Capabilities are identical because both use the same engine.

---

## 2. Quick Start

### Option A: Use as an MCP Server (in your IDE)

Double-click the universal **`setup-mcp.bat`** in the repo root to detect built engines (V19/V20/V21) and write configs automatically. If multiple versions are built on the same machine, run **`setup-mcp.bat --all`** (or pick `[A]` in the prompt) to register conflict-free side-by-side entries (`tia-portal-v19`, `tia-portal-v20`, `tia-portal-v21`). Manual example:

```json
{
  "mcpServers": {
    "tia-portal": {
      "command": "C:\\...\\tools\\tiaportal-mcp\\src\\TiaMcpServer\\bin\\Release\\net48\\TiaMcpServer.exe",
      "args": ["--tia-portal-location", "D:\\app\\TIA21\\Portal V21", "--tia-major-version", "21"],
      "env": {}
    }
  }
}
```

Client config locations:
- **Cursor**: project root `.cursor/mcp.json`
- **VS Code** (Copilot / Cline, etc.): workspace `.vscode/mcp.json`
- **Claude Desktop**: `%APPDATA%\Claude\claude_desktop_config.json`
- **Claude Code**: `claude mcp add` or `~/.claude.json`

Once configured, describe what you need in chat (e.g., "Connect to TIA Portal and build an S7-1500 + WinCC Unified start/stop project").

### Option B: Use as a CLI (`tia`)

1. **Enable the `tia` command** (one-time): add the root directory containing the universal `tia.cmd` (V19 / V20 / V21) to your `PATH` (or invoke the executable directly by full path).
2. **Run commands**:
   ```text
   tia gen   project.yaml              # Build a complete project from a spec
   tia gen   project.yaml --dry-run    # Validate spec offline without connecting to TIA
   tia patch changes.yaml              # Incrementally merge a spec into an existing project
   tia compile  D:\proj\X.ap21 --plc PLC_1
   tia describe D:\proj\X.ap21 --plc PLC_1
   tia prewarm                         # Keep a headless instance warm; subsequent commands connect in ~1s
   tia schema                          # Print documentation for all spec fields
   ```
   Exit codes: **0 = success / 1 = failed step(s) / 2 = error**; add `--json` for machine-readable output.

### Option C: Drag & Drop (`.bat`)

Drag a `spec.yaml` or `spec.json` onto **`scripts\generate-project.bat`** to generate a project. For faster startup, double-click **`scripts\prewarm.bat`** first.

---

## 3. What a Spec Looks Like

A YAML (or JSON) document describes your project for both `tia gen` / `tia patch` and MCP `ScaffoldProject`:

```yaml
projectName: MyLine          # required
plcName: PLC_1
plcFamily: S7-1500
hmiName: HMI_1               # omit to skip HMI
udt:
  - name: UDT_Status
    members:
      - { name: Active, datatype: Bool, commentZhCn: Running }
tagTable:
  - tableName: IO
    tags:
      - { name: Start, dataTypeName: Bool, logicalAddress: "%I0.0" }
sclSourceFiles:              # use .scl external sources for FBs/FCs with logic/expressions
  - D:\blocks\FB_Latch.scl
hmiScreens:
  - { screenName: Main, width: 800, height: 480, designJson: { ... } }
compile: true
save: true
```

- Full field reference: `tia schema`
- **Ready-to-use templates**: `templates/project-blueprints/` (start/stop and motor — both compile with 0 errors). `__BUNDLE__` paths are resolved automatically by `tia`, so you can run `tia gen scaffold_spec_motor.json` directly.
- Let any AI write your spec: see `docs/AI_spec_prompt.md`.

---

## 4. What It Can Build

- **Hardware**: PLC (S7-1200 / S7-1500) + optional WinCC Unified HMI, with automatic HMI↔PLC connection setup
- **PLC program**: UDTs, global DBs, PLC tag tables, SCL blocks (external sources), ladder logic (S7DCL text format)
- **HMI**: WinCC Unified screens (sized to native panel resolution), tags, bindings, and dynamization
- **Compile diagnostics / save**: plus export/import, online status, alarm texts, OPC UA, and other MCP tools

---

## 5. FAQ

- **Why is it slow?** Cold-starting headless TIA on first connect takes ~10–28s; run `tia prewarm` (or `scripts\prewarm.bat`) to drop subsequent connects to ~1s. `CreateProject / AddDevice / Save` durations are inherent to Openness.
- **Multiple TIA versions (V19 / V20 / V21)?** `scripts\Build-Server.ps1` auto-detects and builds each installed version into its own `runtime\v<ver>\` folder. `tia.cmd` selects the right engine via `--tia-major-version 19|20|21`, `TIA_MAJOR_VERSION`, or `.ap19`/`.ap20`/`.ap21` extension; `setup-mcp.bat --all` registers all built versions side-by-side as `tia-portal-vXX`.
- **Want to see the GUI?** Add `--with-ui` (in MCP `args` or after CLI commands) to launch the full TIA Portal UI (slower).
- **Garbled non-ASCII characters?** Output is forced to UTF-8; save `.scl` files as UTF-8 with **BOM**.
- **Relative project paths?** CLI resolves project paths relative to your current working directory.
- **HMI screen clipped or scaled wrong?** Set `width`/`height` to the panel's native resolution (e.g., 800×480 / 1280×800).
- **`hmiTags` verification failed?** Prefer absolute addresses (`%M..` / `%DB..`) for reliable readback.

---

## 6. Further Reading

- `docs/CLI_quickstart.md` — 5-minute guide to `tia` CLI
- `docs/AI_spec_prompt.md` — prompt to let any AI generate specs
- `tools/tiaportal-mcp/skill/SKILL.md` — complete capability & recipe reference for AI agents
- `README.md` — overview, prerequisites, and directory layout
