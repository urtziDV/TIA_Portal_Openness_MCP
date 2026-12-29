# Quick Start — TIA Portal MCP User Manual (v2.8.3)

**English** · [Español](es/quickstart.md)

This manual summarizes how to build, register, and start using **TIA Portal Openness MCP** with **TIA Portal V19, V20, or V21** via the universal `setup-mcp.bat` and `tia.cmd` launchers. For the full step-by-step guide, see [`docs/installation-and-usage.md`](../docs/installation-and-usage.md).

---

## 1. Prerequisites

- **Windows 10/11 (x64)**, **.NET Framework 4.8**, and **.NET SDK 8.0+**
- **TIA Portal V19, V20, or V21** installed **with the Openness component**
- Current Windows user in the local **`Siemens TIA Openness`** group:
  `whoami /groups | findstr Openness` *(sign out and back in after adding yourself)*
- Approve the **Openness** security dialog in TIA Portal on first connect

---

## 2. Build & Check (from source)

This repository **ships no precompiled binaries**. Build locally with auto-detection (builds every installed V19/V20/V21 version into its own `runtime\v<ver>\` folder with `SHA256SUMS.txt`, 100% MIT by default):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1
.\tia.cmd doctor --lang en
```

To add your Windows user to `Siemens TIA Openness` automatically (prompts UAC):

```powershell
.\tia.cmd doctor --fix --lang en
```

---

## 3. Register in Your AI Client — **stdio recommended**

Double-click **`setup-mcp.bat`** in the repository root to open the **bilingual visual configurator** (no commands needed): choose TIA versions (single or side-by-side), safety permissions (read-only / offline write / live PLC), tool profile (`lite`/`full`), audit log, and which of the 10 supported AI clients to configure. You can also pass CLI flags (`--all`, `--auto-build`, `--allow-write`, `--print`, `--cli`) from a terminal:

<p align="center">
  <img src="../docs/assets/demo-wizard-setup.gif" alt="4-step visual setup wizard demo" width="88%" />
</p>

- With **1 built version**, it registers automatically as `tia-portal`.
- With **2+ built versions**, it lets you register **all side-by-side without conflict** (`tia-portal-v19`, `tia-portal-v20`, `tia-portal-v21`), or run `.\setup-mcp.bat --all --lang en` directly.
- By default, it registers the server in **safe read-only mode**.

---

## 4. After Running `setup-mcp.bat`: What Next?

> **Important — You do NOT need to launch `tia.cmd` or `TiaMcpServer.exe` manually.**
> If you double-click `tia.cmd` (or run it with no arguments) and see a black console waiting on `transport reading messages...`, **close it with `Ctrl+C`**. A `stdio` MCP server is **started automatically in the background by your AI client** whenever you chat with it.

1. **Close** the `tia.cmd` window if you left it open.
2. **Restart your AI client** (Cursor, Claude Desktop, Claude Code, VS Code, Windsurf, Cline, Codex…) so it loads the configuration written by `setup-mcp.bat`.
   - If your client was not auto-detected, run:
     ```powershell
     .\setup-mcp.bat --print --lang en
     ```
     and paste the JSON/TOML snippet into your client's MCP server configuration.
3. *(Optional, recommended for your first test)* **Open your project in TIA Portal** (V19, V20, or V21) as usual.
4. **Open a chat in your AI client and send a prompt**, for example:
   > *"Call `Bootstrap`, connect to TIA Portal, attach to the open project, and show me the device tree and PLC blocks."*
   - The first connection takes **~10–25 seconds** while attaching via Openness.
   - If the **TIA Portal Openness** access dialog appears, click **Yes** or **Yes to all**.
5. **When you want to allow offline project edits:** re-run:
   ```powershell
   .\setup-mcp.bat --allow-write --lang en
   ```
   and restart your AI client *(live PLC downloads stay locked unless you explicitly add `--allow-plc-download`)*.

### What is `tia.cmd` for then?

Only for **one-shot terminal commands** (always followed by a subcommand, with no AI client required):

```powershell
.\tia.cmd doctor --lang en                                  # Environment health check
.\tia.cmd describe "C:\path\project.ap19" --plc PLC_1       # Inspect project tree & PLC blocks
.\tia.cmd compile  "C:\path\project.ap19" --plc PLC_1       # Compile from console
.\tia.cmd gen my_project.yaml                               # Generate a project from YAML/JSON
.\tia.cmd patch changes.yaml                                # Patch an existing project
.\tia.cmd schema --lang en                                  # Print YAML/JSON field reference
```

**Static docs shipped in this repository:**

- `manifest/tools-list.json` — tool names / layers
- `docs/tool-capability-matrix.md` — capability matrix

When the server is running, **`tools/list`** (or your client's tool picker) is the **authoritative** runtime roster — counts may vary by profile (`lite` vs `--full`).

---

## 5. HTTP transport (advanced)

```powershell
.\runtime\v19\TiaMcpServer.exe --transport http --http-prefix http://127.0.0.1:8765/ --http-api-key <secret>
```

- **`GET /mcp/health`** — liveness only
- **`POST /mcp`** — full **MCP JSON-RPC session** (not a bare single `tools/call`). Custom scripts must implement the MCP protocol (initialize, session/SSE as required). See **`tools/tiaportal-mcp/skill/SKILL.md`** §2.

---

## 6. First checks inside TIA session

Ask your assistant to run:

1. `RunCapabilitySelfTest` — environment smoke test
2. With a project open: `Connect` → `AttachToOpenProject` or create via `CreateProject` → `GetProjectTree`
3. Example inspection: *"Explain what block `Main` or `FB_Motor` does."* / *"Compile `PLC_1` and list any errors or warnings."*

---

## 7. What Openness cannot do

CPU RUN/STOP read/write, diagnostic buffer, and selective force-clearing as discrete runtime operations — see **`openness-limitations.md`**. Prefer **OPC UA** for runtime data.

---

## 8. Troubleshooting

| Symptom | Fix |
|---|---|
| Black window stuck on `transport reading messages...` | Normal if you opened `tia.cmd` with no subcommand: close it with `Ctrl+C` and let your AI client start it automatically |
| `TIA Portal not running` | Start TIA first (or let Openness launch it headless) |
| Empty tree | Open a project or use `CreateProject` / `AttachToOpenProject` |
| Openness denied | `Siemens TIA Openness` group + sign out/in + TIA authorization dialog |
| Tool blocked by read-only mode | Re-run `.\setup-mcp.bat --allow-write --lang en` and restart your AI client |
| MCP HTTP hangs | Do not use naked POST; use a stdio client or full MCP client |

More: **`error-model.md`**. Natural-language recipes: **`TIA_NL_INTENT_RECIPES.md`**.
