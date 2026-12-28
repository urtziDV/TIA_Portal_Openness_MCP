using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Append-only JSONL audit log for safety-sensitive and refused tool calls.
    /// Zero external dependencies so the offline test suite can verify redaction and formatting.
    /// </summary>
    public static class AuditLogger
    {
        private static readonly object Sync = new object();
        private static string? _cliPathOverride;

        private static readonly string[] SecretKeyMarkers =
        {
            "password", "passwd", "secret", "token", "apikey", "api_key", "credential", "key"
        };

        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = false,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        public static void Configure(string? path)
        {
            _cliPathOverride = string.IsNullOrWhiteSpace(path) ? null : path!.Trim();
        }

        public static void ResetForTests()
        {
            _cliPathOverride = null;
        }

        public static string DefaultLogPath()
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            if (string.IsNullOrWhiteSpace(localAppData))
                localAppData = Path.GetTempPath();
            return Path.Combine(localAppData, "TiaPortalMcp", "audit.jsonl");
        }

        /// <summary>Returns the resolved log file path, or null if auditing is explicitly disabled.</summary>
        public static string? ResolvedPath()
        {
            var raw = _cliPathOverride;
            if (string.IsNullOrWhiteSpace(raw))
                raw = Environment.GetEnvironmentVariable("TIA_MCP_AUDIT_LOG");
            raw = raw?.Trim();
            if (string.Equals(raw, "off", StringComparison.OrdinalIgnoreCase)
                || string.Equals(raw, "none", StringComparison.OrdinalIgnoreCase)
                || string.Equals(raw, "false", StringComparison.OrdinalIgnoreCase)
                || string.Equals(raw, "0", StringComparison.Ordinal))
                return null;
            return string.IsNullOrWhiteSpace(raw) ? DefaultLogPath() : raw!;
        }

        public static void Record(
            string toolName,
            string tier,
            string decision,
            string outcome,
            long durationMs,
            IReadOnlyDictionary<string, string?>? args = null,
            string? reason = null)
        {
            var path = ResolvedPath();
            if (path == null) return;

            try
            {
                var redacted = RedactArgs(args);
                var entry = new Dictionary<string, object?>
                {
                    ["timestampUtc"] = DateTime.UtcNow.ToString("O"),
                    ["tool"] = toolName ?? "",
                    ["tier"] = tier ?? "unknown",
                    ["decision"] = decision ?? "",
                    ["outcome"] = outcome ?? "",
                    ["durationMs"] = durationMs < 0 ? 0 : durationMs,
                };
                if (!string.IsNullOrWhiteSpace(reason)) entry["reason"] = reason;
                if (redacted != null && redacted.Count > 0) entry["args"] = redacted;

                var line = JsonSerializer.Serialize(entry, JsonOpts) + Environment.NewLine;
                var dir = Path.GetDirectoryName(path);
                lock (Sync)
                {
                    if (!string.IsNullOrWhiteSpace(dir)) Directory.CreateDirectory(dir);
                    File.AppendAllText(path, line, new UTF8Encoding(false));
                }
            }
            catch
            {
                // Auditing must never crash or block an engineering call on transient filesystem errors.
            }
        }

        public static Dictionary<string, string?>? RedactArgs(IReadOnlyDictionary<string, string?>? args)
        {
            if (args == null || args.Count == 0) return null;
            var result = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var kv in args)
            {
                result[kv.Key] = IsSensitiveKey(kv.Key) ? "***" : Truncate(kv.Value, 256);
            }
            return result;
        }

        private static bool IsSensitiveKey(string key)
        {
            if (string.IsNullOrWhiteSpace(key)) return false;
            var k = key.ToLowerInvariant();
            foreach (var marker in SecretKeyMarkers)
            {
                if (k.Contains(marker)) return true;
            }
            return false;
        }

        private static string? Truncate(string? value, int maxLen)
        {
            if (value == null || value.Length <= maxLen) return value;
            return value.Substring(0, maxLen) + "...";
        }
    }
}
