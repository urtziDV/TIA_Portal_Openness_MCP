using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using TiaMcpServer.Runtime;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// ReadPlcSymbolsS7Plus (S7CommPlus symbolic read-only, 2026-10-11).
    /// The driver half requires a real CPU (verified on 1513 V4.0); this suite guards three silent
    /// regressions: wrong symbol selection, corrupted value conversion, and accidental write calls.
    /// </summary>
    internal static class S7PlusSymbolReadTests
    {
        private static readonly string[] Browsed =
        {
            "MyDB.Conn.ID", "MyDB.Conn.LocalPort", "MyDB.HeartBeat", "MyDB.SrcIP[1]", "MyDB.SrcIP[2]",
            "MyDB.SrcIP[3]", "MyDB.SrcIP[4]", "MyDB.SrcIPx", "OtherDB.HeartBeat", "Mixed.Case", "mixed.case",
        };

        internal static void Run(Action<bool, string> check)
        {
            RunSelection(check);
            RunValues(check);
            RunReadOnlySource(check);
        }

        /// <summary>2026-10-18 audit: missing items no longer say "type not supported", timeout is capped, unsupported types flagged.</summary>
        internal static void RunAudit1018(Action<bool, string> check)
        {
            var missing = S7PlusSymbolSelect.ReadErrorText(false, ulong.MaxValue, null);
            check(missing.Contains("did not return") && !missing.Contains("not supported"),
                "missing item (driver initializes error code to 0xFFFF...) reports CPU did not return, not type not supported");
            check(S7PlusSymbolSelect.ReadErrorText(true, ulong.MaxValue, null).Contains("not supported"),
                "reverse sentinel: truly unsupported driver type still reports not supported");
            check(S7PlusSymbolSelect.ReadErrorText(false, 0x8104, null) == 0x8104.ToString(), "normal error code preserved");
            check(S7PlusSymbolSelect.ReadErrorText(false, 0, "value could not be decoded: X").StartsWith("value could not be decoded"),
                "per-item decode error takes precedence");
            check(S7PlusSymbolSelect.ClampTimeout(int.MaxValue) == S7PlusSymbolSelect.HardMaxTimeoutMs && S7PlusSymbolSelect.ClampTimeout(0) == 5000
                  && S7PlusSymbolSelect.ClampTimeout(3000) == 3000, "timeout: default 5000, cap 60000, in-range unchanged");

            var src = File.ReadAllText(FindReaderSource());
            check(src.Contains("Unsupported = true") && src.Contains("ClampTimeout(timeoutMs)"), "reader marks unsupported types and clamps timeout");
            check(src.Contains("new PlcTagWString(") && src.Contains("ushort.MaxValue"), "reader raises WSTRING max length from default 254");
            check(Regex.IsMatch(src, @"catch \(Exception ex\)\s*\{[^}]*retrying one by one"), "reader falls back to one-by-one retry if batch ReadTags throws");
        }

        private static string FindReaderSource()
        {
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "src", "TiaMcpServer", "Runtime", "S7PlusSymbolReader.cs");
                if (File.Exists(p)) return p;
            }
            throw new FileNotFoundException("S7PlusSymbolReader.cs");
        }

        private static void RunSelection(Action<bool, string> check)
        {
            var s = S7PlusSymbolSelect.Select(Browsed, new[] { "\"MyDB\".HeartBeat" }, "", 0);
            check(s.Selected.SequenceEqual(new[] { "MyDB.HeartBeat" }), "TIA quoted form \"DB\".Member matches browsed DB.Member");

            s = S7PlusSymbolSelect.Select(Browsed, new[] { "mydb.heartbeat" }, "", 0);
            check(s.Selected.SequenceEqual(new[] { "MyDB.HeartBeat" }), "unique case-insensitive match succeeds when exact match misses");

            s = S7PlusSymbolSelect.Select(Browsed, new[] { "MIXED.CASE" }, "", 0);
            check(s.Selected.Count == 0 && s.NotFound.Contains("MIXED.CASE"),
                "ambiguous case-insensitive match (Mixed.Case / mixed.case) refuses to guess and reports not found");

            s = S7PlusSymbolSelect.Select(Browsed, new[] { "MyDB.SrcIP" }, "", 0);
            check(s.Selected.SequenceEqual(new[] { "MyDB.SrcIP[1]", "MyDB.SrcIP[2]", "MyDB.SrcIP[3]", "MyDB.SrcIP[4]" })
                  && s.Expanded.TryGetValue("MyDB.SrcIP", out var n) && n == 4 && s.NotFound.Count == 0,
                "naming an array expands to [1]..[4]");
            check(!s.Selected.Contains("MyDB.SrcIPx"), "expansion splits on '[' or '.' only, excluding sibling SrcIPx");

            s = S7PlusSymbolSelect.Select(Browsed, new[] { "MyDB.Conn" }, "", 0);
            check(s.Selected.SequenceEqual(new[] { "MyDB.Conn.ID", "MyDB.Conn.LocalPort" }), "naming a struct expands its members");

            s = S7PlusSymbolSelect.Select(Browsed, new[] { "WrongDB.HeartBeat" }, "", 0);
            check(s.NotFound.SequenceEqual(new[] { "WrongDB.HeartBeat" })
                  && s.Suggestions["WrongDB.HeartBeat"].Contains("MyDB.HeartBeat")
                  && s.Suggestions["WrongDB.HeartBeat"].Contains("OtherDB.HeartBeat"),
                "wrong DB name reports not found and suggests matching tail names");

            s = S7PlusSymbolSelect.Select(Browsed, new[] { "MyDB.HeartBeat" }, "mydb.", 0);
            check(s.Selected.First() == "MyDB.HeartBeat" && s.Selected.Count(x => x == "MyDB.HeartBeat") == 1
                  && s.PrefixMatches == 8 && s.Selected.Count == 8,
                "explicit + prefix merge: explicit items first, deduplicated, prefix case-insensitive");

            s = S7PlusSymbolSelect.Select(Browsed, Array.Empty<string>(), "MyDB.", 3);
            check(s.Truncated && s.Selected.Count == 3 && s.MaxItems == 3 && s.Selected[0] == "MyDB.Conn.ID",
                "exceeding maxItems truncates in browse order and sets Truncated");

            check(S7PlusSymbolSelect.ClampMax(0) == S7PlusSymbolSelect.DefaultMaxItems
                  && S7PlusSymbolSelect.ClampMax(999999) == S7PlusSymbolSelect.HardMaxItems,
                "maxItems <= 0 defaults to 200; capped at 2000");

            s = S7PlusSymbolSelect.Select(Browsed, new[] { "", "  " }, "  ", 0);
            check(s.Selected.Count == 0 && s.NotFound.Count == 0, "empty names / prefix match nothing and report no missing symbols");
        }

        private static void RunValues(Action<bool, string> check)
        {
            check(S7PlusSymbolSelect.ToJson(7523)?.GetValue<long>() == 7523, "DInt -> number");
            check(S7PlusSymbolSelect.ToJson(true)?.GetValue<bool>() == true, "Bool -> true/false");
            check(S7PlusSymbolSelect.ToJson((byte)19)?.GetValue<long>() == 19, "Byte -> number");
            check(S7PlusSymbolSelect.ToJson(4294967295u)?.GetValue<long>() == 4294967295L, "UDInt full range does not overflow");
            check(S7PlusSymbolSelect.ToJson(ulong.MaxValue)?.GetValue<ulong>() == ulong.MaxValue, "ULInt full range does not overflow");
            check(S7PlusSymbolSelect.ToJson("SC01")?.GetValue<string>() == "SC01", "String -> string");
            check(S7PlusSymbolSelect.ToJson('A')?.GetValue<string>() == "A", "Char -> single-char string");
            var arr = S7PlusSymbolSelect.ToJson(new byte[] { 83, 67 }) as JsonArray;
            check(arr != null && arr.Count == 2 && arr[0]!.GetValue<long>() == 83,
                "byte[] -> numeric array (not base64 string)");
            check(S7PlusSymbolSelect.ToJson(float.NaN)?.GetValue<string>() == "NaN", "Real NaN -> string so JSON serialization succeeds");
            check(S7PlusSymbolSelect.ToJson(null) == null, "null -> null");
            check(S7PlusSymbolSelect.S5TimeOf(0, 999) == TimeSpan.FromMilliseconds(9990)
                  && S7PlusSymbolSelect.S5TimeOf(3, 999) == TimeSpan.FromSeconds(9990)
                  && S7PlusSymbolSelect.S5TimeOf(1, 0) == TimeSpan.Zero,
                "S5TIME: time base 10ms/100ms/1s/10s * value");
            check(S7PlusSymbolSelect.DtlText(new DateTime(2026, 10, 12, 12, 34, 56), 789_000_000) == "2026-10-12T12:34:56.789000000"
                  && S7PlusSymbolSelect.DtlText(new DateTime(2026, 1, 2, 3, 4, 5), 7) == "2026-01-02T03:04:05.000000007",
                "DTL: seconds + nanoseconds preserve milliseconds");

            check(S7PlusSymbolSelect.QualityText(0xC0) == "Good" && S7PlusSymbolSelect.QualityText(0xD8) == "Good",
                "quality top two bits 11 -> Good (including LOCAL_OVERRIDE 0xD8)");
            check(S7PlusSymbolSelect.QualityText(0x20) == "WaitingForInitialData",
                "0x20 = initial driver value (must not report Good)");
            check(S7PlusSymbolSelect.QualityText(0x00) == "Bad" && S7PlusSymbolSelect.QualityText(0x40) == "Uncertain",
                "Bad / Uncertain");
            check(S7PlusSymbolSelect.TypeNameOf(typeof(FakePlcTagDInt)) == "FakePlcTagDInt"
                  && S7PlusSymbolSelect.TypeNameOf(typeof(PlcTagDInt)) == "DInt",
                "TypeNameOf: PlcTagDInt -> DInt, other class names preserved");
        }

        // Read-only machine gate: S7PlusSymbolReader.cs must never call any driver write entry point.
        private static readonly Regex WriteCall = new Regex(
            @"\b(WriteTags|WriteValues|SetVariable|SetMultiVariables|SetPlcOperatingState|GetWriteValue|DeleteObject)\s*\(",
            RegexOptions.Compiled);

        internal static bool HasWriteCall(string source)
            => WriteCall.IsMatch(Regex.Replace(source, @"//[^\n]*", ""));   // mentions in comments do not count

        private static void RunReadOnlySource(Action<bool, string> check)
        {
            // Must-fail sentinels: verify the gate actually catches write calls.
            check(HasWriteCall("var r = conn.WriteTags(tags);"), "sentinel: WriteTags call must be caught");
            check(HasWriteCall("conn.WriteValues (list, vals, out e);"), "sentinel: WriteValues (with space) must be caught");
            check(!HasWriteCall("// only Connect / Browse / ReadTags allowed here, never WriteTags(...)"), "reverse sentinel: mentions in comments do not count");

            string? src = null;
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "src", "TiaMcpServer", "Runtime", "S7PlusSymbolReader.cs");
                if (File.Exists(p)) { src = File.ReadAllText(p); break; }
            }
            check(src != null, "S7PlusSymbolReader.cs source found");
            if (src == null) return;
            check(!HasWriteCall(src), "S7PlusSymbolReader.cs never calls any driver write method");
            check(src.Contains("conn.ReadTags(") && src.Contains("conn.Browse(") && src.Contains("conn.Connect("),
                "S7PlusSymbolReader.cs uses Connect -> Browse -> ReadTags");
            check(src.Contains("Console.SetOut(TextWriter.Synchronized(captured))") && src.Contains("Console.SetOut(originalOut)"),
                "Console.Out redirected during driver calls and restored in finally (driver stdout corrupts MCP)");
            check(!Regex.IsMatch(src, @"Log\.\w+\([^;]*password", RegexOptions.IgnoreCase), "password is never logged");

            // Driver tag classes without a Value property (e.g. PlcTagS5Time) return null via reflection
            // with quality=Good; each one must be read explicitly in S7PlusSymbolReader.
            string? tagSrc = null;
            for (var d = new DirectoryInfo(AppContext.BaseDirectory); d != null; d = d.Parent)
            {
                var p = Path.Combine(d.FullName, "vendor", "S7CommPlusDriver", "src", "S7CommPlusDriver", "ClientApi", "PlcTag.cs");
                if (File.Exists(p)) { tagSrc = File.ReadAllText(p); break; }
            }
            check(tagSrc != null, "driver PlcTag.cs source found");
            if (tagSrc == null) return;
            var noValue = TagClassesWithoutValue(tagSrc);
            check(TagClassesWithoutValue("public class PlcTagFoo : PlcTag { public ushort TimeBase { get; set; } }").SequenceEqual(new[] { "PlcTagFoo" })
                  && TagClassesWithoutValue("public class PlcTagBar : PlcTag { public int Value { get; set; } }").Count == 0,
                "sentinel: tag classes without Value are detected; classes with Value are not");
            check(noValue.Contains("PlcTagS5Time"), "driver PlcTagS5Time has no Value property");
            foreach (var c in noValue)
                check(Regex.IsMatch(src, @"\b" + c + @"\b"), c + " has no Value property and must be handled explicitly in S7PlusSymbolReader");
            check(src.Contains("ValueNanosecond"), "DTL nanoseconds (ValueNanosecond) must be read explicitly");
        }

        /// <summary>Subclasses of PlcTag in driver source without a public Value property.</summary>
        internal static List<string> TagClassesWithoutValue(string source)
            => Regex.Matches(source, @"public class (PlcTag\w+) : PlcTag\b(.*?)(?=public class PlcTag\w+ : PlcTag\b|\z)", RegexOptions.Singleline)
                    .Cast<Match>()
                    .Where(m => !Regex.IsMatch(m.Groups[2].Value, @"public\s+[\w\[\]<>\.]+\s+Value\s*\{"))
                    .Select(m => m.Groups[1].Value)
                    .ToList();

        private sealed class FakePlcTagDInt { }
        private sealed class PlcTagDInt { }
    }
}
