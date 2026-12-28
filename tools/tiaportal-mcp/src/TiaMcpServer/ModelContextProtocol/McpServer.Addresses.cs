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
    /// Partial: read/write tools for hardware I/O start addresses.
    ///
    /// This is a **hardware configuration** write. A wrong address compiles cleanly and silently reads another module's data,
    /// so the write tool defaults to dryRun=true.
    ///
    /// ResponseMessage here carries only Message + Meta (no three-state Outcome contract):
    /// failures throw McpException (same shape as McpServer.Blocks.cs); only success returns ResponseMessage.
    /// The one exception is "wrote, but could not read back" — neither success nor failure; see verified=false below.
    /// </summary>
    public static partial class McpServer
    {
        #region io addresses

        [McpServerTool(Name = "GetDeviceItemIoAddresses"), Description(
            "[L2][Hardware] READ-ONLY. List the I/O addresses of one device item (signal module, signal board, "
            + "built-in CPU I/O). Returns each address as ioType + startAddress + length in ENGINE RAW VALUES "
            + "(startAddress is the byte offset: %I2.0 is startAddress 2). Use this to confirm an address before "
            + "and after changing it. Device item path looks like 'PLC_1/DI 8x24VDC_1' — get it from GetDeviceItemTree.")]
        public static ResponseMessage GetDeviceItemIoAddresses(
            [Description("deviceItemPath: path in the project structure to the device item")] string deviceItemPath)
        {
            try
            {
                var addresses = Portal.GetDeviceItemAddresses(deviceItemPath);

                if (addresses == null)
                {
                    // "Not connected" and "device item missing" both return null; mention both clearly.
                    throw new McpException(
                        $"Cannot read addresses for '{deviceItemPath}': either no project is connected (call Connect / AttachToOpenProject first), "
                        + "or the device item path does not exist (use GetDeviceItemTree to verify each segment).",
                        McpErrorCode.InvalidParams);
                }

                var arr = new JsonArray();
                foreach (var a in addresses)
                {
                    arr.Add(new JsonObject
                    {
                        ["ioType"] = a.IoType,
                        ["startAddress"] = a.StartAddress,
                        ["length"] = a.Length
                    });
                }

                // addresses==null (not connected / missing path) already threw above; here we have a real list,
                // and an empty list means this device item genuinely owns no I/O addresses.
                // Do not just say "none". On distributed I/O (ET200 series) and rack stations, addresses often live
                // on **child items** rather than the module itself; saying only "no I/O addresses" misleads callers into checking a healthy config.
                var childHints = addresses.Count == 0
                    ? Portal.DescribeChildItemsWithAddresses(deviceItemPath)
                    : new System.Collections.Generic.List<string>();

                var msg = addresses.Count > 0
                    ? $"Device item '{deviceItemPath}' has {addresses.Count} I/O address(es)."
                    : childHints.Count > 0
                        ? $"Device item '{deviceItemPath}' has no I/O addresses **at this level**, but child items do — "
                          + $"addresses live on child items (common on distributed I/O). Use these paths instead: {string.Join("; ", childHints)}"
                        : $"Device item '{deviceItemPath}' has no I/O addresses, and neither do its direct children. "
                          + "Common for racks, power supplies, or interfaces that do not occupy I/O; "
                          + "if you expect addresses (e.g. a distributed I/O module), inspect the hierarchy with GetDeviceItemTree — "
                          + "addresses may live deeper.";

                return new ResponseMessage
                {
                    Message = msg,
                    Meta = new JsonObject
                    {
                        ["timestamp"] = DateTime.Now,
                        ["deviceItemPath"] = deviceItemPath,
                        ["addressCount"] = addresses.Count,
                        ["addresses"] = arr,
                        ["childItemsWithAddresses"] = new JsonArray(
                            childHints.Select(h => (JsonNode)JsonValue.Create(h)!).ToArray()),
                        ["note"] = "startAddress/length are raw engine values without conversion. startAddress is a byte offset."
                    }
                };
            }
            catch (Exception ex) when (ex is not McpException)
            {
                throw new McpException(
                    $"Unexpected error reading IO addresses of '{deviceItemPath}': {ex.Message}{McpHints.Recovery(ex)}",
                    ex, McpErrorCode.InternalError);
            }
        }

        [McpServerTool(Name = "SetDeviceItemIoAddress"), Description(
            "[L2][Hardware][Destructive] Preview or change the I/O START ADDRESS of one device item "
            + "(e.g. move a DI module to start at %I2.0 by passing startAddress=2). Defaults to dryRun=true. "
            + "startAddress is the ENGINE RAW byte offset, not '2.0'. It writes hardware configuration, so a wrong "
            + "value does NOT fail compilation — the program silently reads a different module. Read back with "
            + "GetDeviceItemIoAddresses, then CompileSoftware and SaveProject. Overlapping address ranges are "
            + "rejected by TIA and reported back with the reason.")]
        public static ResponseMessage SetDeviceItemIoAddress(
            [Description("deviceItemPath: path in the project structure to the device item, e.g. 'PLC_1/DI 8x24VDC_1'")] string deviceItemPath,
            [Description("ioType: Input, Output, Diagnosis or Substitute")] string ioType,
            [Description("startAddress: new start address as engine raw byte offset (%I2.0 -> 2)")] int startAddress,
            [Description("dryRun: true (default) only previews the change; set false to actually write it")] bool dryRun = true)
        {
            try
            {
                // Validate argument legality before branching. Putting it only inside dryRun=false would let dry-run
                // approve negative numbers and only fail on the real write — turning dry-run misleading.
                if (startAddress < 0)
                {
                    throw new McpException(
                        $"startAddress cannot be negative (received {startAddress}). It is a raw byte offset: "
                        + "%I2.0 corresponds to startAddress=2, not \"2.0\".",
                        McpErrorCode.InvalidParams);
                }

                if (dryRun)
                {
                    // Dry-run must perform real lookup too, otherwise "preview passed, real write failed" is useless.
                    var current = Portal.GetDeviceItemAddresses(deviceItemPath);
                    if (current == null)
                    {
                        throw new McpException(
                            $"Cannot read addresses for '{deviceItemPath}': either no project is connected (call Connect / AttachToOpenProject first), "
                            + "or the device item path does not exist (use GetDeviceItemTree to verify each segment).",
                            McpErrorCode.InvalidParams);
                    }

                    var match = current.FirstOrDefault(
                        x => string.Equals(x.IoType, ioType, StringComparison.OrdinalIgnoreCase));

                    if (match == null)
                    {
                        // No Outcome=Failure state here, so "preview says cannot modify" must throw —
                        // returning a normal ResponseMessage would be misread as "preflight passed".
                        var have = current.Count == 0
                            ? "(none)"
                            : string.Join(" / ", current.Select(x => x.IoType).Distinct());
                        throw new McpException(
                            $"[dryRun] Cannot modify: '{deviceItemPath}' has no {ioType} address; available: {have}.",
                            McpErrorCode.InvalidParams);
                    }

                    var preview = match.StartAddress == startAddress
                        ? $"[dryRun] No change needed: {ioType} start address is already {startAddress}."
                        : $"[dryRun] Would change {ioType} start address of '{deviceItemPath}' from "
                          + $"{match.StartAddress} to {startAddress} (length={match.Length} unchanged). "
                          + "Re-run with dryRun=false to apply. "
                          + "Note: address overlap with other modules is checked by TIA only on the real write.";

                    return new ResponseMessage
                    {
                        Message = preview,
                        Meta = new JsonObject
                        {
                            ["timestamp"] = DateTime.Now,
                            // Reaching here in dryRun means every checkable precondition passed (overlap is checked by TIA
                            // only on real write, noted in Message). Impossible changes already threw above.
                            ["dryRun"] = true,
                            ["feasible"] = true,
                            ["deviceItemPath"] = deviceItemPath,
                            ["ioType"] = ioType,
                            ["requestedStartAddress"] = startAddress,
                            ["currentStartAddress"] = match.StartAddress,
                            ["currentLength"] = match.Length
                        }
                    };
                }

                var (ok, message, before, after) =
                    Portal.SetDeviceItemStartAddress(deviceItemPath, ioType, startAddress);

                if (!ok)
                {
                    // Out-of-range/overlap/locked module/missing path: Portal wrote the exact failing step into message;
                    // rethrow it verbatim and never return a fake-successful ResponseMessage.
                    throw new McpException(
                        $"SetDeviceItemIoAddress failed for '{deviceItemPath}' ({ioType} -> {startAddress}): {message}",
                        McpErrorCode.InvalidParams);
                }

                var meta = new JsonObject
                {
                    ["timestamp"] = DateTime.Now,
                    ["dryRun"] = false,
                    ["deviceItemPath"] = deviceItemPath,
                    ["ioType"] = ioType,
                    ["requestedStartAddress"] = startAddress,
                    ["beforeStartAddress"] = before?.StartAddress,
                    ["afterStartAddress"] = after?.StartAddress,
                    ["length"] = after?.Length ?? before?.Length,
                    // after is the readback snapshot — the actual evidence the address changed.
                    // When ok=true but after cannot be read back, we cannot tell if it took effect;
                    // without an Unknown state here, report verified=false plus "UNVERIFIED" in Message.
                    ["verified"] = after != null
                };

                if (after != null)
                {
                    meta["nextActions"] = new JsonArray
                    {
                        "CompileSoftware — hardware changes take effect only after compiling",
                        "SaveProject — save after compiling with 0 errors",
                        "GetDeviceItemIoAddresses — independent readback for final confirmation"
                    };
                }

                return new ResponseMessage
                {
                    Message = after != null
                        ? message
                        : $"⚠ UNVERIFIED: {message} — write call returned without error, but the updated address could not be read back, "
                          + "so it **cannot be confirmed** whether the address changed. Verify with GetDeviceItemIoAddresses or in TIA UI, "
                          + "and do not treat it as complete before checking.",
                    Meta = meta
                };
            }
            catch (Exception ex) when (ex is not McpException)
            {
                throw new McpException(
                    $"Unexpected error setting IO address of '{deviceItemPath}': {ex.Message}{McpHints.Recovery(ex)}",
                    ex, McpErrorCode.InternalError);
            }
        }

        #endregion
    }
}
