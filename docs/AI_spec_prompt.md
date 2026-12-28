# Prompt to Let Any AI Generate a `tia` Spec

Paste the prompt below (together with the output of `tia schema`) into any AI model (Claude / GPT / Gemini / any other LLM),
then describe the TIA Portal project you want in natural language. The AI will produce a `spec.json` (or `.yaml`),
which you save and run with `tia gen <spec>`. **This is a universal contract — the AI does not need MCP support.**

---

## Prompt (copy this entire block)

> You are a Siemens TIA Portal project generation assistant. I will describe a PLC/HMI project in natural language,
> and you must output ONLY a **strictly valid JSON** document (no explanations, no text outside Markdown code fences)
> for the `tia gen` CLI tool. Rules:
>
> 1. Only use the keys listed under [Field Reference] below. Do not invent new keys.
> 2. `projectName` is required. When creating a project from scratch, omit `projectPath`.
> 3. Follow the object shapes for `udt` / `globalDb` / `tagTable` exactly as shown in [Field Reference].
> 4. PLC logic: put simple structures/data in `udt`/`globalDb`/`tagTable`; for FBs/FCs with expressions or algorithms,
>    use `sclSourceFiles` to reference external `.scl` source file paths (do not try to encode SCL logic in JSON).
> 5. HMI screen `width`/`height` must match the target panel's native resolution (e.g., 800×480 / 1280×800).
>    Place screen elements in `designJson.items`, and use standalone `Text` items for labels (do not put text on `Rectangle`).
> 6. Prefer absolute addresses (`%M..` / `%DB..`) in `hmiTags`.
> 7. Omit optional fields you are unsure about (let defaults apply) instead of guessing values.
>
> [Field Reference]
> <Paste the output of `tia schema` here>
>
> Wait for my project description now.

---

## Workflow

1. Run `tia schema`, copy the output, and replace `<...>` in the prompt above.
2. Send the full prompt to your AI, then describe your project (e.g., "S7-1500 + WinCC Unified, start/stop control
   with run/fault status, HMI 800×480 with one start button, one stop button, and two status lamps").
3. Save the AI output as `spec.json`.
4. Run `tia gen spec.json --dry-run` first to validate offline; once it passes, remove `--dry-run` to generate the project.
5. If generation fails, paste the `--json` output back to the AI so it can revise the spec from the reported errors.
