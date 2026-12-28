using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.Json.Nodes;
using TiaMcpServer.ModelContextProtocol;

// -----------------------------------------------------------------------------
//  The "execution JSON check" must not be a tautology restating known facts.
//
//  HmiTemplateLayoutAnalyzer previously accepted an optional delegate; when omitted
//  it degraded to:
//      executionJsonChecked = items.Length > 0 && errors.Count == 0
//  Because that condition already contained errors.Count == 0, it could never add
//  a new error - it simply relabeled "no prior errors" as "checked".
//
//  Two critical callers went through that no-op path:
//   1) MCP tool AnalyzeUnifiedHmiTemplateLayout (which promises "execution JSON shape");
//   2) OfflineReleaseValidationSuite (which reported ok=true without ever building execution JSON).
//
//  The fix makes the delegate required (compile-time guard) and places the real check
//  ExecutionJsonBuilds on the analyzer itself. These tests pin both runtime behavior
//  and API shape so an optional `= null` default cannot silently creep back in.
//
//  Fully offline: no TIA Portal, only temporary template JSON files.
// -----------------------------------------------------------------------------
internal static class HmiTemplateLayoutExecutionCheckTests
{
    /// <summary>A layout-clean template: valid dimensions, items within bounds, unique names.</summary>
    private const string CleanTemplate = @"{
  ""TemplateName"": ""ExecCheckClean"",
  ""DesignSystem"": { ""Name"": ""T"", ""Palette"": { ""a"":""#1"",""b"":""#2"",""c"":""#3"",""d"":""#4"",""e"":""#5"",""f"":""#6"" }, ""Layout"": { ""Grid"": 8 } },
  ""Screen"": { ""Width"": 800, ""Height"": 480 },
  ""Items"": [
    { ""Name"": ""Title"", ""Type"": ""Text"", ""Left"": 16, ""Top"": 16, ""Width"": 300, ""Height"": 40 },
    { ""Name"": ""Start"", ""Type"": ""Button"", ""Left"": 16, ""Top"": 80, ""Width"": 120, ""Height"": 48 }
  ]
}";

    public static void Run(Action<bool, string> check)
    {
        var dir = Path.Combine(Path.GetTempPath(), "tia_hmi_exec_check_" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // -- 1. API shape: delegate parameter must be required --
            foreach (var name in new[] { "AnalyzeFile", "AnalyzeDirectory" })
            {
                var method = typeof(HmiTemplateLayoutAnalyzer).GetMethod(name, BindingFlags.Public | BindingFlags.Static);
                check(method != null, "can locate HmiTemplateLayoutAnalyzer." + name);
                var parameter = method?.GetParameters().FirstOrDefault(x => x.Name == "executionJsonCheck");
                check(parameter != null, name + " still exposes executionJsonCheck parameter");
                check(parameter != null && !parameter.IsOptional,
                    name + ".executionJsonCheck must not be optional (prevents reviving the no-op path)");
            }

            var cleanFile = Path.Combine(dir, "unified_clean.json");
            File.WriteAllText(cleanFile, CleanTemplate, Encoding.UTF8);

            // Passing null explicitly must throw rather than silently skipping the check.
            check(Throws<ArgumentNullException>(() => HmiTemplateLayoutAnalyzer.AnalyzeFile(cleanFile, null!)),
                "passing null delegate throws ArgumentNullException instead of skipping the check");

            // -- 2. Real check catches failures: clean layout whose execution JSON fails to build --
            // Add a non-object entry to Items: layout QA skips it via OfType<JsonObject>(), so layout
            // has zero errors while execution JSON item count mismatches the template item count.
            var mismatchFile = Path.Combine(dir, "unified_mismatch.json");
            var mismatchRoot = JsonNode.Parse(CleanTemplate)!.AsObject();
            (mismatchRoot["Items"] as JsonArray)!.Add(JsonValue.Create("not-an-object"));
            File.WriteAllText(mismatchFile, mismatchRoot.ToJsonString(), Encoding.UTF8);

            check(!HmiTemplateLayoutAnalyzer.ExecutionJsonBuilds(mismatchFile),
                "ExecutionJsonBuilds returns false when execution JSON item count mismatches template");

            var mismatchRow = HmiTemplateLayoutAnalyzer.AnalyzeFile(mismatchFile, HmiTemplateLayoutAnalyzer.ExecutionJsonBuilds);
            var mismatchErrors = mismatchRow["errors"] as JsonArray ?? new JsonArray();
            check(!mismatchErrors.Any(x => (x?.ToString() ?? "").StartsWith("json-parse-error")
                                        || (x?.ToString() ?? "").StartsWith("missing-screen")
                                        || (x?.ToString() ?? "").StartsWith("item-out-of-screen")
                                        || (x?.ToString() ?? "").StartsWith("duplicate-item-name")),
                "template is clean at the layout level (which is why the old tautology passed it)");
            check(mismatchErrors.Any(x => (x?.ToString() ?? "").StartsWith("execution-json-build-failed")),
                "execution JSON build failure must report execution-json-build-failed");
            check(string.Equals(mismatchRow["status"]?.ToString(), "fail", StringComparison.OrdinalIgnoreCase),
                "template failing execution JSON check must not report pass");
            check(mismatchRow["executionJsonChecked"]?.GetValue<bool>() == false,
                "executionJsonChecked must truthfully report false");

            var dirResult = HmiTemplateLayoutAnalyzer.AnalyzeDirectory(dir, HmiTemplateLayoutAnalyzer.ExecutionJsonBuilds);
            check(dirResult["ok"]?.GetValue<bool>() == false,
                "directory-level ok must be false when any template fails execution JSON check");

            // -- 3. Reverse sentinels: clean template + passing delegate still passes --
            var cleanRow = HmiTemplateLayoutAnalyzer.AnalyzeFile(cleanFile, HmiTemplateLayoutAnalyzer.ExecutionJsonBuilds);
            check(string.Equals(cleanRow["status"]?.ToString(), "pass", StringComparison.OrdinalIgnoreCase),
                "[sentinel] clean template with real check still passes");
            check(cleanRow["executionJsonChecked"]?.GetValue<bool>() == true,
                "[sentinel] executionJsonChecked is true when real check passes");
            check(!(cleanRow["errors"] as JsonArray ?? new JsonArray()).Any(),
                "[sentinel] clean template produces no spurious errors");
            check(HmiTemplateLayoutAnalyzer.AnalyzeFile(cleanFile, _ => true)["status"]?.ToString() == "pass",
                "[sentinel] custom delegate returning true behaves unchanged");

            // [sentinel] exception thrown by delegate maps to execution-json-build-failed.
            var throwRow = HmiTemplateLayoutAnalyzer.AnalyzeFile(cleanFile, _ => throw new InvalidOperationException("boom"));
            check(string.Equals(throwRow["status"]?.ToString(), "fail", StringComparison.OrdinalIgnoreCase)
                  && (throwRow["errors"] as JsonArray ?? new JsonArray())
                        .Any(x => (x?.ToString() ?? "").Contains("boom")),
                "[sentinel] delegate throwing an exception reports failure instead of passing");
        }
        finally
        {
            try { Directory.Delete(dir, true); } catch { /* ignore temp cleanup errors */ }
        }
    }

    private static bool Throws<T>(Action action) where T : Exception
    {
        try { action(); return false; }
        catch (T) { return true; }
        catch { return false; }
    }
}
