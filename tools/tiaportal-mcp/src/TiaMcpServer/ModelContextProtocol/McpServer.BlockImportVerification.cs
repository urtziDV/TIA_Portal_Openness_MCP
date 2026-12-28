using ModelContextProtocol;
using Siemens.Engineering;
using Siemens.Engineering.SW.Blocks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Three outcomes of post-import readback verification. ResponseMessage only carries Message + Meta
    /// (no three-state Outcome contract), so callers translate these into two states:
    ///   Mismatch -> added to failed[] (real failure; never return as success)
    ///   Unknown  -> normal return, but Message starts with "⚠ UNVERIFIED: " + Meta["verified"]=false
    /// Never collapse Unknown into Verified — pretending an unchecked import succeeded is worse than an error.
    /// </summary>
    internal enum PlcBlockVerificationState
    {
        Verified,
        Mismatch,
        Unknown
    }

    internal sealed class PlcBlockVerificationOutcome
    {
        public PlcBlockVerificationOutcome(PlcBlockVerificationState state, string detail)
        {
            State = state;
            Detail = detail;
        }

        public PlcBlockVerificationState State { get; }
        public string Detail { get; }
    }

    /// <summary>
    /// Block attribute snapshot compared before and after import.
    /// PriorityNumber: SimaticML OB exports omit it and readback often does not expose it either,
    /// so missing PriorityNumber counts as "unavailable", not "mismatch".
    /// </summary>
    internal sealed class PlcBlockAttributeSnapshot
    {
        public string Name { get; set; } = "";
        public int? Number { get; set; }

        /// <summary>OB secondary type (ProgramCycle / Startup / CyclicInterrupt ...). Null for non-OB blocks.</summary>
        public string? SecondaryType { get; set; }
        public int? PriorityNumber { get; set; }
        public string? BlockKind { get; set; }
    }

    /// <summary>
    /// Partial: post-import readback verification.
    ///
    /// Matches on **block name + block number declared in XML**, NOT the XML filename. Two reasons:
    /// 1. Filename != block name. OB100 defaults to "Startup" in TIA; saving its XML as OB100.xml and matching by filename
    ///    reports a **successful import** as "NOT found after import", wasting retries on a non-existent problem.
    /// 2. Conversely, if a block is silently downgraded (.s7dcl OB imports collapsing to OB1), name-only matching may pass;
    ///    only block number catches it.
    /// </summary>
    public static partial class McpServer
    {
        #region block import verification

        /// Post-import check: matches on block name + block number declared in XML rather than filename.
        /// Errors in verification itself (disconnected, stale proxy, unreadable XML block name) become Unknown —
        /// neither faking an import failure nor faking a passing verification.
        /// </summary>
        internal static PlcBlockVerificationOutcome VerifyImportedBlock(string softwarePath, string xmlPath)
        {
            PlcBlockAttributeSnapshot? expected;
            try
            {
                expected = ReadExpectedBlockFromXml(System.IO.File.ReadAllText(xmlPath));
            }
            catch (Exception ex)
            {
                return new PlcBlockVerificationOutcome(PlcBlockVerificationState.Unknown,
                    $"could not read the generated XML back for verification ({ex.Message})");
            }

            if (expected == null)
                return new PlcBlockVerificationOutcome(PlcBlockVerificationState.Unknown,
                    "the generated XML declares no AttributeList/Name, so there is nothing to verify against");

            PlcBlockAttributeSnapshot? actual;
            try
            {
                actual = ReadBackPlcBlockSnapshot(softwarePath, expected);
            }
            catch (Exception ex)
            {
                return new PlcBlockVerificationOutcome(PlcBlockVerificationState.Unknown,
                    $"read-back of block '{expected.Name}' failed ({ex.Message})");
            }

            return CompareBlockSnapshots(expected, actual, System.IO.Path.GetFileNameWithoutExtension(xmlPath));
        }

        /// <summary>
        /// Read back a block after import using "block name + block number declared in XML".
        /// Falls back to block number across all blocks if name lookup misses — OB names can change, numbers do not.
        /// </summary>
        internal static PlcBlockAttributeSnapshot? ReadBackPlcBlockSnapshot(string softwarePath, PlcBlockAttributeSnapshot expected)
        {
            var escaped = Regex.Escape(expected.Name);
            var found = Portal.GetBlocks(softwarePath, $"^{escaped}$");
            if (found == null || found.Count == 0)
                found = Portal.GetBlocks(softwarePath, escaped);

            PlcBlock? hit = found?.FirstOrDefault();

            if (hit == null && expected.Number.HasValue)
            {
                var all = Portal.GetBlocks(softwarePath, "");
                hit = all?.FirstOrDefault(b => SafeNumber(b) == expected.Number.Value);
            }

            return hit == null ? null : SnapshotOf(hit);
        }

        /// <summary>
        /// Extract "what I intended to import" from a SimaticML document.
        /// Name comes from AttributeList/Name (not filename), number from Number, plus SecondaryType for OBs.
        /// </summary>
        internal static PlcBlockAttributeSnapshot? ReadExpectedBlockFromXml(string xml)
        {
            if (string.IsNullOrWhiteSpace(xml))
                return null;

            var doc = XDocument.Parse(xml);
            var obj = doc.Root?.Elements().FirstOrDefault(e =>
                e.Name.LocalName.StartsWith("SW.Blocks.", StringComparison.OrdinalIgnoreCase));
            var attrs = obj?.Element("AttributeList");
            if (attrs == null)
                return null;

            var name = attrs.Element("Name")?.Value?.Trim() ?? "";
            if (string.IsNullOrEmpty(name))
                return null;

            return new PlcBlockAttributeSnapshot
            {
                Name = name,
                Number = ParseIntOrNull(attrs.Element("Number")?.Value),
                SecondaryType = NullIfBlank(attrs.Element("SecondaryType")?.Value),
                // SimaticML OB exports omit PriorityNumber — confirmed against real exports; missing is expected.
                PriorityNumber = ParseIntOrNull(attrs.Element("PriorityNumber")?.Value),
                BlockKind = obj!.Name.LocalName
            };
        }

        /// <summary>
        /// Attribute-by-attribute comparison. Name every mismatch rather than returning a single bool.
        /// Unreadable attributes (e.g. PriorityNumber not exposed by Openness) are not mismatches,
        /// but must be listed so callers do not mistake "unchecked" for "verified".
        /// </summary>
        internal static PlcBlockVerificationOutcome CompareBlockSnapshots(
            PlcBlockAttributeSnapshot expected,
            PlcBlockAttributeSnapshot? actual,
            string importFileNameWithoutExtension = "")
        {
            var fileNameHint = BuildFileNameHint(expected, importFileNameWithoutExtension);

            if (actual == null)
            {
                return new PlcBlockVerificationOutcome(PlcBlockVerificationState.Mismatch,
                    $"block '{expected.Name}'"
                    + (expected.Number.HasValue ? $" (number {expected.Number.Value})" : "")
                    + " NOT found after import" + fileNameHint);
            }

            var mismatches = new List<string>();
            var unavailable = new List<string>();

            if (actual.Name == null)
                unavailable.Add("Name");
            else if (!string.Equals(expected.Name, actual.Name, StringComparison.OrdinalIgnoreCase))
                mismatches.Add($"Name expected '{expected.Name}' actual '{actual.Name}'");

            if (!expected.Number.HasValue)
                unavailable.Add("Number (not declared in the imported XML)");
            else if (!actual.Number.HasValue)
                unavailable.Add("Number (not exposed on read-back)");
            else if (expected.Number.Value != actual.Number.Value)
                mismatches.Add($"Number expected '{expected.Number.Value}' actual '{actual.Number.Value}'");

            if (!string.IsNullOrEmpty(expected.SecondaryType))
            {
                if (string.IsNullOrEmpty(actual.SecondaryType))
                    unavailable.Add("SecondaryType (not exposed on read-back)");
                else if (!string.Equals(expected.SecondaryType, actual.SecondaryType, StringComparison.OrdinalIgnoreCase))
                    mismatches.Add($"SecondaryType expected '{expected.SecondaryType}' actual '{actual.SecondaryType}'");
            }

            // PriorityNumber is lost across XML round-trips: omitted on export and often unexposed on readback.
            // Compare only when both sides provide a value; otherwise record as unavailable.
            if (expected.PriorityNumber.HasValue && actual.PriorityNumber.HasValue)
            {
                if (expected.PriorityNumber.Value != actual.PriorityNumber.Value)
                    mismatches.Add($"PriorityNumber expected '{expected.PriorityNumber.Value}' actual '{actual.PriorityNumber.Value}'");
            }
            else
            {
                unavailable.Add("PriorityNumber (SimaticML block export does not carry it; set/check it in TIA)");
            }

            if (mismatches.Count > 0)
            {
                return new PlcBlockVerificationOutcome(PlcBlockVerificationState.Mismatch,
                    $"block '{actual.Name}' found but attribute mismatch: " + string.Join("; ", mismatches) + fileNameHint);
            }

            var detail = $"block '{actual.Name}'"
                + (actual.Number.HasValue ? $" (number {actual.Number.Value})" : "")
                + " present after import; attributes match" + fileNameHint
                + (unavailable.Count > 0 ? $"; not verifiable via XML round-trip: {string.Join(", ", unavailable)}" : "");

            return new PlcBlockVerificationOutcome(PlcBlockVerificationState.Verified, detail);
        }

        private static string BuildFileNameHint(PlcBlockAttributeSnapshot expected, string fileName)
        {
            if (string.IsNullOrWhiteSpace(fileName)) return "";
            if (string.Equals(fileName, expected.Name, StringComparison.OrdinalIgnoreCase)) return "";

            // Filename OB100 vs block name Startup are not expected to match — comparing filenames misreports success as failure.
            return $" (file name '{fileName}' differs from the block name '{expected.Name}' declared in the XML — "
                 + "normal for OBs, so the block number is the authoritative check)";
        }

        private static PlcBlockAttributeSnapshot SnapshotOf(PlcBlock block)
        {
            var snapshot = new PlcBlockAttributeSnapshot
            {
                Name = block.Name,
                Number = SafeNumber(block),
                BlockKind = block.GetType().Name
            };

            if (block is OB ob)
            {
                try { snapshot.SecondaryType = ob.SecondaryType; } catch { /* On stale proxy prefer unavailable over a false mismatch */ }
            }

            snapshot.PriorityNumber = TryReadPriority(block);
            return snapshot;
        }

        /// <summary>
        /// Priority has no .NET API property (V21 reflection confirmed: OB exposes Name/Number/SecondaryType, etc.);
        /// it can appear only as a dynamic attribute. Query by name and return null (unavailable) if absent — never guess.
        /// </summary>
        private static int? TryReadPriority(PlcBlock block)
        {
            try
            {
                if (block is not IEngineeringObject eo) return null;
                var info = eo.GetAttributeInfos()
                    .FirstOrDefault(a => a.Name.IndexOf("Priority", StringComparison.OrdinalIgnoreCase) >= 0);
                if (info == null) return null;
                var value = eo.GetAttribute(info.Name);
                return value == null ? null : Convert.ToInt32(value);
            }
            catch
            {
                return null;
            }
        }

        private static int? SafeNumber(PlcBlock block)
        {
            try { return block.Number; } catch { return null; }
        }

        private static int? ParseIntOrNull(string? value)
        {
            if (string.IsNullOrWhiteSpace(value)) return null;
            return int.TryParse(value!.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsed) ? parsed : (int?)null;
        }

        private static string? NullIfBlank(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : value!.Trim();

        #endregion
    }
}
