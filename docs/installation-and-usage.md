# Installation & Usage Guide (v2.8.3)

**English** · [Español](es/installation-and-usage.md)

Complete step-by-step guide to audit, build from source, configure, and safely operate **TIA Portal Openness MCP Server** on Windows with **TIA Portal V19, V20, or V21**.

---

## 1. Prerequisites

| Requirement | Notes |
| :--- | :--- |
| **Windows 10 / 11 (x64)** | Required by Siemens TIA Portal Openness |
| **.NET Framework 4.8** | Built into Windows 10 1903+ and Windows 11 |
| **.NET SDK 8.0 or newer** | Needed to build from source and run offline tests (`dotnet --version`) |
| **Siemens TIA Portal V19, V20, or V21** | Must include the **Openness** option during setup |
| **Windows group `Siemens TIA Openness`** | Your user must belong to this local group (**sign out and back in** after adding) |

---

## 2. Clone the Repository

No precompiled binaries are committed to Git. Always clone and build from audited source:

```powershell
git clone https://github.com/urtziDV/TIA_Portal_Openness_MCP.git
cd TIA_Portal_Openness_MCP
```

---

## 3. Build from Source (Reproducible, 100% MIT by Default)

Run `scripts\Build-Server.ps1` matching your installed TIA Portal major version:

```powershell
# TIA Portal V21 (default, pure MIT):
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21

# Auto-detect every installed TIA Portal (V19/V20/V21) and build each into runtime\v<ver>\:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1

# Or target a single version explicitly:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 19
```

> **Tip (non-default install folder):** Pass `-TiaPortalLocation "D:\Siemens\Portal V21"`.
> **Tip (empty `NuGet.Config`):** `Build-Server.ps1` automatically falls back to `https://api.nuget.org/v3/index.json` if no NuGet sources are configured on your machine.

Output is placed in `runtime\v<version>\` along with `SHA256SUMS.txt`.

### Verify SHA-256 Checksums

```powershell
Get-Content .\runtime\v21\SHA256SUMS.txt | ForEach-Object {
    $hash, $name = $_ -split '\s+', 2
    $actual = (Get-FileHash -Algorithm SHA256 -Path (Join-Path .\runtime\v21 $name)).Hash.ToLower()
    if ($actual -ne $hash.ToLower()) { throw "HASH MISMATCH: $name" }
    Write-Host "[ OK ] $name"
}
```

### Optional LGPL-3.0 Module (`S7CommPlusDriver`)

Default builds set `IncludeS7CommPlus=false` (**100% MIT**, no LGPL-3.0 or OpenSSL DLLs).
If you explicitly need symbolic reads of optimized S7-1200/1500 DBs (`ReadPlcSymbolsS7Plus`):

1. Place verified OpenSSL 3.x x64 DLLs (`libcrypto-3-x64.dll`, `libssl-3-x64.dll`, Apache-2.0) in `tools\tiaportal-mcp\vendor\S7CommPlusDriver\src\S7CommPlusDriver\OpenSSL-dll-x64\`.
2. Rebuild with `-IncludeS7CommPlus`:

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21 -IncludeS7CommPlus
```

See [../third-party/NOTICE.md](../third-party/NOTICE.md) and [safety-and-licensing.md](safety-and-licensing.md).

---

## 4. Check Environment & Add Openness Group

Use the universal launcher **`tia.cmd`** — it automatically selects the built engine matching `--tia-major-version 19|20|21`, the `TIA_MAJOR_VERSION` env var, a `.ap19`/`.ap20`/`.ap21` project argument, or the highest built version (`V21` -> `V20` -> `V19`):

```powershell
# Read-only health check (auto-detected):
.\tia.cmd doctor --lang en

# Target a specific version on multi-version PCs:
.\tia.cmd doctor --tia-major-version 19 --lang en

# Auto-add your Windows user to 'Siemens TIA Openness' (prompts UAC):
.\tia.cmd doctor --fix --lang en
```

> **Important:** After adding yourself to `Siemens TIA Openness`, **sign out of Windows and sign back in** (or reboot). Group membership does not take effect in the current session.

---

## 5. Register in Your AI Client

Supported automatically: **Claude Desktop, Claude Code, Cursor, VS Code, Codex, Gemini CLI, Antigravity, DeepSeek Harness, Windsurf, Cline**.

**Option A — Visual Configurator (no commands needed):** Double-click **`setup-mcp.bat`** in the repo root to open the native Windows GUI (`scripts\Setup-McpGui.ps1`). You can build the engine, check/add the `Siemens TIA Openness` group, choose safety permissions (Tier 0 / Tier 1 / Tier 2), tool profile (`lite`/`full`), language, audit log, and tick which AI clients to register (plus **Copy JSON / YAML** to clipboard for any other client).

<p align="center">
  <img src="assets/demo-wizard-setup.gif" alt="4-step visual setup wizard demo" width="88%" />
</p>

<table>
  <tr>
    <td width="50%" align="center"><img src="assets/wizard-step2-permissions.png" alt="Step 2: AI Permissions" width="100%" /><br /><sub><b>Step 2 — Safety permissions</b></sub></td>
    <td width="50%" align="center"><img src="assets/wizard-step3-apps.png" alt="Step 3: Compatible AI Apps" width="100%" /><br /><sub><b>Step 3 — 10 compatible AI apps</b></sub></td>
  </tr>
</table>

**Option B — CLI / Automation:** Pass flags to `setup-mcp.bat` (e.g. `--auto-build`, `--all`, `--print`, `--cli`) or run `tia.cmd config` directly:

```powershell
# Multi-version side-by-side (creates tia-portal-v19, tia-portal-v20, ... with zero conflict):
.\setup-mcp.bat --all --lang en

# Safe read-only mode (DEFAULT — recommended for inspecting existing projects):
.\tia.cmd config --lang en

# Enable Tier 1 offline project edits (live PLC remains locked):
.\tia.cmd config --allow-write --lang en

# Enable Tier 2 live PLC downloads/online writes (TEST BENCHES ONLY):
.\tia.cmd config --allow-write --allow-plc-download --lang en

# Print JSON / TOML snippet without modifying any host configuration file:
.\tia.cmd config --print --lang en

# Target a single host:
.\tia.cmd config --host cursor --lang en
```

Existing host config files are backed up as `*.bak` and other MCP servers are preserved. **Restart your AI client** after running `config`.

### What to Do Right After Running `setup-mcp.bat`

> **Important — You do NOT need to launch `tia.cmd` or `TiaMcpServer.exe` manually.**
> If you double-click `tia.cmd` (or run it with no subcommand) and see a black console waiting on `transport reading messages...`, **close it with `Ctrl+C`**. A `stdio` MCP server is **started automatically in the background by your AI client** when you chat with it.

1. **Close the `tia.cmd` window** if you left it open.
2. **Restart your AI client** (Cursor, Claude Desktop, Claude Code, VS Code, Windsurf, Cline, Codex…) so it loads the configuration written by `setup-mcp.bat`.
   - If your client was not auto-detected, run:
     ```powershell
     .\setup-mcp.bat --print --lang en
     ```
     and paste the printed JSON/TOML snippet into your client's MCP server configuration.
3. *(Optional, recommended for your first test)* **Open a project in TIA Portal** (V19, V20, or V21) as usual.
4. **Open a chat in your AI client and send a prompt**, for example:
   > *"Call `Bootstrap`, connect to TIA Portal, attach to the open project, and show me the device tree and PLC blocks."*
   - The first connection takes **~10–25 seconds** while attaching via Openness.
   - If the **TIA Portal Openness** security prompt appears, click **Yes** or **Yes to all**.
5. **When you want to allow offline project edits:** by default `setup-mcp.bat` registers the server in **safe read-only mode**. To enable offline project edits (while keeping live PLC downloads locked), run once:
   ```powershell
   .\setup-mcp.bat --allow-write --lang en
   ```
   and restart your AI client.

#### What is `tia.cmd` for then?

Only for **one-shot terminal commands** (always followed by a subcommand, with no AI client required):

```powershell
.\tia.cmd doctor --lang en                                  # Environment health check
.\tia.cmd describe "C:\path\project.ap19" --plc PLC_1       # Inspect project tree & PLC blocks
.\tia.cmd compile  "C:\path\project.ap19" --plc PLC_1       # Compile from console
.\tia.cmd gen my_project.yaml                               # Generate a project from YAML/JSON
.\tia.cmd patch changes.yaml                                # Patch an existing project
.\tia.cmd schema --lang en                                  # Print YAML/JSON field reference
```

### Safety Tiers Summary

| Mode | Flags / Env Vars | Offline Project Edits | Live PLC Downloads / Writes |
| :--- | :--- | :---: | :---: |
| **Tier 0 — Default** | *(none)* | Blocked | Blocked |
| **Hard Lock** | `--read-only` / `TIA_MCP_READ_ONLY=1` | Blocked *(overrides all)* | Blocked *(overrides all)* |
| **Tier 1 — Offline** | `--allow-write` / `TIA_MCP_ALLOW_WRITE=1` | Allowed | Blocked |
| **Tier 2 — Live PLC** | `--allow-plc-download` / `TIA_MCP_ALLOW_PLC_DOWNLOAD=1` | Requires Tier 1 | Allowed |

---

## 6. Usage Examples

### A. Natural-Language Prompts in Your AI Client

1. **First session (always start here):**
   > *"Call Bootstrap, connect to TIA Portal, open my project (or attach to the open one), and show me the project tree."*
2. **Bilingual tool discovery (`FindTools`):**
   - `FindTools("watch table")` or `FindTools("tabla de observación")`
   - `FindTools("cross reference")` or `FindTools("referencias cruzadas")`
   - `FindTools("read optimized DB")` or `FindTools("leer DB optimizado")`
   - `FindTools("button event")` or `FindTools("evento de botón")`
3. **Compile & diagnose:**
   > *"Compile PLC_1 and summarize every error and warning."*
4. **Call hidden (non-lite) tools:**
   The default `lite` profile lists core tools plus `FindTools` / `CallTool` so clients with tool-count limits (VS Code/Copilot 128, Windsurf 100) load cleanly. Pass `--full` only if your host supports all 239 tools.

### B. Declarative CLI (`tia`) — No AI Client Required

```powershell
# Optional: keep a headless TIA instance warm (~1s attach afterward):
.\scripts\prewarm.bat

# Inspect a project tree and PLC blocks:
.\tia.cmd describe "C:\Projects\MyLine\MyLine.ap21" --plc PLC_1

# Compile PLC and return exit code 0 (clean) or 1 (errors/unreadable):
.\tia.cmd compile "C:\Projects\MyLine\MyLine.ap21" --plc PLC_1

# Dry-run a project blueprint offline:
.\tia.cmd gen templates\project-blueprints\scaffold_spec_motor.json --dry-run

# Print YAML/JSON spec schema:
.\tia.cmd schema
```

### C. Inspect the Audit Log (`audit.jsonl`)

Every refused and non-read-only call is logged with secrets (`password`, `token`, `apiKey`, `secret`) redacted to `***`:

```powershell
Get-Content "$env:LOCALAPPDATA\TiaPortalMcp\audit.jsonl" -Tail 20
```

Customize the path with `--audit-log "C:\Logs\tia-audit.jsonl"` or disable with `--audit-log off`.

### D. Git Version Control (VCI — V20 / V21)

On TIA Portal V20/V21, ask your AI client to map your project to a VCI workspace and use `tools/vci-watch/` to auto-export on compile. See [version-control-git.md](version-control-git.md). *(On V19, the 5 VCI tools return a clear notice explaining they require V20/V21; use XML export instead.)*

### E. Verify Local Repository Quality (No Python Required)

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Run-LocalChecks.ps1
```

Runs hygiene (zero CJK/promo/binaries), dead-tool reference check, `Validate-Bundle.ps1 -Strict`, and all 801 offline unit tests.

---

## 7. Troubleshooting

| Symptom | Cause | Fix |
| :--- | :--- | :--- |
| `Openness user group: FAIL` | User not in `Siemens TIA Openness` (or hasn't re-logged in) | Run `tia.cmd doctor --fix`, then **sign out and back in** |
| `Attach did not return within 30s` | TIA Portal is showing a modal dialog (Openness access confirmation) | Switch to the TIA window, click **Yes / Yes to all**, and retry `Connect` |
| `NU1100` during `dotnet build` | Machine `NuGet.Config` has no sources | Use `scripts\Build-Server.ps1` (auto-adds `nuget.org`) or pass `-NuGetSource` |
| `MOTW` / blocked DLL warning | Folder came from a downloaded ZIP | Run `Get-ChildItem -Recurse . \| Unblock-File` in PowerShell |
| `ExportAsDocuments` fails on V19 | S7DCL text format was introduced in TIA V20 | Use XML export/import (`ExportBlock` / `ImportBlock`) on V19 |
| `ReadPlcSymbolsS7Plus` disabled | Default build is 100% MIT without LGPL-3.0 | Use `ReadPlcLiveValuesS7` / `ReadPlcLiveValuesOpcUa`, or rebuild with `-IncludeS7CommPlus` |
| `READ-ONLY MODE` / `PLC SAFETY LOCK` | Safe-by-default policy blocked a write/download | Pass `--allow-write` (offline) or `--allow-plc-download` (test PLC only) |
