using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    // Pure logic for whether a Unified HMI connection works at runtime — zero Openness dependency,
    // testable offline (issue #50).
    //
    // ── V21 real-hardware facts (2026-09-17) ──
    //  1. HmiConnection.Partner / Station / Node are **{ get; }** in Openness; SetAttribute reports
    //     "'set_Partner' is not supported". So software-side Connections.Create always produces a
    //     **non-integrated connection**. V20 official docs also document these as read-only (cited in issue #50).
    //     V21 additionally provides a hardware-layer API (2026-10-22, issue #13 user tip, reproduced on hardware):
    //     CommunicationManagement.Connections.Create<HmiConnection>(HMI node, PLC CPU item, PLC node),
    //     owned by the HMI runtime item. For Unified this creates an **integrated connection** (Partner/Station
    //     populated, symbolic bindings compile), and it works for classic panels too. Creating a second connection
    //     for the same device pair fails. V20 does not have this API.
    //  2. Symbolic PLC addressing always fails on non-integrated connections: set_PlcTag("DB_HMI.CmdStop")
    //     throws "controller tag not found". Only absolute addressing works there.
    //  3. Newly created connections default DisabledAtStartup to **True** (do not connect at runtime), and
    //     InitialAddress defaults to
    //     "Version=16.0.0.0;CommunicationInterface=Industrial Ethernet;HostAccessPoint=S7ONLINE;HostAddress=192.168.0.2;PlcAddress=192.168.0.1;"
    //     — those two IPs are **hardcoded defaults**, not synchronized from hardware config. If the PLC IP changes,
    //     the connection still targets 192.168.0.1.
    //  4. InitialAddress setter is strict about formatting: writing back the exact readback string (with a
    //     **trailing semicolon**) is rejected with "Unsupported format for Initial Address"; removing the trailing
    //     semicolon is accepted. Bare IPs are also rejected.
    internal static class HmiConnectionSpec
    {
        // ---------------- InitialAddress ----------------

        /// <summary>Splits on semicolons into ordered key=value pairs; unrecognized segments are preserved verbatim (key=segment, value=null).</summary>
        public static List<KeyValuePair<string, string?>> ParseInitialAddress(string? initialAddress)
        {
            var list = new List<KeyValuePair<string, string?>>();
            foreach (var raw in (initialAddress ?? string.Empty).Split(';'))
            {
                var part = raw.Trim();
                if (part.Length == 0) continue;
                int eq = part.IndexOf('=');
                if (eq <= 0) { list.Add(new KeyValuePair<string, string?>(part, null)); continue; }
                list.Add(new KeyValuePair<string, string?>(part.Substring(0, eq).Trim(), part.Substring(eq + 1).Trim()));
            }
            return list;
        }

        public static string? GetValue(List<KeyValuePair<string, string?>> kvs, string key)
            => kvs.FirstOrDefault(k => string.Equals(k.Key, key, StringComparison.OrdinalIgnoreCase)).Value;

        /// <summary>
        /// Replaces only the PlcAddress / HostAddress keys, keeping all other keys (Version, access point,
        /// Rack/Slot, cycle mode...) untouched and in order. Passing null leaves that key unchanged.
        /// Result has **no trailing semicolon** (V21 rejects it; see item 4 above).
        /// Appends missing keys at the end.
        /// </summary>
        public static string ComposeInitialAddress(string? original, string? plcAddress, string? hostAddress)
        {
            var kvs = ParseInitialAddress(original);
            void Put(string key, string? value)
            {
                if (value == null) return;
                int i = kvs.FindIndex(k => string.Equals(k.Key, key, StringComparison.OrdinalIgnoreCase));
                if (i >= 0) kvs[i] = new KeyValuePair<string, string?>(kvs[i].Key, value);
                else kvs.Add(new KeyValuePair<string, string?>(key, value));
            }
            Put("PlcAddress", plcAddress);
            Put("HostAddress", hostAddress);
            return string.Join(";", kvs.Select(k => k.Value == null ? k.Key : k.Key + "=" + k.Value));
        }

        // ---------------- Pick peer IPs from hardware configuration ----------------

        public sealed class NodeInfo
        {
            public string Address = "";
            public string Subnet = "";
        }

        /// <summary>
        /// Picks the two IPs this connection should use from the PLC's and HMI's Industrial Ethernet nodes.
        /// FindNetworkNodes returns duplicates per port sub-item, so deduplicate by address first.
        /// Rule: if both share a subnet, pick the unique pair on that subnet; otherwise if each has exactly
        /// one distinct address, use it; otherwise return null with a reason rather than guessing.
        /// </summary>
        public static (string? PlcIp, string? HmiIp, string? Reason) PickPeerAddresses(
            IEnumerable<NodeInfo> plcNodes, IEnumerable<NodeInfo> hmiNodes)
        {
            var plc = Distinct(plcNodes);
            var hmi = Distinct(hmiNodes);

            foreach (var p in plc.Where(n => n.Subnet.Length > 0))
            {
                var peers = hmi.Where(h => string.Equals(h.Subnet, p.Subnet, StringComparison.OrdinalIgnoreCase)).ToList();
                if (peers.Count == 1)
                {
                    var plcOnSubnet = plc.Where(x => string.Equals(x.Subnet, p.Subnet, StringComparison.OrdinalIgnoreCase)).ToList();
                    if (plcOnSubnet.Count == 1) return (p.Address, peers[0].Address, null);
                }
            }

            string? plcIp = plc.Select(n => n.Address).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? plc[0].Address : null;
            string? hmiIp = hmi.Select(n => n.Address).Distinct(StringComparer.OrdinalIgnoreCase).Count() == 1 ? hmi[0].Address : null;
            string? reason = null;
            if (plcIp == null)
                reason = plc.Count == 0
                    ? "no Industrial Ethernet node with an IP address was found on the PLC"
                    : $"PLC has {plc.Count} distinct IPs ({string.Join(", ", plc.Select(n => n.Address))}) and no shared subnet with the HMI, so the target IP is ambiguous";
            else if (hmiIp == null)
                reason = hmi.Count == 0
                    ? "no Industrial Ethernet node with an IP address was found on the HMI"
                    : $"HMI has {hmi.Count} distinct IPs ({string.Join(", ", hmi.Select(n => n.Address))}) and no shared subnet with the PLC, so the local interface IP is ambiguous";
            return (plcIp, hmiIp, reason);
        }

        // ---------------- V21 hardware-layer connection creation ----------------

        /// <summary>
        /// Hardware-layer Create requires one Ethernet node per side attached to the **same** subnet
        /// (on real hardware, un-subnetted nodes fail immediately). Returns indices into both lists, or
        /// (-1, -1, reason). Does not modify network topology automatically.
        /// </summary>
        public static (int Plc, int Hmi, string? Reason) PickSharedSubnetPair(IList<NodeInfo> plcNodes, IList<NodeInfo> hmiNodes)
        {
            if (plcNodes.Count == 0) return (-1, -1, "the PLC has no Industrial Ethernet interface");
            if (hmiNodes.Count == 0) return (-1, -1, "the HMI has no Industrial Ethernet interface");
            for (int i = 0; i < plcNodes.Count; i++)
                for (int j = 0; j < hmiNodes.Count; j++)
                    if (plcNodes[i].Subnet.Length > 0
                        && string.Equals(plcNodes[i].Subnet, hmiNodes[j].Subnet, StringComparison.OrdinalIgnoreCase))
                        return (i, j, null);

            var plcNets = plcNodes.Select(n => n.Subnet).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var hmiNets = hmiNodes.Select(n => n.Subnet).Where(s => s.Length > 0).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            var why = plcNets.Count == 0 ? "the PLC's Ethernet interface is not on any subnet"
                    : hmiNets.Count == 0 ? "the HMI's Ethernet interface is not on any subnet"
                    : $"the PLC is on '{string.Join("', '", plcNets)}' and the HMI on '{string.Join("', '", hmiNets)}', not the same subnet";
            return (-1, -1, why + " — connect both to the same PROFINET subnet first (ConnectDeviceNodesToProfinetSubnet; for the HMI pass its interface module, e.g. secondRootPath='HMI_1/HMI_1.IE_CP_1')");
        }

        /// <summary>Human-readable error when hardware-layer Create fails. Calls out existing connections (cannot add a second for the same pair).</summary>
        public static string HardwareCreateFailed(string hmiPath, string plcName, string error, IEnumerable<string> existingConnections)
        {
            var names = (existingConnections ?? Enumerable.Empty<string>()).Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
            var s = $"Creating the HMI connection {hmiPath}<->{plcName} through the TIA V21 hardware connection API failed: {(error ?? string.Empty).Trim().TrimEnd('.')}.";
            if (names.Count > 0)
                s += $" The HMI already has connection(s) '{string.Join("', '", names)}' — Openness cannot add another connection to the same PLC while one exists: "
                   + "pass that connection's name to reuse it, or delete it in the TIA UI and call again.";
            return s;
        }

        public static string ClassicPanelOnV20(string hmiPath)
            => $"'{hmiPath}' is a classic WinCC panel (Basic/Comfort). TIA V20 Openness cannot create classic HMI connections "
             + "(the hardware connection API exists from TIA V21 on). Create the connection once in the TIA UI (Devices & networks → HMI connection) "
             + "or use TIA V21, where EnsureUnifiedHmiConnection creates it. Nothing was changed.";

        private static List<NodeInfo> Distinct(IEnumerable<NodeInfo> nodes)
            => (nodes ?? Enumerable.Empty<NodeInfo>())
                .Where(n => n != null && !string.IsNullOrWhiteSpace(n.Address))
                .GroupBy(n => n.Address.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new NodeInfo { Address = g.Key, Subnet = g.Select(x => x.Subnet ?? "").FirstOrDefault(s => s.Length > 0) ?? "" })
                .ToList();
    }
}
