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
    /// Partial: tools for plugging submodules (signal board SB, signal module SM, communication module CM) into an existing CPU / rack.
    ///
    /// Uses a different Openness API and failure mode from whole-device addition (AddDevice / AddDeviceWithFallback),
    /// so it lives in its own file. To change start addresses after plugging, use SetDeviceItemIoAddress.
    ///
    /// ResponseMessage here carries only Message + Meta (no three-state Outcome):
    /// decidable failures throw McpException (including failure category and attempts in the exception message);
    /// only Reason=VerifyFailed means "cannot tell if plugged" — see note below.
    /// </summary>
    public static partial class McpServer
    {
        #region plug submodule

        [McpServerTool(Name = "GetDevicePlugLocations"), Description(
            "[L2][Hardware] READ-ONLY. List the plug slots of one device item: which slot numbers are FREE "
            + "(as reported by TIA at runtime) and which are already OCCUPIED (by name / order number / built-in). "
            + "Call this BEFORE plugging a signal board (SB), signal module (SM) or communication module (CM) so the "
            + "slot / position number comes from TIA instead of a guess — slot numbers differ per CPU family and are "
            + "never hardcoded by this server. A signal board plugs into the CPU device item itself, so pass the CPU "
            + "path (e.g. 'PLC_1'). Get paths from GetDeviceItemTree.")]
        public static ResponseMessage GetDevicePlugLocations(
            [Description("deviceItemPath: path to the host device item, e.g. 'PLC_1' for a CPU")] string deviceItemPath)
        {
            try
            {
                var slots = Portal.GetDevicePlugLocations(deviceItemPath);

                if (slots == null)
                {
                    // "Not connected" and "missing path" both return null; state both clearly.
                    throw new McpException(
                        $"Cannot read slots for '{deviceItemPath}': either no project is connected (call Connect, then AttachToOpenProject), "
                        + "or the device item path does not exist (use GetDeviceItemTree to verify each segment).",
                        McpErrorCode.InvalidParams);
                }

                var (free, occupied) = slots.Value;

                var freeArr = new JsonArray();
                foreach (var f in free)
                {
                    freeArr.Add(new JsonObject
                    {
                        ["positionNumber"] = f.PositionNumber,
                        ["label"] = f.Label
                    });
                }

                var occArr = new JsonArray();
                foreach (var o in occupied)
                {
                    occArr.Add(new JsonObject
                    {
                        ["positionNumber"] = o.PositionNumber,
                        ["name"] = o.Name,
                        ["isPlugged"] = o.IsPlugged,
                        ["isBuiltIn"] = o.IsBuiltIn,
                        ["typeIdentifier"] = o.TypeIdentifier
                    });
                }

                // Slots reflect actual occupancy reported by TIA at runtime.
                var msg = free.Count == 0
                    ? $"'{deviceItemPath}' currently has no free slots ({occupied.Count} occupied)."
                    : $"'{deviceItemPath}' has {free.Count} free slot(s) and {occupied.Count} occupied slot(s).";

                return new ResponseMessage
                {
                    Message = msg,
                    Meta = new JsonObject
                    {
                        ["timestamp"] = DateTime.Now,
                        ["deviceItemPath"] = deviceItemPath,
                        ["freeSlotCount"] = free.Count,
                        ["freeSlots"] = freeArr,
                        ["occupiedSlots"] = occArr,
                        ["note"] = "Pass positionNumber directly to PlugDeviceItem. Free slots are reported by TIA at runtime; "
                                 + "this service does not hardcode slot tables for any CPU."
                    }
                };
            }
            catch (Exception ex) when (ex is not McpException)
            {
                throw new McpException(
                    $"Unexpected error reading plug locations of '{deviceItemPath}': {ex.Message}{McpHints.Recovery(ex)}",
                    ex, McpErrorCode.InternalError);
            }
        }

        [McpServerTool(Name = "PlugDeviceItem"), Description(
            "[L2][Hardware][Destructive] Insert a SUBMODULE into an existing device: signal board (SB, e.g. SB 1221 "
            + "6ES7221-3BD30-0XB0), signal module (SM), or communication module (CM). This is the 'InsertDeviceItem' / "
            + "'AddSignalBoard' operation — AddDevice only creates whole stations and cannot plug boards into a CPU. "
            + "Defaults to dryRun=true, which runs a REAL TIA feasibility check (CanPlugNew) without writing. "
            + "Pass positionNumber=-1 to let the server pick a free slot reported by TIA; slot numbers are never "
            + "hardcoded — use GetDevicePlugLocations to see them. After a successful plug the module is read back and "
            + "verified (IsPlugged / name / slot). This tool does NOT set addresses: to make the inputs start at %I2.0, "
            + "call SetDeviceItemIoAddress afterwards with startAddress=2, then CompileSoftware and SaveProject. "
            + "Failures are reported by category: SlotOccupied, SlotNotAvailable, OrderNumberNotFound, "
            + "NotSupportedByDevice, PlugFailed, VerifyFailed.")]
        public static ResponseMessage PlugDeviceItem(
            [Description("deviceItemPath: host device item. A signal board plugs into the CPU itself, e.g. 'PLC_1'")] string deviceItemPath,
            [Description("orderNumber: MLFB of the module, e.g. '6ES7221-3BD30-0XB0' (with or without the space). A full 'OrderNumber:.../V1.1' type identifier is also accepted")] string orderNumber,
            [Description("version: module/firmware version, e.g. 'V1.1'. Leave empty to let TIA pick the default")] string version = "",
            [Description("positionNumber: target slot. -1 (default) = pick the first free slot TIA accepts")] int positionNumber = -1,
            [Description("name: name for the new module. Empty = auto-generated and de-duplicated against siblings")] string name = "",
            [Description("dryRun: true (default) only runs the CanPlugNew feasibility check; set false to actually plug")] bool dryRun = true)
        {
            try
            {
                var r = Portal.PlugSubmodule(deviceItemPath, orderNumber, version, positionNumber, name, dryRun);

                // Reason=VerifyFailed means Portal reported "relocation after plugging failed, outcome unknown" —
                // neither success nor failure. Without an Unknown state here, do not throw; report verified=false + "UNVERIFIED".
                var unverified = !r.Ok && string.Equals(r.Reason, "VerifyFailed", StringComparison.Ordinal);

                if (!r.Ok && !unverified)
                {
                    // All other failure categories are decidable. Include attempts in the exception text so troubleshooting data is not lost with Meta.
                    var attemptText = r.Attempts.Count == 0
                        ? ""
                        : " | attempts: " + string.Join("; ", r.Attempts.Take(20));
                    throw new McpException(
                        $"PlugDeviceItem failed [{r.Reason}]: {r.Message}{attemptText}",
                        McpErrorCode.InvalidParams);
                }

                var attempts = new JsonArray();
                foreach (var a in r.Attempts)
                {
                    attempts.Add(a);
                }

                var meta = new JsonObject
                {
                    ["timestamp"] = DateTime.Now,
                    ["dryRun"] = dryRun,
                    // Keep failure category as a structured field for callers, not buried only in prose.
                    ["reason"] = r.Reason,
                    ["verified"] = !unverified,
                    ["deviceItemPath"] = deviceItemPath,
                    ["orderNumber"] = orderNumber,
                    ["version"] = version,
                    ["requestedPositionNumber"] = positionNumber,
                    ["resolvedTypeIdentifier"] = r.TypeIdentifier,
                    ["resolvedPositionNumber"] = r.PositionNumber,
                    ["attempts"] = attempts
                };

                if (r.FreeSlots != null)
                {
                    var freeArr = new JsonArray();
                    foreach (var f in r.FreeSlots)
                    {
                        freeArr.Add(new JsonObject
                        {
                            ["positionNumber"] = f.PositionNumber,
                            ["label"] = f.Label
                        });
                    }

                    meta["freeSlots"] = freeArr;
                }

                if (r.Plugged != null)
                {
                    meta["plugged"] = new JsonObject
                    {
                        ["name"] = r.Plugged.Name,
                        ["positionNumber"] = r.Plugged.PositionNumber,
                        ["isPlugged"] = r.Plugged.IsPlugged,
                        ["typeIdentifier"] = r.Plugged.TypeIdentifier
                    };
                }

                if (r.Addresses != null)
                {
                    var addrArr = new JsonArray();
                    foreach (var a in r.Addresses)
                    {
                        addrArr.Add(new JsonObject
                        {
                            ["ioType"] = a.IoType,
                            ["startAddress"] = a.StartAddress,
                            ["length"] = a.Length
                        });
                    }

                    meta["addresses"] = addrArr;
                }

                if (r.Ok && !dryRun)
                {
                    meta["nextActions"] = new JsonArray
                    {
                        "SetDeviceItemIoAddress — pass startAddress=2 to start inputs at %I2.0 (this tool does not edit addresses)",
                        "CompileSoftware — hardware changes take effect only after compiling",
                        "SaveProject — save after compiling with 0 errors"
                    };
                }

                return new ResponseMessage
                {
                    Message = unverified
                        ? $"⚠ UNVERIFIED: {r.Message} — PlugNew was called, so the module **may already be plugged**, "
                          + "but readback confirmation failed. Check with GetDevicePlugLocations or in TIA UI before continuing; "
                          + "do not retry blindly (would insert a duplicate)."
                        : r.Message,
                    Meta = meta
                };
            }
            catch (Exception ex) when (ex is not McpException)
            {
                throw new McpException(
                    $"Unexpected error plugging '{orderNumber}' into '{deviceItemPath}': {ex.Message}{McpHints.Recovery(ex)}",
                    ex, McpErrorCode.InternalError);
            }
        }

        #endregion
    }
}
