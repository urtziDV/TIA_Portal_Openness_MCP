using System;
using System.Collections.Generic;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// Entry point for the minimal offline self-test suite. Does not connect to TIA Portal,
    /// does not touch the registry, and runs anywhere dotnet is available.
    ///
    /// It targets a specific class of defect: **checks that never actually fired since launch**.
    /// Because a silent alarm looks identical to a missing alarm, human review alone misses them;
    /// only failing tests pin them down. Each group includes reverse sentinels so valid inputs
    /// must continue to pass, confirming we fixed the check rather than breaking the feature.
    ///
    /// Run with `dotnet run`, NOT `dotnet test` (see the note in the csproj).
    /// </summary>
    internal static class Program
    {
        private static int _pass;
        private static int _fail;
        private static int _skip;

        private static void Check(bool ok, string what)
        {
            if (ok)
            {
                _pass++;
            }
            else
            {
                _fail++;
                Console.WriteLine("  FAIL: " + what);
            }
        }

        /// <summary>
        /// Some tests depend on files in the repository layout (such as engine source code).
        /// When unavailable, explicitly skip and count them so "skipped a batch" looks visibly
        /// different from "all passed" in the summary line.
        /// </summary>
        private static void Skip(string what, string why)
        {
            _skip++;
            Console.WriteLine("  SKIP: " + what + "  <- " + why);
        }

        private static int Main()
        {
            Console.WriteLine("== Execution JSON check must not be a tautology ==");
            HmiTemplateLayoutExecutionCheckTests.Run(Check);

            Console.WriteLine("== .s7res en-US scanner (original threw on every real file and swallowed it) ==");
            RunS7ResScannerTests();

            Console.WriteLine("== Argument diagnostics + large-response export store paging ==");
            ExportsAndArgDiagnosticsTests.Run(Check);

            Console.WriteLine("== Unified JS script SyntaxCheck default off + fatal process errors not swallowed (issue #36) ==");
            UnifiedScriptSyntaxCheckTests.Run(Check, Skip);

            Console.WriteLine("== Screens inside screen groups must not be invisible (PR #41) ==");
            HmiScreenWalkTests.Run(Check);

            Console.WriteLine("== HMI tag/screen item detail reads: missing properties must not abort the call ==");
            HmiDetailReadTests.Run(Check);

            Console.WriteLine("== Reflection bridge: allow batch GetAttributes, still block SetAttributes ==");
            ReflectionInvokeSafetyTests.Run(Check);

            Console.WriteLine("== DescribeBlockLogic SCL readback line-by-line fidelity (issue #42) ==");
            SymbolQuotingReadbackTests.Run(Check);

            Console.WriteLine("== Tool safety table: annotations / Openness gate / CallTool refusal list ==");
            ToolSafetyTests.Run(Check, Skip);

            Console.WriteLine("== CallTool: unwrap async task results and populate injected parameters ==");
            ToolBridgeTests.Run(Check);

            Console.WriteLine("== HTTP transport: route responses by id + security checks ==");
            HttpBridgeTests.Run(Check);

            Console.WriteLine("== Download prompt policy: use documented enum values only; explicit opt-in for cancelling test mode ==");
            DownloadPromptPolicyTests.Run(Check);

            Console.WriteLine("== CLI global flags before verb / attach failure notes (#51) + Unified IP rewrite (#50) ==");
            Issue50And51Tests.Run(Check);
            Issue54Tests.Run(Check);

            Console.WriteLine("== 2.7.9: incomplete cross references must fail (#60) / export error context (#63) / classic HMI absolute addresses (#57) ==");
            Release279Tests.Run(Check, Skip);

            Console.WriteLine("== 2.7.10: cross-reference Children (#60) / blocks in software units (#61) / type fields (#62) / absolute PLC sync ==");
            Release2710Tests.Run(Check, Skip);
            Console.WriteLine("== 2.7.11: cross-reference diagnostic nodes (#60 follow-up) / read-only mode (#67) / export by unit (#66) / unit tag tables (#68) ==");
            Release2711Tests.Run(Check, Skip);
            Console.WriteLine("== 2.7.12: S7CommPlus symbolic read-only (#77): selection / value conversion / timeout & hang protection ==");
            TiaMcpServer.Tests.S7PlusSymbolReadTests.Run(Check);
            TiaMcpServer.Tests.S7PlusSymbolReadTests.RunAudit1018(Check);
            TiaMcpServer.Tests.S7PlusHangTests.Run(Check);

            Console.WriteLine("== Everyday edit tools: validation / addresses / group paths / archive names / whole-device guard ==");
            EverydayEditSpecTests.Run(Check);
            Console.WriteLine("== HMI language, events, property paths and tool search ==");
            PublicUxTests.Run(Check);
            Console.WriteLine("== i18n (Loc), two-tier ReadOnlyPolicy, AuditLogger redaction, optional S7CommPlus guard ==");
            I18nAndSafetyPolicyTests.Run(Check, Skip);
            Console.WriteLine("== Multi-version side-by-side MCP config registration (JSON / VS Code / Codex TOML) ==");
            MultiVersionConfigTests.Run(Check);

            Console.WriteLine(_fail == 0
                ? $"{_pass} passed, {_fail} failed, {_skip} skipped."
                : $"{_pass} passed, {_fail} failed, {_skip} skipped.  <<< FAILURES DETECTED");
            return _fail == 0 ? 0 : 1;
        }

        /// <summary>
        /// .s7res files are YAML, not XML. The original implementation used an XML parser,
        /// which threw on **every real file** and had the exception swallowed by an outer catch -
        /// so "no missing en-US entries" was reported without ever actually scanning a file.
        /// </summary>
        private static void RunS7ResScannerTests()
        {
            // Real shape: MultiLingualTexts container + "- id: MLC_xxx" entries + language lines.
            var missing = new List<string>
            {
                "MultiLingualTexts:",
                "  - id: MLC_Comment",
                "    de-DE: 'Start'",
                "  - id: MLC_Title",
                "    en-US: 'Stop'",
            };
            var ids = TiaMcpServer.ModelContextProtocol.S7ResScanner.GetMissingEnUsIdsFromLines(missing);
            Check(ids.Contains("MLC_Comment"), "entry missing en-US must be reported (MLC_Comment)");
            Check(!ids.Contains("MLC_Title"), "entry with en-US must not be falsely reported (MLC_Title)");

            // Reverse sentinel: when all entries have en-US, nothing may be reported.
            // Without this, a broken implementation that always returns an empty list would pass the second check above.
            var complete = new List<string>
            {
                "MultiLingualTexts:",
                "  - id: MLC_Comment",
                "    en-US: 'Start'",
                "  - id: MLC_Title",
                "    en-US: 'Stop'",
            };
            Check(TiaMcpServer.ModelContextProtocol.S7ResScanner.GetMissingEnUsIdsFromLines(complete).Count == 0,
                "[reverse sentinel] no missing entries reported when all entries have en-US");

            // [sentinel] empty input must not throw.
            Check(TiaMcpServer.ModelContextProtocol.S7ResScanner.GetMissingEnUsIdsFromLines(new List<string>()).Count == 0,
                "[sentinel] empty input returns empty list without throwing");
        }
    }
}
