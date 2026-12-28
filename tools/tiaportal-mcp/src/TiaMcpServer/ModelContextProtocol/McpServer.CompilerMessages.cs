using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;

namespace TiaMcpServer.ModelContextProtocol
{
    // ========================================================================
    //  Collection and classification of compiler diagnostic messages.
    //
    //  Originally buried as private static inside McpServer.PlcSoftware.cs. It touches **no Siemens.Engineering types** —
    //  it inspects CompilerResult.Messages purely via duck-typed reflection. Extracting it here lets the test project
    //  link it directly (like BlockHealthAnalyzer / McpServer.SafetyTables) without pulling in Openness dependencies,
    //  enabling fault-injection unit tests.
    //
    //  Pure move: logic matches the original line-for-line; only the two members needed by tests changed from private to internal.
    // ========================================================================
    public static partial class McpServer
    {
        internal sealed class CompilerMessageCollectResult
        {
            public List<string> Raw { get; } = new List<string>();
            public List<string> Errors { get; } = new List<string>();
            public List<string> Warnings { get; } = new List<string>();
            public List<string> Info { get; } = new List<string>();

            /// <summary>Faults hit during traversal (one line each). Empty = clean run.
            ///
            /// Necessary because diagnostic messages are Openness proxies that can go stale at any time
            /// (project switch, TIA UI reclaiming handle), throwing on property access. Previously the whole loop sat in
            /// a catch{} that returned **zero diagnostics** while TIA's ErrorCount stayed accurate — giving callers
            /// "5 errors, errors: []" with no sign whether collection crashed or details were empty.</summary>
            public List<string> CollectFailures { get; } = new List<string>();
        }

        internal static CompilerMessageCollectResult CollectCompilerMessages(object? messagesRoot)
        {
            var collected = new CompilerMessageCollectResult();
            if (messagesRoot is System.Collections.IEnumerable enumerable && messagesRoot is not string)
            {
                // Guard per item: one broken message must not discard others already collected.
                // The enumerator itself can throw in MoveNext, so wrap the whole foreach as well.
                try
                {
                    foreach (var message in enumerable)
                    {
                        try
                        {
                            WalkCompilerMessageNode(message, collected);
                        }
                        catch (Exception ex)
                        {
                            collected.CollectFailures.Add(
                                $"Error reading a compiler message (remaining messages still collected): {ex.GetType().Name}: {ex.Message}");
                        }
                    }
                }
                catch (Exception ex)
                {
                    collected.CollectFailures.Add(
                        $"Interrupted while iterating compiler messages; returning items collected so far: {ex.GetType().Name}: {ex.Message}");
                }
            }
            return collected;
        }

        private static void WalkCompilerMessageNode(object? message, CompilerMessageCollectResult collected)
        {
            if (message == null) return;

            var formatted = FormatCompilerMessage(message);
            if (!string.IsNullOrWhiteSpace(formatted))
            {
                collected.Raw.Add(formatted!);
                ClassifyCompilerMessage(message, formatted!, collected);
            }

            if (!TryGetCompilerMessageChildren(message, out var children)) return;
            foreach (var child in children)
                WalkCompilerMessageNode(child, collected);
        }

        private static void ClassifyCompilerMessage(object message, string formatted, CompilerMessageCollectResult collected)
        {
            var state = ReadCompilerMessageState(message);
            var description = ReadCompilerMessageProperty(message, "Description") ?? string.Empty;
            var hasChildren = HasCompilerMessageChildren(message);

            if (IsCompilerSummaryDescription(description))
                return;

            if (IsCompilerErrorState(state))
            {
                if (!hasChildren || !string.IsNullOrWhiteSpace(description))
                    AddUniqueCompilerLine(collected.Errors, formatted);
                return;
            }

            if (IsCompilerWarningState(state))
            {
                if (!hasChildren || !string.IsNullOrWhiteSpace(description))
                    AddUniqueCompilerLine(collected.Warnings, formatted);
                return;
            }

            if (!string.IsNullOrWhiteSpace(description))
                AddUniqueCompilerLine(collected.Info, formatted);
        }

        private static bool HasCompilerMessageChildren(object message)
        {
            return TryGetCompilerMessageChildren(message, out var children) && children.Count > 0;
        }

        private static bool TryGetCompilerMessageChildren(object message, out List<object> children)
        {
            children = new List<object>();
            try
            {
                var messagesValue = message.GetType().GetProperty("Messages")?.GetValue(message);
                if (messagesValue is System.Collections.IEnumerable enumerable && messagesValue is not string)
                {
                    foreach (var child in enumerable)
                    {
                        if (child != null)
                            children.Add(child);
                    }
                }
            }
            catch
            {
                // best effort only
            }

            return children.Count > 0;
        }

        private static string? ReadCompilerMessageProperty(object message, string propertyName)
        {
            try
            {
                var value = message.GetType().GetProperty(propertyName)?.GetValue(message);
                return value?.ToString();
            }
            catch
            {
                return null;
            }
        }

        private static string ReadCompilerMessageState(object message)
        {
            return ReadCompilerMessageProperty(message, "State") ?? string.Empty;
        }

        private static bool IsCompilerErrorState(string state)
        {
            if (string.IsNullOrWhiteSpace(state)) return false;
            return state.IndexOf("error", StringComparison.OrdinalIgnoreCase) >= 0
                || state.IndexOf("fehler", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsCompilerWarningState(string state)
        {
            if (string.IsNullOrWhiteSpace(state)) return false;
            return state.IndexOf("warning", StringComparison.OrdinalIgnoreCase) >= 0
                || state.IndexOf("warnung", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        private static bool IsCompilerSummaryDescription(string? description)
        {
            if (string.IsNullOrWhiteSpace(description)) return false;
            var text = description!.Trim();
            return text.StartsWith("Compiling finished", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("Compilation finished", StringComparison.OrdinalIgnoreCase)
                || text.StartsWith("Kompilierung beendet", StringComparison.OrdinalIgnoreCase);
        }

        private static void AddUniqueCompilerLine(List<string> target, string line)
        {
            if (!target.Contains(line))
                target.Add(line);
        }

        private static void AppendCompilerEngineeringAttributes(object message, List<string> parts)
        {
            var getAttribute = message.GetType().GetMethod(
                "GetAttribute",
                BindingFlags.Public | BindingFlags.Instance,
                null,
                new[] { typeof(string) },
                null);
            if (getAttribute == null) return;

            foreach (var attrName in new[]
            {
                "Line", "Column", "BlockName", "Severity", "ErrorCode", "Message", "Text", "ObjectPath"
            })
            {
                if (parts.Any(p => p.StartsWith(attrName + "=", StringComparison.OrdinalIgnoreCase)))
                    continue;

                try
                {
                    var value = getAttribute.Invoke(message, new object[] { attrName });
                    if (value == null) continue;
                    var text = value.ToString();
                    if (!string.IsNullOrWhiteSpace(text))
                        parts.Add($"{attrName}={text}");
                }
                catch
                {
                    // attribute not supported on this message type
                }
            }
        }

        private static string? FormatCompilerMessage(object? message)
        {
            if (message == null) return null;

            try
            {
                var t = message.GetType();
                var parts = new List<string>();

                foreach (var name in new[]
                {
                    "State", "Severity", "ErrorCode", "Message", "Description", "Text",
                    "Path", "ObjectPath", "BlockName", "Line", "Column", "DateTime"
                })
                {
                    var p = t.GetProperty(name, BindingFlags.Public | BindingFlags.Instance);
                    if (p == null || p.GetIndexParameters().Length != 0) continue;

                    object? value = null;
                    try { value = p.GetValue(message); } catch { }
                    if (value == null) continue;

                    var s = value.ToString();
                    if (!string.IsNullOrWhiteSpace(s))
                        parts.Add($"{name}={s}");
                }

                AppendCompilerEngineeringAttributes(message, parts);

                if (parts.Count == 0)
                {
                    foreach (var p in t.GetProperties(BindingFlags.Public | BindingFlags.Instance))
                    {
                        if (p.GetIndexParameters().Length != 0) continue;
                        if (string.Equals(p.Name, "Messages", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(p.Name, "Parent", StringComparison.OrdinalIgnoreCase))
                            continue;

                        object? value = null;
                        try { value = p.GetValue(message); } catch { }
                        if (value == null) continue;
                        var s = value.ToString();
                        if (!string.IsNullOrWhiteSpace(s) && s != t.FullName)
                            parts.Add($"{p.Name}={s}");
                    }
                }

                return parts.Count > 0 ? string.Join("; ", parts) : message.ToString();
            }
            catch
            {
                return message.ToString();
            }
        }
    }
}
