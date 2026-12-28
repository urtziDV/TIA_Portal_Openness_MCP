using Siemens.Engineering.HW;
using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Partial: runtime reachability for Unified HMI connections (issue #50).
    /// Real-hardware facts and criteria are documented at the top of <see cref="HmiConnectionSpec"/>.
    /// </summary>
    public partial class Portal
    {
        internal sealed class UnifiedConnectionRuntimeReport
        {
            public bool DisabledAtStartupOk;
            public bool PeerAddressOk;
            /// <summary>Peer IPs could not be determined from hardware config (unknown, not necessarily wrong).</summary>
            public bool PeerAddressUnknown;
            /// <summary>Both Ethernet interfaces are attached to the **same** subnet. Correct IPs alone do not guarantee connectivity.</summary>
            public bool PeerSubnetOk;
            public bool Integrated;
            public List<string> Notes = new List<string>();
        }

        /// <summary>
        /// Fixes and **reads back** two settings that compile cleanly yet fail completely at runtime:
        ///  1) DisabledAtStartup -> false (Openness defaults new connections to True = never connect at runtime);
        ///  2) PlcAddress / HostAddress inside InitialAddress -> real PLC / HMI IPs from hardware config
        ///     (defaults are hardcoded 192.168.0.1 / .2). All other keys remain untouched.
        ///  3) Read-only check: whether both interfaces share the **same** subnet (does not modify topology).
        /// Write failures are never swallowed: reasons go to Notes and corresponding Ok flags stay false.
        /// </summary>
        internal UnifiedConnectionRuntimeReport EnsureUnifiedConnectionRuntime(object connection, string hmiSoftwarePath, string plcSoftwarePath)
        {
            var r = new UnifiedConnectionRuntimeReport();

            // 1) DisabledAtStartup
            var before = TryGetPropertyValue(connection, "DisabledAtStartup") as bool?;
            if (before != false)
            {
                string? err = null;
                try { connection.GetType().GetProperty("DisabledAtStartup")?.SetValue(connection, false); }
                catch (Exception ex) { err = (ex.InnerException ?? ex).Message; }
                var after = TryGetPropertyValue(connection, "DisabledAtStartup") as bool?;
                r.DisabledAtStartupOk = after == false;
                r.Notes.Add(r.DisabledAtStartupOk
                    ? $"DisabledAtStartup {Show(before)}->False (connection establishes at runtime startup)"
                    : $"DisabledAtStartup could not be set to False (read back {Show(after)}{(err != null ? "; " + err : "")}) — this connection will not establish at runtime and tag values will not refresh");
            }
            else
            {
                r.DisabledAtStartupOk = true;
                r.Notes.Add("DisabledAtStartup=False");
            }

            // Integrated status (Partner/Station/Node are read-only; empty on software-layer creates, populated on V21 hardware-layer creates).
            var partnerBack = TryGetPropertyValue(connection, "Partner")?.ToString();
            r.Integrated = !string.IsNullOrWhiteSpace(partnerBack);
            r.Notes.Add(r.Integrated
                ? $"Integrated connection: Partner={partnerBack}, Station={TryGetPropertyValue(connection, "Station")} (read back; verify this is the intended PLC)"
                : "Non-integrated connection (Partner/Station/Node empty): "
                  + "HMI tags can only bind via absolute address (non-optimized DB); symbolic PLC bindings will fail. "
                  + "For symbolic bindings, use an integrated connection: on TIA V21 delete this connection, put both devices on the same subnet, and rerun this tool (on V20 create it manually in TIA Devices & networks -> Connections)");
            if (r.Integrated)
            {
                // Integrated connection addresses are managed by TIA from partner config; do not overwrite them.
                r.PeerAddressUnknown = true;
                r.Notes.Add($"Integrated connection address is managed by TIA from partner configuration; left untouched: InitialAddress={TryGetPropertyValue(connection, "InitialAddress")}");
                return r;
            }

            // 2) Peer IPs
            var plcNodes = ReadIeNodesOfSoftware(plcSoftwarePath, out var plcScanError);
            var hmiNodes = ReadIeNodesOfSoftware(hmiSoftwarePath, out var hmiScanError);
            var (plcIp, hmiIp, reason) = HmiConnectionSpec.PickPeerAddresses(plcNodes, hmiNodes);
            var original = TryGetPropertyValue(connection, "InitialAddress")?.ToString() ?? string.Empty;
            var kvs = HmiConnectionSpec.ParseInitialAddress(original);
            var curPlc = HmiConnectionSpec.GetValue(kvs, "PlcAddress");
            var curHost = HmiConnectionSpec.GetValue(kvs, "HostAddress");

            if (plcIp == null)
            {
                r.PeerAddressUnknown = true;
                r.Notes.Add($"Could not determine PLC IP from hardware config ({reason}{ScanNote(plcScanError, hmiScanError)}); InitialAddress left unchanged: PlcAddress={curPlc ?? "<none>"}. Verify manually");
                return r;
            }

            var wantHost = hmiIp;   // Leave HostAddress unchanged when HMI IP cannot be determined
            bool plcDiff = !string.Equals(curPlc, plcIp, StringComparison.OrdinalIgnoreCase);
            bool hostDiff = wantHost != null && !string.Equals(curHost, wantHost, StringComparison.OrdinalIgnoreCase);
            if (!plcDiff && !hostDiff)
            {
                r.PeerAddressOk = true;
                r.Notes.Add($"PlcAddress={curPlc}, HostAddress={curHost} match hardware configuration");
            }
            else
            {
                var composed = HmiConnectionSpec.ComposeInitialAddress(original, plcIp, wantHost);
                string? err = null;
                try { connection.GetType().GetProperty("InitialAddress")?.SetValue(connection, composed); }
                catch (Exception ex) { err = (ex.InnerException ?? ex).Message; }
                var readback = HmiConnectionSpec.ParseInitialAddress(TryGetPropertyValue(connection, "InitialAddress")?.ToString());
                var rbPlc = HmiConnectionSpec.GetValue(readback, "PlcAddress");
                var rbHost = HmiConnectionSpec.GetValue(readback, "HostAddress");
                r.PeerAddressOk = string.Equals(rbPlc, plcIp, StringComparison.OrdinalIgnoreCase)
                                  && (wantHost == null || string.Equals(rbHost, wantHost, StringComparison.OrdinalIgnoreCase));
                r.Notes.Add(r.PeerAddressOk
                    ? $"InitialAddress updated from hardware config: PlcAddress {curPlc ?? "<none>"}->{rbPlc}, HostAddress {curHost ?? "<none>"}->{rbHost} (other keys preserved)"
                    : $"InitialAddress update failed (wanted PlcAddress={plcIp} HostAddress={wantHost ?? "<unchanged>"}, read back PlcAddress={rbPlc} HostAddress={rbHost}{(err != null ? "; " + err : "")}) — runtime will target the wrong address");
            }
            if (wantHost == null)
            {
                // Do not report Success when HostAddress could not be verified (it may still be the hardcoded 192.168.0.2).
                r.PeerAddressUnknown = true;
                r.Notes.Add($"HMI IP could not be determined ({reason ?? "unknown"}{ScanNote(null, hmiScanError)}); HostAddress={curHost ?? "<none>"} was not verified");
            }

            // 3) Verify both interfaces actually share the same subnet — correct IPs alone do not mean reachable.
            var plcSubnet = SubnetOfAddress(plcNodes, plcIp);
            var hmiSubnet = wantHost == null ? string.Empty : SubnetOfAddress(hmiNodes, wantHost);
            if (plcScanError != null || hmiScanError != null)
            {
                r.Notes.Add($"Device tree scan incomplete ({plcScanError ?? hmiScanError}); peer subnets could not be verified");
            }
            else if (plcSubnet.Length == 0 || (wantHost != null && hmiSubnet.Length == 0))
            {
                r.Notes.Add($"WARNING: Devices are not networked yet: {(plcSubnet.Length == 0 ? "PLC" : "HMI")} Ethernet interface has no ConnectedSubnet. "
                          + "Even with correct IPs, runtime cannot connect — attach both devices to the same PROFINET subnet first "
                          + "(ConnectDeviceNodesToProfinetSubnet), then verify again.");
            }
            else if (wantHost != null && !string.Equals(plcSubnet, hmiSubnet, StringComparison.OrdinalIgnoreCase))
            {
                r.Notes.Add($"WARNING: Peers are on different subnets: PLC on '{plcSubnet}', HMI on '{hmiSubnet}'. Correct IPs alone will not connect.");
            }
            else if (wantHost != null)
            {
                r.PeerSubnetOk = true;
                r.Notes.Add($"Both peers share subnet '{plcSubnet}'");
            }

            // Callers now read PeerSubnetOk directly instead of overloading PeerAddressUnknown.
            return r;
        }

        private static string Show(bool? b) => b.HasValue ? b.Value.ToString() : "<unreadable>";

        /// <summary>Subnet name connected to the node with the given IP, or empty string if un-subnetted/unreadable.</summary>
        private static string SubnetOfAddress(List<HmiConnectionSpec.NodeInfo> nodes, string address)
        {
            foreach (var n in nodes)
            {
                if (n == null) continue;
                if (string.Equals((n.Address ?? string.Empty).Trim(), address, StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrWhiteSpace(n.Subnet))
                    return n.Subnet.Trim();
            }
            return string.Empty;
        }

        private static string ScanNote(string? plcError, string? hmiError)
            => plcError == null && hmiError == null ? string.Empty : $"; device tree scan incomplete: {plcError ?? hmiError}";

        /// <summary>Returns (IP, Subnet) for all Industrial Ethernet nodes on the device hosting the software.
        /// Never throws; sets <paramref name="error"/> if the scan is incomplete so callers do not mistake a partial
        /// list for a complete one.</summary>
        private List<HmiConnectionSpec.NodeInfo> ReadIeNodesOfSoftware(string softwarePath, out string? error)
        {
            error = null;
            var list = new List<HmiConnectionSpec.NodeInfo>();
            try
            {
                object? cur = GetSoftwareContainer(softwarePath)?.Parent;
                while (cur != null && cur is not Device)
                    cur = (cur as DeviceItem)?.Parent;
                if (cur is not Device device)
                {
                    error = $"no owning Device found above '{softwarePath}'";
                    return list;
                }
                foreach (var root in device.DeviceItems)
                {
                    foreach (var n in FindNetworkNodes(root))
                    {
                        if (!IsIndustrialEthernetNode(n.Node)) continue;
                        var subnet = TryGetPropertyValue(n.Node, "ConnectedSubnet");
                        list.Add(new HmiConnectionSpec.NodeInfo
                        {
                            Address = ReadNodeAddress(n.Node) ?? string.Empty,
                            Subnet = TryGetName(subnet) ?? string.Empty,
                        });
                    }
                }
            }
            catch (Exception ex)
            {
                error = $"{ex.GetType().Name}: {(ex.InnerException ?? ex).Message}";
            }
            return list;
        }
    }
}
