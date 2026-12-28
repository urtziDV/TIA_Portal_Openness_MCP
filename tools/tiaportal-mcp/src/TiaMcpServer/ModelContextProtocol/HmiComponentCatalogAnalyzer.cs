using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace TiaMcpServer.ModelContextProtocol
{
    public static class HmiComponentCatalogAnalyzer
    {
        private static readonly (string Id, string Title, string[] Needles)[] ComponentRules =
        {
            ("layout", "Layout Framework", new[] { "Screenlayout", "Header", "Navigation", "SubNavigation", "ThirdNavigation" }),
            ("dashboard", "Dashboard & Overview", new[] { "Dashboard", "Overview", "Tile", "Value Overview", "ListView" }),
            ("popup", "Popups & Option Panels", new[] { "Popup", "OptionPanel", "Option Panel", "Alerts", "Parameter Settings" }),
            ("notification", "Notifications & Alarms", new[] { "Notification", "Alarm", "Warning", "Error", "Alerts" }),
            ("command", "Commands & Function Panels", new[] { "Function Panel", "Functions", "Command", "Button" }),
            ("wizard", "Wizard Steps", new[] { "Wizard", "Progress", "Steps" }),
            ("value-input", "Value Input & Steppers", new[] { "ValueStepper", "IO", "Parameter", "Setting" }),
            ("chart", "Charts & Trends", new[] { "PieChart", "Trend", "Chart" }),
            ("status-graphic", "Status Graphics", new[] { "Graphics", "NoError", "Error", "Ok", "NotOk", "Status" }),
            ("machine-module", "Machine Modules", new[] { "Machine_Modules", "Module", "Motor", "Drive" })
        };

        private static readonly (string Id, string Title, string[] Needles, string SafePolicy)[] EventRules =
        {
            ("navigate", "Screen Navigation", new[] { "Navigation", "Navigate", "Screen" }, "Switches screens only; does not write to PLC."),
            ("open-popup", "Open Popup", new[] { "Popup", "OptionPanel", "Open" }, "Opens a popup or parameter panel only; parameter writes must go through a confirm button."),
            ("close-popup", "Close Popup", new[] { "Close", "Cancel", "Back" }, "Closing a popup does not write to PLC."),
            ("set-bit", "Momentary Command Bit", new[] { "SetBitInTag", "Cmd_", "Start", "Stop", "Reset" }, "May only bind to verified PLC command tags; never invent M bits."),
            ("set-value", "Parameter Write", new[] { "ValueStepper", "Parameter", "SetValue", "Write" }, "Online writes should have permission checks, range checks, confirmation, and error feedback."),
            ("wizard-step", "Wizard Previous/Next Step", new[] { "Wizard", "Next", "Previous", "Step" }, "Wizard events only update internal HMI workflow state; final write is confirmed in one place."),
            ("acknowledge", "Alarm Acknowledge", new[] { "Alarm", "Acknowledge", "Notification_OK" }, "Alarm acknowledgment should use the WinCC alarm service instead of directly modifying PLC alarm bits.")
        };

        public static JsonObject Analyze(string globalLibraryProbeJsonPath, string templateDirectory)
        {
            var root = new JsonObject
            {
                ["timestamp"] = DateTime.Now.ToString("O"),
                ["globalLibraryProbeJsonPath"] = globalLibraryProbeJsonPath,
                ["templateDirectory"] = templateDirectory,
                ["safetyPolicy"] = new JsonObject
                {
                    ["mode"] = "Offline analysis: reads only global library probe reports and local HMI templates.",
                    ["tia"] = "Does not connect to TIA Portal, open projects, or import global library objects.",
                    ["write"] = "Does not modify reference projects, global libraries, watch tables, force tables, or delivery packages.",
                    ["binding"] = "HMI control bindings must be verified against PLC tags, DB members, or explicit HMI internal tags; never invent M bits."
                }
            };

            var libraryPaths = LoadLibraryPaths(globalLibraryProbeJsonPath);
            var templateFacts = LoadTemplateFacts(templateDirectory);
            var componentCatalog = BuildComponentCatalog(libraryPaths, templateFacts);
            var eventCatalog = BuildEventCatalog(libraryPaths, templateFacts);

            root["libraryPathCount"] = libraryPaths.Count;
            root["templateCount"] = templateFacts.Count;
            root["componentCatalog"] = componentCatalog;
            root["eventCatalog"] = eventCatalog;
            root["templateCoverage"] = BuildTemplateCoverage(componentCatalog, eventCatalog, templateFacts);
            root["recommendedScreenBlueprint"] = BuildRecommendedBlueprint();
            root["nextImplementationSteps"] = BuildNextSteps(componentCatalog, eventCatalog);
            root["ok"] = File.Exists(globalLibraryProbeJsonPath) && Directory.Exists(templateDirectory) && libraryPaths.Count > 0 && templateFacts.Count > 0;

            return root;
        }

        public static string BuildMarkdown(JsonObject root, string jsonPath)
        {
            var md = new StringBuilder();
            md.AppendLine("# HMI Component Catalog");
            md.AppendLine();
            md.AppendLine("Generated: " + root["timestamp"]);
            md.AppendLine("JSON: " + jsonPath);
            md.AppendLine();
            md.AppendLine("## Safety");
            md.AppendLine("- Offline analysis only: does not connect to TIA, modify reference projects, or sync delivery packages.");
            md.AppendLine("- All HMI control bindings must ultimately be verified against PLC tags/DB members or explicit HMI internal tags.");
            md.AppendLine("- Online monitoring is read-only; force tables and online modification remain forbidden.");
            md.AppendLine();

            md.AppendLine("## Component Catalog");
            if (root["componentCatalog"] is JsonArray components)
            {
                foreach (var node in components.OfType<JsonObject>())
                {
                    md.AppendLine("- " + node["title"] + ": libraryHits=" + node["libraryHitCount"] + ", templateHits=" + node["templateHitCount"] + ", status=" + node["status"]);
                    var samples = node["sampleLibraryPaths"] as JsonArray ?? new JsonArray();
                    foreach (var sample in samples.Take(3))
                    {
                        md.AppendLine("  - " + sample);
                    }
                }
            }
            md.AppendLine();

            md.AppendLine("## Event Catalog");
            if (root["eventCatalog"] is JsonArray events)
            {
                foreach (var node in events.OfType<JsonObject>())
                {
                    md.AppendLine("- " + node["title"] + ": libraryHints=" + node["libraryHintCount"] + ", templateActions=" + node["templateActionCount"]);
                    md.AppendLine("  - safety: " + node["safePolicy"]);
                }
            }
            md.AppendLine();

            md.AppendLine("## Template Coverage");
            if (root["templateCoverage"] is JsonArray coverage)
            {
                foreach (var node in coverage.OfType<JsonObject>())
                {
                    md.AppendLine("- " + node["templateName"] + ": " + node["summary"]);
                }
            }
            md.AppendLine();

            md.AppendLine("## Recommended Screen Blueprint");
            if (root["recommendedScreenBlueprint"] is JsonArray blueprint)
            {
                foreach (var node in blueprint.OfType<JsonObject>())
                {
                    md.AppendLine("- " + node["area"] + ": " + node["components"] + " - " + node["purpose"]);
                }
            }
            md.AppendLine();

            md.AppendLine("## Next Implementation Steps");
            if (root["nextImplementationSteps"] is JsonArray steps)
            {
                foreach (var step in steps)
                {
                    md.AppendLine("- " + step);
                }
            }

            return md.ToString();
        }

        public static void WriteReports(JsonObject root, string reportDir)
        {
            Directory.CreateDirectory(reportDir);
            var stamp = DateTime.Now.ToString("yyyyMMdd_HHmmss");
            var jsonPath = Path.Combine(reportDir, "hmi_component_catalog_" + stamp + ".json");
            var mdPath = Path.Combine(reportDir, "hmi_component_catalog_" + stamp + ".md");
            File.WriteAllText(jsonPath, root.ToJsonString(new JsonSerializerOptions
            {
                WriteIndented = true,
                Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping
            }), Encoding.UTF8);
            File.WriteAllText(mdPath, BuildMarkdown(root, jsonPath), Encoding.UTF8);
        }

        private static List<string> LoadLibraryPaths(string path)
        {
            var paths = new List<string>();
            if (!File.Exists(path)) return paths;

            var json = JsonNode.Parse(File.ReadAllText(path, Encoding.UTF8)) as JsonObject;
            var probe = json?["probe"] as JsonObject;
            foreach (var key in new[] { "masterCopies", "libraryTypes" })
            {
                if (probe?[key] is not JsonArray arr) continue;
                paths.AddRange(arr.Select(x => x?.ToString() ?? "").Where(x => !string.IsNullOrWhiteSpace(x)));
            }

            return paths.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(x => x, StringComparer.OrdinalIgnoreCase).ToList();
        }

        private static List<TemplateFact> LoadTemplateFacts(string templateDirectory)
        {
            var facts = new List<TemplateFact>();
            if (!Directory.Exists(templateDirectory)) return facts;

            foreach (var file in Directory.EnumerateFiles(templateDirectory, "*.json").OrderBy(x => x, StringComparer.OrdinalIgnoreCase))
            {
                try
                {
                    var json = JsonNode.Parse(File.ReadAllText(file, Encoding.UTF8)) as JsonObject;
                    if (json == null) continue;

                    var fact = new TemplateFact
                    {
                        File = file,
                        TemplateName = json["TemplateName"]?.ToString() ?? Path.GetFileNameWithoutExtension(file),
                        Purpose = json["Purpose"]?.ToString() ?? ""
                    };

                    if (json["Components"] is JsonArray components)
                    {
                        fact.Components.AddRange(components.OfType<JsonObject>().Select(x => x["Kind"]?.ToString() ?? x["Name"]?.ToString() ?? "").Where(x => !string.IsNullOrWhiteSpace(x)));
                    }

                    if (json["Items"] is JsonArray items)
                    {
                        foreach (var itemNode in items.OfType<JsonObject>())
                        {
                            fact.ItemTypes.Add(itemNode["Type"]?.ToString() ?? "");
                            fact.ItemNames.Add(itemNode["Name"]?.ToString() ?? "");
                            if (itemNode["Actions"] is JsonArray actions)
                            {
                                foreach (var action in actions.OfType<JsonObject>())
                                {
                                    fact.Events.Add(action["Event"]?.ToString() ?? "");
                                    fact.Scripts.Add(action["Script"]?.ToString() ?? "");
                                }
                            }
                        }
                    }

                    if (json["Events"] is JsonArray events)
                    {
                        fact.Events.AddRange(events.OfType<JsonObject>().Select(x => x["Event"]?.ToString() ?? x["Kind"]?.ToString() ?? "").Where(x => !string.IsNullOrWhiteSpace(x)));
                    }

                    facts.Add(fact);
                }
                catch (Exception ex)
                {
                    facts.Add(new TemplateFact
                    {
                        File = file,
                        TemplateName = Path.GetFileNameWithoutExtension(file),
                        Purpose = "Parse error: " + ex.Message
                    });
                }
            }

            return facts;
        }

        private static JsonArray BuildComponentCatalog(List<string> libraryPaths, List<TemplateFact> templateFacts)
        {
            var result = new JsonArray();
            foreach (var rule in ComponentRules)
            {
                var libraryHits = libraryPaths.Where(path => ContainsAny(path, rule.Needles)).ToList();
                var templateHits = templateFacts.Where(t => t.ContainsAny(rule.Needles)).Select(t => t.TemplateName).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                result.Add(new JsonObject
                {
                    ["id"] = rule.Id,
                    ["title"] = rule.Title,
                    ["libraryHitCount"] = libraryHits.Count,
                    ["templateHitCount"] = templateHits.Count,
                    ["status"] = templateHits.Count > 0 ? "covered-by-current-templates" : libraryHits.Count > 0 ? "candidate-from-global-library" : "not-found",
                    ["sampleLibraryPaths"] = new JsonArray(libraryHits.Take(8).Select(x => JsonValue.Create(x)).ToArray()),
                    ["coveredTemplates"] = new JsonArray(templateHits.Select(x => JsonValue.Create(x)).ToArray())
                });
            }

            return result;
        }

        private static JsonArray BuildEventCatalog(List<string> libraryPaths, List<TemplateFact> templateFacts)
        {
            var result = new JsonArray();
            foreach (var rule in EventRules)
            {
                var libraryHits = libraryPaths.Where(path => ContainsAny(path, rule.Needles)).ToList();
                var templateActionCount = templateFacts.Sum(t => t.CountEventHints(rule.Needles));
                result.Add(new JsonObject
                {
                    ["id"] = rule.Id,
                    ["title"] = rule.Title,
                    ["libraryHintCount"] = libraryHits.Count,
                    ["templateActionCount"] = templateActionCount,
                    ["safePolicy"] = rule.SafePolicy,
                    ["sampleLibraryPaths"] = new JsonArray(libraryHits.Take(6).Select(x => JsonValue.Create(x)).ToArray())
                });
            }

            return result;
        }

        private static JsonArray BuildTemplateCoverage(JsonArray componentCatalog, JsonArray eventCatalog, List<TemplateFact> templateFacts)
        {
            var result = new JsonArray();
            var componentNames = ComponentRules.Select(x => x.Title).ToArray();
            var eventNames = EventRules.Select(x => x.Title).ToArray();
            foreach (var fact in templateFacts)
            {
                var coveredComponents = ComponentRules.Where(rule => fact.ContainsAny(rule.Needles)).Select(rule => rule.Title).ToList();
                var coveredEvents = EventRules.Where(rule => fact.CountEventHints(rule.Needles) > 0).Select(rule => rule.Title).ToList();
                var missingComponents = componentNames.Except(coveredComponents).Take(5).ToList();
                var missingEvents = eventNames.Except(coveredEvents).Take(4).ToList();
                result.Add(new JsonObject
                {
                    ["templateName"] = fact.TemplateName,
                    ["file"] = fact.File,
                    ["coveredComponents"] = new JsonArray(coveredComponents.Select(x => JsonValue.Create(x)).ToArray()),
                    ["coveredEvents"] = new JsonArray(coveredEvents.Select(x => JsonValue.Create(x)).ToArray()),
                    ["recommendedComponentGaps"] = new JsonArray(missingComponents.Select(x => JsonValue.Create(x)).ToArray()),
                    ["recommendedEventGaps"] = new JsonArray(missingEvents.Select(x => JsonValue.Create(x)).ToArray()),
                    ["summary"] = $"components={coveredComponents.Count}, events={coveredEvents.Count}, recommendedGaps={missingComponents.Count + missingEvents.Count}"
                });
            }

            return result;
        }

        private static JsonArray BuildRecommendedBlueprint()
        {
            return new JsonArray
            {
                new JsonObject { ["area"] = "Top bar", ["components"] = "Header + status pill + current user/time", ["purpose"] = "Establish consistent branding and runtime status entry." },
                new JsonObject { ["area"] = "Main navigation", ["components"] = "MainNavigation + SubNavigation", ["purpose"] = "Organize screens by overview, devices, alarms, parameters, and diagnostics." },
                new JsonObject { ["area"] = "Overview area", ["components"] = "Dashboard Tiles + Value Overview + Status Graphics", ["purpose"] = "Quickly surface key states such as running, auto, fault, throughput, and speed." },
                new JsonObject { ["area"] = "Device card", ["components"] = "Machine Module + Function Panel", ["purpose"] = "Expose status, commands, and detail-navigation events for each device." },
                new JsonObject { ["area"] = "Parameter area", ["components"] = "ValueStepper + OptionPanel + Confirm/Cancel", ["purpose"] = "Provide range checks, confirmation, cancel, and error messages for parameter entry." },
                new JsonObject { ["area"] = "Alarm area", ["components"] = "Notification + Alarm/Alert Popup", ["purpose"] = "Present alarm summary, acknowledge entry, and detail popup in layers." },
                new JsonObject { ["area"] = "Wizard area", ["components"] = "Wizard + Progress Indicator", ["purpose"] = "Support changeover, jog, and commissioning workflows step by step." }
            };
        }

        private static JsonArray BuildNextSteps(JsonArray componentCatalog, JsonArray eventCatalog)
        {
            return new JsonArray
            {
                "Expand existing templates into component contracts such as Header, Navigation, Dashboard, CommandPanel, AlarmBanner, PopupLauncher, and ValueStepper.",
                "Declare Event, ActionKind, and TargetTag or TargetScreen for every button event, and validate that the corresponding tag exists in RequiredTags during precheck.",
                "Add Min/Max/Unit/ConfirmRequired/ErrorTag fields to parameter-write controls to avoid raw HMI-to-PLC writes.",
                "Add PLC/HMI sync validation before applying templates: generate a report only (do not write to the project) when PLC tags or DB members are unverified.",
                "Use reference global library paths only for layout and component naming; actual project writes must be verified by TIA readback, compile, and HMI export."
            };
        }

        private static bool ContainsAny(string value, IEnumerable<string> needles)
        {
            return needles.Any(needle => value.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0);
        }

        private sealed class TemplateFact
        {
            public string File { get; set; } = "";
            public string TemplateName { get; set; } = "";
            public string Purpose { get; set; } = "";
            public List<string> Components { get; } = new List<string>();
            public List<string> ItemTypes { get; } = new List<string>();
            public List<string> ItemNames { get; } = new List<string>();
            public List<string> Events { get; } = new List<string>();
            public List<string> Scripts { get; } = new List<string>();

            public bool ContainsAny(IEnumerable<string> needles)
            {
                var joined = string.Join(" ", new[] { TemplateName, Purpose }.Concat(Components).Concat(ItemTypes).Concat(ItemNames).Concat(Events).Concat(Scripts));
                return HmiComponentCatalogAnalyzer.ContainsAny(joined, needles);
            }

            public int CountEventHints(IEnumerable<string> needles)
            {
                var values = Events.Concat(Scripts).ToList();
                return values.Count(value => HmiComponentCatalogAnalyzer.ContainsAny(value, needles));
            }
        }
    }
}
