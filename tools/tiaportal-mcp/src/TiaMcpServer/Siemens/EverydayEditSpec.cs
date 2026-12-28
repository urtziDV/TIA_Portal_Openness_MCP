using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Pure logic for everyday object editing (PLC tag add/edit/delete, creating tag tables / watch tables,
    /// instance DBs, deleting devices, renaming/renumbering, hardware compile, archiving):
    /// parameter validation and name/address/path normalization. Zero dependencies (does not touch Openness);
    /// linked directly into the offline test project.
    /// All Openness members used exist in both V20 and V21 PublicAPI.
    /// </summary>
    public static class EverydayEditSpec
    {
        public const string KindBlock = "block";
        public const string KindType = "type";
        public const string KindTagTable = "tagtable";
        public const string KindWatchTable = "watchtable";
        public const string KindDevice = "device";

        /// <summary>Kind parser for RenamePlcObject: recognizes common aliases; returns null if unrecognized.</summary>
        public static string? RenameKind(string? kind)
        {
            switch ((kind ?? "").Trim().ToLowerInvariant().Replace("_", "").Replace("-", "").Replace(" ", ""))
            {
                case "block": case "fb": case "fc": case "ob": case "db": return KindBlock;
                case "type": case "udt": case "plctype": case "datatype": return KindType;
                case "tagtable": case "plctagtable": return KindTagTable;
                case "watchtable": case "plcwatchtable": return KindWatchTable;
                case "device": case "station": return KindDevice;
                default: return null;
            }
        }

        /// <summary>
        /// Checks a new name for obvious issues: empty, contains path separators, or leading/trailing whitespace.
        /// null = valid. TIA itself rejects more (invalid characters, duplicates); those are reported verbatim rather than guessed here.
        /// </summary>
        public static string? NameProblem(string? name, string what = "name")
        {
            if (string.IsNullOrWhiteSpace(name)) return $"{what} is empty";
            if (name!.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0) return $"{what} '{name}' contains '/' or '\\' — give the bare name, not a path";
            if (name != name.Trim()) return $"{what} '{name}' has leading/trailing spaces";
            return null;
        }

        /// <summary>
        /// Compares whether two PLC addresses are "the same": strips whitespace and %, uppercases.
        /// Used only for overlap hints; does not compute bit/byte ranges
        /// (overlap between %IW0 and %I0.0 is not judged here — that requires data width, and a false positive is worse than no check).
        /// </summary>
        public static string NormalizeAddress(string? address)
        {
            var s = new string((address ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
            return s.StartsWith("%") ? s.Substring(1) : s;
        }

        /// <summary>Address filter: prefix match ("%Q" / "Q" / "%IW64" all work), ignoring % and case. Empty filter matches all.</summary>
        public static bool AddressMatches(string? address, string? filter)
        {
            var f = NormalizeAddress(filter);
            if (f.Length == 0) return true;
            return NormalizeAddress(address).StartsWith(f, StringComparison.Ordinal);
        }

        /// <summary>Default instance DB name: FB name + "_DB" (matches TIA UI's default when auto-creating on call).</summary>
        public static string DefaultInstanceDbName(string fbName) => (fbName ?? "").Trim() + "_DB";

        /// <summary>Root group labels shown in the UI / GetSoftwareTree (varies by TIA UI language); callers copying paths often include them first.</summary>
        private static readonly Dictionary<string, string[]> RootAliases = new Dictionary<string, string[]>
        {
            [KindBlock] = new[] { "Program blocks", "Bloques de programa" },
            [KindTagTable] = new[] { "PLC tags", "Variables PLC" },
            [KindWatchTable] = new[] { "Watch and force tables", "Tablas de observacion y forzado permanente", "Tablas de observación y forzado permanente" },
        };

        /// <summary>Splits a group path (both '/' and '\' are separators), drops empty segments, and strips a leading segment referring to the root group itself.</summary>
        public static string[] GroupPath(string kind, string? groupPath, string? actualRootName = null)
        {
            var names = (groupPath ?? string.Empty).Replace('\\', '/')
                .Split(new[] { '/' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim())
                .Where(x => x.Length > 0)
                .ToArray();
            if (names.Length == 0) return names;

            var aliases = new List<string>(RootAliases.TryGetValue(kind, out var a) ? a : Array.Empty<string>());
            if (!string.IsNullOrWhiteSpace(actualRootName)) aliases.Add(actualRootName!.Trim());
            return aliases.Any(x => names[0].Equals(x, StringComparison.OrdinalIgnoreCase))
                ? names.Skip(1).ToArray()
                : names;
        }

        /// <summary>
        /// Archive filename: targetName in Project.Archive is the final filename — TIA does not append an extension
        /// (verified on V21: produces an extensionless file). If it already ends with .zapNN, keep it as-is;
        /// otherwise append based on the project file extension (.ap21 -> .zap21, .ap20 -> .zap20), or .zap if unknown.
        /// </summary>
        public static string ArchiveFileName(string name, string? projectExtension)
        {
            var n = (name ?? "").Trim();
            var lower = n.ToLowerInvariant();
            int i = lower.LastIndexOf(".zap", StringComparison.Ordinal);
            if (i >= 0 && lower.Substring(i + 4).All(char.IsDigit)) return n;
            var ext = (projectExtension ?? "").Trim().ToLowerInvariant();
            var digits = ext.StartsWith(".ap") ? ext.Substring(3) : "";
            return n + ".zap" + (digits.Length > 0 && digits.All(char.IsDigit) ? digits : "");
        }

        /// <summary>Archive mode for ArchiveProject -> ProjectArchivationMode enum name; returns null if unrecognized.</summary>
        public static string? ArchiveMode(string? mode)
        {
            switch ((mode ?? "").Trim().ToLowerInvariant().Replace("_", "").Replace("-", ""))
            {
                case "": case "compressed": case "zip": return "Compressed";
                case "none": case "uncompressed": return "None";
                case "discard": case "discardrestorabledata": case "small": return "DiscardRestorableData";
                case "discardcompressed": case "discardrestorabledataandcompressed": case "smallest": return "DiscardRestorableDataAndCompressed";
                default: return null;
            }
        }

        /// <summary>
        /// Tools acting on a whole device (DeleteDevice / RenamePlcObject(kind=device)) accept only two forms:
        /// the device name itself, or a "head" device item name (CPU / interface module / device item hosting
        /// software — the name shown in the IDE project tree). Device lookup resolves any nested device item to
        /// its owning device (GetDeviceByPath), which is convenient for reads but would escalate "delete one module"
        /// into "delete the entire station including its program", so all other forms are refused here.
        /// Returns null if allowed; otherwise the refusal reason (nothing was changed).
        /// </summary>
        public static string? WholeDeviceRefusal(string tool, string requested, string deviceName, IReadOnlyCollection<string> headItemNames)
        {
            var r = (requested ?? string.Empty).Trim();
            if (string.Equals(r, deviceName, StringComparison.OrdinalIgnoreCase)) return null;
            if (r.IndexOf('/') < 0 && headItemNames.Any(h => string.Equals(h, r, StringComparison.OrdinalIgnoreCase))) return null;
            var others = headItemNames.Where(h => !string.Equals(h, deviceName, StringComparison.OrdinalIgnoreCase)).ToList();
            var heads = others.Count > 0 ? " (or its " + string.Join(" / ", others.Select(h => "'" + h + "'")) + ")" : "";
            return $"{tool}: '{requested}' is not a device name, it is a module / device item inside device '{deviceName}'. {tool} operates on the entire device (including its PLC program and HMI screens), "
                   + $"not just that module, so it was not executed and nothing was changed. To operate on the whole device, pass device name '{deviceName}'{heads}.";
        }

        /// <summary>
        /// When RenamePlcObject(kind=device) targets a CPU name, it renames the device (station), leaving the CPU
        /// device item's own name unchanged. Returns null when called with the device name itself.
        /// </summary>
        public static string? RenamedViaHeadItemNote(string requested, string oldDeviceName)
        {
            var r = (requested ?? string.Empty).Trim();
            if (string.Equals(r, oldDeviceName, StringComparison.OrdinalIgnoreCase)) return null;
            return $"'{r}' is the name of the CPU / head module inside this device: the device (station) name '{oldDeviceName}' was renamed; the '{r}' device item itself keeps its name.";
        }

        /// <summary>Warnings emitted after SetPlcTag modifies an existing tag.</summary>
        public static List<string> TagEditWarnings(bool created, IReadOnlyCollection<string> changes)
        {
            var w = new List<string>();
            if (!created && (changes.Contains("name") || changes.Contains("address")))
                w.Add("Symbolic references in the PLC program update automatically; HMI tags bind PLC tags by symbolic name, so re-verify HMI bindings after renaming (use GetHmiTagDetails to inspect PlcTag).");
            return w;
        }

        /// <summary>Warnings emitted after RenamePlcObject. <paramref name="isDataBlock"/> = renamed a DB (global or instance).</summary>
        public static List<string> RenameWarnings(string kind, IReadOnlyCollection<string> changes, bool isDataBlock)
        {
            var w = new List<string>();
            if (kind == KindBlock && changes.Contains("name"))
            {
                w.Add("Calls to this block inside the PLC program update automatically in TIA; external files referencing it by name (exported XML / SCL sources, HMI scripts) do not. Run CompileAndDiagnosePlc afterward.");
                if (isDataBlock)
                    w.Add("WARNING: DB name was changed — HMI tags bound symbolically as 'DBName.Member' will break even if PLC compiles with 0 errors. Verify each HMI tag (GetHmiTagDetails) and compile the HMI; absolute DB-number access (PUT/GET, SCADA) is unaffected by name. Avoid renaming DBs unless necessary.");
            }
            if (kind == KindBlock && changes.Contains("number"))
                w.Add("Block number was changed: update any callers addressing it by number (hardcoded DB numbers in HMI, SCADA reads, PUT/GET). After download the old block number no longer exists on the PLC.");
            if (kind == KindDevice && changes.Contains("name"))
                w.Add("Device name was changed: use the new name in device paths from now on; the PROFINET device name (station name on the hardware) is unaffected.");
            return w;
        }

        /// <summary>
        /// TIA rejected part of a multi-field write: clearly state what already took effect and the current name,
        /// so callers don't retry under the old name, get NotFound, and end up creating a duplicate tag.
        /// </summary>
        public static string PartialApplyMessage(string tool, string what, string requestedName, string currentName, bool created, IReadOnlyCollection<string> applied, string error)
        {
            var head = $"{tool}: TIA refused part of the change ({error}).";
            if (created)
                return head + $" The {what} '{currentName}' WAS created" + (applied.Count > 0 ? " and these were applied: " + string.Join(", ", applied) : "")
                       + $" — it exists now. Read it back (GetPlcTags) before retrying; do not create it again.";
            if (applied.Count == 0) return head + " Nothing was changed.";
            var rename = string.Equals(requestedName, currentName, StringComparison.Ordinal) ? "" : $" Its name is now '{currentName}' (not '{requestedName}') — use that name when retrying.";
            return head + $" Already applied to the {what}: {string.Join(", ", applied)}.{rename} The rest was NOT applied.";
        }
    }
}
