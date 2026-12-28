using ModelContextProtocol;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using System.Text.Json.Nodes;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Partial: delete family — program blocks (Global DB / Instance DB / FB / FC / OB), PLC tag tables, user-defined data types.
    /// Shared spec across all three tools: dryRun defaults to true, exact path required, preview clearly states the cost,
    /// and real deletion must verify absence via readback.
    ///
    /// Regarding "success" semantics (the easiest place for this family to mislead):
    /// ResponseMessage carries only Message/Meta (no three-state Outcome), so "deleted" vs
    /// "delete called, but key evidence missing" is distinguished only by Message + Warnings. Hard rules:
    ///   - Portal throws -> convert to McpException; **never** swallow into an empty Message reporting success;
    ///   - Post-delete readback did not confirm absence -> Ok=false + "UNVERIFIED" in Message; not a success;
    ///   - Cross-references unavailable during dryRun preview -> Ok remains true (the preview itself succeeded),
    ///     but Message and Warnings must state "unavailable != unused" so it is not misread as "safe to delete".
    /// </summary>
    public static partial class McpServer
    {
        #region delete blocks / tag tables / types

        [McpServerTool(Name = "DeletePlcBlock"), Description(
            "[L2][PLC-Software][Destructive] Preview or delete exactly one PLC block by its exact path, including "
            + "blocks inside nested groups. THIS IS ALSO THE TOOL FOR DELETING A DATA BLOCK: global DB, instance DB, "
            + "ARRAY DB, FB, FC and OB are all PLC blocks, so there is no separate DeleteGlobalDb / DeleteDb / "
            + "DeleteFunctionBlock tool - use this one. Defaults to dryRun=true, which changes nothing and reports "
            + "the resolved target plus its cross references. It never deletes instance DBs or callers "
            + "automatically. Before dryRun=false, review the previewed cross references (or run GetCrossReferences) "
            + "and back the block up with ExportAsDocuments; compile with CompileSoftware after deletion and before "
            + "SaveProject. Regex and wildcards are rejected. To delete a tag table use DeletePlcTagTable, a UDT use "
            + "DeletePlcType.")]
        public static ResponseJsonReport DeletePlcBlock(
            [Description("softwarePath: path in the project structure to the PLC software, e.g. 'PLC_1'")] string softwarePath,
            [Description("blockPath: exact block path, e.g. 'DB_Test' or 'GroupA/FB_Motor'. Regex and wildcards are rejected.")] string blockPath,
            [Description("dryRun: true (default) only resolves and reports the target; false performs Delete() and verifies the block is absent")] bool dryRun = true)
        {
            try
            {
                var data = Portal.DeletePlcBlock(softwarePath, blockPath, dryRun);
                bool crossRefOk = data["crossReferenceAvailable"]?.GetValue<bool>() ?? false;
                int? pinned = data["pinnedBlockNumber"]?.GetValue<int>();

                // Explicit block numbers are lost **at the moment of deletion**; warning afterwards is too late:
                // pin FB to 103 (AutoNumber=false) -> delete -> recreate from the same external source ->
                // new block gets an auto-assigned number, 103 is gone, instance DB links break silently.
                // Regenerating over the existing block without deleting preserves the number — so say
                // "deleting loses the number; regenerate in place if you want to keep it."
                string? pinnedWarning = pinned == null ? null
                    : $"This block has a pinned explicit number {pinned} (AutoNumber=false). "
                      + (dryRun ? "Deleting it permanently loses this number — " : "This number was lost with the block — ")
                      + "recreating from external source assigns an automatic number, silently breaking instance DBs bound to the original number. "
                      + "To update content while keeping the number, do not delete; call GenerateBlocksFromExternalSource directly on the existing block. "
                      + $"If you must delete and recreate, restore the number afterward with InvokeObject: SetAttribute(\"AutoNumber\", false) then SetAttribute(\"Number\", {pinned}).";

                return BuildDeletionReport(
                    data, dryRun, crossRefOk,
                    objectLabel: $"block '{data["resolvedBlockPath"]}'",
                    dryRunTail: "Re-run with dryRun=false to delete.",
                    extraWarning: pinnedWarning,
                    nextActions: dryRun
                        ? new JsonArray
                        {
                            "ExportAsDocuments — export a backup of this block before deleting",
                            "GetCrossReferences — check every caller still referencing it",
                            "Once confirmed, run DeletePlcBlock(dryRun=false)"
                        }
                        : new JsonArray
                        {
                            "CompileSoftware — check for dangling caller references",
                            "SaveProject — save only after confirming everything is clean"
                        });
            }
            catch (PortalException pex)
            {
                throw new McpException(
                    $"Failed deleting PLC block '{blockPath}' [{pex.Code}]: {pex.Message}",
                    pex, McpErrorCode.InternalError);
            }
            catch (Exception ex) when (ex is not McpException)
            {
                throw new McpException(
                    $"Unexpected error deleting PLC block '{blockPath}': {ex.Message}{McpHints.Recovery(ex)}",
                    ex, McpErrorCode.InternalError);
            }
        }

        [McpServerTool(Name = "DeletePlcTagTable"), Description(
            "[L2][PLC-Software][Destructive] Preview or delete ONE PLC tag table (variable table / tag list) "
            + "by name, including tables nested in user groups. Defaults to dryRun=true, which only reports what "
            + "the table contains and deletes nothing. DANGER: deleting a tag table removes the SYMBOLS of every "
            + "tag in it. HMI panels bind PLC tags by symbolic name, so the PLC may still compile clean while the "
            + "HMI silently loses its bindings - always review the previewed tag list and cross references first. "
            + "The default tag table (IsDefault) is refused. Cross references are attempted but may be unavailable "
            + "at tag-table level; the response says explicitly whether they were obtained. Regex and wildcards are "
            + "rejected. Back up first with ExportPlcTagTable.")]
        public static ResponseJsonReport DeletePlcTagTable(
            [Description("softwarePath: path in the project structure to the PLC software, e.g. 'PLC_1'")] string softwarePath,
            [Description("tagTableName: bare table name, or the group-qualified path from GetPlcTagTables (e.g. 'Drives/VFD tags'). Regex and wildcards are rejected.")] string tagTableName,
            [Description("dryRun: true (default) only resolves the table and lists its contents; false performs Delete() and verifies the table is absent")] bool dryRun = true)
        {
            try
            {
                var data = Portal.DeletePlcTagTable(softwarePath, tagTableName, dryRun);
                int tagCount = data["tagCount"]?.GetValue<int>() ?? 0;
                bool crossRefOk = data["crossReferenceAvailable"]?.GetValue<bool>() ?? false;

                var report = BuildDeletionReport(
                    data, dryRun, crossRefOk,
                    objectLabel: $"tag table '{data["resolvedTagTablePath"]}' ({tagCount} tag(s))",
                    dryRunTail: "Re-run with dryRun=false to delete.",
                    extraWarning: null,
                    nextActions: dryRun
                        ? new JsonArray
                        {
                            "ExportPlcTagTable — export a backup of this table before deleting",
                            "GetCrossReferences on related blocks — table-level cross-references may be unavailable, block-level works",
                            "Once confirmed, run DeletePlcTagTable(dryRun=false)"
                        }
                        : new JsonArray
                        {
                            "CompileSoftware — check for broken PLC-side links",
                            "⚠️ PLC compile does not catch HMI symbolic bindings; check screen tags separately",
                            "SaveProject — save only after confirming everything is clean"
                        });

                report.Meta!["tagCount"] = tagCount;
                return report;
            }
            catch (PortalException pex)
            {
                throw new McpException(
                    $"Failed deleting PLC tag table '{tagTableName}' [{pex.Code}]: {pex.Message}",
                    pex, McpErrorCode.InternalError);
            }
            catch (Exception ex) when (ex is not McpException)
            {
                throw new McpException(
                    $"Unexpected error deleting PLC tag table '{tagTableName}': {ex.Message}{McpHints.Recovery(ex)}",
                    ex, McpErrorCode.InternalError);
            }
        }

        [McpServerTool(Name = "DeletePlcType"), Description(
            "[L2][PLC-Software][Destructive] Preview or delete ONE PLC user data type (UDT / PlcType) by its exact "
            + "path. Defaults to dryRun=true. Deleting a UDT breaks every DB and block interface declared with it, "
            + "so the preview reports its cross references (GetCrossReferences works at type level) before you "
            + "commit - review them first. Regex and wildcards are rejected. Export the type first with ExportType, "
            + "and CompileSoftware afterwards.")]
        public static ResponseJsonReport DeletePlcType(
            [Description("softwarePath: path in the project structure to the PLC software, e.g. 'PLC_1'")] string softwarePath,
            [Description("typePath: exact UDT path, e.g. 'UDT_Motor' or 'GroupA/UDT_Motor'. Regex and wildcards are rejected.")] string typePath,
            [Description("dryRun: true (default) only resolves the type and reports its cross references; false performs Delete() and verifies the type is absent")] bool dryRun = true)
        {
            try
            {
                var data = Portal.DeletePlcType(softwarePath, typePath, dryRun);
                bool crossRefOk = data["crossReferenceAvailable"]?.GetValue<bool>() ?? false;

                return BuildDeletionReport(
                    data, dryRun, crossRefOk,
                    objectLabel: $"UDT '{typePath}'",
                    dryRunTail: "Re-run with dryRun=false to delete.",
                    extraWarning: null,
                    nextActions: dryRun
                        ? new JsonArray
                        {
                            "ExportType — export a backup of this UDT before deleting",
                            "GetCrossReferences — check which DBs/blocks use it as a data type",
                            "Once confirmed, run DeletePlcType(dryRun=false)"
                        }
                        : new JsonArray
                        {
                            "CompileSoftware — DBs/blocks missing this type will show up here",
                            "SaveProject — save only after confirming everything is clean"
                        });
            }
            catch (PortalException pex)
            {
                throw new McpException(
                    $"Failed deleting PLC type '{typePath}' [{pex.Code}]: {pex.Message}",
                    pex, McpErrorCode.InternalError);
            }
            catch (Exception ex) when (ex is not McpException)
            {
                throw new McpException(
                    $"Unexpected error deleting PLC type '{typePath}': {ex.Message}{McpHints.Recovery(ex)}",
                    ex, McpErrorCode.InternalError);
            }
        }

        /// <summary>
        /// Shared response builder for all three delete tools. Extracted so "what counts as success" stays identical —
        /// separate copies inevitably drop "readback unconfirmed" or "cross-reference unavailable" wording.
        /// </summary>
        private static ResponseJsonReport BuildDeletionReport(
            JsonObject data, bool dryRun, bool crossRefOk,
            string objectLabel, string dryRunTail, string? extraWarning, JsonArray nextActions)
        {
            bool deleted = data["deleted"]?.GetValue<bool>() ?? false;
            bool verifiedAbsent = data["verifiedAbsent"]?.GetValue<bool>() ?? false;

            var warnings = new List<string>();
            if (data["warnings"] is JsonArray raw)
            {
                warnings.AddRange(raw.Select(w => w?.GetValue<string>()).Where(w => w != null)!);
            }
            if (extraWarning != null) warnings.Add(extraWarning);

            string message;
            bool ok;
            if (dryRun)
            {
                // Preview path: project untouched. Cross-references are the entire value of preview; say clearly if unavailable,
                // otherwise "ok" gets misread as "confirmed safe to delete" — the costliest error for delete tools.
                ok = true;
                message = $"[dryRun] No changes made. Target {objectLabel}; "
                        + (crossRefOk
                            ? $"cross-references: {data["crossReferenceCount"]} (see data.crossReferences)."
                            : "⚠️ cross-references unavailable — this does NOT mean nothing references it; verify manually first.")
                        + dryRunTail;
            }
            else if (deleted && verifiedAbsent)
            {
                ok = true;
                message = $"{objectLabel} deleted and confirmed absent via readback.";
            }
            else
            {
                // Reaching here means Delete() was called, but readback did not confirm absence. Never report success.
                ok = false;
                message = $"⚠ UNVERIFIED: deletion outcome for {objectLabel} could not be confirmed (deleted={deleted}, verifiedAbsent={verifiedAbsent}). "
                        + "Check in TIA whether the object still exists; do not assume it was deleted.";
                warnings.Add("Post-delete readback confirmation failed; this result cannot be trusted.");
            }

            return new ResponseJsonReport
            {
                Ok = ok,
                Message = message,
                Data = data,
                Warnings = warnings.Count > 0 ? warnings.ToArray() : null,
                Meta = new JsonObject
                {
                    ["timestamp"] = DateTime.Now,
                    ["success"] = ok,
                    ["dryRun"] = dryRun,
                    ["deleted"] = deleted,
                    ["verifiedAbsent"] = verifiedAbsent,
                    ["crossReferenceAvailable"] = crossRefOk,
                    ["nextActions"] = nextActions
                }
            };
        }

        #endregion
    }
}
