# MCP Full E2E Verify (Verification Assets)

This directory provides **LAD / SCL / Tag** import samples for verifying the MCP import and compile pipeline inside an **existing project**, independent of the main project generated from the **`full_plc_hmi_project.json`** blueprint.

## Relationship to Skill Cookbooks

| Location | Purpose |
|------|------|
| `templates/mcp-full-e2e-verify/` | Bundle acceptance tests: fixed relative paths for easy scripting and documentation references |
| `tools/tiaportal-mcp/skill/lad-cookbook/`, `scl-cookbook/` | Same-named example sources referenced by SKILL documentation; keep consistent with verification blocks |

Use **absolute paths** when calling **`ImportBlock`** / **`ImportPlcExternalSource`**. Do **not** import the same FC/FB name twice or a name conflict error will occur (delete the external source or block first before re-importing).

## Recommended Order (PLC)

1. Tag tables (if `import/*.xml` exists)
2. XML files under `plc/blocks/` (by dependency: FCs first, then FBs containing instances)
3. `plc/scl/*.scl`: import as external source, then call **`GenerateBlocksFromExternalSource`**
4. **`CompileAndDiagnosePlc`**

See **`tools/tiaportal-mcp/skill/SKILL.md`** §9–§11 (LAD), §10 (SCL DSL), and §14 (external SCL).
