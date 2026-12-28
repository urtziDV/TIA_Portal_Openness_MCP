# Quick Start — TIA Portal MCP (Bundle Edition)

This document matches the root **`README.md`** (and **`README.es.md`**): prebuilt bundles ship **`TiaMcpServer.exe`**, so you generally do **not** need to run `dotnet build` unless developing or modifying the server from source.

---

## 1. Prerequisites

- **Windows**, **.NET Framework 4.8**
- **TIA Portal** (**V21** recommended; other major versions depend on matching PublicAPI assemblies)
- User belongs to the **`Siemens TIA Openness`** Windows group: `whoami /groups | findstr Openness`
- Environment variable **`TiaPortalLocation`** pointing to the Portal install root, e.g.:
  `D:\app\TIA21\Portal V21` or `C:\Program Files\Siemens\Automation\Portal V21`
- Approve the **Openness** access dialog in TIA Portal on first connect

---

## 2. Bundle sanity check (offline)

From the repository / bundle root (folder containing `README.md`):

```powershell
powershell -NoProfile -ExecutionPolicy Bypass -File .\scripts\Validate-Bundle.ps1
```

---

## 3. Wire MCP — **stdio recommended**

Copy `cursor-mcp.example.json` into your client config. Set `command` to the **absolute path** of:

`tools\tiaportal-mcp\src\TiaMcpServer\bin\Release\net48\TiaMcpServer.exe` (or `runtime\v21\TiaMcpServer.exe` in a git clone)

Restart the client. First automation calls: **`Bootstrap`** → **`Connect`** → **`GetProjectTree`**.

**Static docs shipped in this bundle:**

- `manifest/tools-list.json` — tool names / layers
- `docs/tool-capability-matrix.md` — capability matrix

When the server is running, **`tools/list`** (or your client's tool picker) is the **authoritative** runtime roster — counts may vary slightly across builds.

---

## 4. HTTP transport (advanced)

```powershell
TiaMcpServer.exe --transport http --http-prefix http://127.0.0.1:8765/ --http-api-key <secret>
```

- **`GET /mcp/health`** — liveness only
- **`POST /mcp`** — full **MCP JSON-RPC session** (not a bare single `tools/call`). Custom scripts must implement the MCP protocol (initialize, session/SSE as required). See **`tools/tiaportal-mcp/skill/SKILL.md`** §2.

---

## 5. First checks inside TIA session

Ask your assistant to run:

1. `RunCapabilitySelfTest` — environment smoke test
2. With a project open: `Connect` → `AttachToOpenProject` or create via `CreateProject` → `GetProjectTree`

---

## 6. What Openness cannot do

CPU RUN/STOP read/write, diagnostic buffer, and selective force-clearing as discrete runtime operations — see **`openness-limitations.md`**. Prefer **OPC UA** for runtime data.

---

## 7. Troubleshooting

| Symptom | Fix |
|---|---|
| `TIA Portal not running` | Start TIA first |
| Empty tree | Open a project or use `CreateProject` / `AttachToOpenProject` |
| Openness denied | Windows group + TIA authorization dialog |
| MCP HTTP hangs | Do not use naked POST; use a stdio client or full MCP client |

More: **`error-model.md`**. Natural-language recipes: **`TIA_NL_INTENT_RECIPES.md`**.
