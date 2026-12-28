"""Agent-facing dead-reference gate: every tool named in tool descriptions must actually be registered.

Why this gate exists: `GetPlcForceTables`'s description once said "use SetForceTableEntry",
while `SetForceTableEntry` had been deliberately unregistered since 0.0.38 (AI must not force values).
The safety removal succeeded, but the agent-facing text drifted — an agent following the description
hits "tool not found" and tries to work around it on a safety-sensitive operation. Similar checks
also caught `GetAxisParameters` and `GetCpuOnlineState`, which never existed.

This kind of drift cannot be tracked reliably by memory — only by cross-checking the actual
registered tool names against all agent-visible text (same philosophy as generating `SafetyTables.cs`:
any list that must stay in sync with code should be generated or drift-checked).

Usage:
    python scripts/Check-DeadToolReferences.py            # 0=clean 1=dead references found
    python scripts/Check-DeadToolReferences.py --selftest # sentinel: inject a fake name, must be caught
"""
import re
import io
import os
import sys
import collections

ROOT = 'tools/tiaportal-mcp/src/TiaMcpServer'

# Allowlist: identifiers shaped like tool names that are NOT tools on this server.
# Every entry MUST explain what it actually is — an unjustified allowlist defeats the gate.
ALLOWED = {
    # Openness / .NET API names referenced when describing underlying calls, not MCP tools
    'GetService': 'Openness IEngineeringObject.GetService<T>()',
    'GetAttribute': 'Openness IEngineeringObject.GetAttribute()',
    'GetAttributeInfos': 'Openness IEngineeringObject.GetAttributeInfos()',
    'GetSupportedFileFormats': 'Openness Workspace.GetSupportedFileFormats()',
    'ConnectObject': 'Openness Workspace.ConnectObject()',
    'ImportDocumentOptions': 'Openness enum type name (values for importOption parameter)',
    'DownloadProvider': 'Openness DownloadProvider type name',
    'AddSignalBoard': "Common TIA UI name for the operation; description says this is 'InsertDeviceItem' / 'AddSignalBoard'",
    # Wildcard tool-family prefixes and non-tool identifiers
    'BuildPlc': 'Wildcard prefix for the BuildPlc* tool family (BuildPlcUdtXml / BuildPlcObXml / ...)',
    'CompileError': 'Error code value, not a tool name',
    'RunOut': 'HMI tag name created by EnsureStartStopUnifiedHmi',
    # Explicit mentions stating that this server does NOT expose the tool
    'DeleteDb': 'Description explicitly says there is no separate DeleteDb/DeleteGlobalDb/DeleteFunctionBlock; use DeletePlcBlock',
    'DeleteGlobalDb': 'Same as above',
    'DeleteFunctionBlock': 'Same as above',
    'ImportInstanceTexts': 'Description explicitly says "not yet exposed"',
    # Internal method names / Openness APIs appearing in ServerInstructions / Bootstrap self-test / SKILL.md
    'GetHardDeniedReflectionReason': 'Internal reflection-denial helper referenced in self-test text',
    'DescribeGuardResult': 'Internal self-test helper name',
    'WriteValue': 'OPC UA write service name (self-test states it is never called)',
    'ReadLineAsync': '.NET StreamReader method (SKILL.md describes the HTTP bridge implementation)',
    'CompileUnit': 'SimaticML element name',
    'SetPoint': 'PLC tag name used in SKILL.md examples',
    'ApplyConfiguration': 'Openness ConnectionConfiguration.ApplyConfiguration()',
    'GenerateBlocks': 'Openness PlcExternalSource.GenerateBlocks()',
    'GenerateBlocksFromSource': 'Openness PlcExternalSource.GenerateBlocksFromSource()',
    'BuildExternalSourceImportArguments': 'Internal Portal helper name referenced in SKILL.md',
}

# Beyond Description(...), models also read handshake instructions / guides (all strings in McpGuides.cs),
# Bootstrap rules and self-test text (all strings in McpServer.cs), and backticked names in SKILL.md.
# Dead name ImportBlocksFromScl once survived several versions inside handshake instructions.
EXTRA_SOURCES = [
    os.path.join(ROOT, 'ModelContextProtocol', 'McpGuides.cs'),
    os.path.join(ROOT, 'ModelContextProtocol', 'McpServer.cs'),
]
SKILL_MD = 'tools/tiaportal-mcp/skill/SKILL.md'
ANY_STR = re.compile(r'@"(?:[^"]|"")*"|"(?:[^"\\\n]|\\.)*"', re.S)
TICK = re.compile(r'`([A-Z][A-Za-z0-9]{3,})(?:\(|`)')

VERB = re.compile(
    r'^(Get|Set|Add|Import|Export|Create|Delete|Compile|Download|Sync|Analyze'
    r'|Build|Write|Read|Ensure|Find|List|Describe|Invoke|Generate|Apply|Bind'
    r'|Move|Rename|Save|Open|Close|Connect|Run|Check|Validate|Preflight|Scaffold|Attach)[A-Z]')
STR = r'"[^"]*"'          # Simple form is sufficient; descriptions avoid unescaped quotes
LIT = re.compile(r'Description\(\s*((?:@?' + STR + r'\s*\+?\s*)+)\)', re.S)
PIECE = re.compile(STR)
TOK = re.compile(r'\b([A-Z][A-Za-z0-9]{3,})\b')


def load(root):
    src = {}
    for dp, _, fs in os.walk(root):
        for f in fs:
            if f.endswith('.cs'):
                p = os.path.join(dp, f)
                src[p] = io.open(p, encoding='utf-8-sig', errors='replace').read()
    return src


def scan(src, extra_text=None):
    """Return (registered_names, {suspected_dead_ref: [locations]}). extra_text is for sentinel injection."""
    names = set()
    for s in src.values():
        names |= set(re.findall(r'McpServerTool\(Name\s*=\s*"([A-Za-z0-9_]+)"', s))
    items = list(src.items())
    if extra_text:
        items.append(('<sentinel>', extra_text))
    bad = collections.defaultdict(list)
    for p, s in items:
        for m in LIT.finditer(s):
            text = ' '.join(x[1:-1] for x in PIECE.findall(m.group(1)))
            line = s[:m.start()].count('\n') + 1
            for t in set(TOK.findall(text)):
                if t in names or t in ALLOWED or not VERB.match(t):
                    continue
                bad[t].append(os.path.basename(p) + ':' + str(line))

    def flag(t, where):
        if t not in names and t not in ALLOWED and VERB.match(t):
            bad[t].append(where)

    for p in EXTRA_SOURCES:
        s = src.get(p)
        if s is None:
            continue
        for m in ANY_STR.finditer(s):
            line = s[:m.start()].count('\n') + 1
            for t in set(TOK.findall(m.group(0))):
                flag(t, os.path.basename(p) + ':' + str(line))
    if os.path.exists(SKILL_MD):
        md = io.open(SKILL_MD, encoding='utf-8-sig', errors='replace').read()
        for m in TICK.finditer(md):
            flag(m.group(1), 'SKILL.md:' + str(md[:m.start()].count('\n') + 1))
    return names, bad


def main():
    src = load(ROOT)
    if not src:
        print('Source directory not found: %s — run from the repository root.' % ROOT)
        return 2

    # Sentinel: inject a guaranteed non-existent tool name; the gate must catch it.
    # Avoids broken-check false-PASS results.
    sentinel = '[McpServerTool(Name = "SentinelTool"), Description("Use GetNonexistentSentinelTool first.")]'
    _, caught = scan(src, extra_text=sentinel)
    if 'GetNonexistentSentinelTool' not in caught:
        print('[FAIL] Sentinel was not caught — this check is broken and its PASS cannot be trusted.')
        return 2

    names, bad = scan(src)
    print('Registered tools: %d; scanned files: %d' % (len(names), len(src)))
    if not bad:
        print('[PASS] All tools referenced in descriptions are registered (sentinel verified).')
        return 0
    print('[FAIL] The following names are referenced in model-facing text ([Description] / handshake / Bootstrap / SKILL.md) but have no [McpServerTool] registration:')
    for t, locs in sorted(bad.items()):
        print('  %-38s %2d hits  %s' % (t, len(locs), ', '.join(sorted(set(locs))[:4])))
    print('Fix: either update the text to state the facts and alternative path, or register the tool. '
          'If it is not a tool name, add it to ALLOWED in this script with a clear reason.')
    return 1


if __name__ == '__main__':
    if '--selftest' in sys.argv:
        src = load(ROOT)
        _, caught = scan(src, extra_text='[Description("Use GetNonexistentSentinelTool first.")]')
        ok = 'GetNonexistentSentinelTool' in caught
        print('Sentinel self-test: ' + ('PASS (fake name caught)' if ok else 'FAIL (fake name not caught)'))
        sys.exit(0 if ok else 1)
    sys.exit(main())
