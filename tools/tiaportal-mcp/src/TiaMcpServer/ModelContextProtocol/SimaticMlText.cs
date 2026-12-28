using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// How SimaticML exports decode "an operand" and "an SCL/STL body" back into text.
    ///
    /// Extracted into a zero-dependency file for two reasons:
    /// 1) LadTextRenderer previously duplicated operand and SCL-body reading logic, copying the same bug twice.
    /// 2) Fake readback is **silent** — compiles cleanly and looks plausible; only failing unit tests catch it,
    ///    so it must live where offline tests can link it (no MCP SDK / Openness dependency).
    ///
    /// Prior bug: Access text joined all `Descendants("Component")`.
    /// That only works for plain symbol access; on function calls it fabricated non-existent symbols:
    /// <c>ABS(#A - #B)</c> became <c>#A.B</c>, <c>MAX(IN1:=#A,IN2:=#B)</c> became <c>#A.B</c>,
    /// <c>SQRT(#R1)</c> became <c>#R1</c> (function vanished); calls with constant args
    /// (<c>TON(IN:=#x, PT:=T#2S)</c>) collapsed to <c>T#2S</c> via Descendants("ConstantValue").
    /// Fix: inspect **direct children only** to determine shape, and replay calls from the token stream.
    /// </summary>
    internal static class SimaticMlText
    {
        /// <summary>
        /// Read one &lt;Access&gt;: constants return literals (literal=true), symbols return #local / "Global",
        /// and calls/composite forms replay the token stream (ABS(#x), #inst(IN:=#a, PT:=T#2S)).
        /// </summary>
        public static (string text, bool literal) ReadAccess(XElement acc)
        {
            var scope = acc.Attribute("Scope")?.Value ?? "";

            // Constants: real exports use <Constant><ConstantValue>, or ConstantValue directly under Access.
            // Support both, looking **only one level down** — Descendants would mistake call-arg constants for this Access's value.
            var cvNode = acc.Element("Constant")?.Element("ConstantValue") ?? acc.Element("ConstantValue");
            if (cvNode != null)
            {
                var cv = cvNode.Value?.Trim();
                return (string.IsNullOrEmpty(cv) ? "?" : cv!, true);
            }
            if (Has(scope, "Constant"))
            {
                // Named constants (local CONSTANT / global user constant) have only a Name: <Constant Name="RUN_FWD"/>.
                // Render as #name / "name" per SCL rules — previously always returned "?", turning distinct MOVEs identical.
                var constName = acc.Element("Constant")?.Attribute("Name")?.Value;
                if (!string.IsNullOrEmpty(constName))
                    return (RootName(constName!, Has(scope, "Global")), true);
                // Neither value nor name: admit unknown instead of inventing one.
                return ("?", true);
            }

            // Plain symbol: components are **direct** children of <Symbol>; array indices are child Access nodes of a Component.
            var symbol = acc.Element("Symbol");
            if (symbol != null)
            {
                var name = RenderSymbol(symbol, Has(scope, "Global"));
                return (string.IsNullOrEmpty(name) ? "?" : name, false);
            }

            // Calls / other composite shapes: replay token stream (instruction name + parens + args live in children).
            var sb = new StringBuilder();
            AppendTokens(acc, sb);
            var text = sb.ToString().Trim();
            return (text.Length == 0 ? "?" : text, false);
        }

        /// <summary>SCL/STL body inside one CompileUnit, reconstructed from the exported token stream (with indentation and newlines).</summary>
        public static string RenderStructuredText(XElement unit)
        {
            var st = unit.Descendants("StructuredText").FirstOrDefault();
            if (st == null) return "";
            var sb = new StringBuilder();
            AppendTokens(st, sb);
            return sb.ToString();
        }

        /// <summary>
        /// Quotes wrap **individual** components, never the whole path (issue #42): <c>"HMI".Axis.Speed</c>,
        /// not <c>"HMI.Axis.Speed"</c> — the latter is a different (usually non-existent) global identifier in SCL.
        /// Root component: globals always quoted; locals use #name, or #"name" when the name itself needs quoting.
        /// Subsequent components: plain identifiers unquoted; names with spaces or '/' (M/A, my var) must be quoted so M/A is not read as division.
        /// Real V21 exports set HasQuotes=true only on global root components, omitting it on M/A or my var —
        /// so inspect the name itself as well as honoring HasQuotes=true.
        /// </summary>
        private static string RenderSymbol(XElement symbol, bool global)
        {
            var sb = new StringBuilder();
            foreach (var comp in symbol.Elements("Component"))
            {
                var name = comp.Attribute("Name")?.Value;
                if (string.IsNullOrEmpty(name)) continue;
                bool hasQuotes = comp.Elements("BooleanAttribute").Any(b =>
                    b.Attribute("Name")?.Value == "HasQuotes" && string.Equals(b.Value.Trim(), "true", StringComparison.OrdinalIgnoreCase));
                if (sb.Length == 0) sb.Append(RootName(name!, global, hasQuotes));
                else sb.Append('.').Append(hasQuotes ? Quote(name!) : MemberName(name!));
                // arr[#i] / arr[1,2]: subscripts are Access children under the Component, not the next path segment.
                var idx = comp.Elements("Access").Select(a => ReadAccess(a).text).ToList();
                if (idx.Count > 0) sb.Append('[').Append(string.Join(", ", idx)).Append(']');
            }
            return sb.ToString();
        }

        // Identifier rule matches SymbolPath (starts with letter/underscore, followed by letters/digits/underscore).
        private static bool IsIdentifier(string value) => Regex.IsMatch(value, @"^[\p{L}_][\p{L}\p{N}_]*$");
        private static string Quote(string value) => "\"" + value.Replace("\"", "\"\"") + "\"";
        private static string MemberName(string value) => IsIdentifier(value) ? value : Quote(value);
        private static string RootName(string value, bool global, bool hasQuotes = false)
            => global ? Quote(value) : "#" + (hasQuotes ? Quote(value) : MemberName(value));

        private static void AppendTokens(XElement parent, StringBuilder sb)
        {
            foreach (var node in parent.Elements())
            {
                switch (node.Name.LocalName)
                {
                    case "Text": sb.Append(node.Value); break;
                    case "Token": sb.Append(node.Attribute("Text")?.Value ?? ""); break;
                    case "Blank": sb.Append(new string(' ', ParseNum(node, 1))); break;
                    case "NewLine": sb.Append('\n', ParseNum(node, 1)); break;
                    case "Access": sb.Append(ReadAccess(node).text); break;
                    // Instruction name is an attribute (instance calls omit Name; instance comes from preceding Access);
                    // parens and arguments live in child nodes — losing Name leaves bare arguments.
                    case "Instruction": sb.Append(node.Attribute("Name")?.Value ?? ""); AppendTokens(node, sb); break;
                    // Block calls (FC/FB): real export is <CallInfo Name BlockType><Instance Scope><Component/></Instance>( ... ).
                    // Emit instance when present ("DB"( ... ) / #inst( ... )), otherwise block name ("FC"( ... )).
                    // Previously unrecognized, rendering the entire call as "?".
                    case "CallInfo":
                        var inst = node.Element("Instance");
                        var instName = inst?.Element("Component")?.Attribute("Name")?.Value;
                        if (!string.IsNullOrEmpty(instName))
                            sb.Append(RootName(instName!, !Has(inst!.Attribute("Scope")?.Value ?? "", "Local")));
                        else if (!string.IsNullOrEmpty(node.Attribute("Name")?.Value))
                            sb.Append(Quote(node.Attribute("Name")!.Value));
                        AppendTokens(node, sb);
                        break;
                    case "Parameter": sb.Append(node.Attribute("Name")?.Value ?? ""); AppendTokens(node, sb); break;
                    case "NamelessParameter": AppendTokens(node, sb); break;
                    case "Comment":
                    case "LineComment":
                        var ct = node.Descendants("Text").FirstOrDefault()?.Value;
                        if (!string.IsNullOrEmpty(ct)) sb.Append("//" + ct);
                        break;
                }
            }
        }

        private static bool Has(string scope, string word)
            => scope.IndexOf(word, StringComparison.OrdinalIgnoreCase) >= 0;

        private static int ParseNum(XElement e, int def)
            => int.TryParse(e.Attribute("Num")?.Value, out var n) ? n : def;
    }
}
