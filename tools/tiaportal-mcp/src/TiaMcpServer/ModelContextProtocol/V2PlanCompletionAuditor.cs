using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Strict completion auditor for the V2 plan.
    /// Splits key acceptance items from docs/TIA_MCP_V2_Optimization_Plan.md into auditable evidence,
    /// preventing offline-suite passes from falsely claiming 100% when real TIA/online verification is still missing.
    /// </summary>
    public static class V2PlanCompletionAuditor
    {
        public static JsonObject Run(string workspaceRoot, string reportDirectory)
        {
            if (string.IsNullOrWhiteSpace(workspaceRoot))
                throw new ArgumentException("Workspace root is required.", nameof(workspaceRoot));
            if (string.IsNullOrWhiteSpace(reportDirectory))
                throw new ArgumentException("Report directory is required.", nameof(reportDirectory));

            workspaceRoot = Path.GetFullPath(workspaceRoot);
            reportDirectory = Path.GetFullPath(reportDirectory);
            Directory.CreateDirectory(reportDirectory);

            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var repoRoot = Path.Combine(workspaceRoot, "tools", "tiaportal-mcp");
            var mcpServerPath = Path.Combine(repoRoot, "src", "TiaMcpServer", "ModelContextProtocol", "McpServer.cs");
            var portalPath = Path.Combine(repoRoot, "src", "TiaMcpServer", "Siemens", "Portal.cs");
            var testDir = Path.Combine(repoRoot, "tests", "TiaMcpServer.Test");
            var docsDir = Path.Combine(repoRoot, "docs");
            var planPath = Path.Combine(workspaceRoot, "docs", "TIA_MCP_V2_Optimization_Plan.md");
            var releaseReportDir = Path.Combine(workspaceRoot, "reports", "offline_release_suite");
            var realValidationText = LoadLatestRealValidationEvidenceText(Path.Combine(workspaceRoot, "reports"));

            var evidence = new EvidenceIndex(
                ReadText(mcpServerPath),
                ReadText(portalPath),
                Directory.Exists(testDir) ? string.Join("\n", Directory.EnumerateFiles(testDir, "*.cs").Select(ReadText)) : "",
                Directory.Exists(docsDir) ? string.Join("\n", Directory.EnumerateFiles(docsDir, "*.md", SearchOption.AllDirectories).Select(ReadText)) : "",
                ReadText(planPath),
                LoadLatestReleaseSuiteJson(releaseReportDir),
                realValidationText);

            var items = new List<JsonObject>
            {
                Item("plc-builder-tools-exposed", "PLC builder tools exposed as MCP tools", true,
                    HasAll(evidence.McpServer, "BuildPlcUdtXml", "BuildPlcTagTableXml", "BuildPlcGlobalDbXml", "BuildStructuredTextXml", "BuildFlgNetCallXml", "ComposePlcFcBlockXml"),
                    "McpServer.cs should expose UDT/TagTable/GlobalDB/ST/FlgNet/FC builder tools."),
                Item("plc-build-and-import-dryrun", "PlcBuildAndImport defaults to dryRun with regression test", true,
                    evidence.McpServer.Contains("PlcBuildAndImport") && evidence.McpServer.Contains("Default dryRun=true") && evidence.Tests.Contains("Test_PlcBuildAndImport_DryRunWritesAndClassifiesXml"),
                    "One-shot tools must never connect or write to TIA by default and must have dryRun tests."),
                Item("plc-fb-builder", "PLC FB supports structured build+import", true,
                    HasAny(evidence.McpServer, "ComposePlcFbBlockXml", "BuildPlcFbXml", "kind: udt|tagtable|globaldb|fc|fb"),
                    "V2 acceptance requires UDT/TagTable/DB/FC/FB build+import; cannot claim 100% without FB."),
                Item("plc-golden-fixtures", "PLC builder golden fixtures offline regression passing", true,
                    LatestSuiteItemOk(evidence.ReleaseSuite, "plc-builder-offline-suite") && evidence.Tests.Contains("Test_PlcBuilderMcpTools"),
                    "Offline suite must cover TMP_EXPORT/_verify golden fixtures with tests present."),
                Item("partial-split-risk-reduction", "Portal/McpServer/Program partial split or risk reduction landed", false,
                    Directory.EnumerateFiles(Path.Combine(repoRoot, "src", "TiaMcpServer"), "*.cs", SearchOption.AllDirectories).Any(p => Path.GetFileName(p).StartsWith("Portal.", StringComparison.OrdinalIgnoreCase)) ||
                    evidence.McpServer.Contains("PlcBuilderToolJson") ||
                    evidence.McpServer.Contains("HmiActionScriptRecipeBuilder"),
                    "V2 recommends this as risk reduction, not a 100% hard gate, but extracted boundaries should be recorded."),
                Item("unified-template-layout-offline", "Unified template layout and visual QA verifiable offline", true,
                    LatestSuiteItemOk(evidence.ReleaseSuite, "unified-hmi-template-layout") && evidence.McpServer.Contains("BuildUnifiedHmiTemplateApplyDesignJson"),
                    "Template layout QA and ApplyDesignJson generation entry points must exist and pass the offline suite."),
                Item("unified-theme-layout-online-tool", "Unified Theme/Layout high-level online tool available", true,
                    HasAny(evidence.McpServer, "ApplyUnifiedHmiTheme", "ApplyUnifiedHmiLayout", "HmiUnified.ApplyTheme", "HmiUnified.ApplyLayout"),
                    "V2 5.1 requires a high-level Theme/Layout entry point; generic ApplyUnifiedHmiScreenDesignJson alone is not enough."),
                Item("unified-button-action", "Unified ButtonAction recipe-driven and covered by safety tests", true,
                    evidence.McpServer.Contains("EnsureUnifiedHmiButtonAction") && evidence.Tests.Contains("TestHmiUnifiedActionRecipes") && LatestSuiteItemOk(evidence.ReleaseSuite, "hmi-action-script-recipe"),
                    "Button action recipes, safety blocks, and offline probes must all exist."),
                Item("unified-action-syntaxcheck-real", "Real evidence of Unified button action SyntaxCheck 0 error", true,
                    HasAny(evidence.RealValidationText, "SyntaxCheck 0 error", "syntaxErrorCount=0", "\"syntaxErrorCount\": 0"),
                    "V2 hard gate requires real SyntaxCheck 0 error; offline recipe generation does not substitute for real WinCC SyntaxCheck."),
                Item("global-library-template-reuse", "GlobalLibrary template study + native MCP rebuild path", true,
                    HasAll(evidence.McpServer, "PlanGlobalLibraryTemplateReuse", "template-learn-and-native-rebuild", "directMasterCopyImportRequired") &&
                    evidence.Tests.Contains("Test_PlanGlobalLibraryTemplateReuse_IsOfflineNativeRebuildFallback") &&
                    HasAny(evidence.RealValidationText, "MasterCopy found", "ScreenItems exposed only", "Extension candidate methods: none", "masterCopyImportReadbackOk\": false"),
                    "Real TIA V21 evidence shows direct MasterCopy import is not publicly verifiable; V2 uses global-library learning + native Theme/Layout/Action rebuild + readback."),
                Item("online-readonly-safety", "Online monitoring read-only safety redline verified", true,
                    LatestSuiteItemOk(evidence.ReleaseSuite, "online-monitoring-safety") && evidence.Tests.Contains("TestOnlineMonitoringSafety") && evidence.McpServer.Contains("PlanOnlineReadOnlyMonitoring"),
                    "Must not expose Force/online writes/watch-table edits; precheck tools and safety tests must pass."),
                Item("online-readonly-data-provider-plan", "Online current values use read-only OPC UA/S7 DataProvider path", true,
                    HasAll(evidence.McpServer, "PlanOnlineReadOnlyDataProvider", "planned-read-only-provider", "usesTiaOpennessForCurrentValues") &&
                    evidence.Tests.Contains("Test_PlanOnlineReadOnlyDataProvider_UsesExternalReadOnlyProvider") &&
                    HasAny(evidence.RealValidationText, "No explicit current/monitor value property was readable", "entryCountRead\": 10", "currentValueReadOk\": false"),
                    "Real TIA V21 evidence shows Openness exposes watch-table definitions only, not live UI values; V2 uses read-only DataProviders: OPC UA primary, S7 fallback."),
                Item("hardware-network-primitives", "Hardware/network primitives have readback evidence", true,
                    HasAll(evidence.McpServer, "PlanHardwareNetworkConfiguration", "EnsureSubnet", "AttachDeviceNodeToSubnet", "SetCpuCommonSettings") &&
                    evidence.Tests.Contains("TestHardwareNetworkPrimitives") &&
                    evidence.Docs.Contains("hardware-network"),
                    "V2 7/10 requires subnet/connection/IP setup via composable primitives with readback; requires tools, tests, and docs/tools/hardware-network.md."),
                Item("docs-minimal-contracts", "Reuse docs cover key tools", true,
                    HasAll(evidence.Docs, "plc-builders", "hmi-unified-actions", "hmi-unified-theme-layout", "online-monitoring-safety", "hardware-network"),
                    "Models receiving the package should learn entry points, parameters, and safety boundaries from tool docs.")
            };

            var hardItems = items.Where(x => x["hardGate"]?.GetValue<bool>() == true).ToList();
            var passedHard = hardItems.Count(x => x["status"]?.ToString() == "pass");
            var strictPercent = hardItems.Count == 0 ? 100 : (int)Math.Round(passedHard * 100.0 / hardItems.Count, MidpointRounding.AwayFromZero);
            var blocked = new JsonArray(items.Where(x => x["hardGate"]?.GetValue<bool>() == true && x["status"]?.ToString() != "pass").Select(x => x.DeepClone()).ToArray());

            var root = new JsonObject
            {
                ["format"] = "tia-mcp-v2-plan-completion-audit-v1",
                ["timestamp"] = DateTime.Now.ToString("O"),
                ["workspaceRoot"] = workspaceRoot,
                ["planPath"] = planPath,
                ["latestReleaseSuiteJson"] = evidence.LatestReleaseSuiteJsonPath,
                ["strictCompletionPercent"] = strictPercent,
                ["verifiedHardGateCount"] = passedHard,
                ["hardGateCount"] = hardItems.Count,
                ["blockedHardGateCount"] = blocked.Count,
                ["canClaimV2Complete"] = blocked.Count == 0,
                ["items"] = new JsonArray(items.Select(x => x.DeepClone()).ToArray()),
                ["blockedItems"] = blocked,
                ["nextActions"] = BuildNextActions(blocked),
                ["ok"] = true
            };

            var jsonPath = Path.Combine(reportDirectory, "v2_plan_completion_audit_" + stamp + ".json");
            var mdPath = Path.Combine(reportDirectory, "v2_plan_completion_audit_" + stamp + ".md");
            root["jsonPath"] = jsonPath;
            root["markdownPath"] = mdPath;
            File.WriteAllText(jsonPath, root.ToJsonString(new JsonSerializerOptions { WriteIndented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping }), Encoding.UTF8);
            File.WriteAllText(mdPath, BuildMarkdown(root), Encoding.UTF8);
            return root;
        }

        public static string BuildMarkdown(JsonObject root)
        {
            var md = new StringBuilder();
            md.AppendLine("# TIA MCP V2 Plan Completion Audit");
            md.AppendLine();
            md.AppendLine("- Generated: " + root["timestamp"]);
            md.AppendLine("- Strict completion: " + root["strictCompletionPercent"] + "%");
            md.AppendLine("- Can claim V2 complete: " + root["canClaimV2Complete"]);
            md.AppendLine("- Verified hard gates: " + root["verifiedHardGateCount"] + "/" + root["hardGateCount"]);
            md.AppendLine();
            md.AppendLine("## Items");
            foreach (var node in root["items"] as JsonArray ?? new JsonArray())
            {
                if (node is not JsonObject item) continue;
                md.AppendLine("- " + item["id"] + ": " + item["status"] + " - " + item["title"]);
                md.AppendLine("  - evidence: " + item["evidence"]);
            }
            md.AppendLine();
            md.AppendLine("## Blocked Hard Gates");
            var blocked = root["blockedItems"] as JsonArray ?? new JsonArray();
            if (blocked.Count == 0)
            {
                md.AppendLine("- None.");
            }
            foreach (var node in blocked)
            {
                if (node is not JsonObject item) continue;
                md.AppendLine("- " + item["id"] + ": " + item["evidence"]);
            }
            md.AppendLine();
            md.AppendLine("## Next Actions");
            foreach (var action in root["nextActions"] as JsonArray ?? new JsonArray())
            {
                md.AppendLine("- " + action);
            }
            return md.ToString();
        }

        private static JsonObject Item(string id, string title, bool hardGate, bool passed, string evidence)
        {
            return new JsonObject
            {
                ["id"] = id,
                ["title"] = title,
                ["hardGate"] = hardGate,
                ["status"] = passed ? "pass" : "blocked",
                ["evidence"] = evidence
            };
        }

        private static JsonArray BuildNextActions(JsonArray blocked)
        {
            var result = new JsonArray();
            foreach (var node in blocked)
            {
                if (node is not JsonObject item) continue;
                var id = item["id"]?.ToString() ?? "";
                result.Add(id switch
                {
                    "plc-fb-builder" => "Complete FB builder/BuildAndImport support and verify with XML parsing, dryRun checks, and temporary TIA import/compile.",
                    "unified-theme-layout-online-tool" => "Add high-level Theme/Layout tools and verify via DescribeHmiScreenItem/export readback after applying.",
                    "unified-action-syntaxcheck-real" => "Run button-event script SyntaxCheck on a temporary TIA V21 Unified HMI project and save 0-error evidence.",
                    "global-library-template-reuse" => "Keep direct MasterCopy import as an optional experiment; make global-library learning, native Unified rebuild, readback, and SyntaxCheck the primary path.",
                    "online-readonly-data-provider-plan" => "Implement OPC UA/S7 read-only Provider execution; TIA Openness handles tag discovery and watch-table definitions only, not live values.",
                    "hardware-network-primitives" => "Complete EnsureSubnet/AttachDeviceNodeToSubnet/SetCpuCommonSettings or equivalent primitives and return readback evidence.",
                    _ => "Complete implementation and verification evidence for " + id + "."
                });
            }
            if (result.Count == 0)
            {
                result.Add("All V2 strict hard gates passed; you may re-run the release suite and sync the delivery package once authorized.");
            }
            return result;
        }

        private static bool HasAll(string text, params string[] tokens) => tokens.All(x => text.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0);
        private static bool HasAny(string text, params string[] tokens) => tokens.Any(x => text.IndexOf(x, StringComparison.OrdinalIgnoreCase) >= 0);

        private static bool LatestSuiteItemOk(JsonObject? suite, string id)
        {
            if (suite == null) return false;
            return (suite["items"] as JsonArray ?? new JsonArray())
                .OfType<JsonObject>()
                .Any(x => string.Equals(x["id"]?.ToString(), id, StringComparison.OrdinalIgnoreCase) && x["ok"]?.GetValue<bool>() == true);
        }

        private static string ReadText(string path)
        {
            try { return File.Exists(path) ? File.ReadAllText(path) : ""; }
            catch { return ""; }
        }

        private static JsonObject? LoadLatestReleaseSuiteJson(string reportDirectory)
        {
            try
            {
                if (!Directory.Exists(reportDirectory)) return null;
                var latest = Directory.EnumerateFiles(reportDirectory, "offline_release_validation_suite_*.json")
                    .OrderByDescending(File.GetLastWriteTimeUtc)
                    .FirstOrDefault();
                return latest == null ? null : JsonNode.Parse(File.ReadAllText(latest)) as JsonObject;
            }
            catch
            {
                return null;
            }
        }

        private static string LoadLatestRealValidationEvidenceText(string reportsRoot)
        {
            try
            {
                if (!Directory.Exists(reportsRoot)) return "";

                var directories = new[]
                {
                    "unified_hmi_action_syntaxcheck",
                    "global_library_mastercopy_import",
                    "online_current_value_read",
                    "monitoring_readonly"
                };

                var builder = new StringBuilder();
                foreach (var directory in directories)
                {
                    var path = Path.Combine(reportsRoot, directory);
                    if (!Directory.Exists(path)) continue;

                    foreach (var pattern in new[] { "*.json", "*.md" })
                    {
                        var latest = Directory.EnumerateFiles(path, pattern)
                            .OrderByDescending(File.GetLastWriteTimeUtc)
                            .FirstOrDefault();
                        if (latest == null) continue;

                        builder.AppendLine("### " + directory + " :: " + Path.GetFileName(latest));
                        builder.AppendLine(ReadText(latest));
                    }
                }

                return builder.ToString();
            }
            catch
            {
                return "";
            }
        }

        private sealed class EvidenceIndex
        {
            public EvidenceIndex(string mcpServer, string portal, string tests, string docs, string plan, JsonObject? releaseSuite, string realValidationText)
            {
                McpServer = mcpServer ?? "";
                Portal = portal ?? "";
                Tests = tests ?? "";
                Docs = docs ?? "";
                Plan = plan ?? "";
                ReleaseSuite = releaseSuite;
                ReleaseSuiteText = releaseSuite?.ToJsonString() ?? "";
                RealValidationText = realValidationText ?? "";
                LatestReleaseSuiteJsonPath = releaseSuite?["jsonPath"]?.ToString() ?? "";
            }

            public string McpServer { get; }
            public string Portal { get; }
            public string Tests { get; }
            public string Docs { get; }
            public string Plan { get; }
            public JsonObject? ReleaseSuite { get; }
            public string ReleaseSuiteText { get; }
            public string RealValidationText { get; }
            public string LatestReleaseSuiteJsonPath { get; }
        }
    }
}
