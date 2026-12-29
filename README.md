<div align="center">

<img src="docs/assets/hero-banner.jpg" alt="TIA Portal Openness MCP v2.8.3" width="100%" />

# TIA Portal Openness MCP Server

**Drive Siemens TIA Portal V19, V20 & V21 from any AI client or declarative CLI — bilingual, source-built, MIT-licensed, and safe by default.**

**English** · [Español](README.es.md)

<p>
  <a href="CHANGELOG.md"><img src="https://img.shields.io/badge/Version-v2.8.3-009999?style=for-the-badge" alt="Version v2.8.3" /></a>
  <a href="LICENSE"><img src="https://img.shields.io/badge/License-MIT_(LGPL--3.0_opt--in)-10B981?style=for-the-badge" alt="License MIT" /></a>
  <img src="https://img.shields.io/badge/TIA_Portal-V19_%7C_V20_%7C_V21-0F766E?style=for-the-badge" alt="TIA Portal V19, V20 and V21" />
  <img src="https://img.shields.io/badge/Languages-English_%7C_Español-3B82F6?style=for-the-badge" alt="English and Spanish" />
</p>

<p>
  <a href="https://github.com/urtziDV/TIA_Portal_Openness_MCP/actions/workflows/validate.yml"><img src="https://github.com/urtziDV/TIA_Portal_Openness_MCP/actions/workflows/validate.yml/badge.svg" alt="validate-bundle" /></a>
  <a href="https://github.com/urtziDV/TIA_Portal_Openness_MCP/actions/workflows/offline-checks.yml"><img src="https://github.com/urtziDV/TIA_Portal_Openness_MCP/actions/workflows/offline-checks.yml/badge.svg" alt="offline-checks" /></a>
  <img src="https://img.shields.io/badge/C%23-.NET_4.8_%26_8+-512BD4?style=flat-square&logo=dotnet&logoColor=white" alt="C# .NET" />
  <img src="https://img.shields.io/badge/PowerShell-5.1_%26_7+-5391FE?style=flat-square&logo=powershell&logoColor=white" alt="PowerShell" />
  <img src="https://img.shields.io/badge/Python-3.x-3776AB?style=flat-square&logo=python&logoColor=white" alt="Python 3" />
  <img src="https://img.shields.io/badge/PLC-SCL_%7C_LAD_%7C_S7DCL-F59E0B?style=flat-square" alt="SCL LAD S7DCL" />
  <img src="https://img.shields.io/badge/Supply_Chain-Source--Only-0EA5E9?style=flat-square" alt="Source-Only" />
</p>

<p>
  <a href="#live-demos">Live Demos</a> ·
  <a href="#screenshots--architecture">Screenshots</a> ·
  <a href="#compatible-ai-clients--ides">IDEs & Clients</a> ·
  <a href="#quick-start">Quick Start</a> ·
  <a href="#two-tier-safety--audit-log">Safety</a> ·
  <a href="#tech-stack--languages">Tech Stack</a> ·
  <a href="#documentation-map">Docs</a>
</p>

</div>

---

> **Free, open-source, and source-only (`MIT`).** No license key, no telemetry, no commercial wrapper, and **no precompiled executables committed to Git**. Audit and build locally from source with `scripts\Build-Server.ps1`.

Control **Siemens TIA Portal V19, V20, or V21** from **Antigravity, DeepSeek Harness, Cursor, VS Code, Claude Desktop, Claude Code, Codex, Gemini CLI, Windsurf, Cline**, any custom HTTP MCP client, or directly from the built-in declarative **`tia` CLI** (`tia gen spec.yaml`).

---

## Live Demos

<p align="center">
  <img src="docs/assets/demo-wizard-setup.gif" alt="Visual 4-step Setup Wizard Demo" width="90%" /><br />
  <sub><i>4-step visual setup wizard (<code>setup-mcp.bat</code>): auto-detect TIA Portal, choose plain-language safety permissions, pick AI apps, and copy your first prompt — zero commands needed.</i></sub>
</p>

| Build from source & run `doctor` (`--lang es`) | Bilingual `FindTools`, PLC safety lock & `audit.jsonl` |
| :---: | :---: |
| <img src="docs/assets/demo-build-doctor.gif" alt="Build from source and doctor demo" width="100%" /> | <img src="docs/assets/demo-mcp-safety.gif" alt="Bilingual tool discovery, safety lock and audit log demo" width="100%" /> |
| *Reproducible 100% MIT build + `SHA256SUMS.txt` + localized environment check.* | *Spanish alias search, Tier 2 PLC download lock, and secret-redacted audit entry.* |

---

## Screenshots & Architecture

<table>
  <tr>
    <td width="50%" align="center">
      <img src="docs/assets/wizard-step1-pc.png" alt="Setup Wizard — Step 1: System Check" width="100%" /><br />
      <sub><b>Step 1 — Your PC:</b> Auto-detects TIA V19/V20/V21, local engine & Openness group.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/assets/wizard-step2-permissions.png" alt="Setup Wizard — Step 2: AI Permissions" width="100%" /><br />
      <sub><b>Step 2 — AI Permissions:</b> Plain-language Read-Only / Offline / Lab-PLC cards.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/assets/wizard-step3-apps.png" alt="Setup Wizard — Step 3: Compatible AI Apps" width="100%" /><br />
      <sub><b>Step 3 — AI Apps:</b> 10 auto-detected clients incl. Antigravity & DeepSeek Harness.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/assets/wizard-step4-apply.png" alt="Setup Wizard — Step 4: Apply & Quick Start" width="100%" /><br />
      <sub><b>Step 4 — Apply & Start:</b> Visual summary, one-click apply & copyable first prompt.</sub>
    </td>
  </tr>
  <tr>
    <td width="50%" align="center">
      <img src="docs/assets/screenshot-ide-mcp.jpg" alt="IDE with SCL block and MCP Assistant" width="100%" /><br />
      <sub><b>IDE Integration:</b> Edit SCL/LAD blocks alongside bilingual MCP tool calls in safe read-only mode.</sub>
    </td>
    <td width="50%" align="center">
      <img src="docs/assets/screenshot-safety-dashboard.jpg" alt="Two-tier operational safety and audit trail" width="100%" /><br />
      <sub><b>Two-Tier Safety Model:</b> Safe read-only by default, explicit opt-in for offline writes and live PLC downloads.</sub>
    </td>
  </tr>
</table>

<p align="center">
  <img src="docs/assets/architecture.svg" alt="TIA Portal Openness MCP v2.8.3 Architecture" width="100%" />
</p>

---

## Key Highlights

- **Bilingual English & Spanish (`--lang en|es`):**
  - Precedence: CLI `--lang` → `TIA_MCP_LANG` env var → OS UI culture (defaults to English).
  - `FindTools` matches natural keywords in **English and Spanish** (with or without accents, e.g. `"referencias cruzadas"`, `"tabla de observación"`, `"leer DB optimizado"`, `"evento de botón"`).
  - Default HMI text culture prefers `en-US` (or `es-ES` under `--lang es`).
  - TIA Portal cross-reference diagnostic nodes detected in **English, Spanish, and German**.
  - Zero Chinese text or paths anywhere in the repository (enforced by CI via `scripts/Check-NoChinese.py`).
- **Source-Only Supply Chain:**
  - Precompiled `runtime/` binaries and third-party OpenSSL `.dll` files are excluded from Git.
  - [`scripts/Build-Server.ps1`](scripts/Build-Server.ps1) compiles locally and writes `SHA256SUMS.txt` for every output binary.
- **239 Tools Across PLC, Hardware, HMI & Online Monitoring:**
  - [**239 tools**](manifest/tools-list.json) layered `[L0]`/`[L1]`/`[L2]`. The default `lite` profile exposes core tools plus `FindTools`/`CallTool` so hosts with strict tool caps (Copilot 128, Windsurf 100) load cleanly.
  - Three-version support for **TIA Portal V19**, **V20** (monolithic `Siemens.Engineering.dll`), and **V21** (split DLLs).
  - **S7DCL** textual format (`.s7dcl` + `.s7res`) and **Version Control Interface (VCI)** Git sync via `tools/vci-watch/`.
- **Visual No-Command Configurator (`setup-mcp.bat`):**
  - Double-clicking **`setup-mcp.bat`** opens a native bilingual Windows GUI (`scripts/Setup-McpGui.ps1`) to build the engine, add the `Siemens TIA Openness` group, choose safety permissions (Read-Only / Offline Write / Live PLC Download), tool profile (`lite`/`full`), language, audit log, and pick any of the **10** supported AI clients — **no terminal commands required**. CLI flags (`--print`, `--all`, `--auto-build`, `--allow-write`, `--cli`) remain supported for automation.
- **Universal Multi-Version Launchers & One-Click Auto-Build:**
  - Single universal **`tia.cmd`** and **`setup-mcp.bat`** covering **TIA Portal V19, V20, and V21** (auto-detects `--tia-major-version`, `TIA_MAJOR_VERSION`, or `.ap19/.ap20/.ap21` extensions — never silently falls back to another version).
  - **`setup-mcp.bat`** offers to compile from source automatically when no engine exists yet (or pass `--auto-build` for non-interactive setups), and **`--all` / `--versioned-name`** registers multiple versions side-by-side (`tia-portal-v19`, `tia-portal-v20`, `tia-portal-v21`) without conflicts.
- **Hardened Dependencies & Clean Builds:**
  - Patched **`YamlDotNet 18.1.2`** (`GHSA-r5w3-c3gf-w53h` fixed, `NU1903` resolved), **zero-warning build**, normalized line endings (`.gitattributes`), and automated **CycloneDX 1.5 SBOM** published on every release.
- **Honest CI:**
  - GitHub-hosted runners execute offline regression tests (**`828` assertions**, `.NET 8`), dead-tool reference checks, bundle validation, zero-CJK/zero-binary checks, and automated SBOM generation ([`.github/workflows/release-sbom.yml`](.github/workflows/release-sbom.yml)).
  - Real TIA Portal checks run via manual `workflow_dispatch` on your own Windows runner ([`.github/workflows/self-hosted-tia-e2e.yml`](.github/workflows/self-hosted-tia-e2e.yml)).

---

## Compatible AI Clients & IDEs

All **10** clients below are auto-detected, backed up (`*.bak`), and configured safely by **`setup-mcp.bat`** (or `tia.cmd config --host <alias>`):

| Client / IDE | Config File | Format | `--host` Alias |
| :--- | :--- | :--- | :--- |
| **Antigravity** | `~/.gemini/config/mcp_config.json` | JSON (`mcpServers`) | `agy` / `antigravity` |
| **DeepSeek Harness** | `~/.dsh/profiles/web/cordis.patch.yml` *(or `$DSH_HOME`)* | Cordis YAML (`@deepseek-ai/dsh-mcp-client`) | `dsh` / `deepseek` |
| **Cursor** | `~/.cursor/mcp.json` | JSON (`mcpServers`) | `cursor` |
| **VS Code** | `%APPDATA%\Code\User\mcp.json` | JSON (`servers`) | `vscode` |
| **Claude Desktop** | `%APPDATA%\Claude\claude_desktop_config.json` | JSON (`mcpServers`) | `claude` |
| **Claude Code** | `~/.claude.json` | JSON (`mcpServers`) | `claude-code` |
| **Codex** | `~/.codex/config.toml` | TOML (`[mcp_servers.*]`) | `codex` |
| **Gemini CLI** | `~/.gemini/settings.json` | JSON (`mcpServers`) | `gemini` |
| **Windsurf** | `~/.codeium/windsurf/mcp_config.json` | JSON (`mcpServers`) | `windsurf` |
| **Cline** | `%APPDATA%\Code\User\globalStorage\saoudrizwan.claude-dev\settings\cline_mcp_settings.json` | JSON (`mcpServers`) | `cline` |

> Use **`setup-mcp.bat --print`** to copy snippets for any other MCP client, and **`setup-mcp.bat --all`** on multi-version PCs to register `tia-portal-v19` / `tia-portal-v20` / `tia-portal-v21` side-by-side without overwriting each other. DeepSeek Harness blocks use `# BEGIN/END TIA-PORTAL-MCP: <key>` markers so existing plugins remain untouched.

---

## Tech Stack & Languages

| Language / Format | Files | Role in Repository |
| :--- | ---: | :--- |
| **C# (.NET Framework 4.8 / .NET 8+)** | 240 | Core MCP server, Siemens Openness integration, CLI engine, offline test suite |
| **Markdown (EN / ES)** | 64 | Bilingual documentation, manuals, runbooks, tool specs |
| **JSON / YAML** | 33 | Tool manifest, project blueprints, HMI/PLC templates, CI workflows |
| **SCL / S7DCL / S7Res / SimaticML XML** | 23 | PLC block examples, LAD cookbook, XML/SD templates |
| **Python 3** | 7 | CI hygiene gates (`Check-NoChinese.py`, `Check-DeadToolReferences.py`), VCI watcher |
| **PowerShell (5.1 / 7+)** | 6 | Reproducible build (`Build-Server.ps1`), bundle validator, task registration |
| **Batch / CMD** | 4 | Universal bilingual launchers (`tia.cmd`, `setup-mcp.bat`, `prewarm.bat`, `generate-project.bat`) |

---

## Quick Start

### Requirements
- Windows 10/11 (x64) + **.NET Framework 4.8** + **.NET SDK 8.0+**
- **TIA Portal V19, V20, or V21** installed **with the Openness component**
- Current Windows user in the local **`Siemens TIA Openness`** group (sign out and back in after adding)

### 1. Build from source (required)

```powershell
# Auto-detect every installed TIA Portal (V19/V20/V21) and build each into runtime\v<ver>\ (pure MIT):
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1

# Or build a single specific version:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 21
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 20
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -TiaVersion 19

# Optional: include LGPL-3.0 S7CommPlusDriver (requires user-supplied OpenSSL 3.x x64 DLLs):
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Build-Server.ps1 -IncludeS7CommPlus
```

Details & SHA-256 verification: [docs/build-from-source.md](docs/build-from-source.md).

### 2. Run environment diagnostics

```powershell
.\tia.cmd doctor            # English
.\tia.cmd doctor --lang es  # Spanish
.\tia.cmd doctor --fix      # Auto-add user to Siemens TIA Openness group (prompts UAC)
```

### 3. Configure visually (no commands needed) or via CLI

**Recommended — double-click `setup-mcp.bat`** to open the **bilingual visual configurator** (build, Openness group, TIA V19/V20/V21 side-by-side, safety permissions, tool profile, audit log, and all 10 AI clients: **Antigravity**, **DeepSeek Harness**, Cursor, VS Code, Claude Desktop, Claude Code, Codex, Gemini CLI, Windsurf & Cline).

Or run from the terminal if you prefer CLI flags:

```powershell
# Safe read-only mode (default):
.\tia.cmd config --lang en

# Enable offline project edits (live PLC remains locked):
.\tia.cmd config --allow-write

# Enable live PLC download/online edits (TEST BENCHES ONLY):
.\tia.cmd config --allow-write --allow-plc-download

# Print manual config snippet without modifying host files:
.\tia.cmd config --print
```

---

## Two-Tier Safety & Audit Log

| Tier | Flags / Env Vars | Offline Project Writes | Live PLC Download / Online Writes |
| :--- | :--- | :---: | :---: |
| **Tier 0 — Default** | *(none)* | Blocked | Blocked |
| **Hard Lock** | `--read-only` / `TIA_MCP_READ_ONLY=1` | Blocked *(overrides all)* | Blocked *(overrides all)* |
| **Tier 1 — Offline** | `--allow-write` / `TIA_MCP_ALLOW_WRITE=1` | Allowed | Blocked |
| **Tier 2 — Live PLC** | `--allow-plc-download` / `TIA_MCP_ALLOW_PLC_DOWNLOAD=1` | Requires Tier 1 | Allowed *(DownloadToPlc, GoOnline, WatchTable write)* |

Every refused and non-read-only call is appended to `%LOCALAPPDATA%\TiaPortalMcp\audit.jsonl` (customize with `--audit-log <path|off>`). Sensitive keys (`password`, `token`, `apiKey`, `secret`, etc.) are automatically redacted to `***`. See [docs/safety-and-licensing.md](docs/safety-and-licensing.md).

## Licensing: Pure MIT Default vs Optional LGPL-3.0

- **Default build (`-p:IncludeS7CommPlus=false`):** **100% MIT** — no LGPL-3.0 or OpenSSL binaries linked or required. Absolute S7 reads (`ReadPlcLiveValuesS7`) and OPC UA reads (`ReadPlcLiveValuesOpcUa`) remain fully available.
- **Opt-in build (`-p:IncludeS7CommPlus=true`):** links `S7CommPlusDriver.dll` (**GNU LGPL-3.0**) as a separate replaceable assembly for symbolic live reads of optimized S7-1200/1500 DBs (`ReadPlcSymbolsS7Plus`). See [third-party/NOTICE.md](third-party/NOTICE.md).

<details>
<summary><b>CLI Quick Path &amp; Offline Verification Commands</b></summary>

```powershell
# Prewarm a headless TIA instance (~1s attach afterward):
.\scripts\prewarm.bat

# Generate a project from a ready-made blueprint:
.\tia.cmd gen templates\project-blueprints\scaffold_spec_motor.json --dry-run

# Offline regression suite (console exe — use `dotnet run`, NOT `dotnet test`):
dotnet run --project tools/tiaportal-mcp/tests/TiaMcpServer.Tests/TiaMcpServer.Tests.csproj -c Release

# Strict bundle validation & version consistency:
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Validate-Bundle.ps1 -Strict

# Run all 4 local verification gates in one command (no Python required):
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Run-LocalChecks.ps1

# Generate CycloneDX 1.5 SBOM proving zero LGPL in default build:
python3 scripts/Generate-Sbom.py --out sbom-mit-default.cdx.json

# Dead-tool reference & zero-CJK/zero-binary hygiene gates:
python3 scripts/Check-DeadToolReferences.py
python3 scripts/Check-NoChinese.py
```

</details>

---

## Documentation Map

| Path | Description |
| :--- | :--- |
| [README.es.md](README.es.md) | Spanish README |
| [docs/installation-and-usage.md](docs/installation-and-usage.md) | **Complete installation & usage guide (V19/V20/V21)** |
| [docs/build-from-source.md](docs/build-from-source.md) | Building from source, SHA-256 verification, self-hosted CI |
| [docs/safety-and-licensing.md](docs/safety-and-licensing.md) | Two-tier safety lock, `audit.jsonl`, MIT vs LGPL-3.0 |
| [docs/CLI_quickstart.md](docs/CLI_quickstart.md) | Declarative `tia` CLI guide |
| [docs/overview-and-usage.md](docs/overview-and-usage.md) | Overview and usage guide |
| [docs/online-live-read-guide.md](docs/online-live-read-guide.md) | Live PLC read-only monitoring (S7 / OPC UA / optional S7CommPlus) |
| [docs/version-control-git.md](docs/version-control-git.md) | Git + Version Control Interface (VCI) workflow |
| [docs/hmi-unified-screen-spec-and-templates.md](docs/hmi-unified-screen-spec-and-templates.md) | WinCC Unified screen spec and templates |
| [docs/full-project-generation-runbook.md](docs/full-project-generation-runbook.md) | End-to-end project generation runbook |
| [tools/tiaportal-mcp/skill/SKILL.md](tools/tiaportal-mcp/skill/SKILL.md) | Primary MCP tool spec, layering, and traps |
| [manifest/tools-list.json](manifest/tools-list.json) | Static roster of all 239 tools |
| [manual/quickstart.md](manual/quickstart.md) | Quick start manual |
| [manual/openness-limitations.md](manual/openness-limitations.md) | Known Siemens Openness limitations |
| [manual/error-model.md](manual/error-model.md) | Error model and recovery |
| [manual/TIA_NL_INTENT_RECIPES.md](manual/TIA_NL_INTENT_RECIPES.md) | Natural-language to tool-sequence recipes |
| [third-party/NOTICE.md](third-party/NOTICE.md) | Third-party licenses & LGPL-3.0 notice (EN / ES) |
| [SECURITY.md](SECURITY.md) | Security policy & operational warnings |

## Standard MCP Loop (abbreviated)

```text
Bootstrap -> Connect -> CreateProject -> AddDeviceWithFallback -> AddHardwareCatalogDeviceWithProbe
-> ConnectDeviceNodesToProfinetSubnet -> GetProjectTree -> ValidateAutomationContext
-> PlcBuildAndImport(dryRun=true) -> PlcBuildAndImport(dryRun=false)
-> CompileAndDiagnosePlc -> EnsureUnifiedHmiConnection -> EnsureUnifiedHmiTagTable -> EnsureUnifiedHmiTag
-> EnsureUnifiedHmiScreen -> ApplyUnifiedHmiScreenDesignJson -> BindUnifiedHmiTagDynamization
-> EnsureUnifiedHmiButtonAction -> SaveProject -> Disconnect
```

---

<div align="center">
  <sub>
    Based on the MIT-licensed open-source <code>TIA_Portal_Openness_MCP</code> engine (see <a href="LICENSE">LICENSE</a>).<br />
    Siemens, TIA Portal, SIMATIC, STEP 7, and WinCC are trademarks of Siemens AG. This project is an independent open-source tool with no affiliation with or authorization from Siemens AG.
  </sub>
</div>
