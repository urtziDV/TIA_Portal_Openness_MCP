using System;
using System.Threading;

namespace TiaMcpServer.Runtime
{
    // ───────────────────────────────────────────────────────────────────────────
    //  Time-bounded, single-flight exclusive runner — zero dependencies, unit-testable
    //  (used by S7PlusSymbolReader to wrap driver calls).
    //
    //  Why this exists (2026-11-02 field report): repeated ReadPlcSymbolsS7Plus calls to a 1211C
    //  frequently hung on the second call with timeoutMs having no effect, blocking the entire engine
    //  (the outer tool gate stayed held so even GetState stopped responding) until the engine process
    //  was killed. The driver has more than one place that can wait indefinitely (unbounded Join on the
    //  receive thread during disconnect, TLS handoff between two threads). Adding timeouts piecemeal is
    //  incomplete, so the caller enforces one overall deadline:
    //  - The driver call runs on a dedicated background thread; the caller waits at most budgetMs.
    //  - At deadline, abort is called (force-close the connection to try to unblock the stuck thread),
    //    then wait graceMs, and still return TimedOut.
    //  - If the abandoned thread has not exited yet, this runner stays "busy" so subsequent callers
    //    **immediately** get Busy (no queueing, no packets sent) instead of blocking forever on a lock.
    //    The thread is a background thread, so it does not prevent process exit.
    // ───────────────────────────────────────────────────────────────────────────
    internal sealed class BoundedExclusiveRunner
    {
        internal enum Status { Completed, Faulted, TimedOut, Busy }

        private int _busy;                 // 0 = idle, 1 = occupied by a call (including an abandoned thread that has not exited)
        private long _busySinceTicksUtc;

        /// <summary>Whether a call currently holds the runner (including an abandoned thread still stuck inside).</summary>
        internal bool IsBusy => Volatile.Read(ref _busy) == 1;

        /// <summary>Exception thrown by the most recent abort callback itself (null if none).</summary>
        internal Exception? LastAbortError { get; private set; }

        /// <summary>How many seconds the runner has been busy (0 when idle).</summary>
        internal int BusySeconds
        {
            get
            {
                if (!IsBusy) return 0;
                var since = new DateTime(Interlocked.Read(ref _busySinceTicksUtc), DateTimeKind.Utc);
                return Math.Max(0, (int)(DateTime.UtcNow - since).TotalSeconds);
            }
        }

        internal Status Run<T>(Func<T> body, int budgetMs, Action? abort, int graceMs, out T? result, out Exception? error)
        {
            if (body == null) throw new ArgumentNullException(nameof(body));
            result = default;
            error = null;
            if (Interlocked.CompareExchange(ref _busy, 1, 0) != 0) return Status.Busy;
            Interlocked.Exchange(ref _busySinceTicksUtc, DateTime.UtcNow.Ticks);

            T? r = default;
            Exception? ex = null;
            var done = new ManualResetEventSlim(false);
            var worker = new Thread(() =>
            {
                try { r = body(); }
                catch (Exception e) { ex = e; }
                finally
                {
                    Volatile.Write(ref _busy, 0);   // Idle only once the thread actually exits — callers get Busy while an abandoned thread is stuck
                    done.Set();
                }
            })
            { IsBackground = true, Name = "BoundedExclusiveRunner" };
            worker.Start();

            if (!done.Wait(Math.Max(1, budgetMs)))
            {
                try { abort?.Invoke(); } catch (Exception e) { LastAbortError = e; }   // Abort failure must not prevent timely return; keep for caller inspection
                // Give the force-disconnected thread a short grace window to exit (if it does, the next caller won't get Busy).
                // Return TimedOut regardless — a read disconnected mid-flight must never count as success.
                done.Wait(Math.Max(0, graceMs));
                return Status.TimedOut;
            }
            result = r;
            error = ex;
            return ex == null ? Status.Completed : Status.Faulted;
        }
    }
}
