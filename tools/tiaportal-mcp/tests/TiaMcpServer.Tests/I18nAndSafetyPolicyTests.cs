using System;
using System.Collections.Generic;
using System.IO;
using TiaMcpServer.I18n;
using TiaMcpServer.ModelContextProtocol;

namespace TiaMcpServer.Tests
{
    internal static class I18nAndSafetyPolicyTests
    {
        internal static void Run(Action<bool, string> check, Action<string, string> skip)
        {
            RunLocTests(check);
            RunLocalizedDiagnosticsTests(check);
            RunTwoTierPolicyTests(check);
            RunAuditLoggerTests(check);
            RunOptionalS7CommPlusGuardTests(check, skip);
        }

        private static void RunLocTests(Action<bool, string> check)
        {
            var prevLang = Environment.GetEnvironmentVariable("TIA_MCP_LANG");
            try
            {
                Environment.SetEnvironmentVariable("TIA_MCP_LANG", null);
                Loc.ResetForTests();

                check(Loc.Normalize("es") == "es", "Loc.Normalize('es') -> 'es'");
                check(Loc.Normalize("es-ES") == "es", "Loc.Normalize('es-ES') -> 'es'");
                check(Loc.Normalize("en") == "en", "Loc.Normalize('en') -> 'en'");
                check(Loc.Normalize("en-US") == "en", "Loc.Normalize('en-US') -> 'en'");
                check(Loc.Normalize("español") == "es", "Loc.Normalize('español') -> 'es'");
                check(Loc.Normalize("fr-FR") == null, "Loc.Normalize unsupported language -> null");

                Loc.SetFromCli("es");
                check(Loc.IsSpanish && Loc.Current == "es", "Loc.SetFromCli('es') activates Spanish");
                check(Loc.T("Hello", "Hola") == "Hola", "Loc.T returns Spanish string when active");

                Loc.SetFromCli("en");
                check(!Loc.IsSpanish && Loc.Current == "en", "Loc.SetFromCli('en') activates English");
                check(Loc.T("Hello", "Hola") == "Hello", "Loc.T returns English string when active");

                Loc.ResetForTests();
                Environment.SetEnvironmentVariable("TIA_MCP_LANG", "es-MX");
                check(Loc.IsSpanish && Loc.T("Open", "Abrir") == "Abrir", "TIA_MCP_LANG env var activates Spanish");

                Environment.SetEnvironmentVariable("TIA_MCP_LANG", "en-GB");
                check(!Loc.IsSpanish && Loc.T("Open", "Abrir") == "Open", "TIA_MCP_LANG env var activates English");

                Loc.SetFromCli("es");
                check(Loc.IsSpanish, "CLI override wins over TIA_MCP_LANG env var");
            }
            finally
            {
                Environment.SetEnvironmentVariable("TIA_MCP_LANG", prevLang);
                Loc.ResetForTests();
            }
        }

        private static void RunTwoTierPolicyTests(Action<bool, string> check)
        {
            var prevReadOnly = Environment.GetEnvironmentVariable("TIA_MCP_READ_ONLY");
            var prevAllowWrite = Environment.GetEnvironmentVariable("TIA_MCP_ALLOW_WRITE");
            var prevAllowPlc = Environment.GetEnvironmentVariable("TIA_MCP_ALLOW_PLC_DOWNLOAD");
            Func<string, bool?> none = _ => null;
            Func<string, bool?> allowWriteArg = k => k == "allowWrite" ? true : (bool?)null;

            try
            {
                Environment.SetEnvironmentVariable("TIA_MCP_READ_ONLY", null);
                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_WRITE", null);
                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_PLC_DOWNLOAD", null);
                Loc.SetFromCli("en");

                // Default (all flags and env vars off)
                ReadOnlyPolicy.ResetForTests();
                check(ReadOnlyPolicy.Enabled && !ReadOnlyPolicy.AllowWrite && !ReadOnlyPolicy.AllowPlcDownload,
                    "two-tier default: Enabled=true, AllowWrite=false, AllowPlcDownload=false");
                check(ReadOnlyPolicy.Evaluate("GetBlocks", none) == null, "two-tier default: GetBlocks allowed");
                check(ReadOnlyPolicy.Evaluate("SetPlcTag", none) != null, "two-tier default: SetPlcTag refused");
                check(ReadOnlyPolicy.Evaluate("DownloadToPlc", none) != null, "two-tier default: DownloadToPlc refused");

                // Tier 1 only: offline project writes enabled, live PLC still blocked
                ReadOnlyPolicy.Configure(false, true, false);
                check(ReadOnlyPolicy.AllowWrite && !ReadOnlyPolicy.AllowPlcDownload,
                    "two-tier Configure(false, true, false): AllowWrite=true, AllowPlcDownload=false");
                check(ReadOnlyPolicy.Evaluate("SetPlcTag", none) == null, "Tier 1: SetPlcTag allowed");
                check(ReadOnlyPolicy.Evaluate("DownloadToPlc", none) != null, "Tier 1: DownloadToPlc still refused");
                check(ReadOnlyPolicy.Evaluate("GoOnline", none) != null, "Tier 1: GoOnline still refused");
                check(ReadOnlyPolicy.Evaluate("SetWatchTableModifyValue", none) != null, "Tier 1: SetWatchTableModifyValue still refused");
                check(ReadOnlyPolicy.Evaluate("InvokeObject", allowWriteArg) != null, "Tier 1: InvokeObject(allowWrite=true) still refused");

                // Tier 1 + Tier 2: both offline and live PLC enabled
                ReadOnlyPolicy.Configure(false, true, true);
                check(ReadOnlyPolicy.AllowWrite && ReadOnlyPolicy.AllowPlcDownload,
                    "two-tier Configure(false, true, true): both flags true");
                check(ReadOnlyPolicy.Evaluate("SetPlcTag", none) == null, "Tier 2: SetPlcTag allowed");
                check(ReadOnlyPolicy.Evaluate("DownloadToPlc", none) == null, "Tier 2: DownloadToPlc allowed");

                // Hard override: --read-only wins over everything
                ReadOnlyPolicy.Configure(true, true, true);
                check(ReadOnlyPolicy.IsForcedReadOnly && !ReadOnlyPolicy.AllowWrite && !ReadOnlyPolicy.AllowPlcDownload,
                    "hard override Configure(true, true, true): IsForcedReadOnly=true, both writes false");
                check(ReadOnlyPolicy.Evaluate("SetPlcTag", none) != null, "hard override: SetPlcTag refused");
                check(ReadOnlyPolicy.Evaluate("DownloadToPlc", none) != null, "hard override: DownloadToPlc refused");

                // Spanish refusal text
                Loc.SetFromCli("es");
                ReadOnlyPolicy.Configure(false, false, false);
                var esReadOnly = ReadOnlyPolicy.Evaluate("SetPlcTag", none) ?? "";
                check(esReadOnly.Contains("MODO SOLO LECTURA"), "Spanish refusal mentions MODO SOLO LECTURA");

                ReadOnlyPolicy.Configure(false, true, false);
                var esPlcLock = ReadOnlyPolicy.Evaluate("DownloadToPlc", none) ?? "";
                check(esPlcLock.Contains("BLOQUEO DE SEGURIDAD PLC"), "Spanish live PLC refusal mentions BLOQUEO DE SEGURIDAD PLC");
            }
            finally
            {
                Environment.SetEnvironmentVariable("TIA_MCP_READ_ONLY", prevReadOnly);
                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_WRITE", prevAllowWrite);
                Environment.SetEnvironmentVariable("TIA_MCP_ALLOW_PLC_DOWNLOAD", prevAllowPlc);
                ReadOnlyPolicy.ResetForTests();
                Loc.ResetForTests();
            }
        }

        private static void RunAuditLoggerTests(Action<bool, string> check)
        {
            var tempFile = Path.Combine(Path.GetTempPath(), "tia_mcp_audit_test_" + Guid.NewGuid().ToString("N") + ".jsonl");
            try
            {
                AuditLogger.Configure(tempFile);
                var args = new Dictionary<string, string?>
                {
                    ["password"] = "secret123",
                    ["apiKey"] = "abc",
                    ["plc"] = "PLC_1",
                };
                AuditLogger.Record("SetPlcTag", "project-write", "refused", "refused", 12, args, "read-only");

                check(File.Exists(tempFile), "AuditLogger writes JSONL file to configured path");
                var content = File.ReadAllText(tempFile);
                check(content.Contains("\"plc\":\"PLC_1\""), "AuditLogger preserves non-sensitive arg plc=PLC_1");
                check(content.Contains("\"password\":\"***\"") && content.Contains("\"apiKey\":\"***\""),
                    "AuditLogger redacts password and apiKey to '***'");
                check(!content.Contains("secret123") && !content.Contains("\"abc\""),
                    "AuditLogger never writes raw secrets to disk");
            }
            finally
            {
                AuditLogger.ResetForTests();
                try { if (File.Exists(tempFile)) File.Delete(tempFile); } catch { }
            }
        }

        private static void RunLocalizedDiagnosticsTests(Action<bool, string> check)
        {
            try
            {
                Loc.SetFromCli("en");
                check(McpHints.Recovery(new Exception("not connected")).Contains("RECOVERY:"), "McpHints EN uses RECOVERY prefix");
                check(McpHints.Recovery(new Exception("engineering version mismatch")).Contains("V19 / V20 / V21"), "McpHints EN version hint includes V19/V20/V21");
                check(McpHints.Recovery(new Exception("not permitted in online mode")).Contains("GoOfflineAll"), "McpHints EN online-mode hint mentions GoOfflineAll");
                check(McpHints.Recovery(new Exception("block is inconsistent")).Contains("CompileSoftware"), "McpHints EN inconsistent hint mentions CompileSoftware");

                Loc.SetFromCli("es");
                check(McpHints.Recovery(new Exception("not connected")).Contains("SOLUCIÓN:"), "McpHints ES uses SOLUCIÓN prefix");
                check(McpHints.Recovery(new Exception("not permitted in online mode")).Contains("modo offline"), "McpHints ES online-mode hint is localized");
                check(McpHints.Recovery(new Exception("block is inconsistent")).Contains("inconsistente"), "McpHints ES inconsistent hint is localized");
                check(McpHints.Recovery(new Exception("engineering version mismatch")).Contains("V19 / V20 / V21"), "McpHints ES version hint includes V19/V20/V21");

                var esConn = TiaMcpServer.Siemens.ConnectFailureText.AttachThenLaunchFailed(
                    new[] { TiaMcpServer.Siemens.ConnectFailureText.AttachTimedOut(42, 10000) },
                    "WithoutUserInterface",
                    "err");
                check(esConn.Contains("ConnectPortal falló") && esConn.Contains("no respondió en 10s"),
                    "ConnectFailureText ES localizes attach timeout and summary");
            }
            finally
            {
                Loc.ResetForTests();
            }
        }

        private static void RunOptionalS7CommPlusGuardTests(Action<bool, string> check, Action<string, string> skip)
        {
            var srcDir = FindSourceDir();
            if (srcDir == null)
            {
                skip("optional LGPL-3.0 S7CommPlus guard", "engine source directory not found (repo-only)");
                return;
            }

            var v21Csproj = File.ReadAllText(Path.Combine(srcDir, "TiaMcpServer.csproj"));
            var v20Csproj = File.ReadAllText(Path.Combine(srcDir, "TiaMcpServer.V20.csproj"));
            var v19Csproj = File.ReadAllText(Path.Combine(srcDir, "TiaMcpServer.V19.csproj"));
            const string expectedProp = "<IncludeS7CommPlus Condition=\"'$(IncludeS7CommPlus)' == ''\">false</IncludeS7CommPlus>";
            check(v21Csproj.Contains(expectedProp), "TiaMcpServer.csproj defaults IncludeS7CommPlus to false");
            check(v20Csproj.Contains(expectedProp), "TiaMcpServer.V20.csproj defaults IncludeS7CommPlus to false");
            check(v19Csproj.Contains(expectedProp), "TiaMcpServer.V19.csproj defaults IncludeS7CommPlus to false");

            var runtimeCs = File.ReadAllText(Path.Combine(srcDir, "ModelContextProtocol", "McpServer.Runtime.cs"));
            check(runtimeCs.Contains("#if ENABLE_S7COMMPLUS") && runtimeCs.Contains("#else"),
                "McpServer.Runtime.cs guards S7CommPlus code with #if ENABLE_S7COMMPLUS / #else");
        }

        private static string? FindSourceDir()
        {
            var dir = AppDomain.CurrentDomain.BaseDirectory;
            for (var k = 0; k < 10 && dir != null; k++)
            {
                var candidate = Path.Combine(dir, "src", "TiaMcpServer");
                if (File.Exists(Path.Combine(candidate, "Program.cs"))) return candidate;
                dir = Path.GetDirectoryName(dir.TrimEnd(Path.DirectorySeparatorChar));
            }
            return null;
        }
    }
}
