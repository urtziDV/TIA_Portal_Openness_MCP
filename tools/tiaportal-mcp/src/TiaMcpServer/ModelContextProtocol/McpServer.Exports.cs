using ModelContextProtocol;
using ModelContextProtocol.Protocol;
using ModelContextProtocol.Server;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Threading;
using System.Threading.Tasks;

namespace TiaMcpServer.ModelContextProtocol
{
    // ───────────────────────────────────────────────────────────────────────────
    //  Wiring layer for large-response staging — decision and slicing live in zero-dependency ExportStore.cs (unit-testable).
    //
    //  Why wrap at registration time instead of adding length limits to each tool:
    //  adding one-by-one guarantees missing some and forgetting every new tool. Wrapping at registration is **structural**:
    //  a tool cannot reach the model without passing through this layer.
    //
    //  Conservative rule: whenever a result is not "exactly one text block", pass it through **unchanged**.
    //  Better to miss one shrink opportunity than corrupt a working response.
    //
    //  StructuredContent must be replaced too. Replacing only the text block leaves hosts with structured output
    //  receiving the entire original payload — saving zero context while truncated=true claims it did.
    //
    //  Note: ResponseMessage here has only Message + Meta (no three-state ResponseOutcome contract or audit wrapper),
    //  so failures throw McpException (same as McpServer.Blocks.cs) and only success returns ResponseMessage.
    // ───────────────────────────────────────────────────────────────────────────
    public static partial class McpServer
    {
        /// <summary>Stage responses larger than this character count and return only the head. 0 or negative = unlimited.</summary>
        public const int DefaultMaxResponseChars = 20000;

        // Pagination tools must not be wrapped by this layer: their output is already clamped by offset,
        // so wrapping them would create nested handles that can never reach the end.
        //
        // Comparer must be OrdinalIgnoreCase, not Ordinal: CallTool's tool map uses OrdinalIgnoreCase
        // (AllToolMethods in McpServer.ToolBridge.cs), so CallTool(name="getexport") **dispatches** to GetExport;
        // a case-sensitive check here would miss it and wrap a paginated slice in another handle.
        private static readonly HashSet<string> ExportToolNames =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            {
                "GetExport", "ListExports", "SaveExport", "DeleteExport", "ClearExports"
            };

        /// <summary>Whether this name is one of the pagination tools itself.</summary>
        internal static bool IsExportTool(string? name) =>
            name != null && ExportToolNames.Contains(name);

        /// <summary>Resolve this session's threshold. TIA_MCP_MAX_RESPONSE_CHARS overrides default;
        /// unparseable values fall back to default so a typo never silently disables capping.</summary>
        public static int ResolvedMaxResponseChars()
        {
            var raw = Environment.GetEnvironmentVariable("TIA_MCP_MAX_RESPONSE_CHARS");
            if (!string.IsNullOrWhiteSpace(raw) && int.TryParse(raw.Trim(), out var v)) return v;
            return DefaultMaxResponseChars;
        }

        /// <summary>Wrap every tool with the large-response staging layer. Fixed signature called by Program.cs / WrapTools.</summary>
        public static IList<McpServerTool> WrapWithResponseGuard(IList<McpServerTool> tools)
        {
            if (tools == null) return new List<McpServerTool>();
            var outList = new List<McpServerTool>(tools.Count);
            foreach (var t in tools)
            {
                if (t == null) continue;
                var name = t.ProtocolTool?.Name;
                // Pagination tools are not staged (see above), but still strip redundant JSON escaping.
                outList.Add(new ResponseGuardTool(t, shrink: !(name != null && ExportToolNames.Contains(name))));
            }
            return outList;
        }

        // ── Pagination tools exposed to the model ───────────────────────────

        [McpServerTool(Name = "GetExport"), Description(
            "[L1][Exports] Read one page of a large response that was parked under an export handle. "
            + "When a tool's response exceeds the size limit the engine stores the full text and returns "
            + "only its head plus an 'exportId'; call this with that id to read the rest. "
            + "Page forward by passing the 'nextOffset' from the previous page until 'eof' is true. "
            + "Each page is a raw CHARACTER SLICE of the original text — it can cut a line or a JSON value "
            + "in half. Concatenate every page first, THEN parse; never parse a single page on its own. "
            + "Handles live for 24 hours and only inside the current engine session.")]
        public static ResponseMessage GetExport(
            [Description("exportId: the handle from a truncated response, e.g. 'ex_20260902103000_0001'")] string exportId,
            [Description("offset: character index to start at; use the previous page's nextOffset. 0 = beginning")] int offset = 0,
            [Description("length: how many characters to return. 0 or omitted = this session's response limit.")] int length = 0)
        {
            // Follow this session's threshold rather than hardcoding 20000: callers lowering TIA_MCP_MAX_RESPONSE_CHARS
            // want smaller pages, and hardcoding would bypass that setting.
            if (length <= 0)
            {
                int lim = ResolvedMaxResponseChars();
                length = lim > 0 ? lim : ExportStore.MaxSliceChars;
            }
            var slice = ExportStore.Slice(exportId, offset, length);
            if (slice.Error != null)
            {
                // Handle missing / expired / evicted — this page cannot be fetched, and we know why.
                // No three-state contract here: throw so the host marks IsError rather than returning an empty Message
                // that misleads the model into thinking the export is empty.
                throw new McpException(
                    slice.Message ?? $"Cannot retrieve handle {exportId} ({slice.Error}).",
                    McpErrorCode.InvalidParams);
            }

            return new ResponseMessage
            {
                Message = slice.Text,
                Meta = new JsonObject
                {
                    ["ok"] = true,
                    ["exportId"] = slice.Id,
                    ["offset"] = slice.Offset,
                    ["returned"] = slice.Returned,
                    ["totalLength"] = slice.TotalLength,
                    ["nextOffset"] = slice.NextOffset.HasValue ? JsonValue.Create(slice.NextOffset.Value) : null,
                    ["eof"] = slice.Eof
                }
            };
        }

        [McpServerTool(Name = "ListExports"), Description(
            "[L1][Exports] List the export handles currently held by this engine session — id, the tool "
            + "that produced each one, its target, age, and total size. Use it when you have lost an "
            + "exportId, or to check what is still available before paging.")]
        public static ResponseMessage ListExports(
            [Description("tool: optional filter, matches part of the producing tool's name")] string? tool = null,
            [Description("limit: maximum handles to return")] int limit = 20)
        {
            var items = ExportStore.List(tool, limit);
            var arr = new JsonArray();
            foreach (var e in items)
            {
                arr.Add(new JsonObject
                {
                    ["exportId"] = e.Id,
                    ["tool"] = e.Tool,
                    ["target"] = e.Target,
                    ["createdUtc"] = e.CreatedUtc.ToString("yyyy-MM-dd HH:mm:ss") + "Z",
                    ["totalLength"] = e.Length
                });
            }
            var (count, chars) = ExportStore.Stats();
            // Listing depends on no external resources; empty list is a valid answer, not an error.
            return new ResponseMessage
            {
                Message = items.Count == 0
                    ? "No staged responses."
                    : $"Staged {count} response(s), {chars} chars total; listing {items.Count}.",
                Meta = new JsonObject { ["ok"] = true, ["count"] = count, ["items"] = arr }
            };
        }

        [McpServerTool(Name = "SaveExport"), Description(
            "[L1][Exports] Write a parked response to a file in one step, instead of paging it through "
            + "the conversation. Prefer this whenever the user wants the whole thing (a full cross-reference "
            + "dump, a whole block list, a whole block export): it costs one call and no context. "
            + "By default the tool's PAYLOAD is written (e.g. the CSV itself), not the JSON envelope around it — "
            + "so saving a truncated table to 'IO.csv' really gives you a CSV you can open in Excel. "
            + "Pass raw=true to write the untouched response text instead. "
            + "Written as UTF-8 with BOM so Chinese opens correctly in Notepad and Excel.")]
        public static ResponseMessage SaveExport(
            [Description("exportId: the handle from a truncated response")] string exportId,
            [Description("outputPath: full file path to write, e.g. 'C:\\\\Temp\\\\IO_Table.csv'")] string outputPath,
            [Description("raw: true = write the response text verbatim (JSON envelope included). Default false = write just the payload.")] bool raw = false,
            [Description("overwrite: DEFAULT false — if the file already exists the call is REFUSED rather than replacing it. Pass true only after the user agreed to overwrite that specific file.")] bool overwrite = false)
        {
            var entry = ExportStore.Get(exportId);
            if (entry == null)
            {
                // Missing handle; nothing was written to disk. Borrow Slice to report expired / evicted / unknown accurately.
                var probe = ExportStore.Slice(exportId, 0, 1);
                throw new McpException(
                    probe.Message ?? $"Handle {exportId} not found.",
                    McpErrorCode.InvalidParams);
            }
            if (string.IsNullOrWhiteSpace(outputPath))
            {
                throw new McpException("outputPath cannot be empty.", McpErrorCode.InvalidParams);
            }

            string full;
            try
            {
                full = Path.GetFullPath(outputPath.Trim());
            }
            catch (Exception ex)
            {
                throw new McpException($"outputPath is not a valid path: {ex.Message}", ex, McpErrorCode.InvalidParams);
            }

            // Do not overwrite existing files. This tool does not touch the TIA project, so it looks low-risk;
            // allowing silent overwrites would create an arbitrary disk-write backdoor. Refuse by default; require explicit overwrite=true.
            if (File.Exists(full) && !overwrite)
            {
                // Intentional refusal, yet the file was not written — must error so callers do not assume a backup was saved.
                throw new McpException(
                    $"{full} already exists; not overwritten. Choose another filename or pass overwrite=true after user approval.",
                    McpErrorCode.InvalidParams);
            }

            // Initialize up front: raw branch skips UnwrapPayload, so out parameter would remain unassigned.
            bool unwrapped = false;
            string content;
            try
            {
                var dir = Path.GetDirectoryName(full);
                if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir)) Directory.CreateDirectory(dir!);

                content = raw
                    ? entry.Content
                    : ResponseGuardTool.UnwrapPayload(entry.Content, out unwrapped);
                File.WriteAllText(full, content, new UTF8Encoding(true));
            }
            catch (Exception ex) when (ex is not McpException)
            {
                // Disk write threw: content was not fully written. A partial file may remain on disk; do not trust it.
                throw new McpException("Failed to write file: " + ex.Message, ex, McpErrorCode.InternalError);
            }

            // WriteAllText returned, so the file is on disk with the exact length of content written.
            return new ResponseMessage
            {
                Message = $"Wrote {full} ({content.Length} chars, from {entry.Tool}). "
                        + (unwrapped ? "Wrote the tool message body (JSON envelope stripped); pass raw=true for the raw payload." : ""),
                Meta = new JsonObject
                {
                    ["ok"] = true,
                    ["exportId"] = entry.Id,
                    ["path"] = full,
                    ["writtenLength"] = content.Length,
                    ["totalLength"] = entry.Length,
                    ["unwrapped"] = unwrapped
                }
            };
        }

        [McpServerTool(Name = "DeleteExport"), Description(
            "[L1][Exports] Drop one export handle once you are done with it. Optional — handles expire on "
            + "their own after 24 hours and the oldest are evicted automatically when the store fills up.")]
        public static ResponseMessage DeleteExport(
            [Description("exportId: the handle to drop")] string exportId)
        {
            if (!ExportStore.Delete(exportId))
            {
                // Missing handle: could be absent/expired or a mistyped id — in the latter case the real handle is still alive,
                // so reporting success would mislead the caller.
                throw new McpException(
                    $"Handle {exportId} not found (may be expired, deleted, or mistyped). Use ListExports to see active handles.",
                    McpErrorCode.InvalidParams);
            }
            return new ResponseMessage
            {
                Message = $"Deleted {exportId}.",
                Meta = new JsonObject { ["ok"] = true, ["exportId"] = exportId ?? "" }
            };
        }

        [McpServerTool(Name = "ClearExports"), Description(
            "[L1][Exports] Drop parked responses in bulk. NOTE: handles already expire on their own at 24h, "
            + "so the default olderThanHours=24 almost always deletes nothing — pass olderThanHours=0 to "
            + "actually free the store now.")]
        public static ResponseMessage ClearExports(
            [Description("olderThanHours: drop handles at least this old; 0 drops every handle")] int olderThanHours = 24)
        {
            int n = ExportStore.Clear(olderThanHours);
            var (count, chars) = ExportStore.Stats();
            // The 24h default is effectively a no-op (handles expire at 24h anyway); call that out so a bare call returning 0 does not look broken.
            string hint = (n == 0 && olderThanHours >= ExportStore.DefaultTtlHours)
                ? $" (Handles expire automatically after {ExportStore.DefaultTtlHours} hours, so this default rarely deletes anything; "
                  + "pass olderThanHours=0 to clear immediately.)" : "";
            // Deleted and remaining counts come directly from memory; outcome is exact.
            return new ResponseMessage
            {
                Message = $"Deleted {n} handle(s); {count} remaining ({chars} chars total)." + hint,
                Meta = new JsonObject { ["ok"] = true, ["deleted"] = n, ["remaining"] = count }
            };
        }
    }

    internal sealed class ResponseGuardTool : McpServerTool
    {
        // Text content is read verbatim by the model. The SDK's default encoder turns every quote and non-ASCII character
        // into six-char \u escapes left inside the text, bloating responses with non-ASCII comments several-fold and hurting readability.
        // The transport layer JSON-encodes the text once more anyway, so leaving it unescaped here is safe.
        private static readonly JsonSerializerOptions StubJson = new JsonSerializerOptions
        {
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        private readonly McpServerTool _inner;
        private readonly bool _shrink;

        public ResponseGuardTool(McpServerTool inner, bool shrink = true)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _shrink = shrink;
        }

        public override Tool ProtocolTool => _inner.ProtocolTool;

        public override async ValueTask<CallToolResult> InvokeAsync(
            RequestContext<CallToolRequestParams> request,
            CancellationToken cancellationToken = default)
        {
            var result = await _inner.InvokeAsync(request, cancellationToken).ConfigureAwait(false);
            // Unescape before measuring length: staging and truncation match what the model actually reads.
            try { result = RelaxJsonText(result); }
            catch { /* On unescape failure return verbatim; never drop the result */ }
            if (!_shrink) return result;
            try
            {
                string name = ProtocolTool?.Name ?? "(unknown)";
                string? forwarded = ForwardedToolName(name, request?.Params?.Arguments);
                // Also pass through when CallTool forwards to a pagination tool — otherwise a GetExport page
                // gets re-staged as a handle-to-a-handle.
                if (forwarded != null && McpServer.IsExportTool(forwarded)) return result;

                string target = DescribeTarget(request?.Params?.Arguments);
                if (forwarded != null) target = ("→" + forwarded + " " + target).Trim();
                return Shrink(result, forwarded ?? name, target);
            }
            catch
            {
                // Never swallow a healthy result if shrinking fails.
                return result;
            }
        }

        /// <summary>One-line summary of the call target so ListExports shows which call produced the handle.
        /// Kept local here since this branch has no audit layer and attaching to McpServer risks name collisions.</summary>
        internal static string DescribeTarget(IReadOnlyDictionary<string, JsonElement>? args)
        {
            if (args == null || args.Count == 0) return "";
            string[] keys = {
                "blockPath", "blockName", "typeName", "path", "softwarePath",
                "softwareName", "deviceName", "tagTableName", "watchTableName", "screenName",
            };
            var parts = new List<string>();
            foreach (var k in keys)
            {
                if (!args.TryGetValue(k, out var v)) continue;
                string? s = v.ValueKind == JsonValueKind.String ? v.GetString() : v.ToString();
                if (!string.IsNullOrWhiteSpace(s)) parts.Add(k + "=" + s);
                if (parts.Count >= 3) break;
            }
            return string.Join(" ", parts);
        }

        /// <summary>Staged content is the **full tool text**, and every tool here returns
        /// <c>ResponseMessage{Message, Meta}</c>, so the text is usually wrapped in a JSON envelope.
        /// Strip that envelope when saving to disk so the file is directly usable (e.g. saving a table as IO.csv
        /// writes CSV content rather than <c>{"message":"..."}</c>).
        ///
        /// Only strip when the shape matches exactly (top-level JSON object + string message); otherwise write verbatim.</summary>
        internal static string UnwrapPayload(string content, out bool unwrapped)
        {
            unwrapped = false;
            if (string.IsNullOrEmpty(content)) return content;
            var t = content.TrimStart();
            if (t.Length == 0 || t[0] != '{') return content;
            try
            {
                var node = JsonNode.Parse(content);
                if (node is not JsonObject obj) return content;
                if (!obj.TryGetPropertyValue("message", out var msg)) return content;
                if (msg is not JsonValue v || !v.TryGetValue<string>(out var s)) return content;
                unwrapped = true;
                return s ?? "";
            }
            catch
            {
                return content;   // If unparseable, assume it is not an envelope
            }
        }

        /// <summary>Rewrite JSON inside a text block with relaxed escaping: identical content, minus redundant escapes.
        /// Touches only text that is a single JSON value containing escapes; unparseable text (incl. duplicate keys) passes through unchanged.</summary>
        internal static CallToolResult RelaxJsonText(CallToolResult result)
        {
            var blocks = result?.Content;
            if (blocks == null || blocks.Count == 0) return result!;

            List<ContentBlock>? rewritten = null;
            for (int i = 0; i < blocks.Count; i++)
            {
                if (!(blocks[i] is TextContentBlock tb)) continue;
                string text = tb.Text ?? "";
                if (text.IndexOf("\\u", StringComparison.Ordinal) < 0) continue;
                var head = text.TrimStart();
                if (head.Length == 0 || (head[0] != '{' && head[0] != '[')) continue;

                string relaxed;
                try { relaxed = JsonNode.Parse(text)?.ToJsonString(StubJson) ?? text; }
                catch { continue; }
                if (relaxed.Length >= text.Length) continue;

                rewritten ??= new List<ContentBlock>(blocks);
                rewritten[i] = new TextContentBlock { Text = relaxed, Annotations = tb.Annotations, Meta = tb.Meta };
            }

            if (rewritten == null) return result!;
            return new CallToolResult
            {
                Content = rewritten,
                IsError = result!.IsError,
                StructuredContent = result.StructuredContent,
                Meta = result.Meta,
            };
        }

        /// <summary>Target tool name forwarded by CallTool; null if this call is not a forward.</summary>
        internal static string? ForwardedToolName(
            string toolName, IReadOnlyDictionary<string, JsonElement>? args)
        {
            if (!string.Equals(toolName, "CallTool", StringComparison.Ordinal)) return null;
            if (args == null || !args.TryGetValue("name", out var v)) return null;
            if (v.ValueKind != JsonValueKind.String) return null;
            var s = v.GetString();
            return string.IsNullOrWhiteSpace(s) ? null : s!.Trim();
        }

        /// <summary>Stage and return head slice when over threshold; otherwise return the exact same object instance.</summary>
        internal static CallToolResult Shrink(CallToolResult? result, string toolName, string target)
        {
            if (result == null) return result!;

            // Do not touch error results: they are short and the model needs full context to self-correct.
            if (result.IsError ?? false) return result;

            int limit = McpServer.ResolvedMaxResponseChars();
            if (limit <= 0) return result;

            // Handle only the "exactly one text block" shape. Pass multi-block, image, or resource results through unchanged.
            var blocks = result.Content;
            if (blocks == null || blocks.Count != 1) return result;
            if (!(blocks[0] is TextContentBlock text)) return result;

            string full = text.Text ?? "";
            // Reverse sentinel: under threshold, return the **exact same object reference** untouched
            // (StructuredContent, Meta, block types identical).
            if (full.Length <= limit) return result;

            // Atomic: stage + head slice under one lock. Two separate locks would let another thread's Put evict
            // our entry in between, returning Error != null and Text="" ("successful but empty" with lost content).
            var (id, head) = ExportStore.PutAndSlice(toolName, target, full, limit);
            // fail-open: if head slice somehow fails, pass the full response through rather than dropping content.
            if (head.Error != null) return result;

            var meta = new JsonObject
            {
                ["truncated"] = true,
                ["exportId"] = id,
                ["offset"] = 0,
                ["returned"] = head.Returned,
                ["totalLength"] = head.TotalLength,
                ["nextOffset"] = head.NextOffset.HasValue ? JsonValue.Create(head.NextOffset.Value) : null,
                ["eof"] = head.Eof,
                ["hint"] = $"This is the first {head.Returned} chars of {toolName} ({head.TotalLength} total). "
                         + $"**To read the full text**: page forward with GetExport(exportId=\"{id}\", offset={head.NextOffset}) "
                         + "until eof=true; each page is a **character slice** that may split lines or JSON — "
                         + "concatenate all pages before parsing, never parse a single page. "
                         + $"**If the user wants a file**: use SaveExport(exportId=\"{id}\", outputPath=...) to write directly to disk "
                         + "(it returns only the path, not the content, so do not use it to read the output yourself)."
            };

            var stub = new JsonObject
            {
                ["message"] = head.Text,
                ["meta"] = meta.DeepClone()
            };

            return new CallToolResult
            {
                IsError = false,
                // Replace structured output too, otherwise the host still forwards the full payload to the model.
                StructuredContent = stub,
                Content = new List<ContentBlock>
                {
                    new TextContentBlock { Text = stub.ToJsonString(StubJson) }
                }
            };
        }
    }
}
