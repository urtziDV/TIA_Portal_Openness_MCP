using System;
using System.Collections.Generic;
using TiaMcpServer.I18n;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Bilingual failure message formatting for ConnectPortal: carries the history of the
    /// "attach to running TIA Portal" phase into the final error (issue #51).
    /// Zero external dependencies so it can be unit-tested offline.
    /// </summary>
    internal static class ConnectFailureText
    {
        internal static string AttachTimedOut(int pid, int timeoutMs)
            => Loc.F(
                "PID={0}: Attach did not return within {1}s",
                "PID={0}: Attach no respondió en {1}s",
                pid, timeoutMs / 1000);

        internal static string AttachFailed(int pid, Exception ex)
            => $"PID={pid}: {ex.GetType().Name}: {FirstLine(ex.Message)}";

        internal static string AttachThenLaunchFailed(IReadOnlyList<string> attachNotes, string launchMode, string launchDetail)
            => Loc.F(
                "ConnectPortal failed: {0} running TIA Portal process(es) found, none could be attached — {1}. Starting a new TIA Portal instance ({2}) then also failed: {3} | Hint: a running TIA Portal whose Attach times out is usually busy or showing a modal dialog (for example the Openness access confirmation for this exe) — answer it in that TIA window and call Connect again.",
                "ConnectPortal falló: se encontraron {0} proceso(s) de TIA Portal en ejecución, ninguno permitió conectar — {1}. Al intentar iniciar una nueva instancia ({2}) también falló: {3} | Sugerencia: si Attach agota el tiempo, suele haber un diálogo modal pendiente (p. ej. la confirmación de acceso Openness) — acéptalo en TIA Portal y vuelve a llamar a Connect.",
                attachNotes.Count, string.Join("; ", attachNotes), launchMode, launchDetail);

        private static string FirstLine(string? s)
        {
            if (string.IsNullOrWhiteSpace(s)) return Loc.T("(no message)", "(sin mensaje)");
            var t = s!.Trim();
            var i = t.IndexOfAny(new[] { '\r', '\n' });
            return i < 0 ? t : t.Substring(0, i).Trim();
        }
    }
}
