using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using TiaMcpServer.ModelContextProtocol;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// 2.7.10: #60 (walk cross-reference Children), #61 (block listing covers software units),
    /// #62 (type paths in software units + declared field projection), and the PLC-HMI sync check
    /// that used to pass a package of absolute-address tags with nothing checked.
    /// </summary>
    internal static class Release2710Tests
    {
        internal static void Run(Action<bool, string> check, Action<string, string> skip)
        {
            RunCrossReferenceChildren(check);
            RunTypeMembers(check);
            RunAbsoluteSync(check);
            RunWiring(check, skip);
        }

        // ---------------- #60 Children ----------------

        private sealed class Loc { public string Name => "NW1"; public string ReferenceLocation => "@FB_Pump NW1"; public string ReferenceType => "UsedBy"; public string Access => "Read"; }
        private sealed class Ref { public string Name { get; set; } = "FB_Pump"; public string Path => "PLC_1\\Program blocks"; public IEnumerable<Loc>? Locations { get; set; } = new[] { new Loc() }; }
        private sealed class Node
        {
            public string Name { get; set; } = "";
            public string Path => "PLC_1\\Program blocks";
            public Func<IEnumerable<Ref>?> RefsGetter { get; set; } = () => Array.Empty<Ref>();
            public Func<IEnumerable<Node>?> ChildrenGetter { get; set; } = () => Array.Empty<Node>();
            public IEnumerable<Ref>? References => RefsGetter();
            public IEnumerable<Node>? Children => ChildrenGetter();
        }
        private sealed class Result { public IEnumerable<Node>? Sources { get; set; } }
        private sealed class NonRecoverableException : Exception { internal NonRecoverableException(string m) : base(m) { } }

        private static Node Leaf(string name, int refs) => new Node { Name = name, RefsGetter = () => Enumerable.Range(0, refs).Select(_ => new Ref()).ToArray() };

        private static void RunCrossReferenceChildren(Action<bool, string> check)
        {
            // V21 data block shape: the top node has no references, the members (children) do.
            var motor = new Node { Name = "Motor", ChildrenGetter = () => new[] { Leaf("Speed", 1) } };
            var db = new Node { Name = "DB_HMI", ChildrenGetter = () => new[] { Leaf("Start", 2), motor } };
            var items = CrossReferenceFlattener.Flatten(new Result { Sources = new[] { db } }, "fb", out var t, out var unread);
            check(t == null && unread.Count == 0 && items.Count == 3, "#60 data block shape: child member references all read and marked complete, got " + items.Count + ", truncation=" + (t ?? "null"));
            check(items.Count(i => i.SourceHierarchy == "DB_HMI.Start") == 2 && items.Any(i => i.SourceHierarchy == "DB_HMI.Motor.Speed" && i.SourceName == "Speed"),
                "#60 every reference carries hierarchy path (DB_HMI.Start / DB_HMI.Motor.Speed)");

            // One branch fails: stop that branch, keep the siblings, say which branch was not read.
            var bad = new Node { Name = "Bad", RefsGetter = () => throw new InvalidOperationException("unexpected result") };
            var db2 = new Node { Name = "DB_X", ChildrenGetter = () => new[] { Leaf("A", 1), bad, Leaf("C", 1) } };
            var items2 = CrossReferenceFlattener.Flatten(new Result { Sources = new[] { db2 } }, "fb", out var t2, out var unread2);
            check(items2.Count == 2 && unread2.Count == 1 && unread2[0].StartsWith("DB_X.Bad"), "#60 failing branch stops only that branch, keeps siblings, lists unread branch (got " + string.Join(" | ", unread2) + ")");
            check(t2 != null && t2.Contains("DB_X.Bad") && t2.Contains("INCOMPLETE") && t2.Contains("unexpected result"), "#60 truncation notice lists branch and native reason");

            var brokenChildren = new Node { Name = "DB_Y", ChildrenGetter = () => throw new InvalidOperationException("children unavailable") };
            CrossReferenceFlattener.Flatten(new Result { Sources = new[] { brokenChildren } }, "fb", out var t3, out var unread3);
            check(t3 != null && unread3.Count == 1 && unread3[0].StartsWith("DB_Y"), "#60 unreadable Children marks incomplete and names branch");

            Node chain = Leaf("deepest", 1);
            for (var i = 0; i < CrossReferenceFlattener.MaxDepth + 2; i++) { var inner = chain; chain = new Node { Name = "L" + i, ChildrenGetter = () => new[] { inner } }; }
            CrossReferenceFlattener.Flatten(new Result { Sources = new[] { chain } }, "fb", out var t4, out var unread4);
            check(t4 != null && unread4.Any(u => u.Contains("deeper than")), "#60 exceeding max depth stops expansion and marks incomplete");

            var many = new Node { Name = "Big", RefsGetter = () => Enumerable.Range(0, CrossReferenceFlattener.MaxEntries + 5).Select(_ => new Ref { Locations = null }).ToArray() };
            var items5 = CrossReferenceFlattener.Flatten(new Result { Sources = new[] { many } }, "fb", out var t5, out _);
            check(items5.Count == CrossReferenceFlattener.MaxEntries && t5 != null && t5.Contains("limit"), "#60 exceeding entry limit stops and marks incomplete");

            var lost = new Node { Name = "DB_Z", ChildrenGetter = () => new[] { new Node { Name = "M", RefsGetter = () => throw new NonRecoverableException("TIA Portal has been closed") } } };
            var rethrown = false;
            try { CrossReferenceFlattener.Flatten(new Result { Sources = new[] { lost } }, "fb", out _, out _); }
            catch (Exception ex) { rethrown = PortalFailureClassifier.IsPortalProcessLost(ex); }
            check(rethrown, "#60 lost TIA process inside child branch is rethrown, not treated as partial result");

            var plain = CrossReferenceFlattener.Flatten(new Result { Sources = new[] { Leaf("FB_Pump", 3) } }, "fb", out var t6, out var unread6);
            check(t6 == null && unread6.Count == 0 && plain.Count == 3 && plain[0].SourceHierarchy == "FB_Pump", "[reverse sentinel] block without children stays 3 entries, complete");
        }

        // ---------------- #62 fields ----------------

        private const string Ns = "http://www.siemens.com/automation/Openness/SW/Interface/v5";

        private static string Udt(string members) =>
            "<Document><SW.Types.PlcStruct ID=\"0\"><AttributeList><Interface><Sections xmlns=\"" + Ns + "\"><Section Name=\"None\">"
            + members + "</Section></Sections></Interface><Name>UDT_T</Name></AttributeList></SW.Types.PlcStruct></Document>";

        private static void RunTypeMembers(Action<bool, string> check)
        {
            // The shape from issue #62: Member -> Sections -> Section -> Member.
            var r = TypeMemberReader.Read(Udt("<Member Name=\"status\" Datatype=\"Struct\"><Sections><Section Name=\"None\"><Member Name=\"ready\" Datatype=\"Bool\" /></Section></Sections></Member>"));
            var paths = (r["members"] as JsonArray)!.Select(m => m!["path"]!.ToString()).ToArray();
            check(r["complete"]!.GetValue<bool>() && paths.SequenceEqual(new[] { "status", "status.ready" }), "#62 Member->Sections->Section->Member shape keeps status.ready, got " + string.Join(",", paths));

            var r2 = TypeMemberReader.Read(Udt(
                "<Member Name=\"speed\" Datatype=\"Real\"><Comment><MultiLanguageText Lang=\"es-ES\">Velocidad_Mínima</MultiLanguageText></Comment><StartValue>1.5</StartValue></Member>"
                + "<Member Name=\"motor\" Datatype=\"Struct\"><Member Name=\"run\" Datatype=\"Bool\"><StartValue>true</StartValue></Member></Member>"
                + "<Member Name=\"arr\" Datatype=\"Array[0..1] of Int\"><Subelement Path=\"1\"><StartValue>7</StartValue></Subelement></Member>"));
            var m2 = (r2["members"] as JsonArray)!.OfType<JsonObject>().ToDictionary(m => m["path"]!.ToString());
            check(r2["complete"]!.GetValue<bool>() && m2.Count == 4, "#62 directly nested Struct: 4 fields, complete");
            check(m2["speed"]["startValue"]?.ToString() == "1.5" && m2["speed"]["comment"]?.ToString() == "Velocidad_Mínima" && m2["speed"]["dataType"]?.ToString() == "Real", "#62 dataType / startValue / UTF-8 comment preserved");
            check(m2["motor.run"]["startValue"]?.ToString() == "true", "#62 nested member start value");
            check(m2["arr"]["elementStartValues"]?[0]?["index"]?.ToString() == "1" && m2["arr"]["elementStartValues"]?[0]?["startValue"]?.ToString() == "7", "#62 array element start value (Subelement)");

            var r3 = TypeMemberReader.Read(Udt("<Member Name=\"x\" Datatype=\"Struct\"><Weird><Member Name=\"hidden\" Datatype=\"Bool\" /></Weird></Member>"));
            check(r3["complete"]!.GetValue<bool>() == false && r3["issues"]!.ToJsonString().Contains("unvisited-members"),
                "#62 unrecognized container with hidden members sets complete=false");

            var r4 = TypeMemberReader.Read("<Document><SW.Blocks.FC /></Document>");
            check(r4["complete"]!.GetValue<bool>() == false, "#62 non-type export (no Interface) sets complete=false");
            var r5 = TypeMemberReader.Read("<not xml");
            check(r5["complete"]!.GetValue<bool>() == false && r5["issues"]!.ToJsonString().Contains("xml-parse-error"), "#62 malformed XML sets complete=false without throwing");
        }

        // ---------------- PLC-HMI sync for absolute tags ----------------

        private static string Package(string tagsJson) => @"{ ""Name"": ""Abs_Sync"",
  ""TagTable"": { ""Name"": ""T"", ""ConnectionName"": ""C1"", ""Tags"": " + tagsJson + @" },
  ""ScreenDesign"": { ""Screen"": {""Name"":""S1"",""Width"":640,""Height"":480},
    ""Items"": [ {""Type"":""Lamp"",""Name"":""L1"",""Left"":20,""Top"":20,""Width"":40,""Height"":40,""Tag"":""Run""} ] } }";

        private static JsonObject Sync(string tagsJson, string symbolsJson)
        {
            var dir = Path.Combine(Path.GetTempPath(), "tia_sync_" + Guid.NewGuid().ToString("N"));
            try
            {
                ClassicHmiMinimalPackageBuilder.WriteFiles(Package(tagsJson), dir);
                return ClassicHmiMinimalPackageBuilder.ValidateFilesWithPlcSymbols(dir, symbolsJson);
            }
            finally { try { Directory.Delete(dir, true); } catch { } }
        }

        private static void RunAbsoluteSync(Action<bool, string> check)
        {
            const string tags = @"[ {""Name"":""Run"",""DataType"":""Bool"",""LogicalAddress"":""%M10.0""}, {""Name"":""Speed"",""DataType"":""Int"",""LogicalAddress"":""%MW30""} ]";
            var ok = Sync(tags, @"[ {""Name"":""Motor_Run"",""Address"":""%M10.0""}, {""Name"":""Motor_Speed"",""Address"":""%MW30""} ]");
            check(ok["ok"]!.GetValue<bool>() && ok["absoluteCheckedCount"]!.GetValue<int>() == 2 && ok["unusedPlcSymbolCount"]!.GetValue<int>() == 0,
                "[reverse sentinel] all absolute addresses present in PLC list: ok, 2 checked, 0 unused (" + ok["errors"]!.ToJsonString() + ")");

            var noAddr = Sync(tags, @"[""Motor_Run"", ""Motor_Speed""]");
            check(noAddr["warnings"]!.ToJsonString().Contains("absolute-bindings-unchecked") && noAddr["absoluteCheckedCount"]!.GetValue<int>() == 0,
                "sync check: absolute tags with address-less symbol list warn explicitly (0 checked)");

            var missing = Sync(tags, @"[ {""Name"":""Motor_Run"",""Address"":""%M10.0""} ]");
            check(missing["warnings"]!.ToJsonString().Contains("no-plc-tag-at-address: Speed = %MW30") && missing["noPlcTagAtAddressCount"]!.GetValue<int>() == 1,
                "sync check: absolute address with no matching PLC tag emits warning");

            // The GetPlcTags result passed as-is.
            var getPlcTags = @"{ ""message"": ""ok"", ""data"": { ""truncated"": false, ""tags"": [ {""name"":""Motor_Run"",""address"":""%M10.0"",""dataType"":""Bool""}, {""name"":""Motor_Speed"",""address"":""%MW30"",""dataType"":""Int""} ] } }";
            var asIs = Sync(tags, getPlcTags);
            check(asIs["ok"]!.GetValue<bool>() && asIs["absoluteCheckedCount"]!.GetValue<int>() == 2 && asIs["plcSymbolCount"]!.GetValue<int>() == 2,
                "sync check: raw GetPlcTags result works directly (" + asIs["errors"]!.ToJsonString() + asIs["warnings"]!.ToJsonString() + ")");
            var truncated = Sync(tags, getPlcTags.Replace("\"truncated\": false", "\"truncated\": true"));
            check(truncated["warnings"]!.ToJsonString().Contains("plc-symbol-list-truncated"), "sync check: truncated symbol list emits warning");

            var german = Sync(@"[ {""Name"":""Run"",""DataType"":""Bool"",""LogicalAddress"":""%E0.0""} ]", @"[ {""Name"":""In0"",""Address"":""%I0.0""} ]");
            check(german["absoluteCheckedCount"]!.GetValue<int>() == 1 && german["noPlcTagAtAddressCount"]!.GetValue<int>() == 0, "sync check: German %E0.0 matches IEC %I0.0");

            var single = Sync(@"[ {""Name"":""Run"",""DataType"":""Bool"",""LogicalAddress"":""%M10.0""} ]", @"{""Name"":""Motor_Run"",""Address"":""%M10.0""}");
            check(single["absoluteCheckedCount"]!.GetValue<int>() == 1 && single["noPlcTagAtAddressCount"]!.GetValue<int>() == 0, "sync check: single symbol object is accepted");

            var db = Sync(@"[ {""Name"":""Run"",""DataType"":""Bool"",""LogicalAddress"":""%DB1.DBX0.0""} ]", @"[ {""Name"":""X"",""Address"":""%M0.0""} ]");
            check(db["ok"]!.GetValue<bool>() && db["uncheckedAbsoluteCount"]!.GetValue<int>() == 1 && db["warnings"]!.ToJsonString().Contains("absolute-address-unchecked"),
                "DB address cannot be checked offline: no error, explicitly marked unchecked");
        }

        // ---------------- wiring in Siemens-dependent files ----------------

        private static void RunWiring(Action<bool, string> check, Action<string, string> skip)
        {
            var blocks = FindSource(Path.Combine("ModelContextProtocol", "McpServer.Blocks.cs"));
            var types = FindSource(Path.Combine("ModelContextProtocol", "McpServer.Types.cs"));
            var helpers = FindSource(Path.Combine("Siemens", "Portal.Helpers.cs"));
            if (blocks == null || types == null || helpers == null)
            {
                skip("#61/#62 wiring (source shape)", "engine source directory not found (repo-only)");
                return;
            }
            var b = File.ReadAllText(blocks);
            var i = b.IndexOf("Name = \"GetBlocksWithHierarchy\"", StringComparison.Ordinal);
            var body = i < 0 ? "" : b.Substring(i, Math.Min(4000, b.Length - i));
            check(body.Contains("GetSoftwareUnitBlockGroups") && body.Contains("[\"complete\"] = unitFailure == null"), "#61 GetBlocksWithHierarchy includes software units and marks incomplete on unit failure");

            var t = File.ReadAllText(types);
            check(t.Contains("Portal.GetTypesWithPaths(") && t.Contains("TypePath = typePath"), "#62 GetTypes returns each type's path (including software units)");
            check(t.Contains("bool includeMembers = false") && t.Contains("TypeMemberReader.Read("), "#62 GetTypeInfo supports optional includeMembers");

            var h = File.ReadAllText(helpers);
            var j = h.IndexOf("private PlcTypeGroup? GetPlcTypeGroupByPath", StringComparison.Ordinal);
            var tg = j < 0 ? "" : h.Substring(j, Math.Min(2500, h.Length - j));
            check(tg.Contains("IsSoftwareUnitsSegment") && tg.Contains("unit?.TypeGroup"), "#62 type path recognizes Software units/<unit>/ prefix");
        }

        private static string? FindSource(string relative)
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            for (var k = 0; k < 10 && dir != null; k++)
            {
                var candidate = Path.Combine(dir, "src", "TiaMcpServer", relative);
                if (File.Exists(candidate)) return candidate;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            return null;
        }
    }
}
