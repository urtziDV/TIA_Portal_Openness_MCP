using System;
using System.Collections.Generic;
using System.Linq;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// Pure logic for everyday edit tools (GetPlcTags / SetPlcTag / DeletePlcTag / tag &amp; watch tables /
    /// CreateInstanceDB / DeleteDevice / RenamePlcObject / CompileHardware / ArchiveProject):
    /// parameter validation, address normalization, group paths, archive file names, whole-device guard.
    /// The Openness half (actual create, delete, readback) requires TIA Portal and is verified on a real instance.
    /// </summary>
    internal static class EverydayEditSpecTests
    {
        internal static void Run(Action<bool, string> check)
        {
            // ---- RenameKind ----
            check(EverydayEditSpec.RenameKind("FB") == EverydayEditSpec.KindBlock, "kind 'FB' -> block");
            check(EverydayEditSpec.RenameKind("watch_table") == EverydayEditSpec.KindWatchTable, "kind 'watch_table' -> watchtable");
            check(EverydayEditSpec.RenameKind("watch-table") == EverydayEditSpec.KindWatchTable, "kind 'watch-table' -> watchtable");
            check(EverydayEditSpec.RenameKind("tag_table") == EverydayEditSpec.KindTagTable, "kind 'tag_table' -> tagtable");
            check(EverydayEditSpec.RenameKind("Station") == EverydayEditSpec.KindDevice, "kind 'Station' -> device");
            check(EverydayEditSpec.RenameKind("group") == null, "[sentinel] unrecognized kind -> null (caller reports error)");
            check(EverydayEditSpec.RenameKind(null) == null, "[sentinel] kind=null -> null");

            // ---- NameProblem ----
            check(EverydayEditSpec.NameProblem("Motor_1") == null, "[reverse sentinel] valid name reports no problem");
            check(EverydayEditSpec.NameProblem("") != null, "empty name must be reported");
            check(EverydayEditSpec.NameProblem("A/B") != null, "name with '/' must be reported (path, not bare name)");
            check(EverydayEditSpec.NameProblem(" A") != null, "leading/trailing whitespace must be reported");

            // ---- Addresses ----
            check(EverydayEditSpec.NormalizeAddress(" %q 4.2") == "Q4.2", "address normalization: strip whitespace, strip %, uppercase");
            check(EverydayEditSpec.AddressMatches("%Q4.2", "%Q"), "prefix %Q matches %Q4.2");
            check(EverydayEditSpec.AddressMatches("%Q4.2", "q4"), "filter ignores % and casing");
            check(!EverydayEditSpec.AddressMatches("%I0.0", "%Q"), "[reverse sentinel] %I0.0 must not match %Q");
            check(EverydayEditSpec.AddressMatches("%I0.0", ""), "empty filter matches all");
            check(!EverydayEditSpec.AddressMatches(null, "%Q"), "[reverse sentinel] tag without address must not match address filter");

            check(EverydayEditSpec.DefaultInstanceDbName("FB_Motor") == "FB_Motor_DB", "default instance DB name = FB name + _DB");

            // ---- Group paths: strip leading segment referring to root group itself ----
            check(string.Join("|", EverydayEditSpec.GroupPath(EverydayEditSpec.KindBlock, "Bloques de programa/Drives/Conveyor")) == "Drives|Conveyor",
                "block group path strips leading Spanish root group segment");
            check(string.Join("|", EverydayEditSpec.GroupPath(EverydayEditSpec.KindTagTable, "PLC tags\\IO")) == "IO",
                "tag table group path handles backslash and strips 'PLC tags'");
            check(string.Join("|", EverydayEditSpec.GroupPath(EverydayEditSpec.KindBlock, "Drives")) == "Drives",
                "[reverse sentinel] non-root leading segment must not be stripped");
            check(EverydayEditSpec.GroupPath(EverydayEditSpec.KindWatchTable, "").Length == 0, "empty path = root group");
            check(string.Join("|", EverydayEditSpec.GroupPath(EverydayEditSpec.KindBlock, "Root/A", "Root")) == "A",
                "actual root group name (varies with TIA UI language) is also stripped");

            // ---- Archive ----
            check(EverydayEditSpec.ArchiveFileName("bak", ".ap21") == "bak.zap21", ".ap21 project appends .zap21 (TIA does not append extension)");
            check(EverydayEditSpec.ArchiveFileName("bak", ".ap20") == "bak.zap20", ".ap20 project appends .zap20");
            check(EverydayEditSpec.ArchiveFileName("bak.zap21", ".ap21") == "bak.zap21", "[reverse sentinel] existing .zap21 must not be duplicated");
            check(EverydayEditSpec.ArchiveFileName("bak", "") == "bak.zap", "unknown version appends .zap");
            check(EverydayEditSpec.ArchiveMode("") == "Compressed", "archive mode defaults to Compressed");
            check(EverydayEditSpec.ArchiveMode("discardcompressed") == "DiscardRestorableDataAndCompressed", "discardcompressed maps correctly");
            check(EverydayEditSpec.ArchiveMode("rar") == null, "[sentinel] unknown archive mode -> null");

            // ---- Whole-device guard: module name must not escalate "delete a module" into "delete entire station" ----
            var heads = new List<string> { "PLC_1" };
            check(EverydayEditSpec.WholeDeviceRefusal("DeleteDevice", "S7-1500/ET200MP station_1", "S7-1500/ET200MP station_1", heads) == null,
                "[reverse sentinel] exact device name (containing '/') is allowed");
            check(EverydayEditSpec.WholeDeviceRefusal("DeleteDevice", "plc_1", "S7-1500 station_1", heads) == null,
                "[reverse sentinel] CPU (head item) name is allowed case-insensitively");
            var refusal = EverydayEditSpec.WholeDeviceRefusal("DeleteDevice", "DI 16x24VDC_1", "S7-1500 station_1", heads);
            check(refusal != null && refusal.Contains("S7-1500 station_1") && refusal.Contains("DeleteDevice") && refusal.Contains("DI 16x24VDC_1"),
                "module name is refused and names the device to use");
            check(EverydayEditSpec.WholeDeviceRefusal("DeleteDevice", "PLC_1/PROFINET interface_1", "S7-1500 station_1", heads) != null,
                "'CPU/interface' form is refused (targets a device item, not the whole device)");

            check(EverydayEditSpec.RenamedViaHeadItemNote("S7-1500 station_1", "S7-1500 station_1") == null, "renaming via device name produces no extra note");
            check(EverydayEditSpec.RenamedViaHeadItemNote("PLC_1", "S7-1500 station_1")?.Contains("PLC_1") == true, "renaming via CPU name notes that the station name changes");

            // ---- Post-edit warnings: computed from change set and only referencing public tools ----
            check(EverydayEditSpec.TagEditWarnings(false, new[] { "address" }).Count == 1, "changing address warns about HMI side");
            check(EverydayEditSpec.TagEditWarnings(true, new[] { "comment" }).Count == 0, "[reverse sentinel] creating a tag emits no warning");
            var rw = EverydayEditSpec.RenameWarnings(EverydayEditSpec.KindBlock, new[] { "name" }, isDataBlock: true);
            check(rw.Count == 2 && rw[1].Contains("DB"), "renaming a DB adds an HMI link-break warning");
            check(EverydayEditSpec.RenameWarnings(EverydayEditSpec.KindBlock, new[] { "name" }, isDataBlock: false).Count == 1, "[reverse sentinel] renaming an FC has no DB warning");
            check(EverydayEditSpec.RenameWarnings(EverydayEditSpec.KindBlock, new[] { "number" }, false).Any(x => x.Contains("PUT/GET")),
                "changing block number warns about number-based access (PUT/GET)");
            var allText = string.Join(" ", rw.Concat(EverydayEditSpec.TagEditWarnings(false, new[] { "name" })));
            check(!allText.Contains("VerifyUnifiedHmiTagBinding"), "warnings must not reference tools absent from the public build");

            // ---- Partial apply failure: report applied changes and current name ----
            var pm = EverydayEditSpec.PartialApplyMessage("SetPlcTag", "tag", "A", "B", false, new[] { "name" }, "bad type");
            check(pm.Contains("'B'") && pm.Contains("name") && pm.Contains("NOT applied"), "rename succeeded, type edit failed -> report new name and applied items");
            check(EverydayEditSpec.PartialApplyMessage("SetPlcTag", "tag", "A", "A", false, Array.Empty<string>(), "x").Contains("Nothing was changed"),
                "nothing applied -> state nothing was changed");
            check(EverydayEditSpec.PartialApplyMessage("SetPlcTag", "tag", "A", "A", true, Array.Empty<string>(), "x").Contains("WAS created"),
                "created then comment write failed -> state tag WAS created so caller does not recreate it");
        }
    }
}
