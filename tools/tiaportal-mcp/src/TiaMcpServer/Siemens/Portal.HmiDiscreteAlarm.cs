using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using TiaMcpServer.ModelContextProtocol;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// Partial: WinCC Unified **Discrete alarms**.
    ///
    /// Fills the gap left by Export/ImportAlarmClasses and ImportAlarmTextLists (which could not create
    /// individual alarms, leaving HmiAlarmControl empty at runtime).
    ///
    /// ── V21 Openness shape (confirmed from Siemens.Engineering.WinCCUnified.xml) ──
    ///   HmiSoftware.DiscreteAlarms : HmiDiscreteAlarmComposition
    ///   HmiDiscreteAlarmComposition.Create(String) / Find(String)
    ///   HmiDiscreteAlarm.TriggerBitAddress          <- read-only composite "tag.bit"
    ///   HmiDiscreteAlarm.RaisedStateTagBitNumber    <- bit index in trigger tag
    ///   HmiDiscreteAlarm.TriggerMode                <- OnRisingEdge / OnFallingEdge
    ///   AlarmBase.EventText / .AlarmClass / .Priority / .Origin / .Area
    ///
    /// Uses reflection rather than strong types so one source builds for both V20 and V21.
    /// Every written property is read back and compared; unreadable values fail explicitly (meta.success=false).
    /// </summary>
    public partial class Portal
    {
        public ResponseMessage EnsureUnifiedHmiDiscreteAlarm(
            string hmiSoftwarePath, string alarmName, string eventText,
            string triggerTag, int bitNumber, string alarmClass, string triggerMode)
        {
            // Pre-check before writing a single byte so invalid inputs that setters accept silently fail cleanly.
            string? canonicalClass = null;
            string? classCheckNote = null;
            if (!IsProjectNull())
            {
                string? rejection;
                try { rejection = PrecheckDiscreteAlarm(hmiSoftwarePath, alarmName, triggerTag, bitNumber, alarmClass, out canonicalClass, out classCheckNote); }
                catch (Exception ex)
                {
                    // Do not treat a failing pre-check as passed.
                    var inner = ex is System.Reflection.TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                    rejection = $"pre-check could not complete ({inner.GetType().Name}: {inner.Message})";
                }
                if (rejection != null)
                {
                    return new ResponseMessage
                    {
                        Message = $"Alarm '{alarmName}' was not written: {rejection}. Project was not modified.",
                        Meta = new JsonObject
                        {
                            ["timestamp"] = DateTime.Now, ["tool"] = "EnsureUnifiedHmiDiscreteAlarm", ["success"] = false,
                            ["rejectedBy"] = "precheck (nothing written)", ["reason"] = rejection,
                        }
                    };
                }
            }

            return RunHmiStepTool("EnsureUnifiedHmiDiscreteAlarm", meta =>
            {
                var sw = ResolveHmiSoftwareOrThrow(hmiSoftwarePath);

                var alarms = TryGetPropertyValue(sw, "DiscreteAlarms");
                if (alarms == null)
                    throw new InvalidOperationException(
                        $"Could not access DiscreteAlarms collection (hmiType={sw.GetType().FullName}). " +
                        "Classic HMI (Comfort/KTP) does not have this collection; this tool supports WinCC Unified only.");

                var existing = TryFindByNameInCollection(sw, new[] { "DiscreteAlarms" }, alarmName);
                string action = "exists";
                object? alarm = existing;
                if (alarm == null)
                {
                    alarm = TryCreateNamedEngineeringObject(alarms, alarmName, out var createError);
                    if (alarm == null)
                        throw new InvalidOperationException(createError ?? $"Create failed on {alarms.GetType().FullName}.");
                    action = "created";
                }

                // ---- Write each field and read back to verify ----
                var writes = new JsonArray();
                var unverified = new List<string>();

                void Apply(string label, object? value, params string[] candidateNames)
                {
                    if (value == null) return;
                    string? hitName = null;
                    var reasons = new List<string>();
                    foreach (var n in candidateNames)
                    {
                        // Write with explicit error reason so out-of-range values aren't disguised as missing properties.
                        if (!TrySetPropertyWithReason(alarm!, n, value, out var why)) { reasons.Add($"{n}: {why}"); continue; }
                        hitName = n;
                        break;
                    }
                    if (hitName == null)
                    {
                        writes.Add(new JsonObject { ["item"] = label, ["written"] = false, ["reason"] = "could not write: " + string.Join("; ", reasons) });
                        unverified.Add(label);
                        return;
                    }
                    var back = TryGetPropertyValue(alarm!, hitName);
                    string expected = value.ToString() ?? "";
                    string actual = back?.ToString() ?? "";
                    bool ok = string.Equals(expected, actual, StringComparison.Ordinal);
                    writes.Add(new JsonObject
                    {
                        ["item"] = label, ["property"] = hitName, ["written"] = true,
                        ["expected"] = expected, ["readBack"] = actual, ["verified"] = ok,
                    });
                    if (!ok) unverified.Add($"{label} (wrote '{expected}', read back '{actual}')");
                }

                // Verified on real hardware:
                //   - TriggerBitAddress is read-only (CanWrite=False); write RaisedStateTag + RaisedStateTagBitNumber.
                //   - EventText is MultilingualText (property read-only); write EventText.Items[].Text.
                ApplyMultilingual(alarm!, "EventText", eventText, writes, unverified);
                Apply("triggerTag", string.IsNullOrWhiteSpace(triggerTag) ? null : triggerTag, "RaisedStateTag");
                // bitNumber=-1 means leave unchanged (avoid accidentally resetting bit 15 to bit 0 when editing text).
                Apply("bitNumber", bitNumber >= 0 ? (object)(uint)bitNumber : null, "RaisedStateTagBitNumber");
                Apply("alarmClass", string.IsNullOrWhiteSpace(alarmClass) ? null : (canonicalClass ?? alarmClass), "AlarmClass");
                if (!string.IsNullOrWhiteSpace(triggerMode))
                    ApplyEnum(alarm!, "TriggerMode", triggerMode, writes, unverified);

                // TriggerBitAddress is read-only, so it acts as an independent cross-check of tag + bitNumber.
                meta["triggerBitAddress"] = TryGetPropertyValue(alarm!, "TriggerBitAddress")?.ToString() ?? "";
                meta["action"] = action;
                meta["alarmType"] = alarm!.GetType().FullName;
                meta["writes"] = writes;
                meta["allWritesVerified"] = unverified.Count == 0;
                meta["alarmClassVerified"] = classCheckNote == null;
                if (classCheckNote != null) meta["alarmClassPrecheckNote"] = classCheckNote;

                if (unverified.Count > 0)
                {
                    // Must throw so RunHmiStepTool never reports Success on a half-verified write.
                    throw new InvalidOperationException(
                        $"Alarm '{alarmName}' {action}, but {unverified.Count} field(s) failed readback verification: " +
                        string.Join("; ", unverified) + ". The project may be partially modified.");
                }

                return $"Unified HMI discrete alarm '{alarmName}' {action}, " +
                       $"trigger {meta["triggerBitAddress"]}, all fields verified via readback." +
                       (classCheckNote == null ? "" : " Note: " + classCheckNote);
            });
        }

        /// <summary>
        /// Pre-write check. Returns null when valid, otherwise the rejection reason (project untouched).
        /// Rules live in <see cref="HmiDiscreteAlarmSpec"/>.
        /// </summary>
        private string? PrecheckDiscreteAlarm(string hmiSoftwarePath, string alarmName, string triggerTag, int bitNumber, string alarmClass, out string? canonicalClass, out string? classCheckNote)
        {
            canonicalClass = null;
            classCheckNote = null;
            var sw = ResolveHmiSoftwareOrThrow(hmiSoftwarePath);
            if (TryGetPropertyValue(sw, "DiscreteAlarms") is not IEnumerable alarms)
                return $"could not access DiscreteAlarms collection (hmiType={sw.GetType().FullName}). Classic HMI (Comfort/KTP) does not have this collection; this tool supports WinCC Unified only";

            // Alarm class: unknown names are accepted silently by setters and fail only at HMI compile.
            if (!string.IsNullOrWhiteSpace(alarmClass))
            {
                // Only reject when a non-empty class list was actually read and does not contain the requested name;
                // if the collection could not be read, allow through with an explicit note.
                var classes = TryListNamesInCollection(sw, "AlarmClasses", out var classesFailure);
                if (classesFailure != null || classes.Count == 0)
                {
                    canonicalClass = alarmClass.Trim();
                    classCheckNote = $"alarm class '{canonicalClass}' could not be verified ({classesFailure ?? "no alarm class names could be read from the project"}) — " +
                                     "an invalid class name is accepted by the setter and fails only at compile ('alarm class property ... is invalid'), so verify via HMI compile.";
                }
                else
                {
                    canonicalClass = HmiDiscreteAlarmSpec.ResolveAlarmClass(classes, alarmClass.Trim());
                    if (canonicalClass == null)
                        return $"alarm class '{alarmClass}' does not exist. Available in project: {string.Join(", ", classes)}";
                }
            }

            // Collect triggers (tag + bit) across existing alarms including self.
            var triggers = new List<HmiDiscreteAlarmSpec.Trigger>();
            object? self = null;
            foreach (var a in alarms)
            {
                if (a == null) continue;
                var name = TryGetPropertyValue(a, "Name") as string ?? "";
                if (string.Equals(name, alarmName, StringComparison.OrdinalIgnoreCase)) self = a;
                triggers.Add(new HmiDiscreteAlarmSpec.Trigger
                {
                    AlarmName = name,
                    Tag = TryGetPropertyValue(a, "RaisedStateTag")?.ToString() ?? "",
                    Bit = Convert.ToInt64(TryGetPropertyValue(a, "RaisedStateTagBitNumber") ?? 0L),
                });
            }

            // Effective tag + bit after this call (omitted values keep existing; new alarms default to bit 0).
            var selfTrigger = triggers.FirstOrDefault(t => self != null && string.Equals(t.AlarmName, alarmName, StringComparison.OrdinalIgnoreCase));
            string effectiveTag = !string.IsNullOrWhiteSpace(triggerTag) ? triggerTag.Trim() : selfTrigger?.Tag ?? "";
            long effectiveBit = bitNumber >= 0 ? bitNumber : selfTrigger?.Bit ?? 0;
            if (string.IsNullOrWhiteSpace(effectiveTag) || effectiveTag.StartsWith("<", StringComparison.Ordinal))
                return null; // Unbound trigger tag (e.g. "<No tag>") — nothing to check yet

            // Trigger tag must exist to avoid creating dangling references.
            var tag = TryFindByNameInCollection(sw, new[] { "Tags" }, effectiveTag);
            if (tag == null)
            {
                if (string.IsNullOrWhiteSpace(triggerTag)) return null; // Pre-existing dangling link not introduced by this call
                var known = ListHmiTagNamesForDiagnostics(sw, 40);
                return $"HMI tag '{triggerTag}' does not exist (refusing to bind a dangling tag name). " +
                       (known.Count > 0 ? "Existing tags (first 40): " + string.Join(", ", known) : "");
            }

            var typeProblem = HmiDiscreteAlarmSpec.CheckTrigger(TryGetPropertyValue(tag, "DataType")?.ToString(), (int)effectiveBit);
            if (typeProblem != null) return $"tag '{effectiveTag}': {typeProblem}";

            var conflict = HmiDiscreteAlarmSpec.FindTriggerConflict(triggers, alarmName, effectiveTag, effectiveBit);
            if (conflict != null)
                return $"tag '{effectiveTag}' bit {effectiveBit} is already used by alarm '{conflict.AlarmName}' "
                     + "(TIA compile fails both with 'The tag/bit combination is also used for other HMI alarms'). Choose a different bit or tag";
            return null;
        }

        /// <summary>
        /// Read-only: lists Unified discrete alarms (trigger tag/bit/class/text...) and project alarm classes.
        /// Any property read that throws is reported explicitly rather than treated as empty.
        /// </summary>
        public ResponseMessage GetUnifiedHmiDiscreteAlarms(string hmiSoftwarePath)
        {
            if (IsProjectNull())
                return new ResponseMessage { Message = "No project is open (project is null) — nothing was read or changed.", Meta = new JsonObject { ["success"] = false } };

            var sw = ResolveHmiSoftwareOrThrow(hmiSoftwarePath);
            if (TryGetPropertyValue(sw, "DiscreteAlarms") is not IEnumerable alarms)
                throw new InvalidOperationException(
                    $"Could not access DiscreteAlarms collection (hmiType={sw.GetType().FullName}). This tool supports WinCC Unified only.");

            // Use failure-reporting variant so unreadable alarm classes are not silently shown as empty.
            var classes = TryListNamesInCollection(sw, "AlarmClasses", out var classesFailure);
            var list = new JsonArray();
            int unreadable = 0;
            foreach (var a in alarms)
            {
                if (a == null) continue;
                var props = new JsonObject();
                foreach (var p in a.GetType().GetProperties(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance))
                {
                    if (p.GetIndexParameters().Length != 0 || !p.CanRead) continue;
                    var t = Nullable.GetUnderlyingType(p.PropertyType) ?? p.PropertyType;
                    if (!(t.IsPrimitive || t.IsEnum || t == typeof(string))) continue;
                    try { props[p.Name] = p.GetValue(a)?.ToString(); }
                    catch (Exception ex) { props[p.Name] = "<read threw: " + ex.GetType().Name + ">"; unreadable++; }
                }
                var texts = new JsonObject();
                if (TryGetPropertyValue(a, "EventText") is object mlt && TryGetPropertyValue(mlt, "Items") is IEnumerable items)
                {
                    foreach (var item in items)
                    {
                        if (item == null) continue;
                        string lang = "?";
                        try { lang = TryGetPropertyValue(TryGetPropertyValue(item, "Language") ?? new object(), "Culture")?.ToString() ?? "?"; } catch { }
                        texts[lang] = StripXmlTags(TryGetPropertyValue(item, "Text") as string ?? "");
                    }
                }
                props["EventText"] = texts;
                list.Add(props);
            }

            return new ResponseMessage
            {
                Message = $"'{hmiSoftwarePath}' has {list.Count} discrete alarm(s); project alarm classes: "
                          + (classesFailure == null ? string.Join(", ", classes) : "<unreadable: " + classesFailure + ">") + "."
                          + (unreadable == 0 ? "" : $" {unreadable} property read(s) threw; see <read threw>."),
                Meta = new JsonObject
                {
                    ["timestamp"] = DateTime.Now,
                    ["success"] = unreadable == 0 && classesFailure == null,
                    ["alarmClassesFailure"] = classesFailure,
                    ["alarmClasses"] = new JsonArray(classes.Select(c => (JsonNode?)JsonValue.Create(c)).ToArray()),
                    ["alarms"] = list,
                }
            };
        }

        /// <summary>Gets a property by name, preferring the most-derived declaration when hidden (avoids AmbiguousMatchException).</summary>
        private static System.Reflection.PropertyInfo? FindSinglePropertyByName(Type type, string name)
        {
            for (var t = type; t != null; t = t.BaseType)
            {
                var p = t.GetProperty(name, System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly);
                if (p != null) return p;
            }
            return null;
        }

        /// <summary>Lists Name properties from a collection property, reporting why if unreadable (failure == null means truly read).</summary>
        private static List<string> TryListNamesInCollection(object root, string collectionProperty, out string? failure)
        {
            failure = null;
            var names = new List<string>();
            try
            {
                if (TryGetPropertyValue(root, collectionProperty) is not IEnumerable col)
                {
                    failure = $"could not access {collectionProperty} collection on {root.GetType().Name}";
                    return names;
                }
                int unnamed = 0;
                foreach (var o in col)
                {
                    if (o == null) continue;
                    if (TryGetPropertyValue(o, "Name") is string n) names.Add(n);
                    else unnamed++;
                }
                if (names.Count == 0 && unnamed > 0)
                    failure = $"{collectionProperty} contains {unnamed} object(s), none with a readable Name";
            }
            catch (Exception ex)
            {
                var inner = ex is System.Reflection.TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                failure = $"enumerating {collectionProperty} threw {inner.GetType().Name}: {inner.Message}";
            }
            return names;
        }

        /// <summary>
        /// Writes a MultilingualText property (EventText / InfoText). The property itself is read-only;
        /// Items has Find(Language) and no Create, so we update every existing project language to the same text.
        /// </summary>
        private static void ApplyMultilingual(object target, string propName, string text, JsonArray writes, List<string> unverified)
        {
            if (string.IsNullOrWhiteSpace(text)) return;

            var mlt = TryGetPropertyValue(target, propName);
            if (mlt == null)
            {
                writes.Add(new JsonObject { ["item"] = propName, ["written"] = false, ["reason"] = $"could not access {propName} on {target.GetType().Name}" });
                unverified.Add(propName);
                return;
            }
            if (TryGetPropertyValue(mlt, "Items") is not IEnumerable items)
            {
                writes.Add(new JsonObject { ["item"] = propName, ["written"] = false, ["reason"] = $"could not access {propName}.Items (type {mlt.GetType().FullName})" });
                unverified.Add(propName);
                return;
            }

            int written = 0, verified = 0;
            var langs = new JsonArray();
            foreach (var item in items)
            {
                if (item == null) continue;
                string lang = "?";
                try { lang = TryGetPropertyValue(TryGetPropertyValue(item, "Language") ?? new object(), "Culture")?.ToString() ?? "?"; } catch { }
                // WinCC Unified alarm texts are rich text (e.g. <body><p/></body>); match the existing format and preserve errors.
                string current = TryGetPropertyValue(item, "Text") as string ?? "";
                bool rich = current.TrimStart().StartsWith("<body", StringComparison.OrdinalIgnoreCase);
                string payload = rich ? "<body><p>" + EscapeXmlText(text) + "</p></body>" : text;

                bool set = TrySetTextWithReason(item, payload, out var reason);
                if (!set && !rich)
                {
                    // When current value is empty, retry once wrapped as rich text.
                    payload = "<body><p>" + EscapeXmlText(text) + "</p></body>";
                    set = TrySetTextWithReason(item, payload, out reason);
                    rich = true;
                }

                var back = TryGetPropertyValue(item, "Text") as string ?? "";
                // Compare stripped plain text because rich text readback includes XML tags.
                bool ok = set && StripXmlTags(back).Trim() == text.Trim();
                if (set) written++;
                if (ok) verified++;
                langs.Add(new JsonObject
                {
                    ["language"] = lang, ["written"] = set, ["verified"] = ok,
                    ["richText"] = rich, ["readBack"] = back,
                    ["reason"] = set ? null : reason,
                });
            }

            writes.Add(new JsonObject
            {
                ["item"] = propName, ["property"] = propName + ".Items[].Text",
                ["written"] = written > 0, ["languages"] = langs,
                ["verified"] = written > 0 && verified == written,
            });

            if (written == 0)
                unverified.Add($"{propName} (could not write any project language — Items empty or Text rejected)");
            else if (verified != written)
                unverified.Add($"{propName} (only {verified} of {written} language(s) matched on readback)");
        }

        /// <summary>Like TrySetProperty (with value coercion), but returns the failure reason (missing / read-only / rejected value).</summary>
        private static bool TrySetPropertyWithReason(object target, string propName, object? value, out string reason)
        {
            reason = "";
            try
            {
                var p = FindSinglePropertyByName(target.GetType(), propName);
                if (p == null) { reason = $"{target.GetType().Name} has no property {propName}"; return false; }
                if (!p.CanWrite) { reason = $"{target.GetType().Name}.{propName} is read-only"; return false; }
                p.SetValue(target, CoerceReflectionValue(value, p.PropertyType));
                return true;
            }
            catch (Exception ex)
            {
                var inner = ex is System.Reflection.TargetInvocationException tie && tie.InnerException != null ? tie.InnerException : ex;
                reason = $"{inner.GetType().Name}: {inner.Message}";
                return false;
            }
        }

        /// <summary>Sets Text and returns the failure reason instead of swallowing exceptions as false.</summary>
        private static bool TrySetTextWithReason(object item, string value, out string? reason)
        {
            reason = null;
            try
            {
                var p = item.GetType().GetProperty("Text");
                if (p == null) { reason = $"{item.GetType().Name} has no Text property"; return false; }
                if (!p.CanWrite) { reason = $"{item.GetType().Name}.Text is read-only"; return false; }
                p.SetValue(item, value);
                return true;
            }
            catch (Exception ex)
            {
                var inner = ex.InnerException ?? ex;
                reason = $"{inner.GetType().Name}: {inner.Message}";
                return false;
            }
        }

        private static string EscapeXmlText(string s)
            => (s ?? string.Empty).Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;");

        /// <summary>Strips rich-text XML tags to plain text for readback comparison.</summary>
        private static string StripXmlTags(string s)
        {
            if (string.IsNullOrEmpty(s)) return string.Empty;
            var plain = System.Text.RegularExpressions.Regex.Replace(s, "<[^>]*>", string.Empty);
            return plain.Replace("&amp;", "&").Replace("&lt;", "<").Replace("&gt;", ">");
        }

        /// <summary>Sets an enum property by name (no numeric parsing), listing valid values on mismatch.</summary>
        private static void ApplyEnum(object target, string propName, string value, JsonArray writes, List<string> unverified)
        {
            var prop = target.GetType().GetProperty(propName);
            if (prop == null)
            {
                writes.Add(new JsonObject { ["item"] = propName, ["written"] = false, ["reason"] = $"{target.GetType().Name} has no property {propName} on this TIA version" });
                unverified.Add(propName);
                return;
            }
            var enumType = Nullable.GetUnderlyingType(prop.PropertyType) ?? prop.PropertyType;
            if (!enumType.IsEnum)
            {
                writes.Add(new JsonObject { ["item"] = propName, ["written"] = false, ["reason"] = $"{propName} is not an enum ({enumType.FullName})" });
                unverified.Add(propName);
                return;
            }
            // Match by name only so numeric strings like "7" cannot smuggle undefined enum values into Openness.
            var names = Enum.GetNames(enumType);
            var hit = names.FirstOrDefault(n => string.Equals(n, value, StringComparison.OrdinalIgnoreCase));
            if (hit == null)
            {
                writes.Add(new JsonObject { ["item"] = propName, ["written"] = false, ["reason"] = $"'{value}' is not a valid value. Valid: {string.Join(", ", names)}" });
                unverified.Add($"{propName} ('{value}' is not valid; valid: {string.Join(", ", names)})");
                return;
            }
            var enumValue = Enum.Parse(enumType, hit);
            bool set = TrySetProperty(target, propName, enumValue);
            var back = TryGetPropertyValue(target, propName);
            bool ok = set && string.Equals(back?.ToString(), hit, StringComparison.Ordinal);
            writes.Add(new JsonObject
            {
                ["item"] = propName, ["property"] = propName, ["written"] = set,
                ["expected"] = hit, ["readBack"] = back?.ToString() ?? "", ["verified"] = ok,
            });
            if (!ok) unverified.Add($"{propName} (wrote '{hit}', read back '{back}')");
        }

        /// <summary>Lists a few existing HMI tag names for diagnostics; never throws.</summary>
        private static List<string> ListHmiTagNamesForDiagnostics(object hmiSoftware, int max)
        {
            var names = new List<string>();
            try
            {
                if (TryGetPropertyValue(hmiSoftware, "Tags") is not IEnumerable tags) return names;
                foreach (var t in tags)
                {
                    if (t == null) continue;
                    names.Add(TryGetPropertyValue(t, "Name") as string ?? "?");
                    if (names.Count >= max) break;
                }
            }
            catch { }
            return names;
        }
    }
}
