using System;
using System.Collections.Generic;
using System.Linq;
using TiaMcpServer.Cli;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// issue #51: global CLI flags placed before a verb silently fell through to MCP server mode;
    /// connection failure only reported the newly launched instance error.
    /// issue #50: Unified connection InitialAddress rewrite and peer IP selection
    /// (DisabledAtStartup / partner readback live on the Openness side and need real TIA).
    /// </summary>
    internal static class Issue50And51Tests
    {
        private static readonly string[] Verbs =
            { "gen", "patch", "compile", "export", "import", "describe", "prewarm", "config", "doctor", "schema", "version", "help", "--help", "-h" };

        private static bool IsVerb(string s) => Array.IndexOf(Verbs, s.ToLowerInvariant()) >= 0;

        private static string Show(string[]? a) => a == null ? "<null>" : string.Join(" ", a);

        internal static void Run(Action<bool, string> check)
        {
            // ---- #51 CLI: global flags before a verb ----
            var a = CliVerbArgs.ExtractVerbArgs(new[] { "--tia-major-version", "21", "prewarm" }, IsVerb);
            check(Show(a) == "prewarm --tia-major-version 21", "prewarm after leading --tia-major-version 21 enters CLI, got " + Show(a));

            a = CliVerbArgs.ExtractVerbArgs(new[] { "--with-ui", "gen", "x.json" }, IsVerb);
            check(Show(a) == "gen x.json --with-ui", "gen after leading --with-ui enters CLI, got " + Show(a));

            a = CliVerbArgs.ExtractVerbArgs(new[] { "--tia-portal-location", "D:\\TIA\\Portal V21", "describe", "p.ap21" }, IsVerb);
            check(Show(a) == "describe p.ap21 --tia-portal-location D:\\TIA\\Portal V21", "global flag taking a path value skips both flag and value, got " + Show(a));

            var plain = new[] { "version", "--tia-major-version", "21" };
            check(ReferenceEquals(CliVerbArgs.ExtractVerbArgs(plain, IsVerb), plain), "verb already first returns original array");

            // [reverse sentinels] MCP host args contain no verb: must stay in MCP server mode.
            check(CliVerbArgs.ExtractVerbArgs(new[] { "--tia-major-version", "21", "--profile", "full" }, IsVerb) == null,
                "[reverse sentinel] only global flags without a verb -> null (MCP server mode)");
            check(CliVerbArgs.ExtractVerbArgs(new string[0], IsVerb) == null, "[reverse sentinel] no args -> null");
            check(CliVerbArgs.ExtractVerbArgs(new[] { "--tia-major-version", "21", "foo", "version" }, IsVerb) == null,
                "[reverse sentinel] unknown token before verb is not a CLI call -> null");

            // Positional skips flag values so `gen --tia-major-version 21 x.json` does not treat 21 as spec path.
            check(CliVerbArgs.Positional(new[] { "gen", "--tia-major-version", "21", "x.json" }) == "x.json", "Positional skips --tia-major-version value");
            check(CliVerbArgs.Positional(new[] { "compile", "--plc", "PLC_1", "p.ap21" }) == "p.ap21", "Positional skips --plc value");
            check(CliVerbArgs.Positional(new[] { "gen", "x.json", "--dry-run" }) == "x.json", "Positional works normally");
            check(CliVerbArgs.Positional(new[] { "gen", "--dry-run" }) == null, "[sentinel] missing positional arg -> null");

            // ---- #51 connection failure message: preserve attach attempt details ----
            TiaMcpServer.I18n.Loc.SetFromCli("en");
            try
            {
                var notes = new List<string>
                {
                    ConnectFailureText.AttachTimedOut(1234, 30000),
                    ConnectFailureText.AttachFailed(5678, new InvalidOperationException("Security error.\r\nsecond line")),
                };
                var msg = ConnectFailureText.AttachThenLaunchFailed(notes, "WithoutUserInterface", "NonRecoverableException: Connection to TiaPortal failed.");
                check(msg.Contains("PID=1234") && msg.Contains("30s"), "timed-out process names PID and wait duration");
                check(msg.Contains("PID=5678") && msg.Contains("InvalidOperationException: Security error."), "attach exception includes type and first line");
                check(!msg.Contains("second line"), "attach exception keeps only the first line");
                check(msg.Contains("Connection to TiaPortal failed."), "launch failure reason is preserved");
                check(msg.Contains("2 running TIA Portal process(es)"), "reports count of running TIA Portal processes");
                check(ConnectFailureText.AttachFailed(1, new Exception("")).Contains("(no message)"), "[sentinel] empty exception message shows placeholder");
            }
            finally { TiaMcpServer.I18n.Loc.ResetForTests(); }

            // ---- #50 InitialAddress: rewrite IPs on default string (with trailing semicolon) ----
            const string def = "Version=16.0.0.0;CommunicationInterface=Industrial Ethernet;HostAccessPoint=S7ONLINE;HostAddress=192.168.0.2;PlcAddress=192.168.0.1;";
            var composed = HmiConnectionSpec.ComposeInitialAddress(def, "10.0.0.10", "10.0.0.20");
            check(composed == "Version=16.0.0.0;CommunicationInterface=Industrial Ethernet;HostAccessPoint=S7ONLINE;HostAddress=10.0.0.20;PlcAddress=10.0.0.10",
                "replaces only the two IPs, preserves key order, strips trailing semicolon, got " + composed);
            check(!composed.EndsWith(";"), "result must not end with trailing semicolon (V21 rejects it as Unsupported format)");
            check(HmiConnectionSpec.ComposeInitialAddress(def, "10.0.0.10", null).Contains("HostAddress=192.168.0.2"), "null key leaves value unchanged");
            var kvs = HmiConnectionSpec.ParseInitialAddress(def);
            check(HmiConnectionSpec.GetValue(kvs, "plcaddress") == "192.168.0.1", "key lookup is case-insensitive");

            // ---- #50 peer IP selection ----
            var plcNodes = new[] { new HmiConnectionSpec.NodeInfo { Address = "10.0.0.10", Subnet = "PN/IE_1" }, new HmiConnectionSpec.NodeInfo { Address = "10.0.0.10", Subnet = "" } };
            var hmiNodes = new[] { new HmiConnectionSpec.NodeInfo { Address = "10.0.0.20", Subnet = "PN/IE_1" } };
            var pick = HmiConnectionSpec.PickPeerAddresses(plcNodes, hmiNodes);
            check(pick.PlcIp == "10.0.0.10" && pick.HmiIp == "10.0.0.20" && pick.Reason == null, "single shared subnet pair picked deterministically");

            var twoPlc = new[] { new HmiConnectionSpec.NodeInfo { Address = "10.0.0.10" }, new HmiConnectionSpec.NodeInfo { Address = "10.0.1.10" } };
            pick = HmiConnectionSpec.PickPeerAddresses(twoPlc, hmiNodes);
            check(pick.PlcIp == null && pick.Reason != null, "[sentinel] two PLC IPs with no shared subnet refuses to guess");
            pick = HmiConnectionSpec.PickPeerAddresses(Enumerable.Empty<HmiConnectionSpec.NodeInfo>(), hmiNodes);
            check(pick.PlcIp == null && pick.Reason != null, "[sentinel] no PLC nodes returns null with reason");

            // ---- #13 V21 hardware connection: both nodes must share a subnet ----
            NodeInfoList N(params (string a, string s)[] xs) => new NodeInfoList(xs.Select(x => new HmiConnectionSpec.NodeInfo { Address = x.a, Subnet = x.s }));
            var pair = HmiConnectionSpec.PickSharedSubnetPair(N(("10.0.1.1", "PN_B"), ("10.0.0.1", "PN_A")), N(("10.0.0.3", "PN_A")));
            check(pair.Plc == 1 && pair.Hmi == 0 && pair.Reason == null, "shared subnet selects second PLC port, got " + pair);
            pair = HmiConnectionSpec.PickSharedSubnetPair(N(("10.0.0.1", "PN_A")), N(("10.0.0.3", "")));
            check(pair.Plc < 0 && (pair.Reason ?? "").Contains("HMI") && (pair.Reason ?? "").Contains("ConnectDeviceNodesToProfinetSubnet"),
                "[sentinel] un-networked HMI refused with next step, got " + pair.Reason);
            pair = HmiConnectionSpec.PickSharedSubnetPair(N(("10.0.0.1", "")), N(("10.0.0.3", "PN_A")));
            check(pair.Plc < 0 && (pair.Reason ?? "").Contains("PLC"), "[sentinel] un-networked PLC refused, got " + pair.Reason);
            pair = HmiConnectionSpec.PickSharedSubnetPair(N(("10.0.0.1", "PN_A")), N(("10.0.0.3", "PN_B")));
            check(pair.Plc < 0 && (pair.Reason ?? "").Contains("PN_A") && (pair.Reason ?? "").Contains("PN_B"),
                "[sentinel] different subnets refused listing both subnet names, got " + pair.Reason);
            pair = HmiConnectionSpec.PickSharedSubnetPair(N(("10.0.0.1", "")), N(("10.0.0.3", "")));
            check(pair.Plc < 0 && pair.Reason != null, "[sentinel] empty subnet names do not count as shared subnet, got " + pair);
            pair = HmiConnectionSpec.PickSharedSubnetPair(N(), N(("10.0.0.3", "PN_A")));
            check(pair.Plc < 0 && pair.Reason != null, "[sentinel] PLC with no Ethernet port refused");

            var hwMsg = HmiConnectionSpec.HardwareCreateFailed("HMI_RT_1", "PLC_1", "Error when calling method 'Create'", new[] { "HMI_Connection_1" });
            check(hwMsg.Contains("HMI_Connection_1") && hwMsg.Contains("reuse"), "existing HMI connection is called out as blocking a second one, got " + hwMsg);
            hwMsg = HmiConnectionSpec.HardwareCreateFailed("HMI_RT_1", "PLC_1", "x", new[] { "", " " });
            check(!hwMsg.Contains("already has"), "no mention of existing connection when none exist");
            check(HmiConnectionSpec.ClassicPanelOnV20("HMI_RT_2").Contains("V21") && !HmiConnectionSpec.ClassicPanelOnV20("HMI_RT_2").Contains("cannot create classic HMI connections (the classic"),
                "V20 classic panel error points to V21 instead of claiming Openness cannot create classic connections");
        }

        private sealed class NodeInfoList : List<HmiConnectionSpec.NodeInfo>
        {
            public NodeInfoList(IEnumerable<HmiConnectionSpec.NodeInfo> xs) : base(xs) { }
        }
    }
}
