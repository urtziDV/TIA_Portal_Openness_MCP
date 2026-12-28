using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;
using System.Xml.Linq;
using TiaMcpServer.ModelContextProtocol;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// 2.7.9: issue #60 (partial cross references reported as success), #63 (structured context for
    /// refused single-object export), #57 (Classic HMI tag table: absolute addresses + reject unknown fields).
    /// </summary>
    internal static class Release279Tests
    {
        internal static void Run(Action<bool, string> check, Action<string, string> skip)
        {
            RunCrossReferences(check);
            RunCrossReferenceWiring(check, skip);
            RunExportErrorContext(check);
            RunClassicHmiTagTable(check);
        }

        // ---------------- #60 ----------------

        private sealed class FakeLocation { public string Name => "NW1"; public string ReferenceLocation => "@FC1 NW1"; public string ReferenceType => "Uses"; public string Access => "Read"; }
        private sealed class FakeReference { public string Name { get; set; } = "FB_Pump"; public string Path => "Program blocks/FB_Pump"; public IEnumerable<FakeLocation>? Locations { get; set; } = new[] { new FakeLocation() }; }
        private sealed class FakeSource
        {
            public string Name { get; set; } = "FC_Main";
            public string Path => "Program blocks/FC_Main";
            public bool Throw { get; set; }
            public bool NullRefs { get; set; }
            public IEnumerable<FakeReference>? References
            {
                get
                {
                    if (Throw) throw new InvalidOperationException("Access to a disposed object");
                    return NullRefs ? null : new[] { new FakeReference() };
                }
            }
        }
        private sealed class FakeResult { public IEnumerable<FakeSource>? Sources { get; set; } }
        private sealed class FakeSourceWithChildren
        {
            public string Name => "DB_Pump";
            public string Path => "Program blocks/DB_Pump";
            public IEnumerable<FakeReference> References => new[] { new FakeReference() };
            public IEnumerable<object> Children { get; set; } = new object[] { new object() };
        }
        private sealed class ChildResult { public IEnumerable<object>? Sources { get; set; } }
        private sealed class LostSource
        {
            public string Name => "FC_Lost";
            public IEnumerable<FakeReference> References => throw new NonRecoverableException("TIA Portal has been closed");
        }
        private sealed class NoSourcesResult { public int Count => 0; }

        private static void RunCrossReferences(Action<bool, string> check)
        {
            var full = CrossReferenceFlattener.Flatten(new FakeResult { Sources = new[] { new FakeSource(), new FakeSource { Name = "FC_Aux" } } }, "fallback", out var t0, out _);
            check(t0 == null && full.Count == 2, "[reverse sentinel] full enumeration: no truncation, both entries present (got " + full.Count + ", truncation=" + (t0 ?? "null") + ")");
            check(full[0].LocationName == "NW1" && full[0].ReferenceName == "FB_Pump", "[reverse sentinel] fields populated as before (Location / Reference)");

            var partial = CrossReferenceFlattener.Flatten(new FakeResult { Sources = new[] { new FakeSource(), new FakeSource { Throw = true } } }, "fallback", out var t1, out _);
            check(partial.Count == 1 && t1 != null, "#60 second source throws: returns collected entry and marks truncated");
            check(t1 != null && t1.Contains("INCOMPLETE") && t1.Contains("disposed"), "#60 truncation reason includes native exception message (got " + (t1 ?? "null") + ")");

            var none = CrossReferenceFlattener.Flatten(new FakeResult { Sources = new[] { new FakeSource { Throw = true } } }, "fallback", out var t2, out _);
            check(none.Count == 0 && t2 != null, "#60 first source throws: empty list must not masquerade as unused");

            CrossReferenceFlattener.Flatten(new NoSourcesResult(), "fallback", out var t3, out _);
            check(t3 != null, "#60 result without Sources collection must mark truncated");

            var skipped = CrossReferenceFlattener.Flatten(new FakeResult { Sources = new[] { new FakeSource(), new FakeSource { NullRefs = true } } }, "fallback", out var t4, out _);
            check(skipped.Count == 1 && t4 != null, "#60 source with null References must mark truncated");

            CrossReferenceFlattener.Flatten(new FakeResult { Sources = Array.Empty<FakeSource>() }, "fallback", out var t5, out _);
            check(t5 == null, "[reverse sentinel] genuinely empty Sources is complete, not truncated");

            CrossReferenceFlattener.Flatten(new ChildResult { Sources = new object[] { new FakeSourceWithChildren { Children = Array.Empty<object>() } } }, "fallback", out var t7, out _);
            check(t7 == null, "[reverse sentinel] empty Children collection is still complete");

            var rethrown = false;
            try { CrossReferenceFlattener.Flatten(new ChildResult { Sources = new object[] { new LostSource() } }, "fallback", out _, out _); }
            catch (Exception ex) { rethrown = PortalFailureClassifier.IsPortalProcessLost(ex); }
            check(rethrown, "#60 lost TIA Portal process mid-walk is rethrown, never reported as partial result");
        }

        /// <summary>The MCP tool and the delete previews live in Siemens-dependent files: pin their shape from source.</summary>
        private static void RunCrossReferenceWiring(Action<bool, string> check, Action<string, string> skip)
        {
            var toolSrc = FindSource(Path.Combine("ModelContextProtocol", "McpServer.PlcSoftware.cs"));
            var delSrc = FindSource(Path.Combine("Siemens", "Portal.Deletion.cs"));
            var portalSrc = FindSource(Path.Combine("Siemens", "Portal.Software.cs"));
            if (toolSrc == null || delSrc == null || portalSrc == null)
            {
                skip("#60 cross-reference truncation wiring (source shape)", "engine source directory not found (repo-only)");
                return;
            }

            var tool = File.ReadAllText(toolSrc);
            var start = tool.IndexOf("Name = \"GetCrossReferences\"", StringComparison.Ordinal);
            var body = start < 0 ? "" : tool.Substring(start, Math.Min(3000, tool.Length - start));
            check(body.Contains("Portal.LastCrossReferenceTruncation") && body.Contains("[\"success\"] = false"),
                "#60 GetCrossReferences reads truncation flag and sets success=false when truncated");

            var del = File.ReadAllText(delSrc);
            var uses = del.Split(new[] { "AddCrossReferenceCompleteness(result, warnings," }, StringSplitOptions.None).Length - 1;
            check(uses == 3, "#60 all three delete previews (block / tag table / UDT) report cross-reference completeness, got " + uses);

            var hmiStart = tool.IndexOf("Name = \"BuildClassicHmiTagTableXml\"", StringComparison.Ordinal);
            var hmiBody = hmiStart < 0 ? "" : tool.Substring(hmiStart, Math.Min(2500, tool.Length - hmiStart));
            check(hmiBody.Contains("catch (ArgumentException ex)") && hmiBody.Contains("McpErrorCode.InvalidParams"),
                "#57 argument validation errors report InvalidParams instead of wrapping as InternalError");

            var portal = File.ReadAllText(portalSrc);
            check(!portal.Contains("TryFlattenCrossReferenceResult"), "#60 old silent-catch flattener must not remain in Portal");
            check(portal.Contains("LastCrossReferenceTruncation = null;"), "#60 truncation flag is cleared at the start of every call");
        }

        // ---------------- #63 ----------------

        private sealed class NonRecoverableException : Exception { internal NonRecoverableException(string m) : base(m) { } }

        private static void RunExportErrorContext(Action<bool, string> check)
        {
            var refused = new Exception("Export failed", new Exception("The export of block 'SyntheticBlock' is not permitted."));
            var c = ExportErrorContext.Build("export", "Block", "PLC_1", "Program blocks/SyntheticBlock", refused);
            check(c["code"]?.ToString() == "ExportFailed" && c["phase"]?.ToString() == "export", "#63 code / phase present");
            check(c["objectKind"]?.ToString() == "Block" && c["objectPath"]?.ToString() == "Program blocks/SyntheticBlock" && c["softwarePath"]?.ToString() == "PLC_1", "#63 object identity present");
            check(c["scope"]?.ToString() == "object", "#63 single-object refusal uses scope=object");
            check(c["reason"]?.ToString() == "notPermitted" && c["rootCauseKnown"]?.GetValue<bool>() == false,
                "#63 'not permitted' alone does not distinguish permission vs capability: reason=notPermitted, rootCauseKnown=false");
            check(c["retryable"]?.GetValue<bool>() == false, "#63 must not be marked retryable");
            check(c["nativeMessage"]?.ToString() == "The export of block 'SyntheticBlock' is not permitted.", "#63 preserves innermost native TIA message");

            var line = ExportErrorContext.Line("export", "Block", "PLC_1", "X", refused);
            JsonObject? parsed = null;
            try { parsed = JsonNode.Parse(line.Substring(ExportErrorContext.Prefix.Length)) as JsonObject; } catch { }
            check(line.StartsWith("ERROR_CONTEXT: ", StringComparison.Ordinal) && parsed != null && !line.Contains("\n"),
                "#63 extra line uses fixed prefix + single-line parseable JSON");

            var lost = ExportErrorContext.Build("export", "Block", "PLC_1", "X", new Exception("Export failed", new NonRecoverableException("TIA Portal has been closed")));
            check(lost["scope"]?.ToString() == "session" && lost["reason"]?.ToString() == "portalProcessLost",
                "#63 lost TIA process uses scope=session, not object");

            var inconsistent = ExportErrorContext.Build("precheck", "Block", "PLC_1", "X", new Exception("Block is inconsistent; TIA Portal does not export inconsistent blocks."));
            check(inconsistent["reason"]?.ToString() == "inconsistent" && inconsistent["rootCauseKnown"]?.GetValue<bool>() == true, "#63 inconsistent block sets reason=inconsistent");

            var noProject = ExportErrorContext.Build("precheck", "Block", "PLC_1", "X", new Exception("No project is open. If a project is already open in the TIA Portal UI, call AttachToOpenProject(projectName); ..."));
            check(noProject["scope"]?.ToString() == "session" && noProject["reason"]?.ToString() == "noProjectOpen", "#63 no open project is session-scoped, not object-scoped");

            var other = ExportErrorContext.Build("export", "Type", "PLC_1", "UDT_X", new Exception("Export failed", new IOException("disk full")));
            check(other["reason"]?.ToString() == "unknown" && other["rootCauseKnown"]?.GetValue<bool>() == false, "[reverse sentinel] unrecognized cause stays unknown");
        }

        // ---------------- #57 ----------------

        // Structure verified by a real V21 import + export in issue #13 (KTP700 Basic PN).
        private const string VerifiedAbsoluteTag = @"<Hmi.Tag.Tag ID=""1"" CompositionName=""Tags"">
  <AttributeList>
    <AcquisitionTriggerMode>Visible</AcquisitionTriggerMode>
    <AddressAccessMode>Absolute</AddressAccessMode>
    <Length>1</Length>
    <LogicalAddress>%M10.0</LogicalAddress>
    <Name>Arranque_Válvula</Name>
  </AttributeList>
  <LinkList>
    <AcquisitionCycle TargetID=""@OpenLink""><Name>1 s</Name></AcquisitionCycle>
    <Connection TargetID=""@OpenLink""><Name>HMI_Conexión_1</Name></Connection>
    <DataType TargetID=""@OpenLink""><Name>Bool</Name></DataType>
    <HmiDataType TargetID=""@OpenLink""><Name>Bool</Name></HmiDataType>
  </LinkList>
</Hmi.Tag.Tag>";

        private static void RunClassicHmiTagTable(Action<bool, string> check)
        {
            // Issue #57 input shape with non-ASCII UTF-8 Spanish names.
            var issueInput = @"{ ""tableName"": ""Tabla_Estándar"", ""connectionName"": ""HMI_Conexión_1"", ""absolute"": true,
  ""tags"": [ { ""name"": ""Arranque_Válvula"", ""dataType"": ""Bool"", ""logicalAddress"": ""%M10.0"" } ] }";
            var r = ClassicHmiTagTableXmlBuilder.BuildFromJson(issueInput);
            var doc = XDocument.Parse(r["xml"]!.ToString());
            var tag = doc.Descendants("Hmi.Tag.Tag").Single();
            check(XNode.DeepEquals(Normalize(tag), Normalize(XElement.Parse(VerifiedAbsoluteTag))),
                "#57 generated tag matches the V21-verified element structure, got: " + tag);
            check(r["ok"]?.GetValue<bool>() == true && r["analysis"]?["absoluteBindingCount"]?.GetValue<int>() == 1,
                "#57 analysis counts 1 absolute binding and sets ok=true");

            var viaAddress = ClassicHmiTagTableXmlBuilder.BuildFromJson(@"{ ""name"": ""T"", ""tags"": [ { ""name"": ""Lámpara"", ""address"": ""%M30.0"", ""connection"": ""HMI_Conexión_1"" } ] }");
            check(viaAddress["xml"]!.ToString().Contains("<LogicalAddress>%M30.0</LogicalAddress>"), "#57 address alias and tag-level connection work");

            check(Throws(@"{ ""name"": ""T"", ""tags"": [ { ""name"": ""A"", ""dataType"": ""Bool"", ""comment"": ""x"" } ] }", "comment", "LogicalAddress"),
                "#57 unknown tag key fails and lists supported keys");
            check(Throws(@"{ ""name"": ""T"", ""connectionNmae"": ""C"", ""tags"": [ { ""name"": ""A"" } ] }", "connectionNmae", "ConnectionName"),
                "#57 misspelled table-level key fails");
            check(Throws(@"{ ""name"": ""T"", ""tags"": [ { ""name"": ""A"", ""logicalAddress"": ""%M1.0"" } ] }", "needs an HMI connection"),
                "#57 absolute address without connection fails instead of creating an internal tag");
            check(Throws(@"{ ""name"": ""T"", ""connectionName"": ""C"", ""tags"": [ { ""name"": ""A"", ""logicalAddress"": ""%M1.0"", ""plcTag"": ""DB1.X"" } ] }", "one addressing mode"),
                "#57 both logicalAddress and plcTag supplied fails");
            check(Throws(@"{ ""name"": ""T"", ""connectionName"": ""C"", ""absolute"": true, ""tags"": [ { ""name"": ""A"" } ] }", "Absolute=true"),
                "#57 absolute=true with missing address fails");
            check(Throws(@"{ ""name"": ""T"", ""connectionName"": ""C"", ""tags"": [ { ""name"": ""A"", ""logicalAddress"": ""M1.0"" } ] }", "starting with %"),
                "#57 address not starting with % fails");
            check(Throws(@"{ ""name"": ""T"", ""connectionName"": ""C"", ""absolute"": 1, ""tags"": [ { ""name"": ""A"" } ] }", "true or false"),
                "#57 absolute=1 fails instead of silently disabling validation");
            check(Throws(@"{ ""name"": ""T"", ""connectionName"": ""C"", ""absolute"": ""yes"", ""tags"": [ { ""name"": ""A"" } ] }", "true or false"),
                "#57 absolute='yes' fails");

            // Reverse sentinels: the existing symbolic and internal forms must come out unchanged.
            var symbolic = ClassicHmiTagTableXmlBuilder.BuildFromJson(@"{ ""Name"": ""Motor"", ""Tags"": [
  {""Name"":""Motor_Start"",""DataType"":""Bool"",""Length"":""1"",""Connection"":""HMI_Connection_1"",""PlcTag"":""DB1_MotorData.Motor.Start""},
  {""Name"":""Speed_Set"",""DataType"":""Int"",""Length"":""2"",""Connection"":""HMI_Connection_1"",""PlcTag"":""DB1_MotorData.SpeedSet""} ] }");
            var sx = symbolic["xml"]!.ToString();
            check(symbolic["ok"]?.GetValue<bool>() == true && symbolic["analysis"]?["symbolicBindingCount"]?.GetValue<int>() == 2
                  && symbolic["analysis"]?["absoluteBindingCount"]?.GetValue<int>() == 0,
                "[reverse sentinel] symbolic addressing unchanged: 2 symbolic bindings, 0 absolute");
            check(sx.Contains("<AddressAccessMode>Symbolic</AddressAccessMode>") && sx.Contains("<LogicalAddress></LogicalAddress>") && sx.Contains("DB1_MotorData.SpeedSet"),
                "[reverse sentinel] symbolic XML shape unchanged (Symbolic + empty LogicalAddress + ControllerTag)");

            var tableConn = ClassicHmiTagTableXmlBuilder.BuildFromJson(@"{ ""name"": ""T"", ""connectionName"": ""C1"", ""tags"": [ { ""name"": ""A"", ""plcTag"": ""DB1.X"" }, { ""name"": ""Internal_1"" } ] }");
            var tx = XDocument.Parse(tableConn["xml"]!.ToString()).Descendants("Hmi.Tag.Tag").ToArray();
            check(tx[0].Element("LinkList")?.Element("Connection")?.Element("Name")?.Value == "C1", "#57 table-level connection applies to symbolic tag with PlcTag");
            check(tx[1].Element("AttributeList")?.Element("AddressAccessMode") == null && tx[1].Element("LinkList")?.Element("Connection") == null,
                "[reverse sentinel] tag without address or symbol stays internal even when table has connectionName");
        }

        private static bool Throws(string json, params string[] mustContain)
        {
            try { ClassicHmiTagTableXmlBuilder.BuildFromJson(json); return false; }
            catch (ArgumentException ex) { return mustContain.All(m => ex.Message.Contains(m)); }
        }

        private static XElement Normalize(XElement e)
            => new XElement(e.Name, e.Attributes(), e.HasElements ? e.Elements().Select(Normalize) : (object)e.Value.Trim());

        private static string? FindSource(string relative)
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            for (var i = 0; i < 10 && dir != null; i++)
            {
                var candidate = Path.Combine(dir, "src", "TiaMcpServer", relative);
                if (File.Exists(candidate)) return candidate;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            return null;
        }
    }
}
