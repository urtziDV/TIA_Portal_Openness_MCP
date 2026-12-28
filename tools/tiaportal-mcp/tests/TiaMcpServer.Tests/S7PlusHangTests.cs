using System;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using System.Threading;
using TiaMcpServer.Runtime;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// 2026-11-02: consecutive ReadPlcSymbolsS7Plus calls against 1211C hung on the second call,
    /// timeoutMs had no effect, and the whole engine blocked.
    /// Fix: wrap driver calls in BoundedExclusiveRunner (total budget + forced abort + immediate Busy
    /// for subsequent callers while stuck). Uses fault-injecting fake bodies here; the driver half
    /// is verified on real CPUs (S7-1200 and PLCSIM Advanced).
    /// </summary>
    internal static class S7PlusHangTests
    {
        internal static void Run(Action<bool, string> check)
        {
            // 1 Reverse sentinel: normal call returns result untouched without calling abort.
            {
                var r = new BoundedExclusiveRunner();
                int aborts = 0;
                var st = r.Run(() => 42, 2000, () => aborts++, 500, out var v, out var e);
                check(st == BoundedExclusiveRunner.Status.Completed && v == 42 && e == null && aborts == 0 && !r.IsBusy,
                    "normal call: Completed, result preserved, abort not called, idle afterwards");
            }

            // 2 Hung call that never returns even after abort: returns TimedOut near budget+grace, abort called once.
            {
                var r = new BoundedExclusiveRunner();
                var never = new ManualResetEventSlim(false);
                int aborts = 0;
                var sw = Stopwatch.StartNew();
                var st = r.Run(() => { never.Wait(); return 1; }, 300, () => Interlocked.Increment(ref aborts), 200, out _, out _);
                long ms = sw.ElapsedMilliseconds;
                check(st == BoundedExclusiveRunner.Status.TimedOut && aborts == 1 && ms >= 280 && ms < 3000,
                    $"hung call: returned TimedOut in {ms} ms, abort called once (previously blocked forever)");

                // 3 Abandoned thread still stuck: next caller immediately gets Busy without running body.
                int ran = 0;
                sw.Restart();
                var st2 = r.Run(() => { ran++; return 2; }, 5000, null, 0, out _, out _);
                check(st2 == BoundedExclusiveRunner.Status.Busy && ran == 0 && sw.ElapsedMilliseconds < 200 && r.IsBusy,
                    "previous call still stuck: next caller immediately returns Busy without executing body");

                // 4 Once stuck thread exits, runner becomes idle and next call runs normally.
                never.Set();
                var deadline = DateTime.UtcNow.AddSeconds(3);
                while (r.IsBusy && DateTime.UtcNow < deadline) Thread.Sleep(10);
                var st3 = r.Run(() => 3, 2000, null, 0, out var v3, out _);
                check(!r.IsBusy && st3 == BoundedExclusiveRunner.Status.Completed && v3 == 3,
                    "after stuck thread exits, runner recovers and next call completes");
            }

            // 5 Abort unblocks stuck thread (simulating socket close): still reports TimedOut, idle immediately.
            {
                var r = new BoundedExclusiveRunner();
                var gate = new ManualResetEventSlim(false);
                var st = r.Run(() => { gate.Wait(); return 5; }, 200, () => gate.Set(), 2000, out var v, out _);
                check(st == BoundedExclusiveRunner.Status.TimedOut && v == 0 && !r.IsBusy,
                    "abort unblocks thread: still reports TimedOut, result withheld, immediately idle");
            }

            // 6 Body throws: Faulted with original exception, not left busy.
            {
                var r = new BoundedExclusiveRunner();
                var st = r.Run<int>(() => throw new InvalidOperationException("boom"), 2000, null, 0, out _, out var e);
                check(st == BoundedExclusiveRunner.Status.Faulted && e is InvalidOperationException && !r.IsBusy,
                    "body throws: Faulted with original exception, not left busy");
            }

            // 7 Reverse sentinel: slow call finishing within budget is not flagged as timed out.
            {
                var r = new BoundedExclusiveRunner();
                var st = r.Run(() => { Thread.Sleep(150); return 7; }, 1500, () => { }, 0, out var v, out _);
                check(st == BoundedExclusiveRunner.Status.Completed && v == 7,
                    "slow call within budget: Completed (not falsely timed out)");
            }

            // 8 Total budget formula: default 5000 -> 45 s; cap 300 s; longer than per-request timeout.
            check(S7PlusSymbolReaderBudget(5000) == 45000, "total budget: timeoutMs=5000 -> 45 s");
            check(S7PlusSymbolReaderBudget(int.MaxValue) == 300000, "total budget capped at 300 s");
            check(S7PlusSymbolReaderBudget(0) > S7PlusSymbolSelect.ClampTimeout(0), "total budget exceeds single-request timeout");

            RunSource(check);
        }

        // S7PlusSymbolReader depends on the driver and is not compiled here; formula checked against source in RunSource.
        private static int S7PlusSymbolReaderBudget(int timeoutMs) => Math.Min(300000, S7PlusSymbolSelect.ClampTimeout(timeoutMs) * 6 + 15000);

        private static void RunSource(Action<bool, string> check)
        {
            string root = FindToolsRoot();
            string reader = File.ReadAllText(Path.Combine(root, "src", "TiaMcpServer", "Runtime", "S7PlusSymbolReader.cs"));
            string client = File.ReadAllText(Path.Combine(root, "vendor", "S7CommPlusDriver", "src", "S7CommPlusDriver", "Net", "S7Client.cs"));
            string conn = File.ReadAllText(Path.Combine(root, "vendor", "S7CommPlusDriver", "src", "S7CommPlusDriver", "S7CommPlusConnection.cs"));

            check(!Regex.IsMatch(reader, @"\block\s*\(\s*Gate\s*\)"), "S7PlusSymbolReader no longer uses lock(Gate)");
            check(reader.Contains("Runner.Run(") && reader.Contains("holder.Abort"), "S7PlusSymbolReader calls driver via BoundedExclusiveRunner and calls Abort on timeout");
            check(reader.Contains("ClampTimeout(timeoutMs) * 6 + 15000") && reader.Contains("Math.Min(300000"), "total budget formula matches source");
            check(reader.Contains("holder.Set(conn)"), "connection is registered with holder immediately so Abort can find it");
            var reread = Regex.Match(reader, @"retrying one by one[\s\S]*?foreach \(var t in tags\)\s*\{(?<b>[\s\S]*?)conn\.ReadTags\(new\[\]");
            check(reread.Success && reread.Groups["b"].Value.Contains("holder.Aborted"), "one-by-one retry loop stops after timeout abort");
            check(Regex.IsMatch(reader, @"if \(holder\.Aborted\)[^\n]*\n\s*else try \{ conn\?\.Disconnect\(\)"), "no Disconnect packet sent after forced abort");

            var join = Regex.Match(client, @"public int Disconnect\(\)\s*\{(?<b>[\s\S]*?)\n\t\t\}");
            check(join.Success && Regex.IsMatch(join.Groups["b"].Value, @"m_runThread\?\.Join\(\s*\d+\s*\)") && !join.Groups["b"].Value.Contains("Join();"),
                "driver S7Client.Disconnect joins receive thread with a timeout");
            check(Regex.IsMatch(client, @"volatile\s+bool\s+m_runThread_DoStop"), "receive loop stop flag is volatile");
            check(Regex.IsMatch(client, @"public void Abort\(\)") && Regex.IsMatch(conn, @"public void Abort\(\)\s*\{\s*m_client\?\.Abort\(\);"),
                "driver exposes forced Abort (connection layer delegates to S7Client)");

            // Must-fail sentinels: patterns must match the old buggy code.
            string oldReader = "lock (Gate)\n{\n conn.Connect(";
            check(Regex.IsMatch(oldReader, @"\block\s*\(\s*Gate\s*\)"), "sentinel: old lock(Gate) pattern is detected");
            string oldClient = "public int Disconnect()\n\t\t{\n\t\t\tm_runThread_DoStop = true;\n\t\t\tm_runThread?.Join();\n\t\t}";
            var m = Regex.Match(oldClient, @"public int Disconnect\(\)\s*\{(?<b>[\s\S]*?)\n\t\t\}");
            check(m.Success && !Regex.IsMatch(m.Groups["b"].Value, @"m_runThread\?\.Join\(\s*\d+\s*\)"), "sentinel: old unbounded Join is detected");
            var oldLoop = Regex.Match("retrying one by one\");\n res = 0;\n foreach (var t in tags)\n {\n try\n {\n int one = conn.ReadTags(new[] { t });", @"retrying one by one[\s\S]*?foreach \(var t in tags\)\s*\{(?<b>[\s\S]*?)conn\.ReadTags\(new\[\]");
            check(oldLoop.Success && !oldLoop.Groups["b"].Value.Contains("holder.Aborted"), "sentinel: old retry loop ignoring Aborted is detected");
        }

        private static string FindToolsRoot()
        {
            var d = new DirectoryInfo(AppContext.BaseDirectory);
            while (d != null && !Directory.Exists(Path.Combine(d.FullName, "vendor", "S7CommPlusDriver"))) d = d.Parent;
            if (d == null) throw new DirectoryNotFoundException("tiaportal-mcp root (with vendor/S7CommPlusDriver) not found above " + AppContext.BaseDirectory);
            return d.FullName;
        }
    }
}
