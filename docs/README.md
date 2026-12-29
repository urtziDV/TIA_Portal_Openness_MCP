# Documentation Guide (Start Here)

> Just want to get running? Return to the root [`README.md`](../README.md) (or [`README.es.md`](../README.es.md) in Spanish) and follow the quickstart steps — you do not need to read everything here.
> This index points you to the right file **by role**.

## Engineer — Zero-Code Project Generation / Patching (CLI Route)

1. [`CLI_quickstart.md`](CLI_quickstart.md) — `tia gen / patch / compile / doctor` subcommands and exit codes
2. [`AI_spec_prompt.md`](AI_spec_prompt.md) — prompt to copy into any AI to produce a spec ready for `tia gen`
3. Ready-to-use templates: `../templates/project-blueprints/` (start/stop and motor specs)

## Connecting an AI Client (Cursor / Claude / VS Code — MCP Route)

1. [`installation-and-usage.md`](installation-and-usage.md) — **full step-by-step installation, build, AI registration & usage guide (V19/V20/V21)**
2. Root `README.md` setup steps — double-click the universal `setup-mcp.bat` (auto-detects V19/V20/V21; `--all` registers side-by-side without conflict)
3. [`overview-and-usage.md`](overview-and-usage.md) — client config file locations, manual setup, and FAQ
4. [`mcp-ide-and-tool-visibility.md`](mcp-ide-and-tool-visibility.md) — why an IDE may show fewer tools (client cache/limits or lite mode, not a stripped package)

## AI Agent Driving This MCP / Authoring Specs

1. `../tools/tiaportal-mcp/skill/SKILL.md` — **primary spec** (tool tiers, parameter pitfalls, LAD/SCL boundaries)
2. [`scl-instruction-library.md`](scl-instruction-library.md) / [`lad-instruction-library.md`](lad-instruction-library.md) — instruction reference libraries
3. [`full-project-generation-runbook.md`](full-project-generation-runbook.md) — step-by-step manual flow (prefer `ScaffoldProject` first; use this runbook for troubleshooting)
4. [`hmi-plc-tag-binding-and-addressing.md`](hmi-plc-tag-binding-and-addressing.md) / [`hmi-connection-driver-matrix.md`](hmi-connection-driver-matrix.md) / [`hmi-unified-screen-spec-and-templates.md`](hmi-unified-screen-spec-and-templates.md) — HMI trio
5. [`online-live-read-guide.md`](online-live-read-guide.md) — read-only live online monitoring

## Troubleshooting

1. Run `tia.cmd doctor` (`--fix` adds the Openness Windows user group)
2. [`../manual/error-model.md`](../manual/error-model.md) — error model and exception metadata
3. [`../manual/openness-limitations.md`](../manual/openness-limitations.md) — what Openness **cannot** do

## Reference & Index (lookup as needed)

- [`tool-capability-matrix.md`](tool-capability-matrix.md) — full tool capability matrix (static snapshot; runtime `tools/list` is authoritative)
- [`../manifest/tools-list.json`](../manifest/tools-list.json) — tool list snapshot
- [`basic-plc-template-library.md`](basic-plc-template-library.md) / [`plc-network-patterns-expanded.md`](plc-network-patterns-expanded.md) / [`optional-reference-materials.md`](optional-reference-materials.md)
- [`../manual/TIA_NL_INTENT_RECIPES.md`](../manual/TIA_NL_INTENT_RECIPES.md) — natural-language → tool sequence recipes
- [`server-maturity-roadmap.md`](server-maturity-roadmap.md) / [`verify-low-barrier-features.md`](verify-low-barrier-features.md) — roadmap and verification notes

> Historical note: `../manual/quickstart.md` overlaps with the root `README.md`; treat the **root `README.md`** as authoritative.
