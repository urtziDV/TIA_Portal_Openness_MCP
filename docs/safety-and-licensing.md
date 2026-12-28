# Operational Safety & Licensing Guide

[English](safety-and-licensing.md) · [Español](es/safety-and-licensing.md)

## 1. Two-Tier Operational Safety (Safe by Default)

Driving TIA Portal through an AI assistant carries real physical risk if a generated project or command touches production hardware. This server enforces **safe read-only operation by default** in code (inside both the outermost tool wrapper and `CallTool`).

| Mode | Flags / Env Vars | Offline Project Writes | Live PLC Downloads / Online Writes |
|---|---|---|---|
| **Default (safe)** | *(none)* | **Blocked** | **Blocked** |
| **Forced lock** | `--read-only` / `TIA_MCP_READ_ONLY=1` | **Blocked** (overrides all opt-ins) | **Blocked** (overrides all opt-ins) |
| **Tier 1 (offline)** | `--allow-write` / `TIA_MCP_ALLOW_WRITE=1` | Allowed | **Blocked** |
| **Tier 2 (live PLC)** | `--allow-plc-download` / `TIA_MCP_ALLOW_PLC_DOWNLOAD=1` | Requires Tier 1 for offline writes | Allowed (`DownloadToPlc`, `GoOnline`, `SetWatchTableModifyValue`, reflective `allowWrite=true`) |

### Audit Trail (`audit.jsonl`)

All **refused** calls and all **non-read-only** calls (Tier 1 & Tier 2) are appended as structured JSON Lines to:

```text
%LOCALAPPDATA%\TiaPortalMcp\audit.jsonl
```

Override the path with `--audit-log <path>` (or `TIA_MCP_AUDIT_LOG=<path>`), or disable explicitly with `--audit-log off`.

Each line records:
- `timestampUtc`, `tool`, `tier` (`read-only` / `project-write` / `plc-live`), `decision` (`allowed` / `refused`), `outcome` (`ok` / `error` / `refused`), `durationMs`
- `reason` (when refused or errored)
- `args` with sensitive keys (`password`, `passwd`, `secret`, `token`, `apiKey`, `api_key`, `credential`, `key`) automatically redacted to `***`

### Plant Safety Checklist

- Always test against a **copy** of the project first (`Save As`).
- Never enable `--allow-plc-download` against live production machinery.
- Keep `tia config` in default read-only mode on shared engineering workstations.
- Review `audit.jsonl` periodically after commissioning sessions.
- Treat AI-generated PLC logic as **untrusted code** until compiled, peer-reviewed, and tested on PLCSIM or a bench CPU.

## 2. Licensing: MIT Default vs Optional LGPL-3.0

The core repository is licensed under the **MIT License** ([../LICENSE](../LICENSE)).

| Component | Default Build (`IncludeS7CommPlus=false`) | Opt-in Build (`IncludeS7CommPlus=true`) |
|---|---|---|
| `TiaMcpServer.exe` | **MIT** | MIT (dynamically references LGPL assembly) |
| `Sharp7` (S7 absolute read) | MIT / LGPL-free (NuGet) | Included |
| `Workstation.UaClient` (OPC UA) | MIT (NuGet) | Included |
| `S7CommPlusDriver.dll` | **Not compiled / not shipped** | **GNU LGPL-3.0** (separate DLL) |
| `Zlib.net` (inside `S7CommPlusDriver`) | **Not compiled / not shipped** | BSD-style |
| OpenSSL 3.x x64 DLLs | **Not required / not shipped** | Apache License 2.0 (user-supplied) |

If you redistribute a proprietary product containing the opt-in `IncludeS7CommPlus=true` build, you must comply with **GNU LGPL-3.0** (keep `S7CommPlusDriver.dll` dynamically linked and replaceable, ship its source under `tools/tiaportal-mcp/vendor/S7CommPlusDriver/`, include `third-party/NOTICE.md`, and list modifications). Using the **default build** avoids LGPL-3.0 entirely.
