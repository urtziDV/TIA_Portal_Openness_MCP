using System;
using System.IO;
using TiaMcpServer.ModelContextProtocol;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// issue #36: calling SyntaxCheck() unconditionally after writing a Unified HMI JS event script
    /// can intermittently throw NonRecoverableException on TIA V21 and kill the Portal process,
    /// losing the script just written.
    ///
    /// Both halves of the fix are pinned here:
    /// 1) SyntaxCheck defaults to false (checked in source text since the engine needs TIA).
    /// 2) Process-fatal errors are classified cleanly instead of swallowed as ordinary failures.
    /// </summary>
    internal static class UnifiedScriptSyntaxCheckTests
    {
        internal static void Run(Action<bool, string> check, Action<string, string> skip)
        {
            RunClassifierTests(check);
            RunDefaultOffContractTests(check, skip);
        }

        private static void RunClassifierTests(Action<bool, string> check)
        {
            // All shapes of a lost TIA Portal process must be recognized.
            check(PortalFailureClassifier.IsPortalProcessLost(
                    new FakeNonRecoverableException("TIA Portal terminated unexpectedly.")),
                "Openness NonRecoverableException is classified as portal process lost");

            check(PortalFailureClassifier.IsPortalProcessLost(
                    new InvalidOperationException("outer",
                        new FakeNonRecoverableException("inner"))),
                "NonRecoverable wrapped in InnerException is classified as portal process lost");

            // On reflection paths the real type name often appears only inside the message.
            check(PortalFailureClassifier.IsPortalProcessLost(
                    new InvalidOperationException(
                        "Siemens.Engineering.NonRecoverableException: the engineering process has exited")),
                "NonRecoverable mentioned only in message is classified as portal process lost");

            check(PortalFailureClassifier.IsPortalProcessLost(
                    new System.Runtime.InteropServices.COMException("RPC server unavailable")),
                "COMException after process exit is classified as portal process lost");

            // [reverse sentinels] ordinary errors must never be flagged as process lost.
            check(!PortalFailureClassifier.IsPortalProcessLost(
                    new InvalidOperationException("Screen item 'Btn_Start' not found on screen 'Main'.")),
                "[reverse sentinel] missing screen item is an ordinary failure, not process lost");

            check(!PortalFailureClassifier.IsPortalProcessLost(
                    new ArgumentException("eventType 'Pressed' is not a valid HmiButtonEventType value.")),
                "[reverse sentinel] invalid argument is an ordinary failure, not process lost");

            // [sentinel] null must not throw.
            check(!PortalFailureClassifier.IsPortalProcessLost(null),
                "[sentinel] null returns false without throwing");
        }

        private static void RunDefaultOffContractTests(Action<bool, string> check, Action<string, string> skip)
        {
            // Both files depend on Siemens.Engineering / MCP SDK and cannot be compiled into this suite.
            var portalSource = FindSource(Path.Combine("Siemens", "Portal.Software.cs"));
            var toolSource = FindSource(Path.Combine("ModelContextProtocol", "McpServer.PlcSoftware.cs"));

            if (portalSource == null || toolSource == null)
            {
                skip("SyntaxCheck default-off source contract", "engine source directory not found (repo-only)");
                return;
            }

            var portal = File.ReadAllText(portalSource);
            var tool = File.ReadAllText(toolSource);

            check(portal.Contains("bool async = false, bool syntaxCheck = false)"),
                "Portal.SetUnifiedHmiButtonEventScriptCode must default syntaxCheck to false (issue #36)");

            check(tool.Contains("bool syntaxCheck = false)"),
                "MCP tool parameter syntaxCheck must default to false (issue #36)");

            // When skipped, syntaxCheckStatus must explicitly be reported as skipped with reason.
            check(portal.Contains("meta[\"syntaxCheckStatus\"] = \"skipped\"") &&
                  portal.Contains("syntaxCheckSkippedReason"),
                "skipping SyntaxCheck must explicitly record skipped status and reason");

            // Guard against ScriptCode write failure before calling SyntaxCheck.
            var guardAt = portal.IndexOf("ScriptCode property could not be written on", StringComparison.Ordinal);
            var checkAt = portal.IndexOf("meta[\"syntaxCheckRequested\"]", StringComparison.Ordinal);
            check(guardAt > 0 && checkAt > 0 && guardAt < checkAt,
                "ScriptCode write-failure check must run before SyntaxCheck");
        }

        /// <summary>Walks up from test binary directory to locate engine source; returns null if missing.</summary>
        private static string? FindSource(string relative)
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            for (var i = 0; i < 10 && dir != null; i++)
            {
                var candidate = Path.Combine(dir, "src", "TiaMcpServer", relative);
                if (File.Exists(candidate))
                {
                    return candidate;
                }

                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }

            return null;
        }

        /// <summary>
        /// Fake Openness fatal exception: the classifier checks type name, so the class name
        /// matches the real Siemens.Engineering.NonRecoverableException.
        /// </summary>
        private sealed class FakeNonRecoverableException : Exception
        {
            internal FakeNonRecoverableException(string message) : base(message)
            {
            }
        }
    }
}
