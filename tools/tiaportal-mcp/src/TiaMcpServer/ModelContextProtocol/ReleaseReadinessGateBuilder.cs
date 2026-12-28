using System;
using System.Linq;
using System.Text;
using System.Text.Json.Nodes;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Commercial readiness gate builder.
    /// Consolidates the offline acceptance suite, diagnostic report, runbook, and release manifest into a deliverable, auditable gap report.
    /// </summary>
    public static class ReleaseReadinessGateBuilder
    {
        public static JsonObject Build(JsonObject suiteRoot, JsonObject diagnostics, JsonObject runbook, JsonObject manifest)
        {
            if (suiteRoot == null) throw new ArgumentNullException(nameof(suiteRoot));
            if (diagnostics == null) throw new ArgumentNullException(nameof(diagnostics));
            if (runbook == null) throw new ArgumentNullException(nameof(runbook));
            if (manifest == null) throw new ArgumentNullException(nameof(manifest));

            var gates = new JsonArray
            {
                Gate("offline-release-suite", "Offline release suite must pass",
                    suiteRoot["ok"]?.GetValue<bool>() == true && diagnostics["suiteOk"]?.GetValue<bool>() == true,
                    "Ensure the offline suite (no TIA connection, no project edits) reports OK=true as the minimal self-check entry."),
                Gate("no-failed-items", "Diagnostic report must have no failed items",
                    (diagnostics["failedItems"] as JsonArray ?? new JsonArray()).Count == 0,
                    "Fix every entry in failedItems or explicitly document degradation; never market a failing suite as complete."),
                Gate("online-monitoring-read-only", "Online capabilities restricted to read-only monitoring",
                    HasObservation(diagnostics, "online-safety", "pass"),
                    "Read-only online monitoring is a safety redline; never modify objects online through watch tables."),
                Gate("force-capability-disabled", "Force / force-table capabilities forbidden",
                    SafetyRedlinesContain(diagnostics, "Force") && SafetyRedlinesContain(diagnostics, "force table"),
                    "Artifacts must not expose, generate, or execute force-table capabilities."),
                Gate("hmi-plc-real-symbol-sync", "HMI bindings must sync to real PLC symbols",
                    !HasBlockingObservation(diagnostics, "hmi-plc-sync"),
                    "All HMI tags, control dynamizations, and event targets must reference real PLC tags or DB members; never invent M bits."),
                Gate("hmi-action-api-readback", "HMI navigation/popup/event APIs require temporary-project discovery and readback",
                    !HasBlockingObservation(diagnostics, "hmi-action-api-discovery"),
                    "WinCC Unified event APIs must not rely on guessed scripts; require temporary-project discovery, apply, readback, and SyntaxCheck evidence."),
                Gate("temporary-tia-project-proof", "Write capabilities require temporary TIA project evidence",
                    HasTemporaryProjectProof(suiteRoot, diagnostics, runbook),
                    "Retain temporary TIA V21 project import, readback, SyntaxCheck, or compile-diagnostic evidence before release."),
                Gate("delivery-package-sync-controlled", "Delivery-package sync requires explicit authorization",
                    SafetyRedlinesContain(diagnostics, "delivery package"),
                    "Code improvements may continue, but syncing to the delivery package requires explicit approval and re-running acceptance.")
            };

            var gaps = new JsonArray(gates
                .OfType<JsonObject>()
                .Where(x => x["passed"]?.GetValue<bool>() != true)
                .Select(x => new JsonObject
                {
                    ["id"] = x["id"]?.ToString() ?? "",
                    ["title"] = x["title"]?.ToString() ?? "",
                    ["requiredEvidence"] = x["requiredEvidence"]?.ToString() ?? "",
                    ["nextAction"] = BuildNextAction(x["id"]?.ToString() ?? "")
                })
                .ToArray());

            return new JsonObject
            {
                ["format"] = "tia-mcp-release-readiness-gate-v1",
                ["timestamp"] = DateTime.Now.ToString("O"),
                ["offlineOnly"] = true,
                ["releaseReady"] = gaps.Count == 0 && manifest["releaseReady"]?.GetValue<bool>() == true,
                ["gateCount"] = gates.Count,
                ["passedGateCount"] = gates.OfType<JsonObject>().Count(x => x["passed"]?.GetValue<bool>() == true),
                ["failedGateCount"] = gaps.Count,
                ["gates"] = gates,
                ["gaps"] = gaps,
                ["safetyRedlines"] = diagnostics["safetyRedlines"]?.DeepClone() ?? new JsonArray(),
                ["ok"] = true
            };
        }

        public static string BuildMarkdown(JsonObject gateReport, string jsonPath)
        {
            var md = new StringBuilder();
            md.AppendLine("# TIA MCP Release Readiness Gate");
            md.AppendLine();
            md.AppendLine("Generated: " + gateReport["timestamp"]);
            md.AppendLine("JSON: " + jsonPath);
            md.AppendLine();
            md.AppendLine("## Summary");
            md.AppendLine("- Release ready: " + gateReport["releaseReady"]);
            md.AppendLine("- Gates: " + gateReport["gateCount"]);
            md.AppendLine("- Passed: " + gateReport["passedGateCount"]);
            md.AppendLine("- Failed: " + gateReport["failedGateCount"]);
            md.AppendLine();
            md.AppendLine("## Gates");
            foreach (var node in gateReport["gates"] as JsonArray ?? new JsonArray())
            {
                if (node is not JsonObject gate) continue;
                md.AppendLine("- " + gate["id"] + ": " + (gate["passed"]?.GetValue<bool>() == true ? "PASS" : "BLOCKED") + " - " + gate["title"]);
                md.AppendLine("  - evidence: " + gate["requiredEvidence"]);
            }
            md.AppendLine();
            md.AppendLine("## Gaps");
            var gaps = gateReport["gaps"] as JsonArray ?? new JsonArray();
            if (gaps.Count == 0)
                md.AppendLine("- None.");
            foreach (var node in gaps)
            {
                if (node is not JsonObject gap) continue;
                md.AppendLine("- " + gap["id"] + ": " + gap["nextAction"]);
            }
            md.AppendLine();
            md.AppendLine("## Safety Redlines");
            foreach (var redline in gateReport["safetyRedlines"] as JsonArray ?? new JsonArray())
            {
                md.AppendLine("- " + redline);
            }
            return md.ToString();
        }

        private static JsonObject Gate(string id, string title, bool passed, string requiredEvidence)
        {
            return new JsonObject
            {
                ["id"] = id,
                ["title"] = title,
                ["passed"] = passed,
                ["requiredEvidence"] = requiredEvidence
            };
        }

        private static bool HasObservation(JsonObject diagnostics, string id, string status)
        {
            return (diagnostics["observations"]?["items"] as JsonArray ?? new JsonArray())
                .OfType<JsonObject>()
                .Any(x => x["id"]?.ToString() == id && x["status"]?.ToString() == status);
        }

        private static bool HasBlockingObservation(JsonObject diagnostics, string id)
        {
            return (diagnostics["observations"]?["items"] as JsonArray ?? new JsonArray())
                .OfType<JsonObject>()
                .Any(x => x["id"]?.ToString() == id && x["blocking"]?.GetValue<bool>() == true);
        }

        private static bool SafetyRedlinesContain(JsonObject diagnostics, string text)
        {
            return (diagnostics["safetyRedlines"] as JsonArray ?? new JsonArray())
                .Any(x => (x?.ToString() ?? "").IndexOf(text, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static bool HasTemporaryProjectProof(JsonObject suiteRoot, JsonObject diagnostics, JsonObject runbook)
        {
            var reportIndex = diagnostics["reportIndex"] as JsonArray ?? new JsonArray();
            var classicPreflightOk = reportIndex.OfType<JsonObject>().Any(x =>
                x["id"]?.ToString() == "classic-hmi-temporary-import-preflight" &&
                x["ok"]?.GetValue<bool>() == true);
            var suiteJson = suiteRoot.ToJsonString();
            var runbookJson = runbook.ToJsonString();
            return classicPreflightOk &&
                   (suiteJson.IndexOf("temporary", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    suiteJson.IndexOf("temporary", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    runbookJson.IndexOf("temporary", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    runbookJson.IndexOf("temporary", StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private static string BuildNextAction(string id)
        {
            return id switch
            {
                "offline-release-suite" => "Re-run the offline release suite and confirm OK=true before evaluating release readiness.",
                "no-failed-items" => "Fix each item in diagnostics.failedItems; add degradation notes and tests where needed.",
                "online-monitoring-read-only" => "Re-run online monitoring safety self-checks confirming no online writes, watch-table edits, or Force capabilities.",
                "force-capability-disabled" => "Complete the Force/force-table block policy and verify tests confirm no related tools are exposed.",
                "hmi-plc-real-symbol-sync" => "Provide real PLC tag/DB member mappings for HMI templates and re-run PLC-HMI sync precheck.",
                "hmi-action-api-readback" => "Discover WinCC Unified event APIs on a temporary TIA V21 project, read back after applying, and retain SyntaxCheck evidence.",
                "temporary-tia-project-proof" => "Run temporary TIA project import, readback, and SyntaxCheck/compile diagnostics, and save the report path.",
                "delivery-package-sync-controlled" => "Wait for explicit approval before syncing the delivery package, then re-run the release suite.",
                _ => "Collect the evidence required by this gate and regenerate the readiness gate."
            };
        }
    }
}
