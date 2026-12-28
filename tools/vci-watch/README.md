# TIA VCI Watchdog

Automatically exports program changes from TIA Portal to text files, appends to a changelog, and commits to git — **with zero manual steps**.

## What It Does / Does Not Do

**Does**:
- Each cycle: checks if TIA Portal is running -> attaches to your open project -> asks VCI which blocks differ from the workspace files -> exports changes (`ProjectToWorkspace`) -> updates `CHANGELOG.md` -> runs `git commit`.
- If nothing changed -> **stays completely silent** and creates no empty commits.

**Never does** (read these three rules before editing):
1. **Never launches TIA Portal or opens a project.** If TIA is not running, it exits immediately. Your project is only ever Attached — hard boundary.
2. **Never writes into the project.** Runs `ProjectToWorkspace` only; never calls `WorkspaceToProject` or `SaveProject`. Saving is always your decision.
3. **Never compiles for you** (unless you explicitly enable `autoCompile` in `config.json`).

## Important Limitation: Modified Blocks Must Be Compiled Before Export

Per Siemens VCI rules, modified blocks are in an inconsistent state and VCI refuses to export them:
`The block is inconsistent. Compile the block prior to export.`

Therefore:
- **Detection**: Changes are detected immediately (even **before saving**, verified in testing).
- **Export / commit**: Requires the block to be compiled first. Once you compile in TIA Portal, the next watchdog cycle picks it up automatically.
- To automate compilation too, set `"autoCompile": true` and list `compileSoftwarePaths` in `config.json` (note: compiling is a write operation that modifies project state).

Additional limitations: **Know-how protected blocks cannot be exported** (VCI explicitly refuses them), so they cannot be placed under version control. **Hardware configuration is also unsupported by VCI** — only program-side objects (blocks / tag tables / UDTs) are tracked.

## Configuration (`config.json`)

```json
{
  "enginePath": "C:\\TIA_MCP\\runtime\\v21\\TiaMcpServer.exe",
  "tiaMajorVersion": 21,
  "workspaceFolder": "C:\\path\\to\\your-git-worktree",
  "workspaceName": "git",
  "gitAuthor": "tia-vci-watch <watch@local>",
  "autoCompile": false,
  "compileSoftwarePaths": ["PLC_1"]
}
```

`workspaceFolder` must be both a **VCI workspace** and a **git worktree**.
Run `ConnectProjectToWorkspace` once on the project side before starting the watchdog.

## Running

- Manual single cycle: `python watch.py`
- Scheduled task: `register-task.ps1` (registers a Windows Scheduled Task, default every 10 minutes); uninstall with `register-task.ps1 -Remove`
- Logs: `log\watch-YYYYMMDD.log` (filename recomputed each run so logs roll over cleanly at midnight)

## Verified Behavior (Real Project, 345 Objects)

- No changes -> no action, no commit (reverse sentinel verified)
- Modified in project **without saving** -> detected
- **Edited in TIA Portal UI and compiled -> auto-detected, exported, CHANGELOG updated, and committed** (field-tested by adding a line comment in TIA and compiling)
- Modified but uncompiled -> logged as pending compile, **no false error, no commit**
- After compile -> auto-exported + CHANGELOG updated + committed with real block diff
- VCI `Unequal` **does not guarantee content changed**: `git checkout`/`pull` rewriting unchanged files (new timestamp) also triggers `Unequal`, so the script checks `git status` for real diffs before committing.

## Resource Guardrails (Never Slows Down the Workstation)

Measured per-cycle cost (with TIA GUI open on a 345-object project):
**~81-95s with no changes; ~273s with export + commit**. Peak server memory ~72 MB, returning to baseline after exit.
A 10-minute interval never overlaps, and intervals below 5 minutes are not recommended.
Most time is spent querying Openness per object (the same check takes 3-10s on a headless instance; GUI contention accounts for the difference).

Six guardrails enforce low impact:
1. **Exits immediately if TIA is not running** — never launches TIA just to check.
2. **Lowers server priority to `BelowNormal`** so it never competes with your interactive TIA UI; scheduled task also runs at low priority (7).
3. **Single-instance lock**: skips the cycle if the previous run has not finished. Locks older than `lockTimeoutSeconds` (default 900s) are treated as stale and reclaimed.
4. **Hard timeout** (`cycleTimeoutSeconds`, default **600s**): reaper thread **actually terminates the server process**, not just logs a warning. Scheduled task adds a 15-minute execution limit on top.
5. **Stale self-cleanup**: stores its own server PID in `watch.state.json` and verifies the command line before terminating a hung previous run. **Never kills by process name** — other MCP client sessions may run the same executable.
6. **No orphan headless TIA instances**: kills only TIA processes whose parent PID is this run's server; your own GUI (parent `explorer`) is never touched.

Pause / resume / uninstall:
```powershell
Disable-ScheduledTask TiaVciWatch       # pause temporarily
Enable-ScheduledTask  TiaVciWatch       # resume
.\register-task.ps1 -Remove             # uninstall
.\register-task.ps1 -IntervalMinutes 30 # change interval
```

## Backoff: Why It Does Not Stay Attached to TIA (2.5.1)

A common mistake in polling automation is retrying a **persistent bad state** as if it were a transient failure.

Real incident: 11 modified blocks were left uncompiled. Every cycle flagged them as changed and failed export with `The block is inconsistent` — retries could never succeed until compiled. With a 2-minute interval and a 533s cycle, the watchdog stayed attached almost continuously.

Three gates prevent this:

| Gate | Parameter | Purpose |
|---|---|---|
| Pending-compile backoff | `pendingCompileCooldownMinutes` (default 30) | When every failure in a cycle is "inconsistent/uncompiled", stops retrying during cooldown. Cleared as soon as the **project directory changes** (compiling writes `XRef\`), not merely when a timer expires |
| Minimum full-check interval | `minFullCheckMinutes` (default 10) | Prevents long cycles from running back-to-back |
| Fallback full check | `forceFullCheckMinutes` (default 60) | Periodically runs a full check even when no directory timestamp signal changed |

When idle, each run exits in **0.37 seconds** without starting the server. Recommended scheduled interval: **5-10 minutes**.

> Rule of thumb: **Any failure where retrying cannot change the outcome must back off, and the backoff release condition must depend on an external state change.**

## How It Detects Whether TIA Is Open (2.5.2)

**It does not count raw `Siemens.Automation.Portal.exe` processes.** Up to three kinds run simultaneously:

| Process | Command-line signature | Counts as user-open TIA? |
|---|---|---|
| GUI opened by double-clicking `.apXX` | Project path only | Yes |
| Background helper spawned by that GUI | `-bootstrapper=...BackgroundProcessBootStrapper` + `-processId=<GUI PID>` | No |
| Headless instance spawned by another Openness client | `-bootstrapper=...Openness.Loader.BootStrapper` | No |

One open GUI actually spawns 3 processes. Counting raw processes causes two bugs:
1. Overcounting (1 open project looks like 3).
2. **Self-sustaining spin**: a leftover headless instance makes the watchdog think TIA is open -> starts server -> no attachable project -> spawns another headless instance -> hits 600s timeout -> repeats indefinitely.

Two checks eliminate this:
- **Before starting the server**: ignore any process whose command line contains `-bootstrapper=`.
- **Before calling `Connect`**: call `ListPortalProcessProjects` (read-only probe of already-running processes; never launches TIA) to confirm a project is actually open.

**Orphan sweep**: if the 15-minute task limit kills Python before `finally` executes, recorded PIDs in `watch.state.json` are verified on the next run against `Openness.Loader.BootStrapper` in their full command line before being terminated — never affecting the user's GUI.
