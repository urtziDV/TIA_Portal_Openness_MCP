using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace TiaMcpServer.Cli
{
    /// <summary>
    /// One-click MCP registration: writes the `tia-portal` server entry into an AI host's
    /// config file (Claude Desktop / Claude Code / Cursor / VS Code), pointing at the exe
    /// that matches the machine's TIA version — no REPLACE_ME, no manual JSON editing.
    /// Merges into existing config (keeps other servers and unrelated keys), backs up the
    /// old file first. Shipped inside the engine so the bundle needs no extra tool.
    /// </summary>
    public static class McpConfigInstaller
    {
        public const string ServerKey = "tia-portal";

        public static string VersionedServerKey(int tiaMajorVersion) => $"{ServerKey}-v{tiaMajorVersion}";

        /// <summary>
        /// Validates and normalizes an MCP server key used in JSON and TOML host configs.
        /// Defaults null/whitespace to <see cref="ServerKey"/> ("tia-portal").
        /// </summary>
        public static string NormalizeServerKey(string? serverKey)
        {
            if (string.IsNullOrWhiteSpace(serverKey)) return ServerKey;
            string trimmed = serverKey!.Trim();
            foreach (char c in trimmed)
            {
                bool ok = (c >= 'A' && c <= 'Z')
                       || (c >= 'a' && c <= 'z')
                       || (c >= '0' && c <= '9')
                       || c == '_' || c == '-';
                if (!ok)
                    throw new ArgumentException($"Invalid MCP server key '{serverKey}': only letters, digits, '-' and '_' are allowed.");
            }
            return trimmed;
        }

        // Keep Unicode path segments (e.g. Spanish accents) human-readable instead of \uXXXX escapes.
        private static readonly JsonSerializerOptions JsonOpts = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };

        /// <summary>Config file schema family.</summary>
        public enum HostStyle
        {
            /// <summary>Root key "mcpServers", entry {command,args} (Claude Desktop / Claude Code / Cursor).</summary>
            McpServers,
            /// <summary>Root key "servers", entry {type:"stdio",command,args} (VS Code mcp.json).</summary>
            VsCode,
            /// <summary>TOML [mcp_servers.*] sections (OpenAI Codex ~/.codex/config.toml).</summary>
            CodexToml,
            /// <summary>Cordis YAML patch (- insert: @deepseek-ai/dsh-mcp-client) for DeepSeek Harness.</summary>
            DeepSeekHarnessYaml,
        }

        public class Host
        {
            public string Name;
            public string ConfigPath;
            public HostStyle Style;
            public Host(string name, string path, HostStyle style)
            {
                Name = name; ConfigPath = path; Style = style;
            }
        }

        public static List<Host> KnownHosts()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            string? dshEnv = Environment.GetEnvironmentVariable("DSH_HOME");
            string dshHome = !string.IsNullOrWhiteSpace(dshEnv) ? dshEnv! : Path.Combine(userProfile, ".dsh");
            return new List<Host>
            {
                new Host("Claude Desktop",   Path.Combine(appData, "Claude", "claude_desktop_config.json"), HostStyle.McpServers),
                new Host("Claude Code",      Path.Combine(userProfile, ".claude.json"),                     HostStyle.McpServers),
                new Host("Cursor",           Path.Combine(userProfile, ".cursor", "mcp.json"),              HostStyle.McpServers),
                new Host("VS Code",          Path.Combine(appData, "Code", "User", "mcp.json"),             HostStyle.VsCode),
                // Additional supported AI hosts.
                new Host("Codex",            Path.Combine(userProfile, ".codex", "config.toml"),            HostStyle.CodexToml),
                new Host("Gemini CLI",       Path.Combine(userProfile, ".gemini", "settings.json"),         HostStyle.McpServers),
                new Host("Antigravity",      Path.Combine(userProfile, ".gemini", "config", "mcp_config.json"), HostStyle.McpServers),
                new Host("DeepSeek Harness", Path.Combine(dshHome, "profiles", "web", "cordis.patch.yml"),  HostStyle.DeepSeekHarnessYaml),
                new Host("Windsurf",         Path.Combine(userProfile, ".codeium", "windsurf", "mcp_config.json"), HostStyle.McpServers),
                new Host("Cline",            Path.Combine(appData, "Code", "User", "globalStorage",
                                                          "saoudrizwan.claude-dev", "settings",
                                                          "cline_mcp_settings.json"),                       HostStyle.McpServers),
            };
        }

        /// <summary>Full path of the currently running engine exe.</summary>
        public static string OwnExePath()
        {
            try { return System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName ?? System.Reflection.Assembly.GetExecutingAssembly().Location; }
            catch { return System.Reflection.Assembly.GetExecutingAssembly().Location; }
        }

        /// <summary>
        /// The exe the config should point at for <paramref name="tiaMajorVersion"/>: this exe
        /// when it matches, otherwise the sibling built for that version (falls back to this
        /// exe — it self-routes at startup anyway, this just avoids the extra hop).
        /// </summary>
        public static string ExeForVersion(int tiaMajorVersion)
        {
            if (tiaMajorVersion == Siemens.EngineRouter.CompiledTiaMajorVersion) return OwnExePath();
            return Siemens.EngineRouter.FindSiblingExe(tiaMajorVersion) ?? OwnExePath();
        }

        public static JsonObject BuildServerEntry(
            string exePath,
            int tiaMajorVersion,
            HostStyle style,
            bool full = false,
            bool allowWrite = false,
            bool allowPlcDownload = false,
            string? lang = null,
            string? auditLogPath = null)
        {
            var entry = new JsonObject();
            if (style == HostStyle.VsCode) entry["type"] = "stdio";
            entry["command"] = exePath;
            var args = new JsonArray(
                JsonValue.Create("--tia-major-version"),
                JsonValue.Create(tiaMajorVersion.ToString()));
            if (!string.IsNullOrWhiteSpace(lang))
            {
                args.Add(JsonValue.Create("--lang"));
                args.Add(JsonValue.Create(lang!.Trim().ToLowerInvariant()));
            }
            if (allowWrite) args.Add(JsonValue.Create("--allow-write"));
            if (allowPlcDownload) args.Add(JsonValue.Create("--allow-plc-download"));
            if (!string.IsNullOrWhiteSpace(auditLogPath))
            {
                args.Add(JsonValue.Create("--audit-log"));
                args.Add(JsonValue.Create(auditLogPath!.Trim()));
            }
            entry["args"] = args;
            // The engine defaults to the lite roster and safe read-only mode on its own.
            // Only the --full opt-out needs an env entry (full exceeds VS Code/Copilot 128 and Windsurf 100 caps).
            if (full) entry["env"] = new JsonObject { ["TIA_MCP_PROFILE"] = "full" };
            return entry;
        }

        /// <summary>Pretty single-server snippet for hosts we don't write automatically.</summary>
        public static string Snippet(
            string exePath,
            int tiaMajorVersion,
            HostStyle style = HostStyle.McpServers,
            bool full = false,
            bool allowWrite = false,
            bool allowPlcDownload = false,
            string? lang = null,
            string? auditLogPath = null,
            string? serverKey = null)
        {
            string key = NormalizeServerKey(serverKey);
            if (style == HostStyle.CodexToml)
                return CodexTomlSection(exePath, tiaMajorVersion, full, allowWrite, allowPlcDownload, lang, auditLogPath, key);
            if (style == HostStyle.DeepSeekHarnessYaml)
                return DeepSeekHarnessYamlSection(exePath, tiaMajorVersion, full, allowWrite, allowPlcDownload, lang, auditLogPath, key);
            string rootKey = style == HostStyle.VsCode ? "servers" : "mcpServers";
            var root = new JsonObject
            {
                [rootKey] = new JsonObject { [key] = BuildServerEntry(exePath, tiaMajorVersion, style, full, allowWrite, allowPlcDownload, lang, auditLogPath) }
            };
            return root.ToJsonString(JsonOpts);
        }

        /// <summary>
        /// Upserts one server entry (default: tia-portal) into one host config without touching
        /// other entries (including side-by-side tia-portal-v19 / tia-portal-v20 entries).
        /// Returns a human-readable status line. Throws on hard I/O / parse failure.
        /// </summary>
        public static string Apply(
            string configPath,
            string exePath,
            int tiaMajorVersion,
            HostStyle style = HostStyle.McpServers,
            bool full = false,
            bool allowWrite = false,
            bool allowPlcDownload = false,
            string? lang = null,
            string? auditLogPath = null,
            string? serverKey = null)
        {
            string key = NormalizeServerKey(serverKey);
            var dir = Path.GetDirectoryName(configPath);
            if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
            if (style == HostStyle.CodexToml)
                return ApplyCodexToml(configPath, exePath, tiaMajorVersion, full, allowWrite, allowPlcDownload, lang, auditLogPath, key);
            if (style == HostStyle.DeepSeekHarnessYaml)
                return ApplyDeepSeekHarnessYaml(configPath, exePath, tiaMajorVersion, full, allowWrite, allowPlcDownload, lang, auditLogPath, key);

            JsonObject root;
            if (File.Exists(configPath))
            {
                var text = File.ReadAllText(configPath);
                root = string.IsNullOrWhiteSpace(text)
                    ? new JsonObject()
                    : JsonNode.Parse(text) as JsonObject ?? throw new InvalidDataException("existing config is not a JSON object");
                File.Copy(configPath, configPath + ".bak", overwrite: true);
            }
            else
            {
                root = new JsonObject();
            }

            string rootKey = style == HostStyle.VsCode ? "servers" : "mcpServers";
            if (root[rootKey] is not JsonObject servers)
            {
                servers = new JsonObject();
                root[rootKey] = servers;
            }

            bool existed = servers.ContainsKey(key);
            servers[key] = BuildServerEntry(exePath, tiaMajorVersion, style, full, allowWrite, allowPlcDownload, lang, auditLogPath);

            AtomicWriteAllText(configPath, root.ToJsonString(JsonOpts));
            return (existed ? "updated" : "wrote") + " " + key + " -> " + configPath;
        }

        private static bool IsManagedKey(string name) =>
            string.Equals(name, ServerKey, StringComparison.OrdinalIgnoreCase)
            || name.StartsWith(ServerKey + "-", StringComparison.OrdinalIgnoreCase);

        /// <summary>
        /// Returns all managed entries ("tia-portal" and "tia-portal-*", e.g. side-by-side
        /// "tia-portal-v19" / "tia-portal-v20") configured in the host along with their command path.
        /// </summary>
        public static Dictionary<string, string> RegisteredCommands(Host host)
        {
            var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!File.Exists(host.ConfigPath)) return result;
                string text = File.ReadAllText(host.ConfigPath);

                if (host.Style == HostStyle.CodexToml)
                {
                    string? currentKey = null;
                    foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
                    {
                        var trimmed = line.TrimStart();
                        if (trimmed.StartsWith("[", StringComparison.Ordinal))
                        {
                            currentKey = null;
                            var sec = System.Text.RegularExpressions.Regex.Match(trimmed, @"^\[mcp_servers\.([A-Za-z0-9_-]+)\]\s*$");
                            if (sec.Success && IsManagedKey(sec.Groups[1].Value))
                                currentKey = sec.Groups[1].Value;
                            continue;
                        }
                        if (currentKey == null) continue;
                        var m = System.Text.RegularExpressions.Regex.Match(trimmed, @"^command\s*=\s*(['""])(.*)\1\s*$");
                        if (m.Success) result[currentKey] = m.Groups[2].Value;
                    }
                    return result;
                }

                if (host.Style == HostStyle.DeepSeekHarnessYaml)
                {
                    string? currentKey = null;
                    foreach (var line in text.Replace("\r\n", "\n").Split('\n'))
                    {
                        var trimmed = line.Trim();
                        var idMatch = System.Text.RegularExpressions.Regex.Match(trimmed, @"^-\s+id:\s*(['""]?)([A-Za-z0-9_-]+)\1\s*$");
                        if (idMatch.Success)
                        {
                            string id = idMatch.Groups[2].Value;
                            string candidate = id.StartsWith("mcp-", StringComparison.OrdinalIgnoreCase) ? id.Substring(4) : id;
                            currentKey = IsManagedKey(candidate) ? candidate : null;
                            continue;
                        }
                        var snMatch = System.Text.RegularExpressions.Regex.Match(trimmed, @"^serverName:\s*(['""]?)([A-Za-z0-9_-]+)\1\s*$");
                        if (snMatch.Success)
                        {
                            string sn = snMatch.Groups[2].Value;
                            currentKey = IsManagedKey(sn) ? sn : null;
                            continue;
                        }
                        if (currentKey == null) continue;
                        var cmdMatch = System.Text.RegularExpressions.Regex.Match(trimmed, @"^command:\s*(.+)$");
                        if (cmdMatch.Success)
                        {
                            result[currentKey] = UnquoteYamlScalar(cmdMatch.Groups[1].Value.Trim());
                            currentKey = null;
                        }
                    }
                    return result;
                }

                if (JsonNode.Parse(text) is not JsonObject root) return result;
                string rootKey = host.Style == HostStyle.VsCode ? "servers" : "mcpServers";
                if (root[rootKey] is not JsonObject servers) return result;
                foreach (var kv in servers)
                {
                    if (!IsManagedKey(kv.Key)) continue;
                    if (kv.Value is JsonObject entry && entry["command"] != null)
                    {
                        var cmd = entry["command"]!.GetValue<string>();
                        if (cmd != null) result[kv.Key] = cmd;
                    }
                }
            }
            catch { }
            return result;
        }

        /// <summary>
        /// The engine path a host is currently configured to launch, or null when the host has no
        /// tia-portal (or tia-portal-*) entry. Prefers "tia-portal" when multiple exist.
        /// </summary>
        public static string? RegisteredCommand(Host host)
        {
            var all = RegisteredCommands(host);
            if (all.Count == 0) return null;
            if (all.TryGetValue(ServerKey, out var direct)) return direct;
            foreach (var kv in all) return kv.Value;
            return null;
        }

        /// <summary>The TOML section Codex needs; standalone so `config --print` can show it too.</summary>
        private static string CodexTomlSection(
            string exePath,
            int tiaMajorVersion,
            bool full,
            bool allowWrite,
            bool allowPlcDownload,
            string? lang,
            string? auditLogPath,
            string key)
        {
            var args = new List<string> { "\"--tia-major-version\"", "\"" + tiaMajorVersion + "\"" };
            if (!string.IsNullOrWhiteSpace(lang))
            {
                args.Add("\"--lang\"");
                args.Add("\"" + lang!.Trim().ToLowerInvariant() + "\"");
            }
            if (allowWrite) args.Add("\"--allow-write\"");
            if (allowPlcDownload) args.Add("\"--allow-plc-download\"");
            if (!string.IsNullOrWhiteSpace(auditLogPath))
            {
                args.Add("\"--audit-log\"");
                args.Add(TomlString(auditLogPath!.Trim()));
            }
            var sb = new StringBuilder();
            sb.AppendLine("[mcp_servers." + key + "]");
            sb.AppendLine("command = " + TomlString(exePath));
            sb.AppendLine("args = [" + string.Join(", ", args) + "]");
            // TIA needs far longer to come up than Codex's 10s default; without this Codex kills
            // the server mid-startup and reports it as a crash.
            sb.AppendLine("startup_timeout_sec = 120");
            if (full)
            {
                sb.AppendLine();
                sb.AppendLine("[mcp_servers." + key + ".env]");
                sb.AppendLine("TIA_MCP_PROFILE = \"full\"");
            }
            return sb.ToString();
        }

        /// <summary>
        /// Codex config is TOML. Drop only the targeted [mcp_servers.&lt;key&gt;] section line by line
        /// and append a fresh one so other servers (and other TIA versions) survive untouched.
        /// </summary>
        private static string ApplyCodexToml(
            string configPath,
            string exePath,
            int tiaMajorVersion,
            bool full,
            bool allowWrite,
            bool allowPlcDownload,
            string? lang,
            string? auditLogPath,
            string key)
        {
            string text = "";
            bool existed = false;
            if (File.Exists(configPath))
            {
                File.Copy(configPath, configPath + ".bak", overwrite: true);
                var kept = new List<string>();
                bool inTia = false;
                foreach (var line in File.ReadAllText(configPath).Replace("\r\n", "\n").Split('\n'))
                {
                    var trimmed = line.TrimStart();
                    if (trimmed.StartsWith("[", StringComparison.Ordinal))
                    {
                        inTia = trimmed.StartsWith("[mcp_servers." + key + "]", StringComparison.Ordinal)
                             || trimmed.StartsWith("[mcp_servers." + key + ".", StringComparison.Ordinal);
                        if (inTia) existed = true;
                    }
                    if (!inTia) kept.Add(line);
                }
                text = string.Join(Environment.NewLine, kept).TrimEnd();
            }

            var sb = new StringBuilder(text);
            if (sb.Length > 0) { sb.AppendLine(); sb.AppendLine(); }
            sb.Append(CodexTomlSection(exePath, tiaMajorVersion, full, allowWrite, allowPlcDownload, lang, auditLogPath, key));
            AtomicWriteAllText(configPath, sb.ToString());
            return (existed ? "updated" : "wrote") + " " + key + " -> " + configPath;
        }

        /// <summary>Windows path as a TOML literal string (no backslash escaping inside '...').</summary>
        private static string TomlString(string s)
        {
            if (s.IndexOf('\'') < 0 && s.IndexOf('\n') < 0 && s.IndexOf('\r') < 0) return "'" + s + "'";
            return "\"" + s.Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\r", "").Replace("\n", "\\n") + "\"";
        }

        private static string YamlSingleQuote(string s) => "'" + s.Replace("'", "''") + "'";

        private static string UnquoteYamlScalar(string raw)
        {
            if (raw.Length >= 2 && raw[0] == '\'' && raw[raw.Length - 1] == '\'')
                return raw.Substring(1, raw.Length - 2).Replace("''", "'");
            if (raw.Length >= 2 && raw[0] == '"' && raw[raw.Length - 1] == '"')
                return raw.Substring(1, raw.Length - 2).Replace("\\\"", "\"").Replace("\\\\", "\\");
            return raw;
        }

        private static string DeepSeekHarnessYamlSection(
            string exePath,
            int tiaMajorVersion,
            bool full,
            bool allowWrite,
            bool allowPlcDownload,
            string? lang,
            string? auditLogPath,
            string key)
        {
            var args = new List<string> { "--tia-major-version", tiaMajorVersion.ToString() };
            if (!string.IsNullOrWhiteSpace(lang))
            {
                args.Add("--lang");
                args.Add(lang!.Trim().ToLowerInvariant());
            }
            if (allowWrite) args.Add("--allow-write");
            if (allowPlcDownload) args.Add("--allow-plc-download");
            if (!string.IsNullOrWhiteSpace(auditLogPath))
            {
                args.Add("--audit-log");
                args.Add(auditLogPath!.Trim());
            }

            var sb = new StringBuilder();
            sb.AppendLine("# BEGIN TIA-PORTAL-MCP: " + key);
            sb.AppendLine("- insert:");
            sb.AppendLine("    - id: mcp-" + key);
            sb.AppendLine("      name: '@deepseek-ai/dsh-mcp-client'");
            sb.AppendLine("      config:");
            sb.AppendLine("        serverName: " + key);
            sb.AppendLine("        transport: stdio");
            sb.AppendLine("        command: " + YamlSingleQuote(exePath));
            sb.AppendLine("        args:");
            foreach (var arg in args)
                sb.AppendLine("          - " + YamlSingleQuote(arg));
            if (full)
            {
                sb.AppendLine("        env:");
                sb.AppendLine("          TIA_MCP_PROFILE: 'full'");
            }
            sb.AppendLine("# END TIA-PORTAL-MCP: " + key);
            return sb.ToString();
        }

        /// <summary>
        /// DeepSeek Harness (Cordis) uses cordis.patch.yml. Replace only the managed marker block
        /// for <paramref name="key"/> so other plugins and other TIA versions remain untouched.
        /// </summary>
        private static string ApplyDeepSeekHarnessYaml(
            string configPath,
            string exePath,
            int tiaMajorVersion,
            bool full,
            bool allowWrite,
            bool allowPlcDownload,
            string? lang,
            string? auditLogPath,
            string key)
        {
            string beginMarker = "# BEGIN TIA-PORTAL-MCP: " + key;
            string endMarker = "# END TIA-PORTAL-MCP: " + key;
            string text = "";
            bool existed = false;

            if (File.Exists(configPath))
            {
                File.Copy(configPath, configPath + ".bak", overwrite: true);
                var kept = new List<string>();
                bool inside = false;
                foreach (var line in File.ReadAllText(configPath).Replace("\r\n", "\n").Split('\n'))
                {
                    var trimmed = line.Trim();
                    if (string.Equals(trimmed, beginMarker, StringComparison.Ordinal))
                    {
                        inside = true;
                        existed = true;
                        continue;
                    }
                    if (inside)
                    {
                        if (string.Equals(trimmed, endMarker, StringComparison.Ordinal))
                            inside = false;
                        continue;
                    }
                    kept.Add(line);
                }
                text = string.Join(Environment.NewLine, kept).TrimEnd();
            }

            var sb = new StringBuilder(text);
            if (sb.Length > 0) { sb.AppendLine(); sb.AppendLine(); }
            sb.Append(DeepSeekHarnessYamlSection(exePath, tiaMajorVersion, full, allowWrite, allowPlcDownload, lang, auditLogPath, key));
            AtomicWriteAllText(configPath, sb.ToString());
            return (existed ? "updated" : "wrote") + " " + key + " -> " + configPath;
        }

        /// <summary>Temp file + replace: a crash mid-write must not truncate the user's config.</summary>
        private static void AtomicWriteAllText(string path, string content)
        {
            string tmp = path + ".tmp." + Guid.NewGuid().ToString("N");
            try
            {
                File.WriteAllText(tmp, content, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(tmp, path, null);
                else File.Move(tmp, path);
            }
            finally
            {
                try { if (File.Exists(tmp)) File.Delete(tmp); } catch { }
            }
        }
    }
}
