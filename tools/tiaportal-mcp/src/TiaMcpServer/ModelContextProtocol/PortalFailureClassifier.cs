using System;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Classifies whether an exception means "this call failed" vs "the TIA Portal process is gone".
    ///
    /// This is not mere wording: a dead process invalidates every Openness handle and loses all unsaved changes.
    /// Treating it as an ordinary failure makes callers assume retrying one step works, when they actually must reconnect, redo, and re-save.
    ///
    /// Isolated as a zero-dependency file so the offline self-check suite can exercise it with real inputs —
    /// buried in a file referencing Siemens.Engineering, it could not be tested on machines without TIA,
    /// leaving a rare crash path silently broken.
    /// </summary>
    internal static class PortalFailureClassifier
    {
        /// <summary>
        /// Matches strictly by type name (including InnerException chain) without hard-referencing exception types, for two reasons:
        /// 1) Openness assemblies are resolved at runtime by TIA version, so exception types vary across major versions;
        /// 2) The engine targets net48 while the self-check suite targets net8.0; RemotingException exists only on net48,
        ///    so a hard reference would prevent compiling and testing this file on both targets.
        /// </summary>
        internal static bool IsPortalProcessLost(Exception? ex)
        {
            for (var e = ex; e != null; e = e.InnerException)
            {
                var name = e.GetType().FullName ?? string.Empty;

                // Openness NonRecoverableException: process-level fatal error; TIA Portal has exited.
                if (Has(name, "NonRecoverable"))
                {
                    return true;
                }

                // When wrapped in TargetInvocationException, the inner type name sometimes appears only in the message.
                if (Has(e.Message, "NonRecoverableException"))
                {
                    return true;
                }

                // Touching any Openness object after the process dies raises an RPC / remoting error.
                if (Has(name, "System.Runtime.InteropServices.COMException") ||
                    Has(name, "RemotingException"))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool Has(string? haystack, string needle)
        {
            return (haystack ?? string.Empty).IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;
        }
    }
}
