using Microsoft.Extensions.Logging;
using Siemens.Engineering.HW;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Partial: read/write hardware I/O start addresses.
    ///
    /// Kept separate because this is a **hardware configuration** write operation with a different risk
    /// model than block edits — a wrong address won't fail compilation, it will just make the program read
    /// data from the wrong module.
    ///
    /// API shape verified via reflection on real hardware (2026-09-03, V21):
    ///   DeviceItem.Addresses     -> AddressComposition (collection itself is read-only)
    ///   Address.StartAddress     -> Int32, **writable**
    ///   Address.Length           -> Int32, **writable**
    ///   Address.IoType           -> AddressIoType, **read-only** (None/Input/Output/Substitute/Diagnosis)
    /// The collection is read-only while its items are writable, so changing an address mutates the Address object.
    /// </summary>
    public partial class Portal
    {
        #region io addresses

        /// <summary>Snapshot of one I/O address. StartAddress / Length are always **raw engine values** with no conversion.</summary>
        public sealed class IoAddressInfo
        {
            public string IoType { get; set; } = "";
            public int StartAddress { get; set; }
            public int Length { get; set; }

            public override string ToString() => $"{IoType} start={StartAddress} length={Length}";
        }

        /// <summary>
        /// Reads all I/O addresses on a device item.
        /// Returns null when not connected to a project or the item is not found — distinct from an empty list
        /// (meaning the device item genuinely has no addresses).
        /// </summary>
        public IReadOnlyList<IoAddressInfo>? GetDeviceItemAddresses(string deviceItemPath)
        {
            _logger?.LogInformation($"Getting IO addresses of device item: {deviceItemPath}");

            if (IsProjectNull())
            {
                return null;
            }

            var item = GetDeviceItemByPath(deviceItemPath);
            if (item == null)
            {
                return null;
            }

            return ReadAddresses(item);
        }

        /// <summary>
        /// When a device item itself has no I/O addresses, checks whether its **child items** do.
        ///
        /// Why this is needed: distributed I/O (ET200 series) and many rack stations attach addresses to
        /// sub-items rather than the module itself. Returning only "no I/O addresses on this item" misleads
        /// users into thinking the tool cannot read them (reported in issue #33).
        /// Returns a list of "childName -> address summary" entries, one level deep only.
        /// </summary>
        public List<string> DescribeChildItemsWithAddresses(string deviceItemPath)
        {
            var hints = new List<string>();
            if (IsProjectNull()) return hints;
            var item = GetDeviceItemByPath(deviceItemPath);
            if (item == null) return hints;

            foreach (DeviceItem child in item.DeviceItems)
            {
                if (child == null) continue;
                List<IoAddressInfo> childAddresses;
                try { childAddresses = ReadAddresses(child); }
                catch { continue; }
                if (childAddresses.Count == 0) continue;
                hints.Add(child.Name + " → " + string.Join(", ",
                    childAddresses.Select(a => a.IoType + " " + a.StartAddress + "(len " + a.Length + ")")));
            }
            return hints;
        }

        private static List<IoAddressInfo> ReadAddresses(DeviceItem item)
        {
            var list = new List<IoAddressInfo>();
            var addresses = item.Addresses;
            if (addresses == null)
            {
                return list;
            }

            foreach (Address a in addresses)
            {
                if (a == null)
                {
                    continue;
                }

                list.Add(new IoAddressInfo
                {
                    IoType = a.IoType.ToString(),
                    StartAddress = a.StartAddress,
                    Length = a.Length
                });
            }

            return list;
        }

        /// <summary>
        /// Sets a device item's I/O start address and **reads it back to verify**.
        /// </summary>
        /// <param name="deviceItemPath">Device item path, e.g. "PLC_1/DI 8x24VDC_1"</param>
        /// <param name="ioType">Input / Output / Diagnosis / Substitute (case-insensitive)</param>
        /// <param name="startAddress">New start address (raw engine value, byte offset; %I2.0 corresponds to 2)</param>
        /// <returns>
        /// (ok, message, before, after). When ok=false, message explains **specifically** which step failed.
        /// Never reports success without reading back and comparing.
        /// </returns>
        public (bool ok, string message, IoAddressInfo? before, IoAddressInfo? after) SetDeviceItemStartAddress(
            string deviceItemPath, string ioType, int startAddress)
        {
            _logger?.LogInformation(
                $"Setting IO start address: item={deviceItemPath}, ioType={ioType}, start={startAddress}");

            if (IsProjectNull())
            {
                return (false, "Not connected to a TIA Portal project. Call Connect / OpenProject "
                             + "(or AttachToOpenProject to attach to an already open project) first.", null, null);
            }

            if (startAddress < 0)
            {
                return (false, $"Start address cannot be negative (got {startAddress}).", null, null);
            }

            if (!TryParseIoType(ioType, out var wanted))
            {
                return (false, $"Unrecognized ioType '{ioType}'. Valid values: Input, Output, Diagnosis, Substitute.",
                        null, null);
            }

            var item = GetDeviceItemByPath(deviceItemPath);
            if (item == null)
            {
                return (false, $"Device item '{deviceItemPath}' not found. Use GetDeviceItemTree to verify each path segment.",
                        null, null);
            }

            var addresses = item.Addresses;
            if (addresses == null || !addresses.Any())
            {
                // Keep "no addresses" distinct from "address cannot be changed".
                return (false, $"Device item '{deviceItemPath}' has no I/O addresses. "
                             + "Common for racks/power supplies/interfaces that occupy no I/O — "
                             + "make sure the path points to the **signal module itself**.", null, null);
            }

            Address? target = null;
            foreach (Address a in addresses)
            {
                if (a != null && a.IoType == wanted)
                {
                    target = a;
                    break;
                }
            }

            if (target == null)
            {
                var have = string.Join(" / ", ReadAddresses(item).Select(x => x.IoType).Distinct());
                return (false, $"Device item '{deviceItemPath}' has no address of type {wanted}; available types: {have}.",
                        null, null);
            }

            var before = new IoAddressInfo
            {
                IoType = target.IoType.ToString(),
                StartAddress = target.StartAddress,
                Length = target.Length
            };

            if (before.StartAddress == startAddress)
            {
                // Idempotent: already set to this value, report unchanged rather than claiming a write.
                return (true, $"Start address is already {startAddress}; no change made.", before, before);
            }

            try
            {
                target.StartAddress = startAddress;
            }
            catch (Exception ex)
            {
                // Address overlaps, locked modules, etc. land here; always return the reason to the caller.
                return (false, $"Failed to write start address: {ex.Message} "
                             + "(common causes: overlaps another module's address range, or the module forbids address changes).",
                        before, null);
            }

            // Always read back and compare after writing; no exception does not guarantee the write took effect.
            var afterList = ReadAddresses(item);
            var after = afterList.FirstOrDefault(x => x.IoType == before.IoType);

            if (after == null)
            {
                return (false, "Readback after writing could not find the address of the same IoType; unexpected state, verify in the TIA Portal UI.", before, null);
            }

            if (after.StartAddress != startAddress)
            {
                return (false, $"Write did not take effect: expected {startAddress}, read back {after.StartAddress}. "
                             + "The module's start address may be locked by configuration.", before, after);
            }

            return (true, $"Start address changed from {before.StartAddress} to {after.StartAddress} "
                        + "(raw engine value, byte offset). Run CompileSoftware and SaveProject afterward.",
                    before, after);
        }

        private static bool TryParseIoType(string text, out AddressIoType value)
        {
            value = AddressIoType.None;
            if (string.IsNullOrWhiteSpace(text))
            {
                return false;
            }

            foreach (AddressIoType candidate in Enum.GetValues(typeof(AddressIoType)))
            {
                if (candidate == AddressIoType.None)
                {
                    continue;
                }

                if (string.Equals(candidate.ToString(), text.Trim(), StringComparison.OrdinalIgnoreCase))
                {
                    value = candidate;
                    return true;
                }
            }

            return false;
        }

        #endregion
    }
}
