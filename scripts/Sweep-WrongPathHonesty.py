"""Feed every read-only tool a NON-EXISTENT path and flag any that report success.

Targets the defect class: **wrong path reported as success**.
This is more dangerous than a crash — a caller (especially a model) receiving isError=false
plus an empty list records "this PLC has nothing of that kind" instead of "my path was wrong",
then acts on that false belief (recreating existing blocks, reporting incorrect conclusions).

This check **cannot run offline**: verifying how tools react to a missing path requires a real
TIA Portal project. It is therefore a manual pre-release gate rather than part of offline-checks.

Usage:
    python scripts/Sweep-WrongPathHonesty.py <project.ap21> [TiaMcpServer.exe]

Exit code: suspects found = 1, all properly errored = 0.

A suspect is not automatically a bug — returning a structured object with ok=false can also be
consistent. Every suspect must be reviewed and intentionally kept rather than overlooked.
"""

import json
import pathlib
import re
import subprocess
import sys
import time

ROOT = pathlib.Path(__file__).resolve().parents[1]

if len(sys.argv) < 2:
    print(__doc__)
    sys.exit(2)

PROJECT = str(pathlib.Path(sys.argv[1]).resolve())
EXE = str(pathlib.Path(sys.argv[2]).resolve() if len(sys.argv) > 2
          else ROOT / "runtime" / "v21" / "TiaMcpServer.exe")

# Call read-only tools only: prefix allowlist + keyword denylist double filter.
# Better to skip a few read tools than accidentally invoke a write against a real project.
READ_PREFIX = ("Get", "List", "Describe", "Find", "Probe", "Validate", "Check",
               "Read", "Search", "Analyze", "Preflight", "Inspect", "Diagnose")
DENY = re.compile(r"Set|Write|Delete|Create|Add|Plug|Import|Export|Compile|Download|"
                  r"Upload|Save|Clear|Sync|Connect|Disconnect|Open|Close|Scaffold|"
                  r"Build|Generate|Ensure|Attach|Detach|Go(Online|Offline)|Start|Stop|"
                  r"Apply|Repair|Fix|Rename|Move|Copy|Reset|Run", re.I)

# Deliberately non-existent paths with _zzz suffix to avoid colliding with real objects.
BOGUS = {
    "softwarePath": "NoSuchPlc_zzz",
    "plcSoftwarePath": "NoSuchPlc_zzz",
    "deviceItemPath": "NoSuchStation_zzz/NoSuchItem_zzz",
    "devicePath": "NoSuchStation_zzz",
    "blockPath": "NoSuchBlock_zzz",
    "blockName": "NoSuchBlock_zzz",
    "objectPath": "NoSuchBlock_zzz",
    "tagTableName": "NoSuchTable_zzz",
    "objectKind": "Block",
    "maxDepth": 3,
    "changedOnly": True,
}
PATH_ARGS = ("softwarePath", "plcSoftwarePath", "deviceItemPath",
             "devicePath", "blockPath", "objectPath")


class Engine:
    def __init__(self, exe):
        self.p = subprocess.Popen([exe, "--logging", "0", "--profile", "full"],
                                  stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                  stderr=subprocess.PIPE, text=True,
                                  encoding="utf-8", errors="replace", bufsize=1)
        self.seq = 0
        self.request("initialize", {"protocolVersion": "2024-11-05", "capabilities": {},
                                    "clientInfo": {"name": "wrong-path-sweep", "version": "1"}})
        self.p.stdin.write(json.dumps({"jsonrpc": "2.0", "method": "notifications/initialized"}) + "\n")
        self.p.stdin.flush()

    def request(self, method, params=None, timeout=600):
        self.seq += 1
        message = {"jsonrpc": "2.0", "id": self.seq, "method": method}
        if params is not None:
            message["params"] = params
        self.p.stdin.write(json.dumps(message, ensure_ascii=False) + "\n")
        self.p.stdin.flush()
        deadline = time.time() + timeout
        while True:
            if time.time() > deadline:
                raise RuntimeError("timeout on " + method)
            line = self.p.stdout.readline()
            if not line:
                raise RuntimeError("engine exited: " + self.p.stderr.read()[:600])
            try:
                parsed = json.loads(line)
            except Exception:
                continue
            if parsed.get("id") == self.seq:
                return parsed

    def call(self, tool, args, timeout=180):
        answer = self.request("tools/call", {"name": tool, "arguments": args}, timeout)
        if "error" in answer:
            return True, json.dumps(answer["error"], ensure_ascii=False)
        result = answer["result"]
        return bool(result.get("isError")), "".join(c.get("text", "") for c in result.get("content", []))

    def close(self):
        try:
            self.p.stdin.close()
            self.p.wait(timeout=60)
        except Exception:
            self.p.kill()


engine = Engine(EXE)
tools = engine.request("tools/list")["result"]["tools"]
engine.call("Connect", {})
failed, opened = engine.call("OpenProject", {"path": PROJECT}, 900)
if failed:
    print("Failed to open project: " + opened[:400])
    sys.exit(2)

# Reverse sentinel: a valid call must still succeed. Without this, a broken server that
# errors on every request would pass this sweep with a false green score.
sentinel_failed, sentinel_out = engine.call("GetDevices", {})
if sentinel_failed:
    print("[Sentinel failed] GetDevices failed on valid input; results are not trustworthy: " + sentinel_out[:300])
    engine.close()
    sys.exit(2)

suspects, honest, skipped = [], [], []
for tool in tools:
    name = tool["name"]
    if not name.startswith(READ_PREFIX) or DENY.search(name):
        continue
    required = (tool.get("inputSchema") or {}).get("required") or []
    if not any(r in PATH_ARGS for r in required):
        continue          # Skip tools without a required path argument
    args, missing = {}, []
    for r in required:
        if r in BOGUS:
            args[r] = BOGUS[r]
        else:
            missing.append(r)
    if missing:
        skipped.append((name, missing))
        continue
    try:
        failed, body = engine.call(name, args)
    except RuntimeError as ex:
        suspects.append((name, args, "TIMEOUT: " + str(ex)))
        continue
    if failed:
        honest.append(name)
    else:
        suspects.append((name, args, body.strip()[:300]))

engine.call("CloseProject", {})
engine.close()

print("\n========= Wrong-path response summary =========")
print("Explicit error: %d  |  Returned success (suspect): %d  |  Skipped (missing required args): %d"
      % (len(honest), len(suspects), len(skipped)))
if suspects:
    print("\n---- Suspects: non-existent path returned success ----")
    for name, args, body in suspects:
        print("  %s %s" % (name, json.dumps(args, ensure_ascii=False)))
        print("      -> %s" % body.replace("\n", " ")[:260])
if skipped:
    print("\n---- Not covered (additional required args cannot be synthesized) ----")
    for name, missing in skipped:
        print("  %s  requires: %s" % (name, ", ".join(missing)))

sys.exit(1 if suspects else 0)
