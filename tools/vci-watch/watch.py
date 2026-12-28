# -*- coding: utf-8 -*-
"""TIA VCI Watchdog -- automatically exports TIA Portal program changes to text, updates CHANGELOG, and commits to git.

One run = one cycle, then exits (invoked periodically by Windows Task Scheduler or loop.cmd).
Even if a run hangs, it does not leave a long-lived process holding TIA Portal open.

Hard rules (read before editing):
1. **Never launch TIA Portal or open a project.** If TIA is not running, or running with no open project,
   exit silently. Only Attach to the engineer's open project.
2. **Never write into the project.** Only run ProjectToWorkspace (writing text files).
   Never call WorkspaceToProject or SaveProject -- saving is always the engineer's choice.
3. **Commit only real changes.** Stay silent and produce no empty commits when nothing changed.
4. Log to log/, appending per run; on failure, log the error and exit with a non-zero code.
"""

import datetime
import io
import json
import os
import queue
import subprocess
import sys
import threading
import time

HERE = os.path.dirname(os.path.abspath(__file__))
CONFIG = os.path.join(HERE, "config.json")
LOGDIR = os.path.join(HERE, "log")


def log(msg):
    os.makedirs(LOGDIR, exist_ok=True)
    # Recompute filename each call so long runs roll over cleanly at midnight.
    path = os.path.join(LOGDIR, "watch-%s.log" % datetime.datetime.now().strftime("%Y%m%d"))
    line = "[%s] %s" % (datetime.datetime.now().strftime("%Y-%m-%d %H:%M:%S"), msg)
    with io.open(path, "a", encoding="utf-8") as f:
        f.write(line + "\n")
    # Under pythonw.exe (used by Task Scheduler to avoid a console window), sys.stdout is None.
    if sys.stdout is not None:
        try:
            print(line)
        except Exception:
            pass


# On Windows, launching console binaries from a windowless parent (pythonw) flashes a console window
# unless CREATE_NO_WINDOW is passed on every Popen/run call.
NO_WINDOW = getattr(subprocess, "CREATE_NO_WINDOW", 0x08000000)

LOCK = os.path.join(HERE, "watch.lock")
STATE = os.path.join(HERE, "watch.state.json")


def ps(cmd):
    """Run a PowerShell snippet and return stripped stdout."""
    p = subprocess.run(["powershell", "-NoProfile", "-Command", cmd],
                       capture_output=True, text=True, encoding="utf-8", errors="replace",
                       creationflags=NO_WINDOW)
    return (p.stdout or "").strip()


def kill_pid(pid, why):
    if not pid:
        return
    ps("Stop-Process -Id %d -Force -ErrorAction SilentlyContinue" % int(pid))
    log("Terminated process %s (%s)" % (pid, why))


def read_state():
    try:
        return json.load(io.open(STATE, encoding="utf-8"))
    except Exception:
        return {}


def write_state(d):
    io.open(STATE, "w", encoding="utf-8").write(json.dumps(d, ensure_ascii=False))


def cleanup_stale(engine_exe):
    """Clean up a hung server left from the previous run. Match ONLY our recorded PID + command line;
    never kill by process name because other MCP client sessions may run the same executable."""
    st = read_state()
    pid = st.get("enginePid")
    if not pid:
        return
    cmd = ps("(Get-CimInstance Win32_Process -Filter \"ProcessId=%d\" -EA SilentlyContinue).CommandLine" % int(pid))
    if cmd and engine_exe.lower() in cmd.lower() and "tia-vci-watch" not in cmd.lower():
        # Command line matches, confirming this PID has not been reused by Windows.
        kill_pid(pid, "stale server from previous run")
    st = read_state()
    st.pop("enginePid", None)
    write_state(st)


def kill_orphan_tia(engine_pid):
    """Never leave a TIA Portal instance spawned by our server. Kill only processes whose ParentProcessId
    matches our server PID; never touch the user's GUI (parent is explorer).

    Record PIDs in state before killing: if the scheduled task's 15-minute limit kills Python before
    finally executes, sweep_recorded_tia() cleans them up on the next run."""
    out = ps("Get-CimInstance Win32_Process -Filter \"Name='Siemens.Automation.Portal.exe'\" | "
             "Where-Object { $_.ParentProcessId -eq %d } | Select-Object -Expand ProcessId" % int(engine_pid))
    pids = [int(l.strip()) for l in out.splitlines() if l.strip().isdigit()]
    if not pids:
        return
    st = read_state()
    st["spawnedTiaPids"] = sorted(set(st.get("spawnedTiaPids", []) + pids))
    write_state(st)
    for pid in pids:
        kill_pid(pid, "headless TIA spawned by this cycle")
    st = read_state()
    st["spawnedTiaPids"] = [p for p in st.get("spawnedTiaPids", []) if p not in pids]
    write_state(st)


def sweep_recorded_tia():
    """Clean up any headless TIA instances recorded in a previous run that did not exit cleanly.

    Only kills processes whose command line contains Openness.Loader.BootStrapper --
    PIDs may be reused, and the user's interactive GUI does not carry -bootstrapper."""
    st = read_state()
    pids = st.get("spawnedTiaPids") or []
    if not pids:
        return
    for pid in list(pids):
        cmd = ps("(Get-CimInstance Win32_Process -Filter \"ProcessId=%d\" -EA SilentlyContinue).CommandLine" % int(pid))
        if cmd and "siemens.automation.portal.exe" in cmd.lower() and "openness.loader.bootstrapper" in cmd.lower():
            kill_pid(pid, "leftover headless TIA from previous run")
    st = read_state()
    st.pop("spawnedTiaPids", None)
    write_state(st)


class Engine(object):
    """Drive the MCP server as a stdio subprocess."""

    def __init__(self, exe, tia_version):
        self.p = subprocess.Popen(
            [exe, "--tia-major-version", str(tia_version), "--profile", "full", "--logging", "0"],
            stdin=subprocess.PIPE, stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, bufsize=0,
            creationflags=NO_WINDOW)
        # Drop priority to BelowNormal so background checks do not compete with the interactive TIA UI.
        try:
            ps("(Get-Process -Id %d).PriorityClass = 'BelowNormal'" % self.p.pid)
        except Exception:
            pass
        self.id = 0
        self.q = queue.Queue()
        threading.Thread(target=self._reader, daemon=True).start()
        self._send("initialize", {"protocolVersion": "2024-11-05", "capabilities": {},
                                  "clientInfo": {"name": "tia-vci-watch", "version": "1"}})
        self._send("notifications/initialized", {}, notify=True)

    def _reader(self):
        buf = b""
        while True:
            ch = self.p.stdout.read(1)
            if not ch:
                self.q.put(None)
                return
            if ch == b"\n":
                line = buf.decode("utf-8", "replace").strip()
                buf = b""
                if line:
                    try:
                        self.q.put(json.loads(line))
                    except ValueError:
                        pass
            else:
                buf += ch

    def _send(self, method, params=None, notify=False, timeout=600):
        msg = {"jsonrpc": "2.0", "method": method}
        if params is not None:
            msg["params"] = params
        if not notify:
            self.id += 1
            msg["id"] = self.id
        self.p.stdin.write((json.dumps(msg) + "\n").encode("utf-8"))
        self.p.stdin.flush()
        if notify:
            return None
        want = self.id
        deadline = time.time() + timeout
        while time.time() < deadline:
            m = self.q.get(timeout=timeout)
            if m is None:
                raise RuntimeError("Server process exited")
            if m.get("id") == want:
                return m
        raise RuntimeError("Timed out waiting for %s" % method)

    def call(self, name, **kwargs):
        r = self._send("tools/call", {"name": name, "arguments": kwargs})
        if "error" in r:
            raise RuntimeError("%s: %s" % (name, json.dumps(r["error"], ensure_ascii=False)))
        texts = [c["text"] for c in r.get("result", {}).get("content", []) if c.get("type") == "text"]
        raw = "\n".join(texts)
        try:
            return json.loads(raw)
        except ValueError:
            return {"message": raw, "items": []}

    def close(self):
        try:
            self.p.terminate()
        except Exception:
            pass


def sh(args, cwd=None):
    p = subprocess.run(args, cwd=cwd, capture_output=True, text=True,
                       encoding="utf-8", errors="replace", creationflags=NO_WINDOW)
    return p.returncode, (p.stdout or "").strip(), (p.stderr or "").strip()


def user_tia_sessions():
    r"""Count engineer-opened TIA Portal GUI sessions (NOT raw Portal.exe count).

    Up to three types of Portal.exe processes may run simultaneously; only type 1 counts:
      1. GUI opened by double-clicking .apXX -- project path only, no -bootstrapper.
      2. Background helper spawned by that GUI (HMICompiler / SearchReplaceBackgroundProcess) --
         carries -bootstrapper=...BackgroundProcessBootStrapper and -processId=<GUI PID>.
      3. Headless instance spawned by another Openness client --
         carries -bootstrapper=Siemens.Automation.Opns.Loader.Impl:...Openness.Loader.BootStrapper.

    Counting raw processes treats types 2 and 3 as open GUIs, causing false positives and
    self-sustaining spin loops when only a leftover headless instance remains.
    Exclude every process with -bootstrapper= in its command line.
    """
    _, out, _ = sh(["powershell", "-NoProfile", "-Command",
                    "@(Get-CimInstance Win32_Process -Filter \"Name='Siemens.Automation.Portal.exe'\""
                    " -EA SilentlyContinue | Where-Object { $_.CommandLine -notlike '*-bootstrapper=*' }).Count"])
    try:
        return int(out.strip() or "0")
    except ValueError:
        return 0


def has_open_project(eng):
    """Ask before calling Connect whether any running TIA Portal process actually has an open project.

    ListPortalProcessProjects only probes running processes and never launches TIA; Connect can.
    Lines look like `PID=49452 project=MyProject_V21` or `PID=48004 projects=<empty>`,
    so match singular ` project=` (`projects=` means none).
    """
    try:
        r = eng.call("ListPortalProcessProjects")
    except Exception:
        return True                   # If probing fails, let Attach decide
    return any(" project=" in it for it in (r.get("items") or []))


def block_names(items):
    """Extract block names from status lines like 'S7-1200 station_5_PLC_Blocks_A3_6 | Unequal | file=... | format=...'."""
    out = []
    for it in items:
        name = it.split("|")[0].strip()
        out.append(name.split("_")[-1] or name)
    return out


def write_changelog(ws, changed, status_items):
    path = os.path.join(ws, "CHANGELOG.md")
    stamp = datetime.datetime.now().strftime("%Y-%m-%d %H:%M")
    body = ["", "## %s" % stamp, ""]
    for it in status_items:
        parts = [p.strip() for p in it.split("|")]
        obj = parts[0] if parts else it
        state = parts[1] if len(parts) > 1 else "?"
        body.append("- `%s` — %s" % (obj, "modified in project" if state == "Unequal" else state))
    body.append("")
    head = ""
    if not os.path.exists(path):
        head = "# TIA Portal Program Changelog\n\nAutomatically generated by TIA VCI Watchdog whenever blocks in the project\ndiffer from workspace text files. **Hardware configuration is excluded** (unsupported by VCI).\n"
    with io.open(path, "a", encoding="utf-8") as f:
        if head:
            f.write(head)
        f.write("\n".join(body))
    return path


def project_signal(project_folder):
    r"""Return the newest mtime for project files touched by TIA editing/compiling.
    Deliberately excludes Vci\ (written by our own sync) to prevent self-triggering."""
    if not project_folder or not os.path.isdir(project_folder):
        return None
    newest = 0.0
    targets = [project_folder,
               os.path.join(project_folder, "XRef"),
               os.path.join(project_folder, "IM", "SearchIndex"),
               os.path.join(project_folder, "System")]
    for d in targets:
        try:
            with os.scandir(d) as it:
                for e in it:
                    if e.name.lower() == "vci":       # Skip our own VCI workspace folder
                        continue
                    try:
                        newest = max(newest, e.stat().st_mtime)
                    except OSError:
                        pass
        except OSError:
            continue
    return newest or None


def main():
    cfg = json.load(io.open(CONFIG, encoding="utf-8"))
    exe = cfg["enginePath"]
    tia_version = cfg.get("tiaMajorVersion", 21)
    ws = cfg["workspaceFolder"]
    ws_name = cfg.get("workspaceName", "")
    author = cfg.get("gitAuthor", "tia-vci-watch <watch@local>")

    if not user_tia_sessions():
        return 0                      # Engineer does not have TIA open -- exit silently

    # Cheap pre-check: exit immediately without starting the server if the project folder is unchanged.
    # Fallback: force a full check after forceFullCheckMinutes regardless of heuristic signal.
    st_prev = read_state()
    sig = project_signal(cfg.get("projectFolder", ""))
    last_sig = st_prev.get("lastSignal")
    last_full = st_prev.get("lastFullCheck", 0)
    since_full = time.time() - last_full
    force_after = cfg.get("forceFullCheckMinutes", 60) * 60
    unchanged = (sig is not None and last_sig is not None and abs(sig - last_sig) < 0.001)

    # a) Project untouched -> quick exit (unless fallback full check is due)
    if unchanged and since_full < force_after:
        return 0

    # b) Minimum spacing between full cycles so long runs never chain back-to-back.
    if since_full < cfg.get("minFullCheckMinutes", 10) * 60:
        return 0

    # c) Pending-compile backoff: if the previous run failed only due to uncompiled blocks,
    #    pause retrying until the project directory changes or cooldown expires.
    if unchanged and st_prev.get("pendingCompile"):
        if time.time() < st_prev.get("pendingUntil", 0):
            return 0

    # Single-instance lock: skip this cycle if the previous one is still running.
    if os.path.exists(LOCK):
        try:
            age = time.time() - os.path.getmtime(LOCK)
        except OSError:
            age = 0
        if age < cfg.get("lockTimeoutSeconds", 900):
            return 0
        log("Found stale lock (%d s old), reclaiming" % age)
    io.open(LOCK, "w", encoding="utf-8").write(str(os.getpid()))

    timeout_s = cfg.get("cycleTimeoutSeconds", 600)
    deadline = time.time() + timeout_s
    _did_something = [False]
    _killed = [False]
    _pending = [None, 0]        # (pending-compile block summary, cooldown end timestamp)
    eng = None

    def _reaper():
        """Hard timeout: terminate the server process rather than only logging."""
        while time.time() < deadline:
            time.sleep(2)
            if _finished[0]:
                return
        if eng is not None and eng.p.poll() is None:
            _killed[0] = True
            log("Cycle exceeded %d s; terminating hung server to release TIA and memory" % timeout_s)
            kill_pid(eng.p.pid, "cycle timeout")

    _finished = [False]
    threading.Thread(target=_reaper, daemon=True).start()
    try:
        eng = Engine(exe, tia_version)
        cleanup_stale(exe)
        sweep_recorded_tia()
        _st = read_state()
        _st.update({"enginePid": eng.p.pid, "startedAt": time.time()})
        write_state(_st)
        # Confirm an open project exists before calling Connect -- see has_open_project()
        if not has_open_project(eng):
            return 0

        eng.call("Connect")
        # Attach only, never Open: the engineer owns the project session.
        att = eng.call("AttachToOpenProject")
        if not att.get("meta", {}).get("success", True):
            log("No open project to attach: %s" % att.get("message", ""))
            return 0

        st = eng.call("GetVersionControlStatus", changedOnly=True, workspaceName=ws_name)
        items = st.get("items") or []
        if not items:
            return 0                  # No changes -- stay silent, no empty commit

        _did_something[0] = True
        log("Detected %d changed object(s): %s" % (len(items), ", ".join(block_names(items)[:8])))

        syn = eng.call("SyncVersionControlWorkspace", direction="ProjectToWorkspace",
                       dryRun=False, workspaceName=ws_name)

        # Two failure classes: "inconsistent -> compile first" is normal before compiling in TIA
        # (VCI refuses with: The block is inconsistent. Compile the block prior to export.).
        fails = [it for it in (syn.get("items") or []) if "FAILED" in it]
        need_compile = [it for it in fails if "inconsistent" in it]
        hard_fails = [it for it in fails if it not in need_compile]

        if need_compile:
            names = ", ".join(block_names(need_compile)[:8])
            if cfg.get("autoCompile", False):
                log("%d block(s) changed but uncompiled; auto-compiling per config: %s" % (len(need_compile), names))
                for sw in cfg.get("compileSoftwarePaths", []):
                    r = eng.call("CompileSoftware", softwarePath=sw)
                    log("  Compile %s -> %s" % (sw, r.get("message", "")))
                syn = eng.call("SyncVersionControlWorkspace", direction="ProjectToWorkspace",
                               dryRun=False, workspaceName=ws_name)
                fails = [it for it in (syn.get("items") or []) if "FAILED" in it]
                need_compile = [it for it in fails if "inconsistent" in it]
                hard_fails = [it for it in fails if it not in need_compile]
            else:
                cool = cfg.get("pendingCompileCooldownMinutes", 30)
                _pending[0] = names
                _pending[1] = time.time() + cool * 60
                log("%d block(s) changed but **uncompiled**; VCI cannot export yet: %s" % (len(need_compile), names))
                log("  -> Compile once in TIA Portal; backing off for %d minutes to avoid repeated attaches" % cool)

        log("Export: %s" % syn.get("message", ""))
        for it in hard_fails:
            log("  Failure detail: %s" % it.replace("\r", " ").replace("\n", " "))
        if hard_fails:
            log("Non-compile failure(s) encountered; skipping commit for manual review")
            return 1

        # VCI Unequal does not guarantee content changed (git checkout/pull updates timestamps too).
        # Verify real git diffs exist so we never spam CHANGELOG-only empty commits.
        _, porcelain, _ = sh(["git", "status", "--porcelain"], cwd=ws)
        real = [l for l in porcelain.splitlines()
                if l.strip() and not l.split(" ")[-1].endswith("CHANGELOG.md")]
        if not real:
            log("No actual text diff after export (likely timestamp-only Unequal); skipping commit")
            return 0

        write_changelog(ws, len(items), items)

        name, email = author.split("<")[0].strip(), author.split("<")[1].rstrip(">")
        sh(["git", "add", "-A"], cwd=ws)
        code, out, err = sh(["git", "-c", "user.name=%s" % name, "-c", "user.email=%s" % email,
                             "commit", "-m",
                             "auto: %d object(s) changed -- %s" % (len(real), ", ".join(block_names(items)[:6]))],
                            cwd=ws)
        if code == 0:
            log("Committed: %s" % (out.splitlines()[0] if out else "ok"))
        else:
            log("git commit failed: %s %s" % (out[:200], err[:200]))
        return 0
    except Exception as e:
        log("Cycle failed: %r" % (e,))
        return 1
    finally:
        _finished[0] = True
        if eng:
            mem = ps("[math]::Round((Get-Process -Id %d -EA SilentlyContinue).WorkingSet64/1MB)" % eng.p.pid)
            over = _killed[0] or time.time() > deadline
            kill_orphan_tia(eng.p.pid)
            eng.close()
            try:
                eng.p.wait(timeout=10)
            except Exception:
                kill_pid(eng.p.pid, "server did not exit cleanly")
            noisy = over or _did_something[0]
            try:
                noisy = noisy or (mem and int(mem) > 300)
            except (TypeError, ValueError):
                pass
            if noisy:
                log("Cycle finished: server peak memory ~%s MB%s" % (mem or "?", " (**TIMED OUT**)" if over else ""))
        # Merge into existing state so spawnedTiaPids just recorded by kill_orphan_tia is preserved.
        _final = read_state()
        _final.update({"lastSignal": project_signal(cfg.get("projectFolder", "")),
                       "lastFullCheck": time.time(),
                       "pendingCompile": _pending[0],
                       "pendingUntil": _pending[1]})
        _final.pop("enginePid", None)
        _final.pop("startedAt", None)
        write_state(_final)
        try:
            os.remove(LOCK)
        except OSError:
            pass


if __name__ == "__main__":
    sys.exit(main())
