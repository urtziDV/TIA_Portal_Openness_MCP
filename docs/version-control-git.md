# Put TIA Portal Projects in Git — Version Control Interface (VCI) Guide

> Applies to: TIA Portal **V21 and later** (VCI was introduced in V21). V20 and earlier do not expose this API.

TIA Portal projects are binary files that Git cannot diff, so "version control" historically meant saving piles of dated folders.
V21's Version Control Interface (VCI) solves this: a **workspace** is an ordinary directory containing one text file (`.xml` / SimaticML) per object — diffable, committable, and reviewable.

This MCP wraps the full cycle in a few commands with **no clicking required in the TIA Portal UI**.

---

## 30-Second Quickstart

Tell your AI:

```text
Put the current project into Git using workspace D:\repos\my-plc
```

The AI calls:

```text
CreateVersionControlWorkspace(workspaceName="git", folderPath="D:\repos\my-plc")
ConnectProjectToWorkspace(dryRun=false)          ← auto-connects the whole project; no manual clicking
SyncVersionControlWorkspace(direction="ProjectToWorkspace", dryRun=false)
```

Then inside that folder:

```bash
git init && git add -A && git commit -m "PLC program baseline"
```

**Done.** Whenever blocks change, ask which ones changed:

```text
GetVersionControlStatus(changedOnly=true)
→ A3_4_Hoist | Unequal | ...
```

Export and commit:

```text
SyncVersionControlWorkspace(direction="ProjectToWorkspace", dryRun=false)
git add -A && git commit -m "Fix hoist speed distribution"
```

---

## Five Tools

| Tool | Purpose | Tier |
|---|---|---|
| `CreateVersionControlWorkspace` | Create a workspace pointing to a folder (**recommended: your Git working tree**) | Standard |
| `ConnectProjectToWorkspace` | **Whole-project auto-enrollment**: walks the tree and connects all supported objects | Standard |
| `GetVersionControlWorkspaces` | List workspaces (name, disk path, connected object count) | Standard |
| `GetVersionControlStatus` | **Per-object compare**: which blocks differ from the text files (feeds changelog) | Standard |
| `SyncVersionControlWorkspace` `direction=ProjectToWorkspace` | Project → text (**export before committing**) | Standard |
| `SyncVersionControlWorkspace` `direction=WorkspaceToProject` | Text → project (**restore; overwrites blocks in the project**) | Write-back / Pro |

Write operations default to `dryRun=true` so they preview what will happen before you pass `dryRun=false`.

---

## Coverage: What VCI Manages and What It Cannot

**Supported:** FC / FB / OB / DB, PLC tag tables, PLC data types (UDTs) — i.e., **the entire program side**.

**Not supported:**
- **Hardware configuration** (devices, modules, subnets) — VCI does not support them (`GetSupportedFileFormats` reports unsupported). Keep `.ap21` backups or CAx/AML exports for hardware.
- **Know-how protected blocks** — TIA refuses export:
  `The block is know-how protected. Export is not possible.`
  Such blocks are explicitly listed in the result and never silently skipped.

`ConnectProjectToWorkspace` uses **coarse-grained-first** enrollment: it maps parent objects when supported instead of splitting further, and reports every unsupported object explicitly.

---

## Three Behaviors You Must Know

### 1. Compile After Editing Before Exporting

Modified blocks sit in an "inconsistent" state, and TIA refuses to export them:

```text
The block is inconsistent. Compile the block prior to export.
```

- **Detection** is unaffected: changes show up immediately even before saving.
- **Export** requires compilation first (in TIA UI or via `CompileSoftware`), then sync.

### 2. `Unequal` Does Not Always Mean Content Changed

Comparison is not purely content-based. Rewriting an identical file (e.g., `git checkout` / `git pull` changing timestamps) can still mark an object `Unequal`. **Check `git status` for real diffs before committing** to avoid empty commits.

### 3. Already-Equal Objects Cannot Be Force-Synced

Calling synchronize on a mapping whose compare status is `Equal` is rejected by TIA:

```text
Synchronize cannot be called on a workspace mapping that has a compare status of equal.
```

This tool **always skips `Equal` objects** and reports the skipped count.

---

## Git Configuration Tips for the Workspace

Exported files are **UTF-8 with BOM + CRLF**, and non-ASCII block names are common. Create `.gitattributes`:

```text
*.xml   text eol=crlf working-tree-encoding=UTF-8
*.s7dcl text eol=crlf working-tree-encoding=UTF-8
*.s7res text eol=crlf working-tree-encoding=UTF-8
```

Also run `git config core.quotepath false` so non-ASCII block names display cleanly in `git log --stat` instead of octal escapes.

---

## Want It Automated? See `tools/vci-watch/`

The repo includes a lightweight watcher: **when a program changes and compiles, it exports, updates a changelog, and runs `git commit` automatically.** It uses read-only/export tools only and is under 300 lines of code.
See [`tools/vci-watch/README.md`](../tools/vci-watch/README.md).

---

## Real-World Reference Numbers

A crane project (5 PLCs, 159 MB project):

| Operation | Count / Duration |
|---|---|
| Whole-project auto-connect | **345 objects**, ~165 s headless (~265 s with TIA GUI open) |
| Subsequent status check | 3–10 s (~80 s with GUI open) |
| Single-block export | ~2 s |
| Text repo size | 345 `.xml` files, ~22 MB |

2 objects failed to enroll, both reported explicitly: one inconsistent block (needed compile) and one know-how protected block.
