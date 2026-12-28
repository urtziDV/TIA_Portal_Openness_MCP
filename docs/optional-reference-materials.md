# Optional Reference Materials (External `reference` Directory)

This repository/bundle stays **size-controlled** and does not ship large Siemens sample projects. If you maintain external sample projects, place them alongside or above the repository:

`...\TIA_MCP\reference\`

Typical contents (examples):

| Content | Typical Use |
|---|---|
| `Siemens Standard Template V5_V21\*.ap21` | Open in TIA Portal to **compare** PLC alarm, drive, and library organization; copy blocks/snippets into MCP-generated projects and recompile. |
| `HMI_Template_Suite_WinCC_Unified_V18\*.al21` / `*_V21` | **Official WinCC Unified template suite**: study **screen layouts, styling, and control compositions**. `templates/hmi/*.json` in this repo is a simplified, scriptable subset inspired by these patterns. |
| `XM_Mxxxx_*_V21\*.ap21` | Full production-line / multi-HMI reference: **devices & networks**, multiple runtimes, routing. |

## Recommended Workflow

1. Open reference `.ap21` projects **separately** in TIA Portal — do **not** mix them into the same unsaved session that MCP is modifying.
2. To reuse blocks: copy via TIA/libraries or **export XML** and import via `ImportBlock`.
3. To reuse HMI styling: record color values and spacing from the reference project and apply them to `designJson` or your own templates.

## Relationship to Included Templates

- `templates/hmi/*.json`: flat `designJson` files that **MCP can apply repeatedly** for automation.
- `.ap21`/`.al21` under `reference`: golden reference projects **maintained manually in TIA Portal**, not meant for full-package scripted import.
