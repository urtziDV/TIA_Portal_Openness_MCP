using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json.Nodes;

namespace TiaMcpServer.Runtime
{
    // Selection ("what to read") and value formatting ("how to return values") for ReadPlcSymbolsS7Plus.
    // Has no dependency on the S7CommPlus driver, so offline tests compile this file directly
    // (the driver half lives in S7PlusSymbolReader.cs and requires a real CPU to test).
    internal static class S7PlusSymbolSelect
    {
        internal const int DefaultMaxItems = 200;
        internal const int HardMaxItems = 2000;

        internal sealed class Selection
        {
            public List<string> Selected = new List<string>();
            /// <summary>Requested by name but missing from browse results; Suggestions holds same-leaf-name candidates.</summary>
            public List<string> NotFound = new List<string>();
            public Dictionary<string, List<string>> Suggestions = new Dictionary<string, List<string>>(StringComparer.Ordinal);
            /// <summary>Requested name referred to an array / struct (only its leaves appear in browse): name -> expanded member count.</summary>
            public Dictionary<string, int> Expanded = new Dictionary<string, int>(StringComparer.Ordinal);
            public int PrefixMatches;
            /// <summary>Match count exceeded maxItems; only the first maxItems (in browse order) were taken.</summary>
            public bool Truncated;
            public int MaxItems;
        }

        /// <summary>
        /// Aligns TIA notation <c>"DB".Member</c> with browse name <c>DB.Member</c>: strips double quotes and trims whitespace.
        /// </summary>
        internal static string Normalize(string name)
            => (name ?? "").Replace("\"", "").Trim();

        internal static int ClampMax(int maxItems)
            => maxItems <= 0 ? DefaultMaxItems : Math.Min(maxItems, HardMaxItems);

        public const int DefaultTimeoutMs = 5000;
        public const int HardMaxTimeoutMs = 60000;

        /// <summary>
        /// Per-request timeout. Previously uncapped: with timeoutMs=int.MaxValue and an unresponsive CPU,
        /// the call and its Gate lock hung indefinitely (S7Plus review).
        /// </summary>
        internal static int ClampTimeout(int timeoutMs)
            => timeoutMs <= 0 ? DefaultTimeoutMs : Math.Min(timeoutMs, HardMaxTimeoutMs);

        /// <summary>
        /// Explains why an item failed to read. The driver initializes the error code for "missing from response"
        /// to 0xFFFFFFFFFFFFFFFF, colliding with the ulong.MaxValue sentinel the engine previously used for
        /// "unsupported type" — so items omitted by the CPU were misreported as type not supported (S7Plus review).
        /// Unsupported types now carry a dedicated unsupported flag; ulong.MaxValue strictly means omitted by the CPU.
        /// </summary>
        internal static string ReadErrorText(bool unsupported, ulong readError, string? errorText)
        {
            if (unsupported) return "type not supported by the S7CommPlus driver - not read";
            if (!string.IsNullOrEmpty(errorText)) return errorText!;
            if (readError == ulong.MaxValue) return "CPU did not return this item (no value and no error code in the response) - not read";
            return readError.ToString();
        }

        /// <param name="browsed">All symbol names returned by driver Browse, in browse order (= PLC declaration order).</param>
        /// <param name="names">Symbols requested by name (exact match; if not found, falls back to unique case-insensitive match).</param>
        /// <param name="prefix">Prefix: reads all symbols starting with it (case-insensitive), e.g. <c>MyDB.</c>.</param>
        internal static Selection Select(IReadOnlyList<string> browsed, IEnumerable<string> names, string prefix, int maxItems)
        {
            var sel = new Selection { MaxItems = ClampMax(maxItems) };
            var exact = new HashSet<string>(browsed, StringComparer.Ordinal);
            var byLower = browsed.GroupBy(b => b, StringComparer.OrdinalIgnoreCase)
                                 .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            var picked = new HashSet<string>(StringComparer.Ordinal);
            var ordered = new List<string>();

            foreach (var raw in names ?? Enumerable.Empty<string>())
            {
                var n = Normalize(raw);
                if (n.Length == 0) continue;
                string? hit = null;
                if (exact.Contains(n)) hit = n;
                else if (byLower.TryGetValue(n, out var ci) && ci.Count == 1) hit = ci[0];
                if (hit == null)
                {
                    // Request targets an array / struct: browse results contain only leaves (SrcIP[1], Conn.ID...), so expand its members.
                    var members = browsed.Where(b => b.Length > n.Length
                                                     && b.StartsWith(n, StringComparison.OrdinalIgnoreCase)
                                                     && (b[n.Length] == '[' || b[n.Length] == '.')).ToList();
                    if (members.Count > 0)
                    {
                        sel.Expanded[n] = members.Count;
                        foreach (var m in members) if (picked.Add(m)) ordered.Add(m);
                        continue;
                    }
                    if (!sel.NotFound.Contains(n))
                    {
                        sel.NotFound.Add(n);
                        sel.Suggestions[n] = SuggestFor(browsed, n);
                    }
                    continue;
                }
                if (picked.Add(hit)) ordered.Add(hit);
            }

            var p = Normalize(prefix);
            if (p.Length > 0)
            {
                foreach (var b in browsed)
                {
                    if (!b.StartsWith(p, StringComparison.OrdinalIgnoreCase)) continue;
                    sel.PrefixMatches++;
                    if (picked.Add(b)) ordered.Add(b);
                }
            }

            if (ordered.Count > sel.MaxItems)
            {
                sel.Truncated = true;
                ordered = ordered.Take(sel.MaxItems).ToList();
            }
            sel.Selected = ordered;
            return sel;
        }

        // Candidates: symbols sharing the same trailing segment (correct "HeartBeat" with wrong DB name is the most common typo).
        private static List<string> SuggestFor(IReadOnlyList<string> browsed, string wanted)
        {
            int dot = wanted.LastIndexOf('.');
            string tail = dot >= 0 ? wanted.Substring(dot) : "." + wanted;
            return browsed.Where(b => b.EndsWith(tail, StringComparison.OrdinalIgnoreCase)
                                      || b.Equals(wanted.TrimStart('.'), StringComparison.OrdinalIgnoreCase))
                          .Take(5).ToList();
        }

        /// <summary>Driver tag class name -> data type name: PlcTagDInt -> DInt.</summary>
        internal static string TypeNameOf(Type tagType)
        {
            var n = tagType?.Name ?? "";
            return n.StartsWith("PlcTag", StringComparison.Ordinal) && n.Length > 6 ? n.Substring(6) : n;
        }

        /// <summary>Driver tag Value (bool/number/char/string/time/array) -> JSON. Unknown types fall back to string without dropping data.</summary>
        internal static JsonNode? ToJson(object? value)
        {
            switch (value)
            {
                case null: return null;
                case bool b: return JsonValue.Create(b);
                case string s: return JsonValue.Create(s);
                case char c: return JsonValue.Create(c.ToString());
                case DateTime dt: return JsonValue.Create(dt.ToString("o", CultureInfo.InvariantCulture));
                case TimeSpan ts: return JsonValue.Create(ts.ToString("c", CultureInfo.InvariantCulture));
                case sbyte or byte or short or ushort or int or uint or long:
                    return JsonValue.Create(Convert.ToInt64(value, CultureInfo.InvariantCulture));
                case ulong ul: return JsonValue.Create(ul);
                case float f: return float.IsNaN(f) || float.IsInfinity(f) ? JsonValue.Create(f.ToString(CultureInfo.InvariantCulture)) : JsonValue.Create(f);
                case double d: return double.IsNaN(d) || double.IsInfinity(d) ? JsonValue.Create(d.ToString(CultureInfo.InvariantCulture)) : JsonValue.Create(d);
                case IEnumerable e:
                    var arr = new JsonArray();
                    foreach (var x in e) arr.Add(ToJson(x));
                    return arr;
                default: return JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture));
            }
        }

        /// <summary>S5TIME: driver PlcTagS5Time has no Value property, only time base (0=10ms, 1=100ms, 2=1s, 3=10s) and value 0..999.</summary>
        internal static TimeSpan S5TimeOf(ushort timeBase, ushort timeValue)
            => TimeSpan.FromMilliseconds(timeValue * S5BaseMs[timeBase & 3]);

        private static readonly int[] S5BaseMs = { 10, 100, 1000, 10000 };

        /// <summary>DTL: driver DateTime has second precision only; nanoseconds are stored separately in ValueNanosecond — combine them so .789 is not truncated to .0000000.</summary>
        internal static string DtlText(DateTime seconds, uint nanosecond)
            => seconds.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture) + "." + nanosecond.ToString("D9", CultureInfo.InvariantCulture);

        /// <summary>Driver Quality byte (OPC style): top two bits 11 = Good, 01 = Uncertain, 00 = Bad.</summary>
        internal static string QualityText(short quality)
        {
            switch (quality & 0xC0)
            {
                case 0xC0: return "Good";
                case 0x40: return "Uncertain";
                default: return quality == 0x20 ? "WaitingForInitialData" : "Bad";
            }
        }
    }
}
