using System;
using System.Collections.Generic;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Failure message formatting for ConnectPortal: carries the history of the "attach to running
    /// TIA Portal" phase into the final error (issue #51).
    ///
    /// ConnectPortal first tries to attach to each running TIA Portal process one by one, and only
    /// launches a new instance if all attach attempts fail. Previously, when launching a new instance
    /// failed, only its own exception (stack trace in TiaPortal..ctor) was reported, while the reason
    /// each running process failed to attach only went to logs — users saw "failed to start new
    /// instance" and assumed the engine never executed GetProcesses -> Attach.
    ///
    /// Kept as a standalone zero-dependency file so it can be unit-tested offline.
    /// </summary>
    internal static class ConnectFailureText
    {
        internal static string AttachTimedOut(int pid, int timeoutMs)
            => $"PID={pid}: Attach did not return within {timeoutMs / 1000}s";

        internal static string AttachFailed(int pid, Exception ex)
            => $"PID={pid}: {ex.GetType().Name}: {FirstLine(ex.Message)}";

        internal static string AttachThenLaunchFailed(IReadOnlyList<string> attachNotes, string launchMode, string launchDetail)
            => $"ConnectPortal failed: {attachNotes.Count} running TIA Portal process(es) found, none could be attached — "
               + string.Join("; ", attachNotes)
               + $". Starting a new TIA Portal instance ({launchMode}) then also failed: {launchDetail}"
               + " | Hint: a running TIA Portal whose Attach times out is usually busy or showing a modal dialog"
               + " (for example the Openness access confirmation for this exe) — answer it in that TIA window and call Connect again.";

        private static string FirstLine(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return "(no message)";
            var t = s!.Trim();
            var i = t.IndexOfAny(new[] { '\r', '\n' });
            return i < 0 ? t : t.Substring(0, i).Trim();
        }
    }
}
