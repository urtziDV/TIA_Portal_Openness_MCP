using Microsoft.Extensions.Logging;
using Siemens.Engineering.HW;
using System;
using System.Collections.Generic;
using System.Linq;
using TiaMcpServer.ModelContextProtocol;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Partial: **plugging submodules** into existing devices (CPU / rack) — signal boards (SB),
    /// signal modules (SM), and communication modules (CM).
    ///
    /// Kept separate because adding whole devices uses <c>Devices.CreateWithItem</c>, whereas plugging
    /// submodules uses <c>HardwareObject.PlugNew</c> with distinct failure modes (slot occupied, slot not
    /// available, order number not found, not supported by device).
    ///
    /// API shape verified via reflection on real hardware (2026-09-03, V21, Siemens.Engineering.Base.dll):
    ///   DeviceItem : HardwareObject                      -> plug directly on DeviceItem (CPU)
    ///   HardwareObject.PlugNew(string typeIdentifier, string name, int positionNumber) -> DeviceItem
    ///   HardwareObject.CanPlugNew(string, string, int)   -> bool (used for dryRun pre-checks)
    ///   HardwareObject.GetPlugLocations()                -> IList&lt;PlugLocation&gt; (Label + PositionNumber, read-only)
    ///   DeviceItem.PositionNumber / IsPlugged / IsBuiltIn -> read-only readback verification
    /// Note: <c>DeviceItemComposition</c> has no Create/PlugNew method (only CreateFrom(MasterCopy)).
    ///
    /// Slot numbers are never hardcoded: <c>GetPlugLocations()</c> reports them at runtime.
    /// </summary>
    public partial class Portal
    {
        #region plug submodule

        /// <summary>One available (empty) plug location. Label is TIA's description; PositionNumber is passed to PlugNew.</summary>
        public sealed class PlugLocationInfo
        {
            public int PositionNumber { get; set; }
            public string Label { get; set; } = "";
        }

        /// <summary>One occupied slot, used to distinguish "slot occupied" from "slot does not exist".</summary>
        public sealed class PluggedItemInfo
        {
            public string Name { get; set; } = "";
            public int PositionNumber { get; set; }
            public bool IsPlugged { get; set; }
            public bool IsBuiltIn { get; set; }
            public string TypeIdentifier { get; set; } = "";
        }

        /// <summary>Result of plugging a submodule. On failure, <see cref="Reason"/> gives a machine-readable failure category.</summary>
        public sealed class PlugResult
        {
            /// <summary>Overall success (for dryRun, pre-check passed).</summary>
            public bool Ok { get; set; }

            /// <summary>
            /// Failure category: NotConnected / DeviceItemNotFound / InvalidParams /
            /// SlotOccupied / SlotNotAvailable / OrderNumberNotFound / NotSupportedByDevice /
            /// PlugFailed / VerifyFailed. Null on success.
            /// </summary>
            public string? Reason { get; set; }

            public string Message { get; set; } = "";

            /// <summary>Accepted TypeIdentifier variant (null on failure).</summary>
            public string? TypeIdentifier { get; set; }

            /// <summary>Final slot position number (automatically selected when positionNumber = -1).</summary>
            public int? PositionNumber { get; set; }

            /// <summary>Module info read back after plugging (null on dryRun or failure).</summary>
            public PluggedItemInfo? Plugged { get; set; }

            /// <summary>Raw I/O addresses read back after plugging (no conversion).</summary>
            public IReadOnlyList<IoAddressInfo>? Addresses { get; set; }

            /// <summary>Free slots found on the host during pre-check.</summary>
            public IReadOnlyList<PlugLocationInfo>? FreeSlots { get; set; }

            /// <summary>Already-occupied slots on the host.</summary>
            public IReadOnlyList<PluggedItemInfo>? OccupiedSlots { get; set; }

            /// <summary>TypeIdentifier variants actually attempted and their outcomes.</summary>
            public List<string> Attempts { get; } = new List<string>();
        }

        /// <summary>
        /// Reads free and occupied plug slots on a host (CPU / rack).
        /// Returns null if not connected or item not found (distinct from an empty free list).
        /// </summary>
        public (IReadOnlyList<PlugLocationInfo> free, IReadOnlyList<PluggedItemInfo> occupied)? GetDevicePlugLocations(
            string deviceItemPath)
        {
            _logger?.LogInformation($"Getting plug locations of: {deviceItemPath}");

            if (IsProjectNull())
            {
                return null;
            }

            var item = GetDeviceItemByPath(deviceItemPath);
            if (item == null)
            {
                return null;
            }

            return (ReadFreeSlots(item), ReadOccupiedSlots(item));
        }

        private List<PlugLocationInfo> ReadFreeSlots(DeviceItem host)
        {
            var list = new List<PlugLocationInfo>();
            try
            {
                var locations = host.GetPlugLocations();
                if (locations == null)
                {
                    return list;
                }

                foreach (var loc in locations)
                {
                    if (loc == null)
                    {
                        continue;
                    }

                    list.Add(new PlugLocationInfo
                    {
                        PositionNumber = loc.PositionNumber,
                        Label = loc.Label ?? ""
                    });
                }
            }
            catch (Exception ex)
            {
                // Some hosts (interfaces, channels, etc.) do not support plugging and throw; return empty list.
                _logger?.LogWarning(ex, "GetPlugLocations failed; treating as no free slots");
            }

            return list.OrderBy(x => x.PositionNumber).ToList();
        }

        private static List<PluggedItemInfo> ReadOccupiedSlots(DeviceItem host)
        {
            var list = new List<PluggedItemInfo>();
            var children = host.DeviceItems;
            if (children == null)
            {
                return list;
            }

            foreach (DeviceItem child in children)
            {
                if (child == null)
                {
                    continue;
                }

                list.Add(DescribeItem(child));
            }

            return list.OrderBy(x => x.PositionNumber).ToList();
        }

        private static PluggedItemInfo DescribeItem(DeviceItem item)
        {
            var info = new PluggedItemInfo { Name = item.Name ?? "" };

            // Guard each property read in case a proxy/special item throws on individual attributes.
            try { info.PositionNumber = item.PositionNumber; } catch { info.PositionNumber = -1; }
            try { info.IsPlugged = item.IsPlugged; } catch { info.IsPlugged = false; }
            try { info.IsBuiltIn = item.IsBuiltIn; } catch { info.IsBuiltIn = false; }
            try { info.TypeIdentifier = item.TypeIdentifier ?? ""; } catch { info.TypeIdentifier = ""; }

            return info;
        }

        /// <summary>
        /// Plugs a submodule (signal board / signal module / communication module) into a host device item.
        /// </summary>
        /// <param name="deviceItemPath">Host device item path (for a signal board, pass the CPU item path).</param>
        /// <param name="orderNumber">Order number, e.g. 6ES7221-3BD30-0XB0 (with or without spaces), or full TypeIdentifier (OrderNumber:.../V1.1).</param>
        /// <param name="version">Firmware/module version, e.g. V1.1. Leave empty to let TIA choose.</param>
        /// <param name="positionNumber">Slot position number, or -1 to pick the first compatible free slot.</param>
        /// <param name="name">New module name. Leave empty to auto-generate a unique sibling name.</param>
        /// <param name="dryRun">If true, only pre-check with CanPlugNew without modifying the project.</param>
        public PlugResult PlugSubmodule(
            string deviceItemPath, string orderNumber, string version, int positionNumber, string? name, bool dryRun)
        {
            _logger?.LogInformation(
                $"Plug submodule: host={deviceItemPath}, order={orderNumber}, version={version}, "
                + $"pos={positionNumber}, dryRun={dryRun}");

            var result = new PlugResult();

            if (string.IsNullOrWhiteSpace(orderNumber))
            {
                result.Reason = "InvalidParams";
                result.Message = "orderNumber is empty. Pass the signal board/module order number, e.g. 6ES7221-3BD30-0XB0.";
                return result;
            }

            if (IsProjectNull())
            {
                result.Reason = "NotConnected";
                result.Message = "Not connected to a TIA Portal project. Call Connect first, "
                               + "then AttachToOpenProject (or OpenProject for a local project).";
                return result;
            }

            var host = GetDeviceItemByPath(deviceItemPath);
            if (host == null)
            {
                result.Reason = "DeviceItemNotFound";
                result.Message = $"Device item '{deviceItemPath}' not found. Signal boards plug into the **CPU item** itself, "
                               + "with a path like 'PLC_1' or 'PLC_1/PLC_1'; use GetDeviceItemTree to verify each segment.";
                return result;
            }

            var free = ReadFreeSlots(host);
            var occupied = ReadOccupiedSlots(host);
            result.FreeSlots = free;
            result.OccupiedSlots = occupied;

            // ---- Check slots first so SlotOccupied is not confused with NotSupportedByDevice ----
            List<int> slotCandidates;
            if (positionNumber >= 0)
            {
                var taken = occupied.FirstOrDefault(x => x.PositionNumber == positionNumber);
                if (taken != null)
                {
                    result.Reason = "SlotOccupied";
                    result.Message = $"Slot {positionNumber} is already occupied by '{taken.Name}'"
                                   + (taken.IsBuiltIn ? " (built-in CPU module, cannot be removed)" : "")
                                   + $". Free slots: {FormatSlots(free)}.";
                    return result;
                }

                if (free.Count > 0 && free.All(x => x.PositionNumber != positionNumber))
                {
                    result.Reason = "SlotNotAvailable";
                    result.Message = $"Slot {positionNumber} is not a valid plug location on '{deviceItemPath}'. "
                                   + $"Currently reported free slots: {FormatSlots(free)}. "
                                   + "Slot numbers are reported by TIA at runtime (never hardcoded) — "
                                   + "call GetDevicePlugLocations first.";
                    return result;
                }

                slotCandidates = new List<int> { positionNumber };
            }
            else
            {
                if (free.Count == 0)
                {
                    result.Reason = "SlotNotAvailable";
                    result.Message = $"'{deviceItemPath}' has no free plug locations (TIA reported 0). "
                                   + "Verify the path points to the CPU item rather than a rack/interface, or free a slot first.";
                    return result;
                }

                slotCandidates = free.Select(x => x.PositionNumber).ToList();
            }

            var typeIdentifiers = BuildPlugTypeIdentifiers(orderNumber, version);
            if (typeIdentifiers.Count == 0)
            {
                result.Reason = "InvalidParams";
                result.Message = $"Could not build a valid TypeIdentifier from orderNumber='{orderNumber}' version='{version}'.";
                return result;
            }

            var itemName = ResolveNewItemName(host, name, slotCandidates[0]);

            // ---- CanPlugNew pre-check (used for both dryRun and compatibility checks) ----
            string? acceptedType = null;
            int acceptedSlot = -1;

            foreach (var slot in slotCandidates)
            {
                foreach (var typeId in typeIdentifiers)
                {
                    bool can;
                    try
                    {
                        can = host.CanPlugNew(typeId, itemName, slot);
                    }
                    catch (Exception ex)
                    {
                        // Re-resolve host after an exception in case the proxy became invalidated.
                        result.Attempts.Add($"slot={slot} {typeId} -> pre-check exception: {ex.Message}");
                        var again = GetDeviceItemByPath(deviceItemPath);
                        if (again == null)
                        {
                            result.Reason = "PlugFailed";
                            result.Message = $"Host proxy invalidated during pre-check and could not re-resolve '{deviceItemPath}': {ex.Message}";
                            return result;
                        }

                        host = again;
                        continue;
                    }

                    result.Attempts.Add($"slot={slot} {typeId} -> CanPlugNew={can}");
                    if (can)
                    {
                        acceptedType = typeId;
                        acceptedSlot = slot;
                        break;
                    }
                }

                if (acceptedType != null)
                {
                    break;
                }
            }

            if (acceptedType == null)
            {
                // Distinguish "order number does not exist" from "incompatible with this CPU" via hardware catalog.
                var (known, catalogNote) = ProbeCatalogForOrderNumber(orderNumber);
                if (known == false)
                {
                    result.Reason = "OrderNumberNotFound";
                    result.Message = $"Order number '{orderNumber}' was not found in the TIA hardware catalog{catalogNote}. "
                                   + "Use SearchHardwareCatalog to confirm order number and version "
                                   + "(missing GSD/HSP packages also produce this result).";
                }
                else if (known == null)
                {
                    // Catalog unavailable: do not claim the order number does not exist.
                    result.Reason = "NotSupportedByDevice";
                    result.Message = $"None of the slots {FormatSlots(free)} on '{deviceItemPath}' accepted '{orderNumber}'"
                                   + $"{catalogNote}, so a wrong order number cannot be distinguished from CPU incompatibility. "
                                   + "See attempts for tried variants.";
                }
                else
                {
                    result.Reason = "NotSupportedByDevice";
                    result.Message = $"'{orderNumber}' exists in the hardware catalog{catalogNote}, "
                                   + $"but none of the slots {FormatSlots(free)} on '{deviceItemPath}' accepted it — "
                                   + "common causes: module incompatible with this CPU model/firmware, or wrong version "
                                   + "(see attempts for tried variants).";
                }

                result.TypeIdentifier = null;
                return result;
            }

            result.TypeIdentifier = acceptedType;
            result.PositionNumber = acceptedSlot;

            if (dryRun)
            {
                result.Ok = true;
                result.Message = $"[dryRun] Pre-check passed: '{acceptedType}' can be plugged as '{itemName}' into "
                               + $"slot {acceptedSlot} of '{deviceItemPath}'. Call with dryRun=false to apply. "
                               + "To change the start address afterward (e.g. %I2.0), use SetDeviceItemIoAddress.";
                return result;
            }

            DeviceItem? created;
            try
            {
                created = host.PlugNew(acceptedType, itemName, acceptedSlot);
            }
            catch (Exception ex)
            {
                result.Reason = "PlugFailed";
                result.Message = $"CanPlugNew returned true, but PlugNew failed: {ex.Message} "
                               + "(project may be locked/read-only, or the slot was taken concurrently).";
                return result;
            }

            if (created == null)
            {
                result.Reason = "PlugFailed";
                result.Message = "PlugNew returned null without throwing; module was not created.";
                return result;
            }

            // ---- Readback verification ----
            var verifyHost = GetDeviceItemByPath(deviceItemPath);
            if (verifyHost == null)
            {
                result.Reason = "VerifyFailed";
                result.Message = $"Could not re-resolve '{deviceItemPath}' after plugging; verify the result in the TIA Portal UI.";
                return result;
            }

            var after = ReadOccupiedSlots(verifyHost).FirstOrDefault(x => x.PositionNumber == acceptedSlot);
            if (after == null)
            {
                result.Reason = "VerifyFailed";
                result.Message = $"Readback failed: no module found in slot {acceptedSlot}. "
                               + "PlugNew returned an object but it is missing from the configuration; check the TIA Portal UI.";
                return result;
            }

            if (!after.IsPlugged)
            {
                result.Plugged = after;
                result.Reason = "VerifyFailed";
                result.Message = $"Readback failed: '{after.Name}' in slot {acceptedSlot} reports IsPlugged=false.";
                return result;
            }

            result.Plugged = after;

            // Read back current I/O addresses to save an extra round-trip.
            var verifyItem = verifyHost.DeviceItems?.FirstOrDefault(d =>
            {
                try { return d.PositionNumber == acceptedSlot; } catch { return false; }
            });
            if (verifyItem != null)
            {
                result.Addresses = ReadAddresses(verifyItem);
            }

            result.Ok = true;
            var addrText = result.Addresses == null || result.Addresses.Count == 0
                ? "no I/O addresses currently assigned"
                : "current addresses: " + string.Join(" / ", result.Addresses.Select(a => a.ToString()));

            result.Message = $"Plugged '{acceptedType}' into slot {acceptedSlot} of '{deviceItemPath}' "
                           + $"as '{after.Name}' (verified IsPlugged=true; {addrText}). "
                           + "Use SetDeviceItemIoAddress to change the start address (e.g. startAddress=2 for %I2.0). "
                           + "Run CompileSoftware + SaveProject afterward.";
            return result;
        }

        private static string FormatSlots(IReadOnlyList<PlugLocationInfo> free)
        {
            return free.Count == 0
                ? "(none)"
                : string.Join(", ", free.Select(x => string.IsNullOrWhiteSpace(x.Label)
                    ? x.PositionNumber.ToString()
                    : $"{x.PositionNumber}({x.Label})"));
        }

        /// <summary>
        /// Builds TypeIdentifier variants (with/without MLFB spaces and version formats) because TIA accepts
        /// only one specific formatting per catalog entry.
        /// </summary>
        private static List<string> BuildPlugTypeIdentifiers(string orderNumber, string version)
        {
            var raw = (orderNumber ?? "").Trim();

            // Use full TypeIdentifier verbatim if provided.
            if (raw.StartsWith("OrderNumber:", StringComparison.OrdinalIgnoreCase))
            {
                return new List<string> { raw };
            }

            var orders = new List<string>
            {
                raw,
                NormalizeOrderNumber(raw),
                TryFormatMlfbWithSpaces(raw),
                TryFormatMlfbWithSpaces(NormalizeOrderNumber(raw))
            }.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var v = (version ?? "").Trim();
            var vNoV = v.StartsWith("V", StringComparison.OrdinalIgnoreCase) ? v.Substring(1) : v;

            var versions = new List<string>();
            if (!string.IsNullOrWhiteSpace(v))
            {
                versions.Add(v);
                versions.Add("V" + vNoV);
                versions.Add(vNoV);
                if (v.Contains('.'))
                {
                    versions.Add("V" + vNoV + ".0");
                }
            }

            versions = versions.Where(x => !string.IsNullOrWhiteSpace(x))
                               .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

            var result = new List<string>();
            foreach (var o in orders)
            {
                foreach (var ver in versions)
                {
                    result.Add($"OrderNumber:{o}/{ver}");
                }

                // Append versionless variant last so TIA can select the default version.
                result.Add($"OrderNumber:{o}");
            }

            return result.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        }

        /// <summary>Auto-generates a module name avoiding sibling collisions when omitted.</summary>
        private static string ResolveNewItemName(DeviceItem host, string? requested, int slot)
        {
            var siblings = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                foreach (DeviceItem child in host.DeviceItems)
                {
                    if (child?.Name != null)
                    {
                        siblings.Add(child.Name);
                    }
                }
            }
            catch
            {
                // If siblings cannot be read, let TIA report any name collision.
            }

            var baseName = string.IsNullOrWhiteSpace(requested) ? $"Module_{slot}" : requested!.Trim();
            if (!siblings.Contains(baseName))
            {
                return baseName;
            }

            for (int i = 2; i < 100; i++)
            {
                var candidate = $"{baseName}_{i}";
                if (!siblings.Contains(candidate))
                {
                    return candidate;
                }
            }

            return baseName;
        }

        /// <summary>
        /// Checks whether the hardware catalog recognizes the order number.
        /// Returns (null, note) when the catalog cannot be queried, distinct from "not found".
        /// </summary>
        private (bool? known, string note) ProbeCatalogForOrderNumber(string orderNumber)
        {
            try
            {
                var hits = SearchHardwareCatalog(NormalizeOrderNumber(orderNumber), 5);
                if (hits == null || hits.Count == 0)
                {
                    return (false, "");
                }

                var first = hits.FirstOrDefault();
                var desc = first?.Description ?? first?.TypeName ?? "";
                var ver = string.IsNullOrWhiteSpace(first?.Version) ? "" : $", catalog version {first!.Version}";
                return (true, string.IsNullOrWhiteSpace(desc) ? ver : $" ({desc}{ver})");
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Hardware catalog probe failed while classifying plug failure");
                return (null, " (hardware catalog currently unavailable; cannot verify whether order number exists)");
            }
        }

        #endregion
    }
}
