using Siemens.Engineering;
using Siemens.Engineering.HW;
#if !TIA_V19 && !TIA_V20
using Siemens.Engineering.HW.CommunicationConnections;
using Siemens.Engineering.HW.Features;
#endif
using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Partial: creates PLC-to-HMI connections on the V21 hardware layer (also works for classic panels;
    /// creates an integrated connection for Unified panels).
    /// Real-hardware facts are documented in item 1 at the top of <see cref="HmiConnectionSpec"/>.
    /// </summary>
    public partial class Portal
    {
        internal sealed class HwConnectionAttempt
        {
            public bool Created = false;
            public object? Connection = null;
            /// <summary>Reason creation failed; also populated if creation succeeded but renaming failed.</summary>
            public string? Error = null;
            public string Readback = string.Empty;
        }

#if !TIA_V19 && !TIA_V20
        /// <summary>
        /// owner = runtime DeviceItem hosting the HMI software (on real hardware: device root, IE_CP, interface,
        /// and port all expose CommunicationManagement, but only the runtime item succeeds in Create);
        /// partnerTarget = CPU DeviceItem hosting the PLC software; both Nodes = Ethernet nodes on the same subnet.
        /// Does not throw: failure reason is placed in Error.
        /// </summary>
        internal HwConnectionAttempt TryCreateHardwareHmiConnection(string hmiSoftwarePath, string plcName, string connectionName)
        {
            var a = new HwConnectionAttempt();
            try
            {
                var hmiItem = GetSoftwareContainer(hmiSoftwarePath)?.Parent as DeviceItem;
                var plcItem = GetSoftwareContainer(plcName)?.Parent as DeviceItem;
                if (hmiItem == null) { a.Error = $"no device item owns HMI software '{hmiSoftwarePath}'"; return a; }
                if (plcItem == null) { a.Error = $"PLC software '{plcName}' not found"; return a; }
                var cm = hmiItem.GetService<CommunicationManagement>();
                if (cm == null) { a.Error = $"'{hmiItem.Name}' exposes no CommunicationManagement service"; return a; }

                var plcNodes = IeNodesOfDevice(plcItem);
                var hmiNodes = IeNodesOfDevice(hmiItem);
                var (pi, hi, reason) = HmiConnectionSpec.PickSharedSubnetPair(
                    plcNodes.Select(n => n.Info).ToList(), hmiNodes.Select(n => n.Info).ToList());
                if (reason != null) { a.Error = reason; return a; }

                var c = cm.Connections.Create<HmiConnection>(hmiNodes[hi].Node, plcItem, plcNodes[pi].Node);
                a.Created = true;
                a.Connection = c;
                try { c.LocalConnectionName = connectionName; }
                catch (Exception ex) { a.Error = $"created, but renaming it to '{connectionName}' failed: {(ex.InnerException ?? ex).Message}"; }
                a.Readback = DescribeHardwareHmiConnection(c);
            }
            catch (Exception ex)
            {
                a.Error = (ex.InnerException ?? ex).Message;
            }
            return a;
        }

        /// <summary>Finds a hardware-layer connection on the HMI runtime item by LocalConnectionName (classic panels use this path; also finds connections created in the TIA Portal UI).</summary>
        internal HmiConnection? FindHardwareHmiConnection(string hmiSoftwarePath, string connectionName, out List<string> allNames)
        {
            allNames = new List<string>();
            var cm = (GetSoftwareContainer(hmiSoftwarePath)?.Parent as DeviceItem)?.GetService<CommunicationManagement>();
            if (cm == null) return null;
            HmiConnection? hit = null;
            foreach (Connection c in cm.Connections)
            {
                if (c is not HmiConnection h) continue;
                allNames.Add(h.LocalConnectionName);
                if (hit == null && string.Equals(h.LocalConnectionName, connectionName, StringComparison.Ordinal)) hit = h;
            }
            return hit;
        }

        private static string DescribeHardwareHmiConnection(HmiConnection c)
        {
            object? valid = null;
            try { valid = c.GetAttribute("IsValid"); } catch { }
            return $"LocalConnectionName={c.LocalConnectionName}; IsValid={valid ?? "<unreadable>"}; LocalAddress={c.LocalAddress}; PartnerAddress={c.PartnerAddress}";
        }

        /// <summary>All Industrial Ethernet nodes on the device (deduplicated by IP: FindNetworkNodes may return multiple entries per interface due to port sub-items).</summary>
        private static List<(Node Node, HmiConnectionSpec.NodeInfo Info)> IeNodesOfDevice(DeviceItem anyItem)
        {
            object? cur = anyItem;
            while (cur != null && cur is not Device) cur = (cur as DeviceItem)?.Parent;
            var list = new List<(Node, HmiConnectionSpec.NodeInfo)>();
            if (cur is not Device device) return list;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var root in device.DeviceItems)
                foreach (var n in FindNetworkNodes(root))
                {
                    if (!IsIndustrialEthernetNode(n.Node) || n.Node is not Node node) continue;
                    var address = ReadNodeAddress(node) ?? string.Empty;
                    if (!seen.Add(address)) continue;
                    list.Add((node, new HmiConnectionSpec.NodeInfo
                    {
                        Address = address,
                        Subnet = TryGetName(TryGetPropertyValue(node, "ConnectedSubnet")) ?? string.Empty,
                    }));
                }
            return list;
        }

        /// <summary>Classic panels (HmiTarget): hardware layer only; reports the actual failure without falling back (classic panels have no software-layer Create).</summary>
        private ModelContextProtocol.ResponseObjectDescribe EnsureClassicHmiConnection(string hmiSoftwarePath, string connectionName, string plcName)
        {
            var conn = FindHardwareHmiConnection(hmiSoftwarePath, connectionName, out var names);
            var state = "exists";
            if (conn == null)
            {
                var hw = TryCreateHardwareHmiConnection(hmiSoftwarePath, plcName, connectionName);
                if (!hw.Created)
                    throw new InvalidOperationException(HmiConnectionSpec.HardwareCreateFailed(hmiSoftwarePath, plcName, hw.Error ?? "unknown", names) + " Nothing was changed.");
                if (hw.Error != null)
                    throw new InvalidOperationException($"Classic HMI connection to '{plcName}' {hw.Error}. Readback: {hw.Readback}");
                conn = (HmiConnection)hw.Connection!;
                state = "created";
            }

            return new ModelContextProtocol.ResponseObjectDescribe
            {
                ObjectKind = "HmiConnection",
                ObjectPath = $"{hmiSoftwarePath}:{connectionName}",
                TypeName = conn.GetType().FullName,
                Members = DescribeMembers(conn, 220),
                Message = $"Classic HMI connection '{connectionName}' {state} (TIA V21 hardware connection API). Readback: {DescribeHardwareHmiConnection(conn)}. "
                    + "On classic panels import HMI tags with absolute addressing on this connection (AddressAccessMode=Absolute + LogicalAddress, "
                    + "non-optimized DB); Openness refuses symbolic ControllerTag links in classic tag imports. The start screen still has to be set once in the TIA UI."
            };
        }
#endif
    }
}
