using System;
using System.IO;
using System.Linq;
using System.Security.Principal;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Temporary-project import preflight suite for Classic/Basic HMI.
    /// Performs pre-import checks and execution-plan generation only; does not connect to TIA Portal, create projects, or import files.
    /// </summary>
    public static class ClassicHmiTemporaryImportPreflightSuite
    {
        public static JsonObject Run(string workspaceRoot, string reportDirectory)
        {
            workspaceRoot = Path.GetFullPath(string.IsNullOrWhiteSpace(workspaceRoot) ? Directory.GetCurrentDirectory() : workspaceRoot);
            Directory.CreateDirectory(reportDirectory);
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var suiteDir = Path.Combine(reportDirectory, "preflight_" + stamp);
            var packageDir = Path.Combine(suiteDir, "classic_hmi_package");
            var plcDir = Path.Combine(suiteDir, "plc_xml");
            Directory.CreateDirectory(packageDir);
            Directory.CreateDirectory(plcDir);

            File.WriteAllText(Path.Combine(plcDir, "MotorTags.xml"), BuildPlcTagTableXml(), Encoding.UTF8);
            File.WriteAllText(Path.Combine(plcDir, "DB1_MotorData.xml"), BuildMotorDbXml(), Encoding.UTF8);
            var plcManifest = PlcSymbolManifestBuilder.BuildFromXmlPath(plcDir);
            var package = ClassicHmiMinimalPackageBuilder.WriteFiles(BuildClassicHmiPackageJson(), packageDir);
            var fileValidation = ClassicHmiMinimalPackageBuilder.ValidateFiles(packageDir);
            var syncValidation = ClassicHmiMinimalPackageBuilder.ValidateFilesWithPlcSymbols(packageDir, plcManifest["symbolNames"]?.ToJsonString() ?? "[]");

            var env = BuildEnvironmentPreflight();
            var importPlan = BuildImportPlan(package);
            var gates = new JsonArray(
                Gate("tia-public-api", "TIA V21 PublicAPI net48 available", env["publicApiExists"]?.GetValue<bool>() == true),
                Gate("tia-portal-exe", "TIA Portal V21 executable available", env["portalExeExists"]?.GetValue<bool>() == true),
                Gate("openness-group", "Current user belongs to Siemens TIA Openness group", env["opennessGroupDetected"]?.GetValue<bool>() == true),
                Gate("hmi-package-files", "Classic HMI package complete and XML parseable", fileValidation["ok"]?.GetValue<bool>() == true),
                Gate("plc-symbols", "PLC XML yields a symbol manifest", plcManifest["ok"]?.GetValue<bool>() == true),
                Gate("plc-hmi-sync", "All HMI ControllerTag entries exist in the PLC symbol manifest", syncValidation["ok"]?.GetValue<bool>() == true),
                Gate("import-order", "Import order confirmed: tag tables before screens", importPlan["ok"]?.GetValue<bool>() == true));

            var ok = gates.OfType<JsonObject>().All(x => x["ok"]?.GetValue<bool>() == true);
            var root = new JsonObject
            {
                ["timestamp"] = DateTime.Now.ToString("O"),
                ["mode"] = "classic-hmi-temporary-import-preflight",
                ["offlineOnly"] = true,
                ["ok"] = ok,
                ["workspaceRoot"] = workspaceRoot,
                ["suiteDirectory"] = suiteDir,
                ["safetyPolicy"] = new JsonObject
                {
                    ["tia"] = "Temporary import preflight: does not connect to TIA Portal, create projects, or import HMI/PLC objects.",
                    ["write"] = "Writes only preflight files and reports under the reports directory; does not modify any project, reference, or delivery package.",
                    ["apply"] = "Only after all gates pass may you proceed to the temporary-project import/readback/compile-diagnose chain; real projects still require explicit confirmation."
                },
                ["gates"] = gates,
                ["environment"] = env,
                ["plcManifest"] = plcManifest,
                ["package"] = package,
                ["fileValidation"] = fileValidation,
                ["syncValidation"] = syncValidation,
                ["importPlan"] = importPlan,
                ["blockedReasons"] = new JsonArray(gates.OfType<JsonObject>()
                    .Where(x => x["ok"]?.GetValue<bool>() != true)
                    .Select(x => JsonValue.Create(x["title"]?.ToString() ?? x["id"]?.ToString() ?? "unknown"))
                    .ToArray())
            };

            var jsonPath = Path.Combine(reportDirectory, "classic_hmi_temporary_import_preflight_" + stamp + ".json");
            var mdPath = Path.Combine(reportDirectory, "classic_hmi_temporary_import_preflight_" + stamp + ".md");
            File.WriteAllText(jsonPath, root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }), Encoding.UTF8);
            File.WriteAllText(mdPath, BuildMarkdown(root, jsonPath), Encoding.UTF8);
            root["jsonPath"] = jsonPath;
            root["markdownPath"] = mdPath;
            return root;
        }

        private static JsonObject BuildEnvironmentPreflight()
        {
            var publicApi = @"D:\app\TIA21\Portal V21\PublicAPI\V21\net48";
            var portalExe = @"D:\app\TIA21\Portal V21\Bin\Siemens.Automation.Portal.exe";
            var currentUser = "";
            var groupNames = Array.Empty<string>();
            try
            {
                var identity = WindowsIdentity.GetCurrent();
                currentUser = identity.Name;
                groupNames = identity.Groups?
                    .Select(g =>
                    {
                        try { return g.Translate(typeof(NTAccount)).Value; }
                        catch { return g.Value; }
                    })
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .ToArray() ?? Array.Empty<string>();
            }
            catch
            {
                groupNames = Array.Empty<string>();
            }

            var publicApiExists = Directory.Exists(publicApi);
            return new JsonObject
            {
                ["currentUser"] = currentUser,
                ["publicApiPath"] = publicApi,
                ["publicApiExists"] = publicApiExists,
                ["siemensEngineeringDllCount"] = publicApiExists ? Directory.GetFiles(publicApi, "Siemens.Engineering*.dll").Length : 0,
                ["portalExePath"] = portalExe,
                ["portalExeExists"] = File.Exists(portalExe),
                ["opennessGroupDetected"] = groupNames.Any(x => x.IndexOf("Siemens TIA Openness", StringComparison.OrdinalIgnoreCase) >= 0),
                ["tiaEngineerGroupDetected"] = groupNames.Any(x => x.IndexOf("Siemens TIA Engineer", StringComparison.OrdinalIgnoreCase) >= 0),
                ["matchedGroups"] = new JsonArray(groupNames
                    .Where(x => x.IndexOf("Siemens", StringComparison.OrdinalIgnoreCase) >= 0 || x.IndexOf("TIA", StringComparison.OrdinalIgnoreCase) >= 0)
                    .Select(x => JsonValue.Create(x))
                    .ToArray())
            };
        }

        private static JsonObject BuildImportPlan(JsonObject package)
        {
            var tagPath = package["tagTableXmlPath"]?.ToString() ?? "";
            var screenPath = package["screenXmlPath"]?.ToString() ?? "";
            var steps = new JsonArray(
                Step(1, "Create temporary TIA V21 project", "CreateProject(projectDirectory, projectName)", "Create the project only in a temporary directory."),
                Step(2, "Add temporary KTP700 Basic PN HMI", "AddHardwareCatalogDeviceWithProbe(...)", "Use temporary-project hardware only."),
                Step(3, "Import Classic HMI tag table first", "ImportHmiTagTable(\"HMI_RT_1\", \"\", tagTableXmlPath)", tagPath),
                Step(4, "Import Classic HMI screen second", "ImportHmiScreen(\"HMI_RT_1\", \"\", screenXmlPath)", screenPath),
                Step(5, "Read back HMI tags/screens/items", "GetHmiTagTables/GetHmiScreens/DescribeHmiTag/DescribeHmiScreenItem", "Verify tags, ControllerTag, dynamic bindings, and button events."),
                Step(6, "Compile/diagnose HMI where public API supports it", "DescribeService/InvokeService guarded compile discovery", "Discovery only until API is confirmed; never save a real project."),
                Step(7, "Save temporary project only after readback succeeds", "SaveProject()", "Temporary project only."));

            return new JsonObject
            {
                ["ok"] = File.Exists(tagPath) && File.Exists(screenPath),
                ["tagTableXmlPath"] = tagPath,
                ["screenXmlPath"] = screenPath,
                ["steps"] = steps,
                ["executionBlockedByDefault"] = true,
                ["recommendedCli"] = "TiaMcpServer.exe --tia-major-version 21 --project-directory <temp> --project-name <probe> --probe-ktp700-basic-hmi-import",
                ["note"] = "This preflight generates an execution plan only; actual execution should import the emitted tag table and screen XML into a temporary project and verify via readback."
            };
        }

        private static JsonObject Gate(string id, string title, bool ok)
        {
            return new JsonObject { ["id"] = id, ["title"] = title, ["ok"] = ok };
        }

        private static JsonObject Step(int order, string title, string tool, string evidence)
        {
            return new JsonObject
            {
                ["order"] = order,
                ["title"] = title,
                ["tool"] = tool,
                ["evidence"] = evidence
            };
        }

        private static string BuildClassicHmiPackageJson()
        {
            return @"{
  ""Name"": ""Classic_Motor_TemporaryImportPreflight"",
  ""TagTable"": {
    ""Name"": ""Motor_HMI_Tags"",
    ""Tags"": [
      {""Name"":""Motor_Start"",""DataType"":""Bool"",""Length"":""1"",""Connection"":""HMI_Connection_1"",""PlcTag"":""DB1_MotorData.Motor.Start""},
      {""Name"":""Motor_Run"",""DataType"":""Bool"",""Length"":""1"",""Connection"":""HMI_Connection_1"",""PlcTag"":""DB1_MotorData.Motor.Run""},
      {""Name"":""Speed_Set"",""DataType"":""Int"",""Length"":""2"",""Connection"":""HMI_Connection_1"",""PlcTag"":""DB1_MotorData.SpeedSet""}
    ]
  },
  ""ScreenDesign"": {
    ""Screen"": {""Name"":""Motor_Main"",""Width"":640,""Height"":480},
    ""Items"": [
      {""Type"":""Text"",""Name"":""Title"",""Left"":20,""Top"":20,""Width"":260,""Height"":36,""Text"":{""zh-CN"":""Motor Control""}},
      {""Type"":""Button"",""Name"":""Btn_Start"",""Left"":20,""Top"":82,""Width"":130,""Height"":46,""Text"":{""zh-CN"":""Start""},""Actions"":[
        {""Event"":""Press"",""ActionKind"":""SetBit"",""TargetTag"":""Motor_Start""},
        {""Event"":""Release"",""ActionKind"":""ResetBit"",""TargetTag"":""Motor_Start""}
      ]},
      {""Type"":""Lamp"",""Name"":""Lamp_Run"",""Left"":180,""Top"":86,""Width"":42,""Height"":42,""Tag"":""Motor_Run""},
      {""Type"":""IOField"",""Name"":""IO_Speed"",""Left"":20,""Top"":154,""Width"":140,""Height"":38,""ProcessValueTag"":""Speed_Set""}
    ]
  }
}";
        }

        private static string BuildPlcTagTableXml()
        {
            return @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document><SW.Tags.PlcTagTable ID=""0""><AttributeList><Name>MotorTags</Name></AttributeList><ObjectList>
<SW.Tags.PlcTag ID=""1"" CompositionName=""Tags""><AttributeList><DataTypeName>Bool</DataTypeName><LogicalAddress>%M0.0</LogicalAddress><Name>Motor_Start</Name></AttributeList></SW.Tags.PlcTag>
<SW.Tags.PlcTag ID=""2"" CompositionName=""Tags""><AttributeList><DataTypeName>Bool</DataTypeName><LogicalAddress>%M0.2</LogicalAddress><Name>Motor_Run</Name></AttributeList></SW.Tags.PlcTag>
</ObjectList></SW.Tags.PlcTagTable></Document>";
        }

        private static string BuildMotorDbXml()
        {
            return @"<?xml version=""1.0"" encoding=""utf-8""?>
<Document><SW.Blocks.GlobalDB ID=""0""><AttributeList><Interface><Sections xmlns=""http://www.siemens.com/automation/Openness/SW/Interface/v5""><Section Name=""Static"">
<Member Name=""Motor"" Datatype=""&quot;UDT_Motor&quot;""><Member Name=""Start"" Datatype=""Bool"" /><Member Name=""Run"" Datatype=""Bool"" /></Member>
<Member Name=""SpeedSet"" Datatype=""Int"" />
</Section></Sections></Interface><Name>DB1_MotorData</Name><Number>1</Number><ProgrammingLanguage>DB</ProgrammingLanguage></AttributeList></SW.Blocks.GlobalDB></Document>";
        }

        private static string BuildMarkdown(JsonObject root, string jsonPath)
        {
            var md = new StringBuilder();
            md.AppendLine("# Classic HMI Temporary Import Preflight");
            md.AppendLine();
            md.AppendLine("Generated: " + root["timestamp"]);
            md.AppendLine("JSON: " + jsonPath);
            md.AppendLine();
            md.AppendLine("## Safety");
            md.AppendLine("- Preflight does not connect to TIA Portal, create projects, or import HMI/PLC objects.");
            md.AppendLine("- Writes only preflight files and reports under the reports directory; does not modify any project, reference, or delivery package.");
            md.AppendLine();
            md.AppendLine("## Summary");
            md.AppendLine("- OK: " + root["ok"]);
            md.AppendLine("- Suite directory: " + root["suiteDirectory"]);
            md.AppendLine();
            md.AppendLine("## Gates");
            foreach (var node in root["gates"] as JsonArray ?? new JsonArray())
            {
                if (node is not JsonObject gate) continue;
                md.AppendLine("- " + gate["title"] + ": " + (gate["ok"]?.GetValue<bool>() == true ? "PASS" : "FAIL"));
            }
            md.AppendLine();
            md.AppendLine("## Import Plan");
            foreach (var node in root["importPlan"]?["steps"] as JsonArray ?? new JsonArray())
            {
                if (node is not JsonObject step) continue;
                md.AppendLine("- " + step["order"] + ". " + step["title"] + " -> `" + step["tool"] + "`");
            }
            return md.ToString();
        }
    }
}
