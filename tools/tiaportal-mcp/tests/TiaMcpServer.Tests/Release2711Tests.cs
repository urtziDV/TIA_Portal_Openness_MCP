using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using TiaMcpServer.ModelContextProtocol;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// 2.7.11: #60 follow-up (TIA's non-throwing cross-reference diagnostic node), #67 (server-side read-only
    /// mode), and the wiring of #66 (bulk export by software unit) and #68 (software unit tag tables), whose
    /// behaviour needs TIA and is verified on the real engine.
    /// </summary>
    internal static class Release2711Tests
    {
        internal static void Run(Action<bool, string> check, Action<string, string> skip)
        {
            RunDiagnosticNode(check);
            RunReadOnlyPolicy(check);
            RunReadOnlyRosterSweep(check, skip);
            RunWiring(check, skip);
        }

        // ---------------- #60 diagnostic node ----------------

        private sealed class Loc { public string Name => "NW1"; public string ReferenceLocation => "NW1"; public string ReferenceType => "UsedBy"; public string Access => "Read"; }
        private sealed class Ref { public string Name => "Caller"; public string Path => "Caller"; public IEnumerable Locations => new[] { new Loc() }; }

        /// <summary>Records which branch getters were touched, like the reporter's repro.</summary>
        private sealed class Node
        {
            public Node(string name, string path, params Node[] children) { Name = name; Path = path; ChildItems = children; }
            public string Name { get; }
            public string Path { get; }
            public object[] RefItems { get; set; } = new object[] { new Ref() };
            public Node[] ChildItems { get; }
            public List<string> Reads { get; } = new List<string>();
            public IEnumerable References { get { Reads.Add("References"); return RefItems; } }
            public IEnumerable Children { get { Reads.Add("Children"); return ChildItems; } }
        }
        private sealed class Result { public IEnumerable Sources { get; set; } = Array.Empty<object>(); }

        private const string EsDiagnostic = "Se produjo un resultado inesperado. Vuelva a crear la información de referencias cruzadas en la configuración.";

        private static void RunDiagnosticNode(Action<bool, string> check)
        {
            // The reporter's shape: a parent without references whose only child is TIA's message, empty Path,
            // empty References / Children, no exception. Before 2.7.11 this came back as "0 entries, complete".
            var diag = new Node(EsDiagnostic, "") { RefItems = Array.Empty<object>() };
            var parent = new Node("SyntheticParent", "PLC_1", diag) { RefItems = Array.Empty<object>() };
            var items = CrossReferenceFlattener.Flatten(new Result { Sources = new[] { parent } }, "fb", out var t, out var unread);
            check(items.Count == 0 && t != null && unread.Count == 1 && unread[0].StartsWith("SyntheticParent [TIA returned a cross-reference diagnostic"),
                "#60 follow-up: Spanish diagnostic node without exception marks incomplete and names branch (truncation=" + (t ?? "null") + ")");
            check(diag.Reads.Count == 0, "#60 follow-up: recognized diagnostic node skips reading References / Children (read: " + string.Join(",", diag.Reads) + ")");
            check(t != null && t.Contains("INCOMPLETE"), "#60 follow-up: truncation notice states list is INCOMPLETE");

            var en = new Node("An unexpected result occurred. Re-create the cross-reference information in the settings.", "") { RefItems = Array.Empty<object>() };
            CrossReferenceFlattener.Flatten(new Result { Sources = new[] { new Node("P", "PLC_1", en) { RefItems = Array.Empty<object>() } } }, "fb", out var tEn, out _);
            check(tEn != null && en.Reads.Count == 0, "#60 follow-up: English diagnostic node is also recognized");
            check(CrossReferenceFlattener.IsDiagnosticNode("Unexpected result. Recreate the cross reference information.", ""), "#60 follow-up: English 'cross reference' without hyphen is recognized");

            var de = new Node("Unerwartetes Ergebnis. Bitte die Querverweis-Informationen in den Einstellungen neu erstellen.", "") { RefItems = Array.Empty<object>() };
            CrossReferenceFlattener.Flatten(new Result { Sources = new[] { new Node("P", "PLC_1", de) { RefItems = Array.Empty<object>() } } }, "fb", out var tDe, out _);
            check(tDe != null && de.Reads.Count == 0, "#60 follow-up: German diagnostic node is also recognized");

            // Reverse sentinels: neither condition alone is enough.
            var emptyPath = new Node("Motor", "");
            var okItems = CrossReferenceFlattener.Flatten(new Result { Sources = new[] { new Node("DB", "PLC_1", emptyPath) { RefItems = Array.Empty<object>() } } }, "fb", out var t1, out _);
            check(t1 == null && okItems.Count == 1 && emptyPath.Reads.Contains("References"), "#60 follow-up [reverse sentinel]: ordinary node with empty Path is still read");
            var namedLikeDiag = new Node(EsDiagnostic, "PLC_1\\Program blocks");
            var okItems2 = CrossReferenceFlattener.Flatten(new Result { Sources = new[] { namedLikeDiag } }, "fb", out var t2, out _);
            check(t2 == null && okItems2.Count == 1, "#60 follow-up [reverse sentinel]: node with diagnostic-like name and non-empty Path is still read");
            check(!CrossReferenceFlattener.IsDiagnosticNode("", "") && !CrossReferenceFlattener.IsDiagnosticNode("Tabla de referencias cruzadas", ""),
                "#60 follow-up [reverse sentinel]: empty name and ordinary 'Tabla de referencias cruzadas' are not diagnostic nodes");
        }

        // ---------------- #67 read-only policy ----------------

        private static void RunReadOnlyPolicy(Action<bool, string> check)
        {
            Func<string, bool?> none = _ => null;
            string[] allowed = { "GetBlocks", "GetPlcTags", "GetCrossReferences", "DescribeBlockLogic", "ExportBlocks", "ExportBlock",
                                 "ExportPlcTagTable", "ExportBlocksAsDocuments", "GetExport", "SaveExport", "FindTools", "CallTool",
                                 "Bootstrap", "Connect", "ConnectIsolated", "AttachToOpenProject", "OpenProject", "CloseProject", "Disconnect",
                                 "ReadPlcLiveValuesS7" };
            var wronglyRefused = allowed.Where(n => ReadOnlyPolicy.Refusal(n, none) != null).ToList();
            check(wronglyRefused.Count == 0, "#67 read-only policy allows read, export, and session tools (wrongly refused: " + string.Join(", ", wronglyRefused) + ")");

            string[] refused = { "SetPlcTag", "SetPlcTags", "CompileSoftware", "CompileAndDiagnosePlc", "SaveProject", "DownloadToPlc", "GoOnline",
                                 "ImportBlock", "ImportFromDocuments", "DeletePlcBlock", "CreatePlcTagTable", "RenamePlcObject",
                                 "GenerateBlocksFromExternalSource", "PlcSimWriteTags", "SetWatchTableModifyValue", "InvokeObject", "InvokeService",
                                 "ScaffoldProject", "CreateProject", "SaveAsProject", "ArchiveProject", "NoSuchToolXyz", "" };
            var wronglyAllowed = refused.Where(n => ReadOnlyPolicy.Refusal(n, none) == null).ToList();
            check(wronglyAllowed.Count == 0, "#67 read-only policy refuses mutating, compile, save, download, online write, reflection, and unknown tools (wrongly allowed: " + string.Join(", ", wronglyAllowed) + ")");

            TiaMcpServer.I18n.Loc.SetFromCli("en");
            try
            {
                var r = ReadOnlyPolicy.Refusal("SetPlcTag", none) ?? "";
                check(r.StartsWith("READ-ONLY MODE") && r.Contains("Nothing was executed"), "#67 refusal text clearly states read-only mode and nothing was executed");
            }
            finally { TiaMcpServer.I18n.Loc.ResetForTests(); }

            check(ReadOnlyPolicy.Refusal("OpenProject", k => k == "closeForeignProject" ? true : (bool?)null) != null
                  && ReadOnlyPolicy.Refusal("CloseProject", k => k == "closeForeignProject" ? true : (bool?)null) != null,
                "#67 session tools with closeForeignProject=true are refused");
            check(ReadOnlyPolicy.Refusal("Doctor", none) != null && ReadOnlyPolicy.Refusal("Doctor", k => k == "fix" ? false : (bool?)null) == null,
                "#67 Doctor defaults to modifying Windows group membership (refused), fix=false is allowed");

            var prevReadOnly = Environment.GetEnvironmentVariable("TIA_MCP_READ_ONLY");
            var prevAllowWrite = Environment.GetEnvironmentVariable("TIA_MCP_ALLOW_WRITE");
            var prevAllowPlc = Environment.GetEnvironmentVariable("TIA_MCP_ALLOW_PLC_DOWNLOAD");
            try
            {
                ReadOnlyPolicy.ResetForTests();
                Environment.SetEnvironmentVariable("TIA_MCP_READ_ONLY", null);
                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_WRITE", null);
                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_PLC_DOWNLOAD", null);
                var defaultOn = ReadOnlyPolicy.Enabled;
                var evalDefaultWrite = ReadOnlyPolicy.Evaluate("SetPlcTag", none) != null;

                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_WRITE", "0");
                var allowWriteZero = ReadOnlyPolicy.Enabled;

                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_WRITE", "1");
                var allowWriteOne = ReadOnlyPolicy.Enabled;
                var evalWriteAllowed = ReadOnlyPolicy.Evaluate("SetPlcTag", none) == null;
                var evalDownloadStillRefused = ReadOnlyPolicy.Evaluate("DownloadToPlc", none) != null;

                Environment.SetEnvironmentVariable("TIA_MCP_READ_ONLY", "1");
                var forcedReadOnly = ReadOnlyPolicy.Enabled;
                var evalForcedRefused = ReadOnlyPolicy.Evaluate("SetPlcTag", none) != null;

                Environment.SetEnvironmentVariable("TIA_MCP_READ_ONLY", "0");
                var readOnlyZeroWithAllowWrite = ReadOnlyPolicy.Enabled;

                check(defaultOn && evalDefaultWrite && allowWriteZero, "#67 safe-by-default: Enabled is true when TIA_MCP_ALLOW_WRITE is unset or 0");
                check(!allowWriteOne && evalWriteAllowed && evalDownloadStillRefused, "#67 TIA_MCP_ALLOW_WRITE=1 unlocks offline writes while keeping PLC download locked");
                check(forcedReadOnly && evalForcedRefused && !readOnlyZeroWithAllowWrite, "#67 TIA_MCP_READ_ONLY=1 overrides TIA_MCP_ALLOW_WRITE=1; 0 does not");
            }
            finally
            {
                Environment.SetEnvironmentVariable("TIA_MCP_READ_ONLY", prevReadOnly);
                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_WRITE", prevAllowWrite);
                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_PLC_DOWNLOAD", prevAllowPlc);
                ReadOnlyPolicy.ResetForTests();
            }
        }

        // Every tool the server registers: whatever read-only mode lets through must not be a writer by name.
        private static readonly string[] WriterVerbs =
        {
            "Set", "Delete", "Import", "Create", "Ensure", "Compile", "Save", "Download", "Apply", "Bind", "Move", "Rename",
            "Repair", "Seed", "Sync", "Scaffold", "Write", "Go", "Invoke", "Generate", "Add", "Plug", "Change", "Clear", "Copy",
            "Capture", "Archive", "Assign", "Detach", "Rebuild", "Plc", "Run", "Fix", "Workspace",
        };

        private static void RunReadOnlyRosterSweep(Action<bool, string> check, Action<string, string> skip)
        {
            var dir = FindSourceDir();
            if (dir == null) { skip("#67 full roster sweep", "engine source directory not found (repo-only)"); return; }
            var names = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var f in Directory.GetFiles(Path.Combine(dir, "ModelContextProtocol"), "McpServer*.cs"))
                foreach (Match m in Regex.Matches(File.ReadAllText(f), "McpServerTool\\(Name = \"([A-Za-z0-9]+)\""))
                    names.Add(m.Groups[1].Value);
            check(names.Count > 200 && names.Contains("SetPlcTag") && names.Contains("GetBlocks"), "#67 roster sweep sentinel: found " + names.Count + " tools in source");

            var allowed = names.Where(n => ReadOnlyPolicy.Refusal(n, _ => null) == null).ToList();
            // SaveExport writes an export into a file; the two Run*SafetySelfTest tools are offline self-tests that
            // ToolSafety lists as read-only one by one.
            var exempt = new HashSet<string> { "SaveExport", "RunHmiActionScriptRecipeSafetySelfTest", "RunOnlineMonitoringSafetySelfTest" };
            var suspicious = allowed.Where(n => !exempt.Contains(n) && WriterVerbs.Any(v => n.StartsWith(v, StringComparison.Ordinal) && n.Length > v.Length && char.IsUpper(n[v.Length]))).ToList();
            check(suspicious.Count == 0, "#67 none of the " + allowed.Count + " read-only-allowed tools looks like a writer by name (suspicious: " + string.Join(", ", suspicious) + ")");
            check(!allowed.Contains("SetPlcTag") && allowed.Contains("GetPlcTags"), "#67 roster sweep sentinel: SetPlcTag refused, GetPlcTags allowed");
        }

        // ---------------- wiring ----------------

        private static void RunWiring(Action<bool, string> check, Action<string, string> skip)
        {
            var dir = FindSourceDir();
            if (dir == null) { skip("#66/#67/#68 wiring (source shape)", "engine source directory not found (repo-only)"); return; }
            string Read(params string[] p) => File.ReadAllText(Path.Combine(new[] { dir }.Concat(p).ToArray()));

            var arg = Read("ModelContextProtocol", "McpServer.ArgDiagnostics.cs");
            check(arg.Contains("WrapWithReadOnlyPolicy(WrapWithArgDiagnostics("), "#67 read-only policy wraps the outermost tool registration layer");
            var bridge = Read("ModelContextProtocol", "McpServer.ToolBridge.cs");
            check(bridge.Contains("ReadOnlyPolicy.Evaluate(target"), "#67 CallTool re-evaluates policy against the real target tool");
            check(Read("Program.cs").Contains("ReadOnlyPolicy.Configure(options.ReadOnly, options.AllowWrite, options.AllowPlcDownload)") && Read("CliOptions.cs").Contains("\"--read-only\""),
                "#67 CLI safety flags are wired through ReadOnlyPolicy.Configure");
            check(bridge.Contains("ReadOnlyPolicy.Evaluate(target, argBool)") && bridge.Contains("TryGetValue<bool>(out var b)) return b;"),
                "#67 CallTool treats JSON null as omitted (binder uses default fix=true), not as false");
            var plcSw = Read("ModelContextProtocol", "McpServer.PlcSoftware.cs");
            var ao = plcSw.IndexOf("internal static T WithAutoOffline<T>", StringComparison.Ordinal);
            var aoBody = ao > 0 ? plcSw.Substring(ao, Math.Min(900, plcSw.Length - ao)) : "";
            var roAt = aoBody.IndexOf("if (ReadOnlyPolicy.Enabled)", StringComparison.Ordinal);
            check(roAt > 0 && roAt < aoBody.IndexOf("GoOfflineAll", StringComparison.Ordinal),
                "#67 read-only mode does not automatically call GoOfflineAll on export");
            check(Read("Siemens", "Portal.cs").Replace("\r\n", "\n").Contains("ReadOnlyPolicy.Enabled\n                            ? _portal?.Projects.Open(fi)"),
                "#67 read-only mode opens projects without upgrading");

            var blocks = Read("ModelContextProtocol", "McpServer.Blocks.cs");
            check(blocks.Contains("Portal.GetBlocksForExport(softwarePath, regexName, softwareUnit, \"ExportBlocks\")") && blocks.Contains("Portal.LastExportBlocksFailures"),
                "#66 ExportBlocks fetches blocks by software unit and returns per-block failures");
            check(Read("ModelContextProtocol", "McpServer.Documents.cs").Contains("Portal.GetBlocksForExport(softwarePath, regexName, softwareUnit, \"ExportBlocksAsDocuments\")"),
                "#66 ExportBlocksAsDocuments also fetches blocks by software unit");

            var edit = Read("Siemens", "Portal.EverydayEdit.cs");
            check(edit.Contains("SelectSoftwareUnits(plc, unitScope, \"GetPlcTags\"") && edit.Contains("result[\"complete\"] = unitFailure == null"),
                "#68 GetPlcTags reads software unit tag tables and marks incomplete on unit failure");
            var sw = Read("Siemens", "Portal.Software.cs");
            check(sw.Contains("ResolveUnitScopedPath(plc, wanted, \"ExportPlcTagTable\")") && sw.Contains("diagnostics.SoftwareUnitsFailure = unitFailure"),
                "#68 GetPlcTagTables lists unit tag tables and ExportPlcTagTable resolves unit paths");
        }

        private static string? FindSourceDir()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            for (var k = 0; k < 10 && dir != null; k++)
            {
                var candidate = Path.Combine(dir, "src", "TiaMcpServer");
                if (File.Exists(Path.Combine(candidate, "Program.cs"))) return candidate;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            return null;
        }
    }
}
