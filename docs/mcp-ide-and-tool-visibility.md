# MCP and IDE: Bundle Boundary Notes

This package is **not tied to any single IDE** (Cursor, VS Code, Claude Desktop, or custom HTTP clients all work).
It speaks two standard transports: **stdio** (child-process JSON-RPC) and **HTTP** (full MCP session); see `tools/tiaportal-mcp/skill/SKILL.md` §2.

## 1. Authoritative Source for the Tool List

| Source | Role |
|---|---|
| **`manifest/tools-list.json`** | Offline snapshot for search, cross-references, and CI validation. |
| **`tools/list` returned by a running `TiaMcpServer`** | **Authoritative**: reflects the actually loaded assembly; names/parameters may differ slightly from the static snapshot. |

Any properly connected MCP client can enumerate the **full** toolset (via `FindTools`/`CallTool` in default lite mode, or directly in full mode).

## 2. What "IDE Truncation" Means (not a bundle defect)

Some IDEs expose only a **cached or pre-generated JSON descriptor** on disk to the model for autocomplete/validation. If that descriptor is **out of sync with the server binary**, the model sees **missing tools** even though the **same executable exposes the full roster** in other clients or via CLI.

**Options to resolve:**

1. Cross-check actual requirements against **`manifest/tools-list.json`** and **`docs/tool-capability-matrix.md`**;
2. **Refresh / re-register** the MCP server in your client so cached descriptors match the current `TiaMcpServer.exe`;
3. Call **`tools/list`** directly against the running server to capture an up-to-date tool inventory.

## 3. Relationship to Other Docs

- Tool names in `README.md` and `full-project-generation-runbook.md` follow the **bundle manifest + SKILL**.
- If your IDE claims a tool does not exist, **suspect a stale client descriptor first** (or check `FindTools` when lite mode is active).
