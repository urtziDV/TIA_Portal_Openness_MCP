# Project Blueprints

This directory stores complete project generation blueprints.

| File | Purpose |
|---|---|
| `full_plc_hmi_project.json` | Master recipe for creating a PLC + WinCC Unified project, covering hardware, PLC, HMI, button actions, dynamizations, and acceptance criteria. |

**Self-check:** Run `scripts\Validate-Bundle.ps1` from the bundle root to confirm all paths listed in `requiredBundleFiles` exist and all JSON parses cleanly.

Usage rules:

1. Read the root `README.md`, `tools/tiaportal-mcp/skill/SKILL.md`, and this blueprint first.
2. The first MCP tool to call is `Bootstrap`.
3. All project, software, and device paths must come from TIA readback.
4. For PLC writes, run dryRun first, then perform the real import.
5. For HMI, create the connection and tags first, then screens, and finally bind actions and dynamizations.
6. Compile and read back key objects before saving the project.
