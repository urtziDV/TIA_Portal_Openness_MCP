using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using S7CommPlusDriver;
using S7CommPlusDriver.ClientApi;

namespace TiaMcpServer.Runtime
{
    // S7CommPlus (TIA's native protocol + TLS) read-only symbolic access: can read optimized blocks
    // without enabling PUT/GET or disabling optimized block access on the CPU.
    // The driver is vendor\S7CommPlusDriver (LGPL, separate DLL).
    //
    // Read-only is a hard constraint: only Connect / Browse / ReadTags / Disconnect may be called here.
    // Offline test S7PlusSymbolReadTests scans this source file and fails if any driver write API appears —
    // add write functionality in a separate tool instead of modifying this file.
    //
    // The driver calls Console.WriteLine for diagnostics, while the engine's MCP protocol uses stdout:
    // calling it directly would corrupt the protocol stream. So each call temporarily swaps Console.Out
    // to an in-memory buffer and restores it afterwards; the buffer goes to logs and the returned driverLog.
    // (The MCP SDK's stdio transport writes to the raw Console.OpenStandardOutput() stream, bypassing
    // Console.Out, so swapping it does not affect the protocol.)
    //
    // Overall deadline (2026-11-02): the whole call runs inside BoundedExclusiveRunner with a budget of
    // OverallBudgetMs(timeoutMs); at deadline the connection is force-closed and failure is returned so a
    // thread stuck in the driver no longer holds the tool gate. Previously a static lock wrapped the entire
    // call: if one call hung forever, the lock was never released and subsequent calls deadlocked.
    internal static class S7PlusSymbolReader
    {
        private static readonly BoundedExclusiveRunner Runner = new BoundedExclusiveRunner();

        // Write diagnostic lines to stderr (stdio MCP uses stdout only); write failures do not affect reading.
        private static class Log
        {
            internal static void Info(string msg) { try { Console.Error.WriteLine("[S7CommPlus] " + msg); } catch { } }
        }

        /// <summary>Overall deadline for the full call (connect + TLS + browse + chunked read + disconnect): per-request timeoutMs * 6 + 15 s, capped at 300 s.</summary>
        internal static int OverallBudgetMs(int timeoutMs) => Math.Min(300000, S7PlusSymbolSelect.ClampTimeout(timeoutMs) * 6 + 15000);

        private sealed class ConnHolder
        {
            private volatile S7CommPlusConnection? _conn;
            private volatile bool _aborted;
            /// <summary>Timed out and force-closed the connection: each subsequent request would wait the full timeout, so the abandoned thread stops when it sees this.</summary>
            public bool Aborted => _aborted;
            public void Set(S7CommPlusConnection? c) => _conn = c;
            public void Abort() { _aborted = true; try { _conn?.Abort(); } catch (Exception ex) { Log.Info("S7CommPlus force-close threw " + ex.GetType().Name + ": " + ex.Message); } }
        }

        internal sealed class Item
        {
            public string Name = "";
            public string Type = "";
            public object? Value;
            public short Quality;
            public ulong ReadError;
            public bool Unsupported;
            public string? ErrorText;
            public bool Ok => !Unsupported && ErrorText == null && ReadError == 0 && (Quality & 0xC0) == 0xC0;
        }

        internal sealed class Result
        {
            public bool Connected;
            public string? Error;
            public string DeviceIdentity = "";
            public bool? IdentityConfirmed;
            public int BrowsedCount;
            public long ConnectMs, BrowseMs, ReadMs, ElapsedMs;
            public S7PlusSymbolSelect.Selection? Selection;
            public List<Item> Items = new List<Item>();
            public List<string> DriverLog = new List<string>();
        }

        internal static Result Read(string ip, IList<string> names, string prefix, int maxItems,
                                    string password, string expectIdentityContains, int timeoutMs)
        {
            var total = System.Diagnostics.Stopwatch.StartNew();
            var holder = new ConnHolder();
            int budget = OverallBudgetMs(timeoutMs);
            var st = Runner.Run(() => ReadCore(ip, names, prefix, maxItems, password, expectIdentityContains, timeoutMs, holder),
                                budget, holder.Abort, 3000, out var done, out var thrown);
            switch (st)
            {
                case BoundedExclusiveRunner.Status.Completed:
                    return done!;
                case BoundedExclusiveRunner.Status.Busy:
                    return new Result
                    {
                        ElapsedMs = total.ElapsedMilliseconds,
                        Error = $"A previous S7CommPlus call is still stuck inside the driver ({Runner.BusySeconds}s). This call was NOT sent to {ip}. "
                              + "Retry in a minute; if it stays busy, restart the engine to clear it. Nothing was written to any CPU."
                    };
                case BoundedExclusiveRunner.Status.TimedOut:
                    Log.Info($"S7CommPlus [{ip}]: call abandoned after {budget} ms (stuck inside the driver); connection force-closed");
                    return new Result
                    {
                        ElapsedMs = total.ElapsedMilliseconds,
                        Error = $"S7CommPlus call to {ip} did not finish within {budget / 1000}s and was abandoned (stuck inside the driver; timeoutMs applies per request). "
                              + $"The connection was force-closed; nothing was written to the CPU. The request that was in flight may keep the reader busy for up to about {S7PlusSymbolSelect.ClampTimeout(timeoutMs) / 1000}s more, and the CPU may keep the old session briefly - retry after that."
                    };
                default:
                    return new Result { ElapsedMs = total.ElapsedMilliseconds, Error = "S7CommPlus read threw " + thrown?.GetType().Name + ": " + thrown?.Message };
            }
        }

        private static Result ReadCore(string ip, IList<string> names, string prefix, int maxItems,
                                       string password, string expectIdentityContains, int timeoutMs, ConnHolder holder)
        {
            var r = new Result();
            var total = System.Diagnostics.Stopwatch.StartNew();
            {
                var originalOut = Console.Out;
                var captured = new StringWriter();
                Console.SetOut(TextWriter.Synchronized(captured));
                S7CommPlusConnection? conn = null;
                try
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    conn = new S7CommPlusConnection();
                    holder.Set(conn);
                    int res = conn.Connect(ip, password ?? "", "", S7PlusSymbolSelect.ClampTimeout(timeoutMs));
                    r.ConnectMs = sw.ElapsedMilliseconds;
                    if (res != 0)
                    {
                        conn = null; // Driver already disconnected in its failure branch
                        r.Error = $"S7CommPlus connect/TLS handshake to {ip} failed (res={res}). Check the IP is reachable on port 102, the CPU is S7-1200/1500 with TLS-capable firmware, and supply the CPU access password if protection is set.";
                        return r;
                    }
                    r.Connected = true;
                    r.DeviceIdentity = conn.DeviceIdentity ?? "";

                    if (!string.IsNullOrWhiteSpace(expectIdentityContains))
                    {
                        r.IdentityConfirmed = r.DeviceIdentity.IndexOf(expectIdentityContains, StringComparison.OrdinalIgnoreCase) >= 0;
                        if (r.IdentityConfirmed != true)
                        {
                            r.Error = $"Identity guard tripped: CPU at {ip} reports '{r.DeviceIdentity}', which does not contain '{expectIdentityContains}'. Nothing was read.";
                            return r;
                        }
                    }

                    sw.Restart();
                    res = conn.Browse(out List<VarInfo> vars);
                    r.BrowseMs = sw.ElapsedMilliseconds;
                    if (res != 0 || vars == null)
                    {
                        r.Error = $"S7CommPlus symbol browse failed (res={res}).";
                        return r;
                    }
                    r.BrowsedCount = vars.Count;

                    var byName = new Dictionary<string, VarInfo>(StringComparer.Ordinal);
                    var order = new List<string>(vars.Count);
                    foreach (var v in vars)
                        if (v?.Name != null && !byName.ContainsKey(v.Name)) { byName[v.Name] = v; order.Add(v.Name); }

                    r.Selection = S7PlusSymbolSelect.Select(order, names, prefix, maxItems);
                    if (r.Selection.Selected.Count == 0) return r;

                    // TagFactory returns null for data types the driver does not recognize (and prints "Unknown softdatatype"); skip reading those and report them separately.
                    var tags = new List<PlcTag>();
                    foreach (var n in r.Selection.Selected)
                    {
                        var tag = PlcTags.TagFactory(n, new ItemAddress(byName[n].AccessSequence), byName[n].Softdatatype);
                        // The driver's WSTRING tag defaults to max length 254, so its setter throws if the CPU returns a longer string
                        // (WSTRING supports up to 16382). That limit is only for writes (never done here), so raise it to max for reads.
                        if (tag is PlcTagWString) tag = new PlcTagWString(n, new ItemAddress(byName[n].AccessSequence), byName[n].Softdatatype, ushort.MaxValue);
                        if (tag != null) tags.Add(tag);
                        else r.Items.Add(new Item { Name = n, Type = "Unsupported(softdatatype " + byName[n].Softdatatype + ")", ReadError = ulong.MaxValue, Unsupported = true });
                    }
                    if (tags.Count == 0) return r;
                    sw.Restart();
                    var failed = new Dictionary<PlcTag, string>();
                    try { res = conn.ReadTags(tags); }
                    catch (Exception ex)
                    {
                        // Decoding one item threw (the driver runs ProcessReadResult per item, so one throw drops the whole batch): retry one by one so only the bad item fails.
                        captured.WriteLine("ReadTags threw " + ex.GetType().Name + ": " + ex.Message + " — retrying one by one");
                        res = 0;
                        foreach (var t in tags)
                        {
                            if (holder.Aborted) { failed[t] = "not read: the call was abandoned (timeout)"; continue; }
                            try
                            {
                                int one = conn.ReadTags(new[] { t });
                                if (one != 0) failed[t] = $"S7CommPlus read failed (res={one})";
                            }
                            catch (Exception e1) { failed[t] = "value could not be decoded: " + e1.GetType().Name + ": " + e1.Message; }
                        }
                    }
                    r.ReadMs = sw.ElapsedMilliseconds;
                    foreach (var t in tags)
                    {
                        r.Items.Add(new Item
                        {
                            Name = t.Name,
                            Type = S7PlusSymbolSelect.TypeNameOf(t.GetType()),
                            Value = ValueOf(t),
                            Quality = t.Quality,
                            ReadError = t.LastReadError,
                            ErrorText = failed.TryGetValue(t, out var why) ? why : null
                        });
                    }
                    if (res != 0) r.Error = $"S7CommPlus read failed (res={res}); no value in this response is current.";
                    return r;
                }
                catch (Exception ex)
                {
                    r.Error = "S7CommPlus read threw " + ex.GetType().Name + ": " + ex.Message;
                    return r;
                }
                finally
                {
                    // Sending a Disconnect packet on an already force-closed connection would just wait another full timeout.
                    if (holder.Aborted) captured.WriteLine("connection was force-closed after the timeout; Disconnect skipped");
                    else try { conn?.Disconnect(); } catch (Exception ex) { captured.WriteLine("Disconnect threw " + ex.GetType().Name + ": " + ex.Message); }
                    Console.SetOut(originalOut);
                    r.ElapsedMs = total.ElapsedMilliseconds;
                    foreach (var line in captured.ToString().Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                        r.DriverLog.Add(line);
                    if (r.DriverLog.Count > 0) Log.Info("S7CommPlus driver [" + ip + "]: " + string.Join(" | ", r.DriverLog));
                }
            }
        }

        /// <summary>
        /// Tag value. Most driver tag classes expose a Value property; those without one (PlcTagS5Time)
        /// or with an incomplete Value (PlcTagDTL stores nanoseconds separately) are handled explicitly
        /// so they don't return null with Good quality or lose milliseconds (2026-10-12 review).
        /// Covered by offline gate in S7PlusSymbolReadTests.
        /// </summary>
        private static object? ValueOf(PlcTag t) => t switch
        {
            PlcTagS5Time s => S7PlusSymbolSelect.S5TimeOf(s.TimeBase, s.TimeValue),
            PlcTagDTL d => S7PlusSymbolSelect.DtlText(d.Value, d.ValueNanosecond),
            _ => t.GetType().GetProperty("Value")?.GetValue(t),
        };
    }
}
