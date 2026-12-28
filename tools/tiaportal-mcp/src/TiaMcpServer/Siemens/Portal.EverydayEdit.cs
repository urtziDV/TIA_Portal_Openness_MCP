using Siemens.Engineering;
using Siemens.Engineering.HW;
using Siemens.Engineering.SW;
using Siemens.Engineering.SW.Blocks;
using Siemens.Engineering.SW.Tags;
using Siemens.Engineering.SW.WatchAndForceTables;
using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json.Nodes;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Partial: everyday object editing — read/create/edit/delete individual PLC tags, create tag/watch tables,
    /// delete watch tables, create instance DBs for FBs, delete devices, rename/renumber blocks, rename tag tables /
    /// data types / watch tables / devices, compile hardware configuration, and archive projects.
    ///
    /// All members exist in both V20 and V21 PublicAPI. Property writes always go through IEngineeringObject.SetAttribute
    /// (some CLR setters are missing on V20, e.g. watch table Name); TIA throws on disallowed edits and errors are reported verbatim.
    /// Deletion tools match DeletePlcBlock: dryRun defaults to true, previews impact, and verifies absence after deleting.
    /// </summary>
    public partial class Portal
    {
        private const int TagListDefaultLimit = 300;

        private sealed class TagHit
        {
            public PlcTag Tag = null!;
            public PlcTagTable Table = null!;
            public string TablePath = "";
        }

        private PlcSoftware RequirePlc(string tool, string softwarePath)
        {
            if (IsProjectNull())
            {
                throw new PortalException(PortalErrorCode.InvalidState,
                    $"{tool}: no project is open. Connect + OpenProject (or AttachToOpenProject) first.");
            }
            var plc = GetPlcSoftware(softwarePath);
            if (plc == null)
            {
                throw new PortalException(PortalErrorCode.NotFound,
                    $"{tool}: PLC software not found at '{softwarePath}'." + AvailablePlcPathsSuffix());
            }
            return plc;
        }

        /// <summary>All tag tables (including nested groups) with group-qualified paths.</summary>
        private static List<(PlcTagTable Table, string Path)> AllTagTables(PlcSoftware plc)
        {
            var list = new List<(PlcTagTable, string)>();
            CollectTagTables(plc.TagTableGroup, "", list);
            return list;
        }

        private static void CollectTagTables(PlcTagTableGroup? g, string prefix, List<(PlcTagTable, string)> list)
        {
            if (g == null) return;
            foreach (var t in g.TagTables)
                list.Add((t, prefix.Length == 0 ? t.Name : prefix + "/" + t.Name));
            foreach (PlcTagTableGroup sub in g.Groups)
                CollectTagTables(sub, prefix.Length == 0 ? sub.Name : prefix + "/" + sub.Name, list);
        }

        private static (PlcTagTable Table, string Path)? FindTagTableByName(List<(PlcTagTable Table, string Path)> tables, string wanted)
        {
            var w = (wanted ?? "").Replace('\\', '/').Trim('/');
            var exact = tables.Where(t => string.Equals(t.Path, w, StringComparison.OrdinalIgnoreCase)).ToList();
            if (exact.Count == 1) return exact[0];
            var byName = tables.Where(t => string.Equals(t.Table.Name, w, StringComparison.OrdinalIgnoreCase)).ToList();
            if (byName.Count == 1) return byName[0];
            if (byName.Count > 1)
            {
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"tag table name '{wanted}' is ambiguous: " + string.Join(", ", byName.Select(t => t.Path)) + " — give the group-qualified path");
            }
            return null;
        }

        private static List<TagHit> FindTagsByName(List<(PlcTagTable Table, string Path)> tables, string name)
        {
            var hits = new List<TagHit>();
            foreach (var (table, path) in tables)
            {
                var t = table.Tags.Find(name);
                if (t != null) hits.Add(new TagHit { Tag = t, Table = table, TablePath = path });
            }
            return hits;
        }

        private static JsonObject ReadComment(MultilingualText? text)
        {
            var o = new JsonObject();
            if (text == null) return o;
            try
            {
                foreach (var item in text.Items)
                {
                    var culture = item.Language?.Culture?.Name ?? "";
                    var s = item.Text ?? "";
                    if (culture.Length > 0 && s.Length > 0) o[culture] = s;
                }
            }
            catch (Exception ex)
            {
                o["_error"] = ex.Message;
            }
            return o;
        }

        private static JsonObject TagToJson(PlcTag tag, string tablePath)
        {
            var o = new JsonObject
            {
                ["name"] = tag.Name,
                ["table"] = tablePath,
                ["dataType"] = tag.DataTypeName,
                ["address"] = tag.LogicalAddress,
                ["comment"] = ReadComment(tag.Comment),
            };
            try
            {
                o["externalAccessible"] = tag.ExternalAccessible;
                o["externalVisible"] = tag.ExternalVisible;
                o["externalWritable"] = tag.ExternalWritable;
            }
            catch { /* Occasional safety tags cannot expose these properties; keep main fields */ }
            return o;
        }

        // ─────────────────────────────────────────────────────────────── GetPlcTags
        public JsonObject GetPlcTags(string softwarePath, string tagTableName, string nameFilter, string addressFilter, bool includeConstants, int maxTags, string softwareUnit = "")
        {
            var plc = RequirePlc("GetPlcTags", softwarePath);
            // #68: read the software units' tag tables too, under "Software units/<unit>/...". softwareUnit set =
            // that unit only (nothing from the PLC root or other units, so same-named tables cannot mix).
            var unitScope = (softwareUnit ?? "").Trim();
            var tables = unitScope.Length == 0 ? AllTagTables(plc) : new List<(PlcTagTable Table, string Path)>();
            var units = SelectSoftwareUnits(plc, unitScope, "GetPlcTags", out var unitFailure);
            foreach (var u in units)
                CollectTagTables(u.TagTableGroup, $"{SoftwareUnitsRoot}/{u.Name}", tables);
            if (!string.IsNullOrWhiteSpace(tagTableName))
            {
                var hit = FindTagTableByName(tables, tagTableName);
                if (hit == null)
                {
                    throw new PortalException(PortalErrorCode.NotFound,
                        $"GetPlcTags: no tag table '{tagTableName}' in '{softwarePath}'. Available: " + string.Join(", ", tables.Select(t => t.Path)));
                }
                tables = new List<(PlcTagTable, string)> { hit.Value };
            }
            int limit = maxTags <= 0 ? TagListDefaultLimit : Math.Min(maxTags, 5000);
            var nf = (nameFilter ?? "").Trim();
            var arr = new JsonArray();
            var consts = new JsonArray();
            int matched = 0, total = 0;
            foreach (var (table, path) in tables)
            {
                foreach (var tag in table.Tags)
                {
                    total++;
                    if (nf.Length > 0 && tag.Name.IndexOf(nf, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    if (!EverydayEditSpec.AddressMatches(tag.LogicalAddress, addressFilter)) continue;
                    matched++;
                    if (arr.Count < limit) arr.Add(TagToJson(tag, path));
                }
                if (includeConstants)
                {
                    foreach (var c in table.UserConstants)
                    {
                        if (nf.Length > 0 && c.Name.IndexOf(nf, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        consts.Add(new JsonObject
                        {
                            ["name"] = c.Name,
                            ["table"] = path,
                            ["dataType"] = c.DataTypeName,
                            ["value"] = c.Value,
                            ["comment"] = ReadComment(c.Comment),
                        });
                    }
                }
            }
            var result = new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["tables"] = new JsonArray(tables.Select(t => (JsonNode)JsonValue.Create(t.Path)!).ToArray()),
                ["totalTags"] = total,
                ["matchedTags"] = matched,
                ["returnedTags"] = arr.Count,
                ["truncated"] = matched > arr.Count,
                ["tags"] = arr,
            };
            if (includeConstants) result["userConstants"] = consts;
            result["scope"] = unitScope.Length == 0 ? "plcRootAndSoftwareUnits" : "softwareUnit";
            result["softwareUnits"] = new JsonArray(units.Select(u => (JsonNode)JsonValue.Create(u.Name)!).ToArray());
            result["complete"] = unitFailure == null;
            if (unitFailure != null)
                result["warnings"] = new JsonArray((JsonNode)JsonValue.Create(
                    $"The software units could not be read ({unitFailure}); only the PLC root tag tables are listed. The list is INCOMPLETE.")!);
            return result;
        }

        // ─────────────────────────────────────────────────────────────── SetPlcTag
        /// <summary>
        /// Pre-validate comment language before writing: if validated after rename/type/address changes,
        /// an InvalidParams error would leave earlier fields already mutated.
        /// <paramref name="probe"/> = any existing object's comment in the same project (project languages are shared);
        /// null = cannot pre-check, defer to write time.
        /// </summary>
        private static void PrecheckCommentLanguage(MultilingualText? probe, string? comment, string language)
        {
            if (probe == null || string.IsNullOrEmpty(comment)) return;
            ResolveCommentItem(probe, language, out _);
        }

        private static MultilingualTextItem ResolveCommentItem(MultilingualText text, string language, out string usedCulture)
        {
            var items = text.Items.ToList();
            var cultures = items.Select(i => i.Language?.Culture?.Name ?? "").Where(c => c.Length > 0).ToList();
            MultilingualTextItem? target;
            if (string.IsNullOrWhiteSpace(language))
            {
                // Default to English (en-US); fall back to the first project language if absent (never add project languages automatically).
                target = items.FirstOrDefault(i => string.Equals(i.Language?.Culture?.Name, "en-US", StringComparison.OrdinalIgnoreCase))
                         ?? items.FirstOrDefault();
            }
            else
            {
                target = items.FirstOrDefault(i => string.Equals(i.Language?.Culture?.Name, language.Trim(), StringComparison.OrdinalIgnoreCase));
            }
            if (target == null)
            {
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"comment language '{language}' is not a project language. Project languages: " + (cultures.Count > 0 ? string.Join(", ", cultures) : "(none)")
                    + ". Add the language in TIA (Project languages) first, or pick one of these.");
            }
            usedCulture = target.Language?.Culture?.Name ?? "";
            return target;
        }

        public JsonObject SetPlcTag(string softwarePath, string tagName, string tagTableName, string newName, string dataType, string address, string comment, string commentLanguage)
        {
            var p = EverydayEditSpec.NameProblem(tagName, "tagName");
            if (p != null) throw new PortalException(PortalErrorCode.InvalidParams, "SetPlcTag: " + p);
            if (!string.IsNullOrEmpty(newName))
            {
                p = EverydayEditSpec.NameProblem(newName, "newName");
                if (p != null) throw new PortalException(PortalErrorCode.InvalidParams, "SetPlcTag: " + p);
            }
            var plc = RequirePlc("SetPlcTag", softwarePath);
            var tables = AllTagTables(plc);
            var hits = FindTagsByName(tables, tagName);
            (PlcTagTable Table, string Path)? wantedTable = string.IsNullOrWhiteSpace(tagTableName) ? null : FindTagTableByName(tables, tagTableName);
            if (!string.IsNullOrWhiteSpace(tagTableName) && wantedTable == null)
            {
                throw new PortalException(PortalErrorCode.NotFound,
                    $"SetPlcTag: no tag table '{tagTableName}' in '{softwarePath}'. Available: " + string.Join(", ", tables.Select(t => t.Path)));
            }
            PrecheckCommentLanguage(hits.Count == 1 ? hits[0].Tag.Comment : tables.SelectMany(t => t.Table.Tags).FirstOrDefault()?.Comment, comment, commentLanguage);

            bool created = false;
            TagHit hit;
            if (hits.Count == 0)
            {
                // Create: PLC tag names are unique across the PLC; table, data type, and address are required.
                if (wantedTable == null)
                    throw new PortalException(PortalErrorCode.InvalidParams,
                        $"SetPlcTag: tag '{tagName}' does not exist; to create it give tagTableName (one of: {string.Join(", ", tables.Select(t => t.Path))}), dataType and address.");
                if (string.IsNullOrWhiteSpace(dataType) || string.IsNullOrWhiteSpace(address))
                    throw new PortalException(PortalErrorCode.InvalidParams,
                        $"SetPlcTag: tag '{tagName}' does not exist; creating it needs both dataType (e.g. 'Bool') and address (e.g. '%Q0.0').");
                if (!string.IsNullOrEmpty(newName))
                    throw new PortalException(PortalErrorCode.InvalidParams, "SetPlcTag: newName only applies to an existing tag; to create, put the name in tagName.");
                var t = wantedTable.Value.Table.Tags.Create(tagName, dataType.Trim(), address.Trim());
                hit = new TagHit { Tag = t, Table = wantedTable.Value.Table, TablePath = wantedTable.Value.Path };
                created = true;
            }
            else if (hits.Count > 1)
            {
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"SetPlcTag: tag '{tagName}' exists in several tables ({string.Join(", ", hits.Select(h => h.TablePath))}) — TIA should not allow this; fix it in TIA first.");
            }
            else
            {
                hit = hits[0];
                if (wantedTable != null && wantedTable.Value.Path != hit.TablePath)
                {
                    throw new PortalException(PortalErrorCode.InvalidParams,
                        $"SetPlcTag: tag '{tagName}' lives in table '{hit.TablePath}', not '{tagTableName}'. Moving a tag between tables is not supported here; "
                        + "leave tagTableName empty to edit it where it is.");
                }
            }

            var before = created ? null : TagToJson(hit.Tag, hit.TablePath);
            var changes = new List<string>();
            if (!created && !string.IsNullOrWhiteSpace(newName) && newName != hit.Tag.Name
                && !string.Equals(newName, hit.Tag.Name, StringComparison.OrdinalIgnoreCase))
            {
                // Case-only rename is not a collision (Find is case-insensitive and returns self).
                var clash = FindTagsByName(tables, newName);
                if (clash.Count > 0)
                    throw new PortalException(PortalErrorCode.InvalidParams,
                        $"SetPlcTag: a tag named '{newName}' already exists (table '{clash[0].TablePath}'). Tag names are unique per PLC. Nothing was changed.");
            }
            string? usedCulture = null;
            try
            {
                if (!created)
                {
                    if (!string.IsNullOrWhiteSpace(newName) && newName != hit.Tag.Name)
                    {
                        hit.Tag.SetAttribute("Name", newName);
                        changes.Add("name");
                    }
                    if (!string.IsNullOrWhiteSpace(dataType) && !string.Equals(dataType.Trim(), hit.Tag.DataTypeName, StringComparison.OrdinalIgnoreCase))
                    {
                        hit.Tag.SetAttribute("DataTypeName", dataType.Trim());
                        changes.Add("dataType");
                    }
                    if (!string.IsNullOrWhiteSpace(address) && EverydayEditSpec.NormalizeAddress(address) != EverydayEditSpec.NormalizeAddress(hit.Tag.LogicalAddress))
                    {
                        hit.Tag.SetAttribute("LogicalAddress", address.Trim());
                        changes.Add("address");
                    }
                }
                if (comment != null && comment.Length > 0)
                {
                    ResolveCommentItem(hit.Tag.Comment, commentLanguage, out var c).SetAttribute("Text", comment);
                    usedCulture = c;
                    changes.Add("comment");
                }
            }
            catch (Exception ex) when (created || changes.Count > 0)
            {
                string current = tagName;
                try { current = hit.Tag.Name; } catch { }
                throw new PortalException(PortalErrorCode.OpennessError,
                    EverydayEditSpec.PartialApplyMessage("SetPlcTag", "tag", tagName, current, created, changes, ex.Message), inner: ex);
            }

            // Read back by searching the PLC again (after a rename, the old name should no longer resolve).
            var finalName = !created && !string.IsNullOrWhiteSpace(newName) ? newName : tagName;
            var tables2 = AllTagTables(plc);
            var again = FindTagsByName(tables2, finalName);
            bool verified = again.Count == 1;
            JsonObject? after = verified ? TagToJson(again[0].Tag, again[0].TablePath) : null;
            if (verified)
            {
                if (!string.IsNullOrWhiteSpace(dataType) && !string.Equals(after!["dataType"]?.ToString(), dataType.Trim(), StringComparison.OrdinalIgnoreCase)) verified = false;
                if (!string.IsNullOrWhiteSpace(address) && EverydayEditSpec.NormalizeAddress(after!["address"]?.ToString()) != EverydayEditSpec.NormalizeAddress(address)) verified = false;
                if (usedCulture != null && after!["comment"]?[usedCulture]?.ToString() != comment) verified = false;
            }
            if (!created && !string.Equals(finalName, tagName, StringComparison.OrdinalIgnoreCase) && FindTagsByName(tables2, tagName).Count > 0) verified = false;

            // Warn on address overlap without blocking: TIA allows it (yellow warning) during I/O migration.
            var warnings = new JsonArray();
            var addr = after?["address"]?.ToString();
            if (!string.IsNullOrEmpty(addr))
            {
                var same = tables2.SelectMany(t => t.Table.Tags.Select(x => (x, t.Path)))
                    .Where(x => x.x.Name != finalName && EverydayEditSpec.NormalizeAddress(x.x.LogicalAddress) == EverydayEditSpec.NormalizeAddress(addr))
                    .Select(x => x.x.Name + " (" + x.Path + ")").ToList();
                if (same.Count > 0) warnings.Add($"Address {addr} is also used by: {string.Join(", ", same)}. TIA allows overlap, but this often means an incomplete migration — update or delete the old tag after confirming.");
            }
            foreach (var w in EverydayEditSpec.TagEditWarnings(created, changes)) warnings.Add(w);
            return new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["created"] = created,
                ["changed"] = created || changes.Count > 0,
                ["changes"] = ToJsonArray(changes),
                ["commentLanguage"] = usedCulture,
                ["before"] = before,
                ["after"] = after,
                ["verified"] = verified,
                ["warnings"] = warnings,
            };
        }

        // ─────────────────────────────────────────────────────────────── DeletePlcTag
        public JsonObject DeletePlcTag(string softwarePath, string tagName, string tagTableName, bool dryRun)
        {
            var p = EverydayEditSpec.NameProblem(tagName, "tagName");
            if (p != null) throw new PortalException(PortalErrorCode.InvalidParams, "DeletePlcTag: " + p);
            var plc = RequirePlc("DeletePlcTag", softwarePath);
            var tables = AllTagTables(plc);
            var hits = FindTagsByName(tables, tagName);
            if (!string.IsNullOrWhiteSpace(tagTableName))
            {
                var t = FindTagTableByName(tables, tagTableName);
                if (t == null)
                    throw new PortalException(PortalErrorCode.NotFound,
                        $"DeletePlcTag: no tag table '{tagTableName}' in '{softwarePath}'. Available: " + string.Join(", ", tables.Select(x => x.Path)));
                hits = hits.Where(h => h.TablePath == t.Value.Path).ToList();
            }
            if (hits.Count == 0)
                throw new PortalException(PortalErrorCode.NotFound,
                    $"DeletePlcTag: no tag named '{tagName}'" + (string.IsNullOrWhiteSpace(tagTableName) ? "" : $" in table '{tagTableName}'") + $" on '{softwarePath}'. Use GetPlcTags to list tags.");
            if (hits.Count > 1)
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"DeletePlcTag: '{tagName}' found in several tables ({string.Join(", ", hits.Select(h => h.TablePath))}); give tagTableName.");
            var hit = hits[0];
            var info = TagToJson(hit.Tag, hit.TablePath);
            var result = new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["tag"] = info,
                ["dryRun"] = dryRun,
                ["deleted"] = false,
                ["verifiedAbsent"] = false,
                ["warnings"] = new JsonArray
                {
                    "After deletion, symbolic references in the PLC program become absolute addresses or compile errors; HMI symbolic tag bindings break silently until runtime/HMI compile.",
                    "Tag comments are permanently lost on deletion — call ExportPlcTagTable first to back them up."
                },
            };
            if (dryRun) return result;
            hit.Tag.Delete();
            bool absent = FindTagsByName(AllTagTables(plc), tagName).Count == 0;
            result["deleted"] = true;
            result["verifiedAbsent"] = absent;
            if (!absent)
                throw new PortalException(PortalErrorCode.OpennessError, $"DeletePlcTag: Delete() returned but '{tagName}' is still present");
            return result;
        }

        // ─────────────────────────────────────────────────────────────── CreatePlcTagTable / CreatePlcWatchTable
        private static PlcTagTableGroup? FindTagTableGroup(PlcSoftware plc, string? groupPath)
        {
            PlcTagTableGroup cur = plc.TagTableGroup;
            foreach (var n in EverydayEditSpec.GroupPath(EverydayEditSpec.KindTagTable, groupPath, cur.Name))
            {
                PlcTagTableGroup? next = cur.Groups.FirstOrDefault(g => g.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
                if (next == null) return null;
                cur = next;
            }
            return cur;
        }

        private static PlcWatchAndForceTableGroup? FindWatchGroup(PlcSoftware plc, string? groupPath)
        {
            PlcWatchAndForceTableGroup cur = plc.WatchAndForceTableGroup;
            foreach (var n in EverydayEditSpec.GroupPath(EverydayEditSpec.KindWatchTable, groupPath, cur.Name))
            {
                PlcWatchAndForceTableGroup? next = cur.Groups.FirstOrDefault(g => g.Name.Equals(n, StringComparison.OrdinalIgnoreCase));
                if (next == null) return null;
                cur = next;
            }
            return cur;
        }

        public JsonObject CreatePlcTagTable(string softwarePath, string tableName, string groupPath)
        {
            var p = EverydayEditSpec.NameProblem(tableName, "tableName");
            if (p != null) throw new PortalException(PortalErrorCode.InvalidParams, "CreatePlcTagTable: " + p);
            var plc = RequirePlc("CreatePlcTagTable", softwarePath);
            var all = AllTagTables(plc);
            var clash = all.FirstOrDefault(t => string.Equals(t.Table.Name, tableName, StringComparison.OrdinalIgnoreCase));
            if (clash.Table != null)
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"CreatePlcTagTable: a tag table named '{clash.Table.Name}' already exists ('{clash.Path}'). Tag table names are unique per PLC. Nothing was changed.");
            var group = FindTagTableGroup(plc, groupPath)
                ?? throw new PortalException(PortalErrorCode.NotFound,
                    $"CreatePlcTagTable: tag table group '{groupPath}' not found. Create the group in TIA first, or leave groupPath empty for the root.");
            group.TagTables.Create(tableName.Trim());
            var back = AllTagTables(plc).FirstOrDefault(t => string.Equals(t.Table.Name, tableName.Trim(), StringComparison.Ordinal));
            return new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["tableName"] = tableName.Trim(),
                ["tablePath"] = back.Path,
                ["verified"] = back.Table != null,
            };
        }

        public JsonObject CreatePlcWatchTable(string softwarePath, string tableName, string groupPath)
        {
            var p = EverydayEditSpec.NameProblem(tableName, "tableName");
            if (p != null) throw new PortalException(PortalErrorCode.InvalidParams, "CreatePlcWatchTable: " + p);
            var plc = RequirePlc("CreatePlcWatchTable", softwarePath);
            var clash = AllWatchTables(plc).FirstOrDefault(t => string.Equals(t.Table.Name, tableName, StringComparison.OrdinalIgnoreCase));
            if (clash.Table != null)
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"CreatePlcWatchTable: a watch table named '{clash.Table.Name}' already exists ('{clash.Path}'). Nothing was changed.");
            var group = FindWatchGroup(plc, groupPath)
                ?? throw new PortalException(PortalErrorCode.NotFound,
                    $"CreatePlcWatchTable: watch table group '{groupPath}' not found. Create the group in TIA first, or leave groupPath empty for the root.");
            group.WatchTables.Create(tableName.Trim());
            var back = AllWatchTables(plc).FirstOrDefault(t => string.Equals(t.Table.Name, tableName.Trim(), StringComparison.Ordinal));
            return new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["tableName"] = tableName.Trim(),
                ["tablePath"] = back.Path,
                ["verified"] = back.Table != null,
            };
        }

        // ─────────────────────────────────────────────────────────────── DeletePlcWatchTable
        public JsonObject DeletePlcWatchTable(string softwarePath, string watchTableName, bool dryRun)
        {
            if (string.IsNullOrWhiteSpace(watchTableName))
                throw new PortalException(PortalErrorCode.InvalidParams, "DeletePlcWatchTable: watchTableName is empty");
            var plc = RequirePlc("DeletePlcWatchTable", softwarePath);
            var all = AllWatchTables(plc);
            var w = watchTableName.Replace('\\', '/').Trim('/');
            var hits = all.Where(x => string.Equals(x.Path, w, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 0) hits = all.Where(x => string.Equals(x.Table.Name, w, StringComparison.OrdinalIgnoreCase)).ToList();
            if (hits.Count == 0)
                throw new PortalException(PortalErrorCode.NotFound,
                    $"DeletePlcWatchTable: watch table '{watchTableName}' not found. Available: " + (all.Count > 0 ? string.Join(", ", all.Select(x => x.Path)) : "(none)"));
            if (hits.Count > 1)
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"DeletePlcWatchTable: '{watchTableName}' is ambiguous: {string.Join(", ", hits.Select(x => x.Path))} — give the group-qualified path.");
            var hit = hits[0];
            int entries = -1;
            try { if (TryGetPropertyValue(hit.Table, "Entries") is IEnumerable e) entries = e.Cast<object>().Count(); } catch { }
            var result = new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["watchTable"] = hit.Path,
                ["entryCount"] = entries,
                ["dryRun"] = dryRun,
                ["deleted"] = false,
                ["verifiedAbsent"] = false,
                ["warnings"] = new JsonArray { "Watch tables affect debugging only, not the PLC program; however entries, modify values, and comments are lost on deletion — call ExportPlcWatchTable first to back them up." },
            };
            if (dryRun) return result;
            hit.Table.Delete();
            bool absent = !AllWatchTables(plc).Any(x => string.Equals(x.Path, hit.Path, StringComparison.OrdinalIgnoreCase));
            result["deleted"] = true;
            result["verifiedAbsent"] = absent;
            if (!absent)
                throw new PortalException(PortalErrorCode.OpennessError, $"DeletePlcWatchTable: Delete() returned but '{hit.Path}' is still present");
            return result;
        }

        // ─────────────────────────────────────────────────────────────── CreateInstanceDB
        public JsonObject CreateInstanceDB(string softwarePath, string fbName, string dbName, int number, string groupPath)
        {
            if (string.IsNullOrWhiteSpace(fbName))
                throw new PortalException(PortalErrorCode.InvalidParams, "CreateInstanceDB: fbName is empty");
            var plc = RequirePlc("CreateInstanceDB", softwarePath);
            var fb = FindBlockLoose(softwarePath, fbName);
            if (fb == null)
                throw new PortalException(PortalErrorCode.NotFound, $"CreateInstanceDB: block '{fbName}' not found in '{softwarePath}'. Use GetBlocks to list blocks.");
            if (!(fb is FB))
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"CreateInstanceDB: '{fbName}' is a {fb.GetType().Name}, not an FB — only function blocks have instance DBs.");
            var name = string.IsNullOrWhiteSpace(dbName) ? EverydayEditSpec.DefaultInstanceDbName(fb.Name) : dbName.Trim();
            var p = EverydayEditSpec.NameProblem(name, "dbName");
            if (p != null) throw new PortalException(PortalErrorCode.InvalidParams, "CreateInstanceDB: " + p);
            if (FindBlockLoose(softwarePath, name) != null)
                throw new PortalException(PortalErrorCode.InvalidParams, $"CreateInstanceDB: a block named '{name}' already exists. Pick another dbName.");

            PlcBlockGroup target = plc.BlockGroup;
            if (!string.IsNullOrWhiteSpace(groupPath))
            {
                foreach (var n in EverydayEditSpec.GroupPath(EverydayEditSpec.KindBlock, groupPath, plc.BlockGroup.Name))
                {
                    var next = target.Groups.FirstOrDefault(g => string.Equals(g.Name, n, StringComparison.OrdinalIgnoreCase));
                    if (next == null)
                        throw new PortalException(PortalErrorCode.NotFound,
                            $"CreateInstanceDB: block group '{groupPath}' not found (stuck at '{n}'). Create it with CreatePlcBlockGroup, or leave groupPath empty for the root.");
                    target = next;
                }
            }
            bool auto = number <= 0;
            var db = target.Blocks.CreateInstanceDB(name, auto, auto ? 1 : number, fb.Name);
            var back = FindBlockLoose(softwarePath, name) as InstanceDB;
            bool verified = back != null && string.Equals(back.InstanceOfName, fb.Name, StringComparison.Ordinal);
            return new JsonObject
            {
                ["softwarePath"] = softwarePath,
                ["fbName"] = fb.Name,
                ["dbName"] = name,
                ["dbNumber"] = back?.Number ?? db.Number,
                ["autoNumber"] = auto,
                ["blockPath"] = back != null ? GetBlockPath(back) : null,
                ["instanceOfName"] = back?.InstanceOfName,
                ["verified"] = verified,
            };
        }

        // ─────────────────────────────────────────────────────────────── DeleteDevice
        /// <summary>
        /// "Head" device item names of a device: CPU / interface module (Classification != None) or device items
        /// hosting a software container (HMI panels, PC station applications). The IDE project tree displays these
        /// names (e.g. PLC_1), while Device.Name is often a hidden station name (e.g. S7-1500/ET200MP station_1).
        /// </summary>
        private List<string> HeadItemNames(Device device)
        {
            var heads = new List<string>();
            void Walk(DeviceItemComposition c, int depth)
            {
                foreach (DeviceItem di in c)
                {
                    bool head = false;
                    try { head = di.Classification != DeviceItemClassifications.None; } catch { }
                    if (!head) head = TryGetServiceByTypeSuffix(di, "SoftwareContainer") != null;
                    if (head && !string.IsNullOrEmpty(di.Name) && !heads.Contains(di.Name)) heads.Add(di.Name);
                    if (depth < 2) Walk(di.DeviceItems, depth + 1);
                }
            }
            Walk(device.DeviceItems, 0);
            return heads;
        }

        private string DeviceNamesForMessage()
        {
            var names = EnumerateAllDevices().Select(d => d.Name).ToList();
            return names.Count > 0 ? string.Join(", ", names) : "(none)";
        }

        public JsonObject DeleteDevice(string devicePath, bool dryRun)
        {
            if (string.IsNullOrWhiteSpace(devicePath))
                throw new PortalException(PortalErrorCode.InvalidParams, "DeleteDevice: devicePath is empty");
            if (IsProjectNull())
                throw new PortalException(PortalErrorCode.InvalidState, "DeleteDevice: no project is open. Connect + OpenProject (or AttachToOpenProject) first.");
            var device = GetDevice(devicePath)
                         ?? throw new PortalException(PortalErrorCode.NotFound,
                             $"DeleteDevice: device '{devicePath}' not found. Devices: " + DeviceNamesForMessage());
            var refusal = EverydayEditSpec.WholeDeviceRefusal("DeleteDevice", devicePath, device.Name, HeadItemNames(device));
            if (refusal != null) throw new PortalException(PortalErrorCode.InvalidParams, refusal);
            var name = device.Name;
            var items = new JsonArray();
            var software = new JsonArray();
            void Walk(DeviceItemComposition c, int depth)
            {
                foreach (DeviceItem di in c)
                {
                    if (items.Count < 100 && depth <= 1) items.Add(di.Name);
                    var sc = TryGetServiceByTypeSuffix(di, "SoftwareContainer");
                    var sw = sc == null ? null : TryGetPropertyValue(sc, "Software");
                    if (sw != null)
                    {
                        var o = new JsonObject { ["name"] = TryGetPropertyValue(sw, "Name")?.ToString(), ["type"] = sw.GetType().Name };
                        if (sw is PlcSoftware ps)
                        {
                            int blocks = 0;
                            void Count(PlcBlockGroup g) { blocks += g.Blocks.Count; foreach (var s in g.Groups) Count(s); }
                            try { Count(ps.BlockGroup); o["blockCount"] = blocks; } catch { }
                        }
                        software.Add(o);
                    }
                    if (depth < 3) Walk(di.DeviceItems, depth + 1);
                }
            }
            Walk(device.DeviceItems, 0);
            string? typeId = null;
            try { typeId = device.TypeIdentifier; } catch { }
            var warnings = new JsonArray();
            if (software.Count > 0)
                warnings.Add("WARNING: This device contains software (see software) — deleting the device permanently removes its entire program / HMI screens. Call ExportBlocks / ArchiveProject first to back it up.");
            warnings.Add("Network links, I/O system assignments, S7 connections, and HMI connections pointing to this device will be disconnected.");
            var result = new JsonObject
            {
                ["requestedDevicePath"] = devicePath,
                ["deviceName"] = name,
                ["typeIdentifier"] = typeId,
                ["topLevelItems"] = items,
                ["software"] = software,
                ["dryRun"] = dryRun,
                ["deleted"] = false,
                ["verifiedAbsent"] = false,
                ["warnings"] = warnings,
            };
            if (dryRun) return result;
            device.Delete();
            bool absent = !EnumerateAllDevices().Any(d => string.Equals(d.Name, name, StringComparison.Ordinal));
            result["deleted"] = true;
            result["verifiedAbsent"] = absent;
            if (!absent)
                throw new PortalException(PortalErrorCode.OpennessError, $"DeleteDevice: Delete() returned but device '{name}' is still present");
            return result;
        }

        // ─────────────────────────────────────────────────────────────── RenamePlcObject
        public JsonObject RenamePlcObject(string kind, string softwarePath, string objectPath, string newName, int newNumber)
        {
            var k = EverydayEditSpec.RenameKind(kind)
                    ?? throw new PortalException(PortalErrorCode.InvalidParams,
                        $"RenamePlcObject: unknown kind '{kind}'. Use block | type | tagtable | watchtable | device.");
            if (string.IsNullOrWhiteSpace(objectPath))
                throw new PortalException(PortalErrorCode.InvalidParams, "RenamePlcObject: objectPath is empty");
            bool wantName = !string.IsNullOrWhiteSpace(newName);
            if (wantName)
            {
                var p = EverydayEditSpec.NameProblem(newName, "newName");
                if (p != null) throw new PortalException(PortalErrorCode.InvalidParams, "RenamePlcObject: " + p);
            }
            if (newNumber > 0 && k != EverydayEditSpec.KindBlock)
                throw new PortalException(PortalErrorCode.InvalidParams, "RenamePlcObject: newNumber only applies to kind=block.");
            if (!wantName && newNumber <= 0)
                throw new PortalException(PortalErrorCode.InvalidParams, "RenamePlcObject: give newName and/or newNumber (blocks).");

            IEngineeringObject target;
            string oldName;
            Func<string, bool> stillFindable;   // Lookup by name (used for readback verification)
            Func<string, string?> otherOwner;   // Conflicting owner with the same name (pre-check)
            int? oldNumber = null;
            switch (k)
            {
                case EverydayEditSpec.KindBlock:
                {
                    RequirePlc("RenamePlcObject", softwarePath);
                    var b = FindBlockLoose(softwarePath, objectPath)
                            ?? throw new PortalException(PortalErrorCode.NotFound, $"RenamePlcObject: block '{objectPath}' not found in '{softwarePath}'.");
                    target = b; oldName = b.Name; oldNumber = b.Number;
                    stillFindable = n => FindBlockLoose(softwarePath, n) != null;
                    otherOwner = n => { var o = FindBlockLoose(softwarePath, n); return o != null && o.Name != b.Name ? GetBlockPath(o) : null; };
                    break;
                }
                case EverydayEditSpec.KindType:
                {
                    RequirePlc("RenamePlcObject", softwarePath);
                    var t = FindTypeLoose(softwarePath, objectPath)
                            ?? throw new PortalException(PortalErrorCode.NotFound, $"RenamePlcObject: PLC data type '{objectPath}' not found in '{softwarePath}'.");
                    target = t; oldName = t.Name;
                    stillFindable = n => FindTypeLoose(softwarePath, n) != null;
                    otherOwner = n => { var o = FindTypeLoose(softwarePath, n); return o != null && o.Name != t.Name ? o.Name : null; };
                    break;
                }
                case EverydayEditSpec.KindTagTable:
                {
                    var plc = RequirePlc("RenamePlcObject", softwarePath);
                    var all = AllTagTables(plc);
                    var hit = FindTagTableByName(all, objectPath)
                              ?? throw new PortalException(PortalErrorCode.NotFound,
                                  $"RenamePlcObject: tag table '{objectPath}' not found. Available: " + string.Join(", ", all.Select(x => x.Path)));
                    target = hit.Table; oldName = hit.Table.Name;
                    var oldPath = hit.Path;
                    stillFindable = n => AllTagTables(plc).Any(x => string.Equals(x.Table.Name, n, StringComparison.OrdinalIgnoreCase));
                    otherOwner = n => AllTagTables(plc).Where(x => x.Path != oldPath && string.Equals(x.Table.Name, n, StringComparison.OrdinalIgnoreCase)).Select(x => x.Path).FirstOrDefault();
                    break;
                }
                case EverydayEditSpec.KindWatchTable:
                {
                    var plc = RequirePlc("RenamePlcObject", softwarePath);
                    var all = AllWatchTables(plc);
                    var w = (objectPath ?? "").Replace('\\', '/').Trim('/');
                    var hit = all.FirstOrDefault(x => string.Equals(x.Path, w, StringComparison.OrdinalIgnoreCase) || string.Equals(x.Table.Name, w, StringComparison.OrdinalIgnoreCase));
                    if (hit.Table == null)
                        throw new PortalException(PortalErrorCode.NotFound,
                            $"RenamePlcObject: watch table '{objectPath}' not found. Available: " + (all.Count > 0 ? string.Join(", ", all.Select(x => x.Path)) : "(none)"));
                    target = hit.Table; oldName = hit.Table.Name;
                    var oldPath = hit.Path;
                    stillFindable = n => AllWatchTables(plc).Any(x => string.Equals(x.Table.Name, n, StringComparison.OrdinalIgnoreCase));
                    otherOwner = n => AllWatchTables(plc).Where(x => x.Path != oldPath && string.Equals(x.Table.Name, n, StringComparison.OrdinalIgnoreCase)).Select(x => x.Path).FirstOrDefault();
                    break;
                }
                default:
                {
                    if (IsProjectNull())
                        throw new PortalException(PortalErrorCode.InvalidState, "RenamePlcObject: no project is open. Connect + OpenProject (or AttachToOpenProject) first.");
                    var d = GetDevice(objectPath)
                            ?? throw new PortalException(PortalErrorCode.NotFound,
                                $"RenamePlcObject: device '{objectPath}' not found. Devices: " + DeviceNamesForMessage());
                    var refusal = EverydayEditSpec.WholeDeviceRefusal("RenamePlcObject(kind=device)", objectPath, d.Name, HeadItemNames(d));
                    if (refusal != null) throw new PortalException(PortalErrorCode.InvalidParams, refusal);
                    target = d; oldName = d.Name;
                    var oldDeviceName = d.Name;
                    stillFindable = n => EnumerateAllDevices().Any(x => string.Equals(x.Name, n, StringComparison.Ordinal));
                    otherOwner = n => EnumerateAllDevices().Where(x => x.Name != oldDeviceName && string.Equals(x.Name, n, StringComparison.OrdinalIgnoreCase)).Select(x => x.Name).FirstOrDefault();
                    break;
                }
            }

            if (wantName && !string.Equals(newName, oldName, StringComparison.Ordinal))
            {
                var clash = string.Equals(newName, oldName, StringComparison.OrdinalIgnoreCase) ? null : otherOwner(newName);
                if (clash != null)
                    throw new PortalException(PortalErrorCode.InvalidParams, $"RenamePlcObject: '{newName}' is already used by '{clash}'. Nothing was changed.");
            }
            if (newNumber > 0 && target is PlcBlock blk && blk.Number != newNumber)
            {
                // Writing Number fails when automatic numbering is enabled, and AutoNumber is read-only in Openness —
                // disabling it requires the TIA UI. Refuse cleanly before renaming so nothing is partially modified.
                if (blk.AutoNumber)
                    throw new PortalException(PortalErrorCode.InvalidState,
                        $"RenamePlcObject: block '{oldName}' uses automatic numbering, and Openness does not allow switching that off (AutoNumber is read-only). "
                        + "In TIA: block Properties -> General -> untick 'Number automatically', save, then call again. Nothing was changed.");
                var clashBlock = NumberClash(softwarePath, blk, newNumber);
                if (clashBlock != null)
                    throw new PortalException(PortalErrorCode.InvalidParams,
                        $"RenamePlcObject: number {newNumber} is already used by '{clashBlock}' (same block family). Nothing was changed.");
            }

            var changes = new List<string>();
            try
            {
                if (wantName && !string.Equals(newName, oldName, StringComparison.Ordinal))
                {
                    target.SetAttribute("Name", newName);
                    changes.Add("name");
                }
                if (newNumber > 0 && target is PlcBlock b2 && b2.Number != newNumber)
                {
                    target.SetAttribute("Number", newNumber);
                    changes.Add("number");
                }
            }
            catch (Exception ex) when (ex is not PortalException)
            {
                // Only emit the V20 hint when actually running on V20; on V21 "not supported" has a different cause.
                var v20 = k == EverydayEditSpec.KindWatchTable && Engineering.TiaMajorVersion == 20 && ex.Message.IndexOf("not supported", StringComparison.OrdinalIgnoreCase) >= 0
                    ? " TIA V20 Openness does not allow renaming watch tables (V21 does); rename it in the TIA UI."
                    : "";
                throw new PortalException(PortalErrorCode.OpennessError,
                    $"RenamePlcObject: TIA refused the change ({ex.Message}).{v20}" + (changes.Count > 0 ? " Already applied: " + string.Join(",", changes) : " Nothing was changed."), inner: ex);
            }

            var finalName = wantName ? newName : oldName;
            bool verified = stillFindable(finalName) && (!wantName || string.Equals(finalName, oldName, StringComparison.OrdinalIgnoreCase) || !stillFindable(oldName));
            int? finalNumber = null;
            if (k == EverydayEditSpec.KindBlock)
            {
                var back = FindBlockLoose(softwarePath, finalName);
                finalNumber = back?.Number;
                if (newNumber > 0 && finalNumber != newNumber) verified = false;
            }
            var result = new JsonObject
            {
                ["kind"] = k,
                ["softwarePath"] = k == EverydayEditSpec.KindDevice ? null : softwarePath,
                ["oldName"] = oldName,
                ["newName"] = finalName,
                ["oldNumber"] = oldNumber,
                ["newNumber"] = finalNumber,
                ["changes"] = ToJsonArray(changes),
                ["changed"] = changes.Count > 0,
                ["verified"] = verified,
            };
            var warnings = EverydayEditSpec.RenameWarnings(k, changes, target is DataBlock);
            if (target is Device && changes.Contains("name"))
            {
                var viaHead = EverydayEditSpec.RenamedViaHeadItemNote(objectPath ?? "", oldName);
                if (viaHead != null) warnings.Add(viaHead);
            }
            result["warnings"] = ToJsonArray(warnings);
            return result;
        }

        private static List<(PlcWatchTable Table, string Path)> AllWatchTables(PlcSoftware plc)
        {
            var list = new List<(PlcWatchTable, string)>();
            void Walk(PlcWatchAndForceTableGroup g, string prefix)
            {
                foreach (var t in g.WatchTables)
                    list.Add((t, prefix.Length == 0 ? t.Name : prefix + "/" + t.Name));
                foreach (PlcWatchAndForceTableGroup sub in g.Groups)
                    Walk(sub, prefix.Length == 0 ? sub.Name : prefix + "/" + sub.Name);
            }
            Walk(plc.WatchAndForceTableGroup, "");
            return list;
        }

        /// <summary>
        /// Blocks: try the given path first (GetBlock only searches the specified group; bare name = root group);
        /// if a bare name misses, search all groups in the PLC (block names are unique across a PLC).
        /// </summary>
        private PlcBlock? FindBlockLoose(string softwarePath, string blockPath)
        {
            var b = GetBlock(softwarePath, blockPath);
            if (b != null || (blockPath ?? "").Contains("/")) return b;
            var plc = GetPlcSoftware(softwarePath);
            if (plc == null) return null;
            PlcBlock? Walk(PlcBlockGroup g)
            {
                var hit = g.Blocks.FirstOrDefault(x => string.Equals(x.Name, blockPath, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return hit;
                foreach (var s in g.Groups) { var r = Walk(s); if (r != null) return r; }
                return null;
            }
            return Walk(plc.BlockGroup);
        }

        /// <summary>Data types: same lookup rule as FindBlockLoose.</summary>
        private global::Siemens.Engineering.SW.Types.PlcType? FindTypeLoose(string softwarePath, string typePath)
        {
            var t = GetType(softwarePath, typePath);
            if (t != null || (typePath ?? "").Contains("/")) return t;
            var plc = GetPlcSoftware(softwarePath);
            if (plc == null) return null;
            global::Siemens.Engineering.SW.Types.PlcType? Walk(global::Siemens.Engineering.SW.Types.PlcTypeGroup g)
            {
                var hit = g.Types.FirstOrDefault(x => string.Equals(x.Name, typePath, StringComparison.OrdinalIgnoreCase));
                if (hit != null) return hit;
                foreach (global::Siemens.Engineering.SW.Types.PlcTypeGroup s in g.Groups) { var r = Walk(s); if (r != null) return r; }
                return null;
            }
            return Walk(plc.TypeGroup);
        }

        /// <summary>Checks whether a number is already used within the same numbering family (OB/FB/FC/all DBs), returning the owner path. Excludes self by name (Openness proxies cannot be compared by reference).</summary>
        private string? NumberClash(string softwarePath, PlcBlock self, int number)
        {
            var plc = GetPlcSoftware(softwarePath);
            if (plc == null) return null;
            string Family(PlcBlock b) => b is DataBlock ? "DB" : b.GetType().Name;
            var fam = Family(self);
            string? hit = null;
            void Walk(PlcBlockGroup g)
            {
                foreach (var b in g.Blocks)
                    if (hit == null && b.Name != self.Name && b.Number == number && Family(b) == fam) hit = GetBlockPath(b);
                foreach (var s in g.Groups) Walk(s);
            }
            Walk(plc.BlockGroup);
            return hit;
        }

        // ─────────────────────────────────────────────────────────────── CompileHardware
        /// <summary>
        /// Compiles the hardware configuration of a device. Probes ICompilable on the device itself first,
        /// then on its device items (CPU etc., two levels deep); records every probed level on failure.
        /// </summary>
        public (global::Siemens.Engineering.Compiler.CompilerResult Result, string Target) CompileHardware(string devicePath)
        {
            if (string.IsNullOrWhiteSpace(devicePath))
                throw new PortalException(PortalErrorCode.InvalidParams, "CompileHardware: devicePath is empty");
            if (IsProjectNull())
                throw new PortalException(PortalErrorCode.InvalidState, "CompileHardware: no project is open. Connect + OpenProject (or AttachToOpenProject) first.");
            var device = GetDevice(devicePath)
                         ?? throw new PortalException(PortalErrorCode.NotFound,
                             $"CompileHardware: device '{devicePath}' not found. Devices: " + DeviceNamesForMessage());
            var probed = new List<string>();
            global::Siemens.Engineering.Compiler.ICompilable? Probe(IEngineeringServiceProvider p, string label)
            {
                try
                {
                    var s = p.GetService<global::Siemens.Engineering.Compiler.ICompilable>();
                    probed.Add(label + (s == null ? "(no)" : "(OK)"));
                    return s;
                }
                catch (Exception ex) { probed.Add(label + "(threw " + ex.GetType().Name + ")"); return null; }
            }
            var svc = Probe(device, "Device " + device.Name);
            string target = "Device " + device.Name;
            if (svc == null)
            {
                foreach (DeviceItem di in device.DeviceItems)
                {
                    svc = Probe(di, "DeviceItem " + di.Name);
                    if (svc != null) { target = "DeviceItem " + di.Name; break; }
                    foreach (DeviceItem sub in di.DeviceItems)
                    {
                        svc = Probe(sub, "DeviceItem " + di.Name + "/" + sub.Name);
                        if (svc != null) { target = "DeviceItem " + di.Name + "/" + sub.Name; break; }
                    }
                    if (svc != null) break;
                }
            }
            if (svc == null)
                throw new PortalException(PortalErrorCode.InvalidState,
                    $"CompileHardware: device '{device.Name}' offers no ICompilable at the device or its first two item levels. Probed: {string.Join(" -> ", probed)}");
            return (svc.Compile(), target);
        }

        // ─────────────────────────────────────────────────────────────── ArchiveProject
        public JsonObject ArchiveProject(string targetDirectory, string archiveName, string mode)
        {
            if (IsProjectNull())
                throw new PortalException(PortalErrorCode.InvalidState, "ArchiveProject: no project is open.");
            if (!(_project is Project project))
                throw new PortalException(PortalErrorCode.InvalidState, "ArchiveProject: the open project is not a local project (multiuser sessions cannot be archived this way).");
            var modeName = EverydayEditSpec.ArchiveMode(mode)
                           ?? throw new PortalException(PortalErrorCode.InvalidParams,
                               $"ArchiveProject: unknown mode '{mode}'. Use compressed (default) | none | discard | discardcompressed.");
            if (string.IsNullOrWhiteSpace(targetDirectory))
                throw new PortalException(PortalErrorCode.InvalidParams, "ArchiveProject: targetDirectory is empty");
            bool modified;
            try { modified = project.IsModified; }
            catch (Exception ex) { throw new PortalException(PortalErrorCode.InvalidState, $"ArchiveProject: cannot read IsModified ({ex.Message}); SaveProject first and retry.", inner: ex); }
            if (modified)
                throw new PortalException(PortalErrorCode.InvalidState,
                    "ArchiveProject: the project has unsaved changes. Archive packs the saved state — call SaveProject first (the engine does not save on the user's behalf), then retry.");
            var name = string.IsNullOrWhiteSpace(archiveName) ? project.Name + "_" + DateTime.Now.ToString("yyyyMMdd_HHmm") : archiveName.Trim();
            var p = EverydayEditSpec.NameProblem(name, "archiveName");
            if (p != null) throw new PortalException(PortalErrorCode.InvalidParams, "ArchiveProject: " + p);
            var dir = new DirectoryInfo(targetDirectory);
            if (!dir.Exists) dir.Create();
            // Project.Archive uses targetName as the final filename without appending an extension
            // (passing 'x' creates an extensionless file). Append .zapNN based on the project file extension.
            string projExt = "";
            try { projExt = Path.GetExtension(project.Path?.FullName ?? ""); } catch { }
            var fileName = EverydayEditSpec.ArchiveFileName(name, projExt);
            var target = new FileInfo(Path.Combine(dir.FullName, fileName));
            if (target.Exists)
                throw new PortalException(PortalErrorCode.InvalidParams,
                    $"ArchiveProject: '{target.FullName}' already exists. Pick another archiveName (the engine does not overwrite archives).");
            var modeVal = (ProjectArchivationMode)Enum.Parse(typeof(ProjectArchivationMode), modeName);
            var started = DateTime.Now;
            project.Archive(dir, fileName, modeVal);
            target.Refresh();
            var file = target.Exists ? target : null;
            return new JsonObject
            {
                ["projectName"] = project.Name,
                ["mode"] = modeName,
                ["archivePath"] = file?.FullName,
                ["sizeBytes"] = file?.Length,
                ["seconds"] = Math.Round((DateTime.Now - started).TotalSeconds, 1),
                ["verified"] = file != null && file.Length > 0,
            };
        }
    }
}
