using ModelContextProtocol;
using ModelContextProtocol.Server;
using System;
using System.ComponentModel;
using System.Linq;
using System.Text.Json.Nodes;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Partial: everyday object edits — single PLC tag read/create/edit/delete, create tag/watch tables, delete watch tables,
    /// create instance DB for an FB, delete device, rename/renumber, compile hardware config, archive project. Implementation in Portal.EverydayEdit.cs.
    /// Deletes match DeletePlcBlock: dryRun defaults to true, preview lists impact, real execution verifies via readback.
    /// </summary>
    public static partial class McpServer
    {
        private static McpException EditError(string tool, string what, Exception ex)
        {
            if (ex is PortalException pex)
                return new McpException($"{tool} failed for '{what}' [{pex.Code}]: {pex.Message}", pex,
                    pex.Code == PortalErrorCode.InvalidParams || pex.Code == PortalErrorCode.NotFound ? McpErrorCode.InvalidParams
                    : pex.Code == PortalErrorCode.InvalidState ? McpErrorCode.InvalidRequest : McpErrorCode.InternalError);
            return new McpException($"Unexpected error in {tool} for '{what}': {ex.Message}{McpHints.Recovery(ex)}", ex, McpErrorCode.InternalError);
        }

        private static string[]? WarningsOf(JsonObject data) =>
            data["warnings"] is JsonArray w && w.Count > 0 ? w.Select(x => x?.ToString() ?? "").ToArray() : null;

        [McpServerTool(Name = "GetPlcTags"), Description("[L1][PLC-Software][READ-ONLY] List PLC tags (name, type, address, comment in every project language, HMI flags) without an XML export, from the PLC root AND every software unit (unit tables are listed as 'Software units/<unit>/<table>'; softwareUnit limits the read to one unit). Filter by table, name substring and/or address prefix ('%Q' = every output). includeConstants adds user constants (value = the definition text as written, not evaluated). Use to find what sits on an address or which addresses are free. Capped by maxTags (default 300, Meta.truncated). Requires: Connect + OpenProject (or AttachToOpenProject).")]
        public static ResponseJsonReport GetPlcTags(
            [Description("PLC software path, e.g. 'PLC_1'")] string softwarePath,
            [Description("one table (bare or group-qualified); empty = all")] string tagTableName = "",
            [Description("case-insensitive name substring; empty = all")] string nameFilter = "",
            [Description("address prefix, e.g. '%Q', '%I0.', '%MW'; empty = all")] string addressFilter = "",
            [Description("also list user constants")] bool includeConstants = false,
            [Description("cap (default 300, max 5000)")] int maxTags = 300,
            [Description("software unit name: only that unit's tag tables (nothing from the PLC root or other units); empty = PLC root + all units")] string softwareUnit = "")
        {
            try
            {
                var data = Portal.GetPlcTags(softwarePath, tagTableName, nameFilter, addressFilter, includeConstants, maxTags, softwareUnit);
                bool complete = data["complete"]?.GetValue<bool>() ?? true;
                int matched = data["matchedTags"]!.GetValue<int>();
                int returned = data["returnedTags"]!.GetValue<int>();
                return new ResponseJsonReport
                {
                    Ok = true,
                    Message = $"{matched} tag(s) matched (of {data["totalTags"]} total), returned {returned}"
                              + (matched > returned ? "; truncated — narrow filter or increase maxTags." : ".")
                              + (complete ? "" : " ⚠️ Software units could not be read; only root PLC tag tables are listed (incomplete)."),
                    Data = data,
                    Warnings = WarningsOf(data),
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["readOnly"] = true, ["truncated"] = matched > returned, ["complete"] = complete, ["scope"] = data["scope"]?.ToString() },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("GetPlcTags", softwarePath, ex); }
        }

        [McpServerTool(Name = "SetPlcTag"), Description("[L2][PLC-Software] Create or modify ONE PLC tag in place. Existing tag (any table): change newName / dataType / address / comment; omitted fields stay. Missing tag: created in tagTableName with dataType + address. Tag names are unique per PLC; a clash is refused. Read back (Data.verified); warns when the address is shared. Requires: Connect + OpenProject (or AttachToOpenProject). Then CompileAndDiagnosePlc + SaveProject.")]
        public static ResponseJsonReport SetPlcTag(
            [Description("PLC software path, e.g. 'PLC_1'")] string softwarePath,
            [Description("tag to modify, or name of the tag to create")] string tagName,
            [Description("table for a NEW tag (bare or group-qualified); optional for an existing tag")] string tagTableName = "",
            [Description("rename an existing tag (empty = keep)")] string newName = "",
            [Description("e.g. 'Bool', 'Int', 'Real' (empty = keep; required to create)")] string dataType = "",
            [Description("e.g. '%I0.0', '%Q4.2', '%MW100' (empty = keep; required to create)")] string address = "",
            [Description("comment text (empty = keep)")] string comment = "",
            [Description("culture, e.g. 'zh-CN' (empty = zh-CN, else first project language)")] string commentLanguage = "")
        {
            try
            {
                var data = Portal.SetPlcTag(softwarePath, tagName, tagTableName, newName, dataType, address, comment, commentLanguage);
                bool created = data["created"]!.GetValue<bool>();
                bool changed = data["changed"]!.GetValue<bool>();
                bool verified = data["verified"]!.GetValue<bool>();
                var name = data["after"]?["name"]?.ToString() ?? tagName;
                var msg = created ? $"Created tag '{name}' ({data["after"]?["dataType"]} {data["after"]?["address"]}, table '{data["after"]?["table"]}')."
                    : changed ? $"Updated tag '{tagName}': {string.Join(", ", data["changes"]!.AsArray())}."
                    : $"Tag '{tagName}' already matches requested values; no changes made.";
                msg += verified ? " Verified via readback." : " ⚠️ Readback did not match requested values; see Data.after.";
                if (changed) msg += " Remember to run CompileAndDiagnosePlc and SaveProject.";
                return new ResponseJsonReport
                {
                    Ok = verified,
                    Message = msg,
                    Data = data,
                    Warnings = WarningsOf(data),
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["created"] = created, ["changed"] = changed, ["verified"] = verified },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("SetPlcTag", tagName, ex); }
        }

        [McpServerTool(Name = "DeletePlcTag"), Description("[L2][PLC-Software][Destructive] Preview or delete ONE PLC tag. Defaults to dryRun=true (shows name/type/address/comment). DANGER: code using the symbol falls back to the absolute address or stops compiling, HMI bindings by name break silently, the comment is lost. Verified after delete; then CompileAndDiagnosePlc + SaveProject.")]
        public static ResponseJsonReport DeletePlcTag(
            [Description("PLC software path, e.g. 'PLC_1'")] string softwarePath,
            [Description("exact tag name")] string tagName,
            [Description("optional table to disambiguate")] string tagTableName = "",
            [Description("true (default) previews; false deletes and verifies")] bool dryRun = true)
        {
            try
            {
                var data = Portal.DeletePlcTag(softwarePath, tagName, tagTableName, dryRun);
                var t = data["tag"]!;
                return new ResponseJsonReport
                {
                    Ok = true,
                    Message = dryRun
                        ? $"[dryRun] No changes made. Tag '{t["name"]}' ({t["dataType"]} {t["address"]}, table '{t["table"]}') can be deleted; re-run with dryRun=false to apply."
                        : $"Tag '{t["name"]}' deleted and confirmed absent via readback. Run CompileAndDiagnosePlc to check for broken references, then SaveProject.",
                    Data = data,
                    Warnings = WarningsOf(data),
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["dryRun"] = dryRun },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("DeletePlcTag", tagName, ex); }
        }

        [McpServerTool(Name = "CreatePlcTagTable"), Description(
            "[L2][PLC-Software] Create one EMPTY PLC tag table, optionally inside an existing tag-table group. Names are unique per PLC; a clash is refused. "
            + "Then fill it tag by tag with SetPlcTag (tagTableName = this table), or import a whole table with ImportPlcTagTable. "
            + "Requires: Connect + OpenProject (or AttachToOpenProject). Afterwards SaveProject.")]
        public static ResponseJsonReport CreatePlcTagTable(
            [Description("softwarePath: PLC software path, e.g. 'PLC_1'")] string softwarePath,
            [Description("tagTableName: name of the new tag table")] string tagTableName,
            [Description("groupPath: existing tag-table group, e.g. 'IO' (empty = root)")] string groupPath = "")
        {
            try
            {
                var data = Portal.CreatePlcTagTable(softwarePath, tagTableName, groupPath);
                bool verified = data["verified"]!.GetValue<bool>();
                return new ResponseJsonReport
                {
                    Ok = verified,
                    Message = verified ? $"Created tag table '{data["tablePath"]}' and confirmed via readback. Add tags with SetPlcTag, then SaveProject." : "⚠️ Table creation returned, but readback could not find the table.",
                    Data = data,
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["verified"] = verified },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("CreatePlcTagTable", tagTableName, ex); }
        }

        [McpServerTool(Name = "CreatePlcWatchTable"), Description(
            "[L2][PLC-Software] Create one EMPTY watch table, optionally inside an existing watch-table group. A name clash is refused. "
            + "Entries with a modify value go in with SetWatchTableModifyValue; plain monitor rows are added in the TIA UI. "
            + "Requires: Connect + OpenProject (or AttachToOpenProject). Afterwards SaveProject.")]
        public static ResponseJsonReport CreatePlcWatchTable(
            [Description("softwarePath: PLC software path, e.g. 'PLC_1'")] string softwarePath,
            [Description("watchTableName: name of the new watch table")] string watchTableName,
            [Description("groupPath: existing watch-table group (empty = root)")] string groupPath = "")
        {
            try
            {
                var data = Portal.CreatePlcWatchTable(softwarePath, watchTableName, groupPath);
                bool verified = data["verified"]!.GetValue<bool>();
                return new ResponseJsonReport
                {
                    Ok = verified,
                    Message = verified ? $"Created watch table '{data["tablePath"]}' and confirmed via readback. Remember to SaveProject." : "⚠️ Watch table creation returned, but readback could not find the table.",
                    Data = data,
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["verified"] = verified },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("CreatePlcWatchTable", watchTableName, ex); }
        }

        [McpServerTool(Name = "DeletePlcWatchTable"), Description("[L2][PLC-Software][Destructive] Preview or delete ONE watch table. Defaults to dryRun=true (path and entry count). Affects commissioning only, not the program - but entries, modify values and comments are lost (ExportPlcWatchTable first). Verified after delete; then SaveProject.")]
        public static ResponseJsonReport DeletePlcWatchTable(
            [Description("PLC software path, e.g. 'PLC_1'")] string softwarePath,
            [Description("bare name or group-qualified path")] string watchTableName,
            [Description("true (default) only previews; false deletes and verifies")] bool dryRun = true)
        {
            try
            {
                var data = Portal.DeletePlcWatchTable(softwarePath, watchTableName, dryRun);
                int entries = data["entryCount"]!.GetValue<int>();
                var count = entries >= 0 ? $"{entries} entry/entries" : "entry count unreadable";
                return new ResponseJsonReport
                {
                    Ok = true,
                    Message = dryRun
                        ? $"[dryRun] No changes made. Watch table '{data["watchTable"]}' ({count}) can be deleted; re-run with dryRun=false to apply."
                        : $"Watch table '{data["watchTable"]}' deleted and confirmed absent via readback. Remember to SaveProject.",
                    Data = data,
                    Warnings = WarningsOf(data),
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["dryRun"] = dryRun },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("DeletePlcWatchTable", watchTableName, ex); }
        }

        [McpServerTool(Name = "CreateInstanceDB"), Description("[L2][PLC-Software] Create a single-instance DB for an existing FB directly - no XML, no dummy call. dbName defaults to '<FB>_DB'; dbNumber 0 = auto; groupPath = existing block group. Read back incl. InstanceOfName (Data.verified). Then call the FB with it, CompileAndDiagnosePlc and SaveProject.")]
        public static ResponseJsonReport CreateInstanceDB(
            [Description("PLC software path, e.g. 'PLC_1'")] string softwarePath,
            [Description("the FB (name or group path), e.g. 'FB_Motor'")] string fbName,
            [Description("new instance DB name (empty = '<FB>_DB')")] string dbName = "",
            [Description("DB number, 0 = automatic")] int dbNumber = 0,
            [Description("existing block group (empty = root)")] string groupPath = "")
        {
            try
            {
                var data = Portal.CreateInstanceDB(softwarePath, fbName, dbName, dbNumber, groupPath);
                bool verified = data["verified"]!.GetValue<bool>();
                return new ResponseJsonReport
                {
                    Ok = verified,
                    Message = $"Created instance DB '{data["dbName"]}' (DB{data["dbNumber"]}) for FB '{data["fbName"]}'. "
                              + (verified ? "Confirmed via readback as this FB's instance DB." : "⚠️ Readback InstanceOfName mismatch; see Data.") + " Remember to SaveProject.",
                    Data = data,
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["verified"] = verified },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("CreateInstanceDB", fbName, ex); }
        }

        [McpServerTool(Name = "DeleteDevice"), Description("[L2][Hardware][Destructive] Preview or delete ONE device / station (PLC, HMI, IO device, drive). Defaults to dryRun=true = lists the device, its modules and software (block count), deletes nothing. Give the device name or its CPU/head-module name; a module name is refused. DANGER: deleting a PLC deletes its whole program; network, IO-system, S7 and HMI connections to it are cut. Verified after delete; then SaveProject.")]
        public static ResponseJsonReport DeleteDevice(
            [Description("device (station) name as listed by GetDevices, or its CPU name, e.g. 'PLC_1'")] string devicePath,
            [Description("true (default) only previews; false deletes and verifies")] bool dryRun = true)
        {
            try
            {
                var data = Portal.DeleteDevice(devicePath, dryRun);
                int sw = data["software"]!.AsArray().Count;
                return new ResponseJsonReport
                {
                    Ok = true,
                    Message = dryRun
                        ? $"[dryRun] No changes made. Device '{data["deviceName"]}'" + (sw > 0 ? $" contains {sw} software container(s) (programs will also be deleted; see Data.software)" : "") + "; re-run with dryRun=false to apply."
                        : $"Device '{data["deviceName"]}' deleted and confirmed absent via readback. Remember to SaveProject.",
                    Data = data,
                    Warnings = WarningsOf(data),
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["dryRun"] = dryRun, ["softwareCount"] = sw },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("DeleteDevice", devicePath, ex); }
        }

        [McpServerTool(Name = "RenamePlcObject"), Description("[L2][PLC-Software] Rename a PLC block (and/or renumber), a UDT, a tag table, a watch table or a device; kind = block | type | tagtable | watchtable | device. Clashes refused first; read back (Data.verified). TIA updates calls in the project; exported files, HMI scripts and hard-coded DB numbers do not follow. V20 cannot rename watch tables. Then CompileAndDiagnosePlc + SaveProject.")]
        public static ResponseJsonReport RenamePlcObject(
            [Description("block | type | tagtable | watchtable | device")] string kind,
            [Description("current name or path (tables: group-qualified allowed; device: name)")] string objectPath,
            [Description("new name (empty = keep, e.g. when only renumbering)")] string newName = "",
            [Description("new block number (blocks only, 0 = keep)")] int newNumber = 0,
            [Description("PLC software path, e.g. 'PLC_1' (not for kind=device)")] string softwarePath = "")
        {
            try
            {
                var data = Portal.RenamePlcObject(kind, softwarePath, objectPath, newName, newNumber);
                bool changed = data["changed"]!.GetValue<bool>();
                bool verified = data["verified"]!.GetValue<bool>();
                var msg = !changed ? $"'{data["oldName"]}' already has the requested name/number; no changes made."
                    : "Updated: " + string.Join(", ", new[]
                        {
                            data["oldName"]?.ToString() != data["newName"]?.ToString() ? $"'{data["oldName"]}' → '{data["newName"]}'" : null,
                            data["newNumber"] != null && data["oldNumber"]?.ToString() != data["newNumber"]?.ToString() ? $"'{data["newName"]}' number {data["oldNumber"]} → {data["newNumber"]}" : null,
                        }.Where(x => x != null)) + ". "
                      + (verified ? "Verified via readback." : "⚠️ Readback mismatch; see Data.") + " Remember to run CompileAndDiagnosePlc and SaveProject.";
                return new ResponseJsonReport
                {
                    Ok = verified,
                    Message = msg,
                    Data = data,
                    Warnings = WarningsOf(data),
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["changed"] = changed, ["verified"] = verified },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("RenamePlcObject", objectPath, ex); }
        }

        [McpServerTool(Name = "CompileHardware"), Description("[L2][Hardware] Compile the HARDWARE configuration of one device (modules, addresses, network, firmware) and return TIA's errors/warnings - CompileSoftware / CompileAndDiagnosePlc do not cover this; use after PlugDeviceItem, IO-address or network changes. Requires: Connect + OpenProject, and the PLC offline (GoOffline first).")]
        public static ResponseJsonReport CompileHardware(
            [Description("device (station) name as listed by GetDevices, e.g. 'PLC_1'")] string devicePath)
        {
            try
            {
                var (result, target) = Portal.CompileHardware(devicePath);
                var collected = CollectCompilerMessages(result.Messages);
                JsonArray Arr(System.Collections.Generic.IEnumerable<string> xs) => new JsonArray(xs.Select(x => (JsonNode)JsonValue.Create(x)!).ToArray());
                bool hasErrors = result.ErrorCount > 0 || result.State.ToString().Equals("Error", StringComparison.OrdinalIgnoreCase);
                bool collectedAll = collected.CollectFailures.Count == 0;
                return new ResponseJsonReport
                {
                    // Compile finished; the result itself is the answer. When details are incomplete, Ok=false ("0 items" may mean missing).
                    Ok = collectedAll,
                    Message = $"Hardware compile finished ({target}): State={result.State}, errors={result.ErrorCount}, warnings={result.WarningCount}. "
                              + (hasErrors ? "See Errors. " : "")
                              + (collectedAll ? "" : "⚠️ Some details were not collected; see Data.collectFailures."),
                    Errors = collected.Errors.ToArray(),
                    Warnings = collected.Warnings.ToArray(),
                    Data = new JsonObject
                    {
                        ["devicePath"] = devicePath,
                        ["compiledVia"] = target,
                        ["state"] = result.State.ToString(),
                        ["errorCount"] = result.ErrorCount,
                        ["warningCount"] = result.WarningCount,
                        ["collectFailures"] = Arr(collected.CollectFailures),
                    },
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["errorCount"] = result.ErrorCount },
                };
            }
            catch (Exception ex) when (ex is not McpException && IsOnlineModeError(ex))
            {
                throw new McpException($"CompileHardware: '{devicePath}' is online, and TIA does not compile while online. Call GoOffline first, then retry. ({ex.Message})", ex, McpErrorCode.InvalidRequest);
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("CompileHardware", devicePath, ex); }
        }

        [McpServerTool(Name = "ArchiveProject"), Description("[L1][Project] Archive the open project into one file (.zap20/.zap21, TIA 'Archive...') for backup or hand-over; the project itself is unchanged. Must be saved first (unsaved changes are refused - SaveProject; the engine never saves on its own). mode: compressed (default) | none | discard | discardcompressed. Existing archives are never overwritten.")]
        public static ResponseJsonReport ArchiveProject(
            [Description("folder for the archive (created if missing)")] string targetDirectory,
            [Description("file name without extension (empty = '<project>_yyyyMMdd_HHmm')")] string archiveName = "",
            [Description("compressed (default) | none | discard | discardcompressed")] string mode = "compressed")
        {
            try
            {
                var data = Portal.ArchiveProject(targetDirectory, archiveName, mode);
                bool verified = data["verified"]!.GetValue<bool>();
                return new ResponseJsonReport
                {
                    Ok = verified,
                    Message = verified
                        ? $"Project archived: {data["archivePath"]} ({Math.Round((data["sizeBytes"]?.GetValue<long>() ?? 0) / 1048576.0, 1)} MB, {data["seconds"]} s)."
                        : "Archive executed, but the resulting archive file was not found in the target directory — please check the directory.",
                    Data = data,
                    OutputPath = data["archivePath"]?.ToString(),
                    Meta = new JsonObject { ["timestamp"] = DateTime.Now, ["verified"] = verified },
                };
            }
            catch (Exception ex) when (ex is not McpException) { throw EditError("ArchiveProject", targetDirectory, ex); }
        }
    }
}
