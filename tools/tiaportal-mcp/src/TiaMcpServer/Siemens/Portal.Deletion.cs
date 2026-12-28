using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Types;
using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Partial: delete program blocks / PLC tag tables / user data types (UDTs).
    ///
    /// Kept in one partial file rather than scattered across Portal.Blocks.cs / Portal.Software.cs because
    /// deletion is the only **irreversible** write category in this server — the guardrails (exact path,
    /// dryRun, post-delete readback) must stay identical across all three entry points.
    ///
    /// Three shared rules:
    /// 1) Exact path only — reject any leaf containing regex metacharacters (see <see cref="ResolveSingleByName"/>).
    /// 2) dryRun=true touches nothing in the project; resolves target and shows impact (cross-references).
    /// 3) dryRun=false re-resolves after Delete(); if still present, throws instead of reporting success.
    ///
    /// Deleting a tag table is even riskier than deleting a block: missing blocks fail PLC compile immediately,
    /// whereas deleting a tag table removes all symbols at once, potentially breaking HMI symbolic bindings
    /// without PLC compile errors. So the preview lists the tags inside the table.
    /// </summary>
    public partial class Portal
    {
        #region delete blocks / tag tables / types

        /// <summary>
        /// Preview or delete **one** PLC block (FB / FC / OB / global DB / instance DB).
        /// dryRun=true (default) only resolves the target without modifying anything.
        /// </summary>
        public JsonObject DeletePlcBlock(string softwarePath, string blockPath, bool dryRun)
        {
            // Validate parameters before connection checks so offline tests exercise these guards too.
            if (string.IsNullOrWhiteSpace(blockPath))
            {
                throw new PortalException(PortalErrorCode.InvalidParams, "DeletePlcBlock: blockPath is empty");
            }

            var leaf = blockPath.Contains("/") ? blockPath.Substring(blockPath.LastIndexOf("/") + 1) : blockPath;
            if (leaf.IndexOfAny(_regexChars) >= 0)
            {
                throw new PortalException(PortalErrorCode.InvalidParams,
                    "DeletePlcBlock requires one exact block path; regular expressions and wildcards are not allowed");
            }

            if (IsProjectNull())
            {
                throw new PortalException(PortalErrorCode.InvalidState,
                    "DeletePlcBlock: no project is open. Connect / AttachToOpenProject first.");
            }

            var block = GetBlock(softwarePath, blockPath);
            if (block == null)
            {
                // List available blocks to distinguish typos from missing blocks.
                var known = GetBlocks(softwarePath);
                var names = known?.Select(GetBlockPath).OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                                  .Take(50).ToList() ?? new List<string>();
                throw new PortalException(PortalErrorCode.NotFound,
                    $"DeletePlcBlock: block '{blockPath}' not found in '{softwarePath}'" +
                    (names.Count > 0
                        ? ". Available (first 50): " + string.Join(", ", names)
                        : " (this PLC has no blocks, or the block list could not be read)") +
                    AvailablePlcPathsSuffix(),
                    names);
            }

            string resolvedPath = GetBlockPath(block);
            string blockType = block.GetType().Name;

            // Capture explicit block numbers before deletion: deleting a pinned FB (e.g. AutoNumber=false, #103)
            // and recreating it from source assigns an automatic number, silently breaking instance DB associations.
            // (Regenerating in-place without deleting preserves the number.)
            int? pinnedNumber = null;
            try
            {
                if (!block.AutoNumber) pinnedNumber = block.Number;
            }
            catch
            {
                // Some block types do not expose Number/AutoNumber; do not block deletion.
            }

            var result = new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["requestedBlockPath"] = blockPath,
                ["resolvedBlockPath"] = resolvedPath,
                ["blockName"] = block.Name,
                ["blockType"] = blockType,
                ["pinnedBlockNumber"] = pinnedNumber,
                ["dryRun"] = dryRun,
                ["deleted"] = false,
                ["verifiedAbsent"] = false
            };

            var warnings = new JsonArray
            {
                "Deleting removes only this single block. Its instance DBs and callers are not deleted "
                + "and will become dangling references — run CompileSoftware afterward to see the full impact."
            };

            // Cross-references: report unavailability honestly rather than implying zero callers.
            var refs = GetCrossReferences(softwarePath, resolvedPath, "Block");
            result["crossReferenceAvailable"] = refs != null;
            if (refs != null)
            {
                result["crossReferenceCount"] = refs.Count;
                result["crossReferences"] = ToCrossReferenceArray(refs);
                AddCrossReferenceCompleteness(result, warnings, LastCrossReferenceTruncation);
            }
            else
            {
                result["crossReferenceCount"] = null;
                result["crossReferences"] = null;
                warnings.Add("WARNING: Cross-references could not be read for this block — that does NOT mean nothing calls it. "
                    + "Back up with ExportAsDocuments first and run CompileSoftware after deleting.");
            }
            result["warnings"] = warnings;

            if (dryRun) return result;

            block.Delete();

            // Proxy is invalid after Delete(); re-resolve from PlcSoftware to verify absence.
            bool absent = GetBlock(softwarePath, resolvedPath) == null;
            result["deleted"] = true;
            result["verifiedAbsent"] = absent;
            if (!absent)
            {
                throw new PortalException(PortalErrorCode.OpennessError,
                    $"DeletePlcBlock: Delete() returned but '{resolvedPath}' is still present");
            }
            return result;
        }

        /// <summary>
        /// Preview or delete a PLC tag table. <paramref name="tagTableName"/> accepts a bare table name or a
        /// group-qualified name returned by GetPlcTagTables (e.g. "Drives/VfdTags"); backslashes are normalized.
        /// dryRun=true (default) only resolves and summarizes contents.
        /// </summary>
        public JsonObject DeletePlcTagTable(string softwarePath, string tagTableName, bool dryRun)
        {
            // Validate parameters before connection checks so offline tests cover these guards.
            if (string.IsNullOrWhiteSpace(tagTableName))
            {
                throw new PortalException(PortalErrorCode.InvalidParams, "DeletePlcTagTable: tagTableName is empty");
            }

            // '/' is allowed as a group separator, so only check the leaf name for regex metacharacters.
            var tableLeaf = tagTableName.Replace('\\', '/').Trim('/');
            tableLeaf = tableLeaf.Contains("/") ? tableLeaf.Substring(tableLeaf.LastIndexOf("/") + 1) : tableLeaf;
            if (tableLeaf.IndexOfAny(_regexChars) >= 0)
            {
                // Keep all delete entry points rejecting regex metacharacters consistently.
                throw new PortalException(PortalErrorCode.InvalidParams,
                    "DeletePlcTagTable requires one exact tag table name or group-qualified path; "
                    + "regular expressions and wildcards are not allowed");
            }

            if (IsProjectNull())
            {
                throw new PortalException(PortalErrorCode.InvalidState,
                    "DeletePlcTagTable: no project is open. Connect / AttachToOpenProject first.");
            }

            var plc = GetPlcSoftware(softwarePath);
            if (plc == null)
            {
                throw new PortalException(PortalErrorCode.NotFound,
                    $"DeletePlcTagTable: PLC software not found at '{softwarePath}'." + AvailablePlcPathsSuffix());
            }

            var group = ResolvePlcTagTableGroup(plc);
            if (group == null)
            {
                throw new PortalException(PortalErrorCode.NotFound,
                    $"DeletePlcTagTable: tag table group not found on '{softwarePath}' (plcType={plc.GetType().FullName})");
            }

            var wanted = tagTableName.Replace('\\', '/').Trim('/');
            var table = FindTagTableWithPath(group, string.Empty, wanted,
                new HashSet<object>(ReferenceEqualityComparer.Instance), out var resolvedPath);
            if (table == null)
            {
                // List available tag tables to distinguish typos from missing tables.
                var known = GetPlcTagTables(softwarePath) ?? new List<string>();
                throw new PortalException(PortalErrorCode.NotFound,
                    $"DeletePlcTagTable: no tag table named '{tagTableName}' in '{softwarePath}'" +
                    (known.Count > 0 ? ". Available: " + string.Join(", ", known) : " (this PLC has no tag tables)"),
                    known);
            }

            var name = TryGetPropertyValue(table, "Name")?.ToString() ?? wanted;
            bool isDefault = TryGetPropertyValue(table, "IsDefault") is bool b && b;
            if (isDefault)
            {
                // A PLC must keep one default tag table; deleting it is unsafe/undefined.
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"DeletePlcTagTable: '{resolvedPath}' is the DEFAULT tag table (IsDefault=true) and is refused. " +
                    "A PLC always needs one default table. To empty it, delete its tags individually in TIA.");
            }

            var tags = CollectTagSummary(table, out int tagCount);
            int userConstants = CountOf(TryGetPropertyValue(table, "UserConstants"));
            int systemConstants = CountOf(TryGetPropertyValue(table, "SystemConstants"));

            var warnings = new JsonArray
            {
                "Deleting this table removes all " + tagCount + " tag symbols at once. "
                + "HMI tags bind PLC tags by symbolic name; PLC compile may still pass while HMI bindings break at runtime.",
                "If deleted tags are referenced by absolute address (%I/%Q/%M), the program may still compile "
                + "but all symbols and comments are permanently lost."
            };

            var result = new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["requestedTagTableName"] = tagTableName,
                ["resolvedTagTablePath"] = resolvedPath,
                ["tagTableName"] = name,
                ["isDefaultTable"] = isDefault,
                ["tagCount"] = tagCount,
                ["tags"] = tags,
                ["userConstantCount"] = userConstants,
                ["systemConstantCount"] = systemConstants,
                ["dryRun"] = dryRun,
                ["deleted"] = false,
                ["verifiedAbsent"] = false
            };

            // Cross-references: report unavailability honestly rather than implying zero users.
            var refs = TryGetTagTableCrossReferences(table, resolvedPath, out var crossRefReason, out var crossRefTruncation);
            result["crossReferenceAvailable"] = refs != null;
            result["crossReferenceUnavailableReason"] = crossRefReason;
            if (refs != null)
            {
                result["crossReferences"] = ToCrossReferenceArray(refs);
                result["crossReferenceCount"] = refs.Count;
                AddCrossReferenceCompleteness(result, warnings, crossRefTruncation);
            }
            else
            {
                result["crossReferences"] = null;
                result["crossReferenceCount"] = null;
                warnings.Add("WARNING: Cross-references could not be queried for this table (see crossReferenceUnavailableReason). "
                    + "That does NOT mean nothing references it. Back up with ExportPlcTagTable first, "
                    + "and verify callers via GetCrossReferences on suspect blocks or in the TIA Portal UI.");
            }

            result["warnings"] = warnings;

            if (dryRun) return result;

            // Invoke Delete() via reflection to stay consistent with object-typed tag table traversal.
            var invoked = TryInvokeVoidMethod(table, "Delete");
            if (!invoked)
            {
                throw new PortalException(PortalErrorCode.OpennessError,
                    $"DeletePlcTagTable: '{resolvedPath}' has no callable Delete() (type={table.GetType().FullName})");
            }

            // Re-resolve from PlcSoftware after Delete() because the old proxy is invalidated.
            var plc2 = GetPlcSoftware(softwarePath);
            var group2 = plc2 == null ? null : ResolvePlcTagTableGroup(plc2);
            bool absent = group2 == null || FindTagTableWithPath(group2, string.Empty, resolvedPath,
                new HashSet<object>(ReferenceEqualityComparer.Instance), out _) == null;

            result["deleted"] = true;
            result["verifiedAbsent"] = absent;
            if (!absent)
            {
                throw new PortalException(PortalErrorCode.OpennessError,
                    $"DeletePlcTagTable: Delete() returned but '{resolvedPath}' is still present");
            }
            return result;
        }

        /// <summary>
        /// Preview or delete a PLC user data type (UDT). dryRun=true (default) only resolves and checks references.
        /// </summary>
        public JsonObject DeletePlcType(string softwarePath, string typePath, bool dryRun)
        {
            // Validate parameters before connection checks.
            if (string.IsNullOrWhiteSpace(typePath))
            {
                throw new PortalException(PortalErrorCode.InvalidParams, "DeletePlcType: typePath is empty");
            }

            var leaf = typePath.Contains("/") ? typePath.Substring(typePath.LastIndexOf("/") + 1) : typePath;
            if (leaf.IndexOfAny(_regexChars) >= 0)
            {
                // GetType() falls back to anchored regex matching when no literal match exists; disallow for deletes.
                throw new PortalException(PortalErrorCode.InvalidParams,
                    "DeletePlcType requires one exact type path; regular expressions and wildcards are not allowed");
            }

            if (IsProjectNull())
            {
                throw new PortalException(PortalErrorCode.InvalidState,
                    "DeletePlcType: no project is open. Connect / AttachToOpenProject first.");
            }

            PlcType? type = GetType(softwarePath, typePath);
            if (type == null)
            {
                throw new PortalException(PortalErrorCode.NotFound,
                    $"DeletePlcType: type '{typePath}' not found in '{softwarePath}'." + AvailablePlcPathsSuffix());
            }

            var result = new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["requestedTypePath"] = typePath,
                ["typeName"] = type.Name,
                ["dryRun"] = dryRun,
                ["deleted"] = false,
                ["verifiedAbsent"] = false
            };

            var warnings = new JsonArray
            {
                "After deleting a UDT, all DBs and block interfaces using it lose their type definition — "
                + "recompile the entire PLC to see the full impact."
            };

            var refs = GetCrossReferences(softwarePath, typePath, "Type");
            result["crossReferenceAvailable"] = refs != null;
            if (refs != null)
            {
                result["crossReferenceCount"] = refs.Count;
                result["crossReferences"] = ToCrossReferenceArray(refs);
                AddCrossReferenceCompleteness(result, warnings, LastCrossReferenceTruncation);
            }
            else
            {
                result["crossReferenceCount"] = null;
                result["crossReferences"] = null;
                warnings.Add("WARNING: Cross-references could not be read for this UDT — that does NOT mean nothing uses it. "
                    + "Back up with ExportType first and run CompileSoftware after deleting.");
            }
            result["warnings"] = warnings;

            if (dryRun) return result;

            type.Delete();
            bool absent = GetType(softwarePath, typePath) == null;
            result["deleted"] = true;
            result["verifiedAbsent"] = absent;
            if (!absent)
            {
                throw new PortalException(PortalErrorCode.OpennessError,
                    $"DeletePlcType: Delete() returned but '{typePath}' is still present");
            }
            return result;
        }

        private static JsonArray ToCrossReferenceArray(List<ModelContextProtocol.CrossReferenceEntry> refs)
        {
            var arr = new JsonArray();
            foreach (var r in refs)
            {
                arr.Add(new JsonObject
                {
                    ["sourceName"] = r.SourceName,
                    ["sourcePath"] = r.SourcePath,
                    ["sourceHierarchy"] = r.SourceHierarchy,
                    ["referenceName"] = r.ReferenceName,
                    ["referencePath"] = r.ReferencePath,
                    ["referenceType"] = r.ReferenceType,
                    ["access"] = r.Access
                });
            }
            return arr;
        }

        /// <summary>
        /// Walks the same tree with the same matching rules as FindTagTable in Portal.Software.cs,
        /// but also returns the group-qualified path so deletion reports exactly which table is targeted.
        /// </summary>
        private static object? FindTagTableWithPath(
            object group, string prefix, string wanted, HashSet<object> visited, out string resolvedPath)
        {
            resolvedPath = wanted;
            if (!visited.Add(group)) return null;

            var tables = TryGetPropertyValue(group, "TagTables");
            if (tables is IEnumerable tEnum and not string)
            {
                foreach (var t in tEnum)
                {
                    if (t == null) continue;
                    var name = TryGetPropertyValue(t, "Name")?.ToString() ?? string.Empty;
                    if (name.Length == 0) continue;
                    var qualified = string.IsNullOrEmpty(prefix) ? name : prefix + "/" + name;
                    if (string.Equals(name, wanted, StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(qualified, wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        resolvedPath = qualified;
                        return t;
                    }
                }
            }

            var groups = TryGetPropertyValue(group, "Groups", "UserGroups", "SubGroups");
            if (groups is IEnumerable gEnum and not string)
            {
                foreach (var sub in gEnum)
                {
                    if (sub == null) continue;
                    var gname = TryGetPropertyValue(sub, "Name")?.ToString() ?? string.Empty;
                    var next = string.IsNullOrEmpty(prefix) ? gname : prefix + "/" + gname;
                    var hit = FindTagTableWithPath(sub, next, wanted, visited, out resolvedPath);
                    if (hit != null) return hit;
                }
            }
            resolvedPath = wanted;
            return null;
        }

        /// <summary>Summarizes tags in the table, capped to keep responses bounded on very large tables.</summary>
        private const int TagPreviewLimit = 200;

        private static JsonArray CollectTagSummary(object table, out int tagCount)
        {
            tagCount = 0;
            var arr = new JsonArray();
            var tags = TryGetPropertyValue(table, "Tags");
            if (tags is not IEnumerable e || tags is string) return arr;

            foreach (var tag in e)
            {
                if (tag == null) continue;
                tagCount++;
                if (arr.Count >= TagPreviewLimit) continue;
                arr.Add(new JsonObject
                {
                    ["name"] = TryGetPropertyValue(tag, "Name")?.ToString(),
                    ["dataType"] = TryGetPropertyValue(tag, "DataTypeName")?.ToString(),
                    ["address"] = TryGetPropertyValue(tag, "LogicalAddress")?.ToString()
                });
            }
            return arr;
        }

        private static int CountOf(object? collection)
        {
            if (collection == null) return 0;
            if (TryGetPropertyValue(collection, "Count") is int n) return n;
            if (collection is IEnumerable e and not string) return e.Cast<object?>().Count(x => x != null);
            return 0;
        }

        /// <summary>
        /// Attempts to obtain CrossReferenceService from the tag table object itself.
        /// On V21, Software/Device/DeviceItem levels report service unavailable (only Block provides it);
        /// probe once and report null + reason honestly if unavailable.
        /// </summary>
        private static List<ModelContextProtocol.CrossReferenceEntry>? TryGetTagTableCrossReferences(
            object table, string resolvedPath, out string? reason, out string? truncation)
        {
            truncation = null;
            var svc = TryGetServiceByTypeSuffix(table, "CrossReferenceService");
            if (svc == null)
            {
                reason = "PlcTagTable does not expose CrossReferenceService (on V21, Software/Device/DeviceItem "
                       + "do not expose it either; only Block does), so references to this table cannot be queried here.";
                return null;
            }

            var raw = TryInvokeGetCrossReferences(svc, "AllObjects");
            if (raw == null)
            {
                reason = "CrossReferenceService was obtained, but GetCrossReferences(AllObjects) could not be invoked.";
                return null;
            }

            reason = null;
            return CrossReferenceFlattener.Flatten(raw, resolvedPath, out truncation, out _);
        }

        /// <summary>
        /// A partial cross-reference list must not read as "only N users" (issue #60):
        /// flag it in the preview and warn before anyone deletes on the strength of it.
        /// </summary>
        private static void AddCrossReferenceCompleteness(JsonObject result, JsonArray warnings, string? truncation)
        {
            result["crossReferenceComplete"] = truncation == null;
            result["crossReferenceTruncation"] = truncation;
            if (truncation != null)
                warnings.Add("WARNING: Cross-reference enumeration was incomplete (stopped early); crossReferenceCount "
                    + "only reflects entries read so far, NOT all references. Back up before deleting and run CompileSoftware afterward. Reason: " + truncation);
        }

        private static bool TryInvokeVoidMethod(object target, string methodName)
        {
            var method = target.GetType().GetMethod(methodName, Type.EmptyTypes);
            if (method == null) return false;
            method.Invoke(target, Array.Empty<object>());
            return true;
        }

        #endregion
    }
}
