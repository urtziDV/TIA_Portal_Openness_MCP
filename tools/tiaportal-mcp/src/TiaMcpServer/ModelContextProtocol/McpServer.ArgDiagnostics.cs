using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;

namespace TiaMcpServer.ModelContextProtocol
{
    // Tool wrapper wiring: safety policy + audit log -> arg diagnostics -> Openness gate -> response guard.
    // Wrapping at registration time guarantees every tool (lite, full, stdio, HTTP) goes through the same pipeline.
    public static partial class McpServer
    {
        /// <summary>Single registration entry point for all MCP tools.</summary>
        public static IList<McpServerTool> WrapTools(IList<McpServerTool> tools) =>
            WrapWithReadOnlyPolicy(WrapWithArgDiagnostics(WrapWithPortalGate(WrapWithResponseGuard(Annotate(tools)))));

        /// <summary>
        /// Two-tier safe-by-default policy and audit logger at the outermost layer:
        /// refused calls never enter argument binding or wait on the Openness gate.
        /// </summary>
        public static IList<McpServerTool> WrapWithReadOnlyPolicy(IList<McpServerTool> tools)
        {
            if (tools == null) return new List<McpServerTool>();
            var outList = new List<McpServerTool>(tools.Count);
            foreach (var t in tools)
            {
                if (t == null) continue;
                outList.Add(new ReadOnlyPolicyTool(t));
            }
            return outList;
        }

        /// <summary>Writes ToolSafety hints onto protocol-level MCP annotations.</summary>
        public static IList<McpServerTool> Annotate(IList<McpServerTool> tools)
        {
            if (tools == null) return new List<McpServerTool>();
            foreach (var t in tools)
            {
                var pt = t?.ProtocolTool;
                if (pt == null) continue;
                var s = ToolSafety.Classify(pt.Name);
                pt.Annotations ??= new ToolAnnotations();
                pt.Annotations.ReadOnlyHint = s.ReadOnly;
                pt.Annotations.DestructiveHint = s.Destructive;
                pt.Annotations.IdempotentHint = s.Idempotent;
                pt.Annotations.OpenWorldHint = s.OpenWorld;
            }
            return tools;
        }

        /// <summary>Serializes tools that touch the process-wide TIA Portal handle.</summary>
        public static IList<McpServerTool> WrapWithPortalGate(IList<McpServerTool> tools)
        {
            if (tools == null) return new List<McpServerTool>();
            var outList = new List<McpServerTool>(tools.Count);
            foreach (var t in tools)
            {
                if (t == null) continue;
                outList.Add(ToolSafety.Classify(t.ProtocolTool?.Name).TouchesPortal ? new PortalGateTool(t) : t);
            }
            return outList;
        }

        /// <summary>Wraps every tool so missing/unknown arguments report clear diagnostics.</summary>
        public static IList<McpServerTool> WrapWithArgDiagnostics(IList<McpServerTool> tools)
        {
            if (tools == null) return new List<McpServerTool>();
            var outList = new List<McpServerTool>(tools.Count);
            foreach (var t in tools)
            {
                if (t == null) continue;
                outList.Add(new ArgDiagnosticTool(t));
            }
            return outList;
        }
    }

    internal sealed class ReadOnlyPolicyTool : McpServerTool
    {
        private readonly McpServerTool _inner;

        public ReadOnlyPolicyTool(McpServerTool inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public override Tool ProtocolTool => _inner.ProtocolTool;

        public override async ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request,
            CancellationToken cancellationToken = default)
        {
            var toolName = ProtocolTool?.Name ?? "";
            var args = request?.Params?.Arguments;
            Func<string, bool?> argBool = key => ArgBool(args, key);
            var tier = ReadOnlyPolicy.SafetyTier(toolName, argBool);
            var refusal = ReadOnlyPolicy.Evaluate(toolName, argBool);
            if (refusal != null)
            {
                AuditLogger.Record(toolName, tier, "refused", "refused", 0, SummarizeArgs(args), refusal);
                return new CallToolResult
                {
                    IsError = true,
                    Content = new List<ContentBlock> { new TextContentBlock { Text = refusal } }
                };
            }

            var sw = Stopwatch.StartNew();
            try
            {
                var res = await _inner.InvokeAsync(request!, cancellationToken).ConfigureAwait(false);
                sw.Stop();
                if (tier != "read-only")
                {
                    AuditLogger.Record(toolName, tier, "allowed", res.IsError == true ? "error" : "ok",
                        sw.ElapsedMilliseconds, SummarizeArgs(args));
                }
                return res;
            }
            catch (Exception ex)
            {
                sw.Stop();
                if (tier != "read-only")
                {
                    AuditLogger.Record(toolName, tier, "allowed", "error",
                        sw.ElapsedMilliseconds, SummarizeArgs(args), ex.Message);
                }
                throw;
            }
        }

        internal static bool? ArgBool(IReadOnlyDictionary<string, JsonElement>? args, string key)
        {
            if (args == null) return null;
            foreach (var kv in args)
            {
                if (!string.Equals(kv.Key, key, StringComparison.OrdinalIgnoreCase)) continue;
                var v = kv.Value;
                if (v.ValueKind == JsonValueKind.True) return true;
                if (v.ValueKind == JsonValueKind.False) return false;
                if (v.ValueKind == JsonValueKind.String && bool.TryParse(v.GetString(), out var b)) return b;
                return null;
            }
            return null;
        }

        internal static Dictionary<string, string?>? SummarizeArgs(IReadOnlyDictionary<string, JsonElement>? args)
        {
            if (args == null || args.Count == 0) return null;
            var map = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in args)
            {
                map[kv.Key] = kv.Value.ValueKind == JsonValueKind.String ? kv.Value.GetString() : kv.Value.GetRawText();
            }
            return map;
        }
    }

    internal sealed class ArgDiagnosticTool : McpServerTool
    {
        private readonly McpServerTool _inner;

        public ArgDiagnosticTool(McpServerTool inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public override Tool ProtocolTool => _inner.ProtocolTool;

        public override async ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request,
            CancellationToken cancellationToken = default)
        {
            if (request == null) throw new ArgumentNullException(nameof(request));

            var tool = ProtocolTool;
            var known = new List<string>();
            var required = new List<string>();
            var types = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

            if (ReadSchema(tool, known, required, types))
            {
                var supplied = new List<string>();
                var args = request.Params?.Arguments;
                if (args != null)
                    foreach (var kv in args)
                        if (!IsProtocolField(kv.Key))
                            supplied.Add(kv.Key);

                if (known.Count == 0)
                {
                    if (supplied.Count > 0)
                        return TextError((tool?.Name ?? "(tool)")
                            + " takes no arguments, but got: " + string.Join(", ", supplied)
                            + ". They would have been SILENTLY IGNORED (nothing was executed).");
                }
                else
                {
                    string problem = ArgDiagnostics.Check(tool?.Name ?? "(tool)", known, required, supplied, types);
                    if (problem.Length > 0)
                        return TextError(problem);
                }
            }

            return await _inner.InvokeAsync(request, cancellationToken).ConfigureAwait(false);
        }

        private static bool IsProtocolField(string key) =>
            string.Equals(key, "_meta", StringComparison.OrdinalIgnoreCase);

        /// <summary>Extracts property names, required list and types from JSON schema.
        /// false = unreadable schema (do not block the call).</summary>
        private static bool ReadSchema(Tool? tool, List<string> known, List<string> required,
                                      Dictionary<string, string> types)
        {
            if (tool == null) return false;
            try
            {
                JsonElement schema = tool.InputSchema;
                if (schema.ValueKind != JsonValueKind.Object) return false;
                if (!schema.TryGetProperty("properties", out var props)) return true;
                if (props.ValueKind != JsonValueKind.Object) return false;

                foreach (var p in props.EnumerateObject())
                {
                    known.Add(p.Name);
                    if (p.Value.ValueKind == JsonValueKind.Object
                        && p.Value.TryGetProperty("type", out var ty)
                        && ty.ValueKind == JsonValueKind.String)
                    {
                        var s = ty.GetString();
                        if (!string.IsNullOrEmpty(s)) types[p.Name] = s!;
                    }
                }

                if (schema.TryGetProperty("required", out var req) && req.ValueKind == JsonValueKind.Array)
                    foreach (var r in req.EnumerateArray())
                        if (r.ValueKind == JsonValueKind.String)
                        {
                            var s = r.GetString();
                            if (!string.IsNullOrEmpty(s)) required.Add(s!);
                        }

                return true;
            }
            catch
            {
                return false;
            }
        }

        private static CallToolResult TextError(string message) =>
            new CallToolResult
            {
                IsError = true,
                Content = new List<ContentBlock> { new TextContentBlock { Text = message } }
            };
    }

    /// <summary>Serializes all calls that access the process-wide TIA Portal handle.</summary>
    internal sealed class PortalGateTool : McpServerTool
    {
        internal static readonly SemaphoreSlim Gate = new SemaphoreSlim(1, 1);

        private readonly McpServerTool _inner;

        public PortalGateTool(McpServerTool inner)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
        }

        public override Tool ProtocolTool => _inner.ProtocolTool;

        public override async ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request,
            CancellationToken cancellationToken = default)
        {
            await Gate.WaitAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await _inner.InvokeAsync(request, cancellationToken).ConfigureAwait(false);
            }
            finally
            {
                Gate.Release();
            }
        }
    }
}
