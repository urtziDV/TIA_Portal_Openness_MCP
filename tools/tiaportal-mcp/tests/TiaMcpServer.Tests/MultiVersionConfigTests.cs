using System;
using System.IO;
using System.Text.Json.Nodes;
using TiaMcpServer.Cli;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// Verifies conflict-free side-by-side multi-version MCP registration across all host config
    /// formats (mcpServers JSON, VS Code servers JSON, and Codex TOML).
    /// </summary>
    internal static class MultiVersionConfigTests
    {
        public static void Run(Action<bool, string> check)
        {
            string tmpDir = Path.Combine(Path.GetTempPath(), "tia-multiver-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(tmpDir);
            try
            {
                // ---- Server key normalization & validation ----
                check(McpConfigInstaller.NormalizeServerKey(null) == "tia-portal", "null server key defaults to tia-portal");
                check(McpConfigInstaller.NormalizeServerKey("   ") == "tia-portal", "blank server key defaults to tia-portal");
                check(McpConfigInstaller.NormalizeServerKey(" tia-portal-v19 ") == "tia-portal-v19", "valid server key is trimmed");
                check(McpConfigInstaller.VersionedServerKey(19) == "tia-portal-v19", "VersionedServerKey(19) == tia-portal-v19");
                check(McpConfigInstaller.VersionedServerKey(20) == "tia-portal-v20", "VersionedServerKey(20) == tia-portal-v20");

                foreach (var bad in new[] { "tia portal", "tia[19]", "tia\"19", "tia.19" })
                {
                    bool threw = false;
                    try { McpConfigInstaller.NormalizeServerKey(bad); }
                    catch (ArgumentException) { threw = true; }
                    check(threw, $"NormalizeServerKey rejects invalid key '{bad}'");
                }

                // ---- JSON mcpServers style: default + side-by-side V19/V20 coexistence ----
                string jsonPath = Path.Combine(tmpDir, "mcp.json");
                McpConfigInstaller.Apply(jsonPath, @"C:\tia\v19\TiaMcpServer.exe", 19, McpConfigInstaller.HostStyle.McpServers, serverKey: McpConfigInstaller.VersionedServerKey(19));
                McpConfigInstaller.Apply(jsonPath, @"C:\tia\v20\TiaMcpServer.exe", 20, McpConfigInstaller.HostStyle.McpServers, serverKey: McpConfigInstaller.VersionedServerKey(20));

                var root = JsonNode.Parse(File.ReadAllText(jsonPath)) as JsonObject;
                var servers = root?["mcpServers"] as JsonObject;
                check(servers != null && servers.ContainsKey("tia-portal-v19") && servers.ContainsKey("tia-portal-v20"),
                    "mcpServers preserves both tia-portal-v19 and tia-portal-v20 side-by-side");
                check(servers?["tia-portal-v19"]?["command"]?.GetValue<string>() == @"C:\tia\v19\TiaMcpServer.exe",
                    "mcpServers V19 command preserved");
                check(servers?["tia-portal-v20"]?["command"]?.GetValue<string>() == @"C:\tia\v20\TiaMcpServer.exe",
                    "mcpServers V20 command preserved");

                var jsonHost = new McpConfigInstaller.Host("Cursor", jsonPath, McpConfigInstaller.HostStyle.McpServers);
                var jsonCmds = McpConfigInstaller.RegisteredCommands(jsonHost);
                check(jsonCmds.Count == 2 && jsonCmds["tia-portal-v19"] == @"C:\tia\v19\TiaMcpServer.exe" && jsonCmds["tia-portal-v20"] == @"C:\tia\v20\TiaMcpServer.exe",
                    "RegisteredCommands discovers both V19 and V20 in mcpServers JSON");

                // ---- VS Code servers style: side-by-side + default coexistence ----
                string vsPath = Path.Combine(tmpDir, "vscode-mcp.json");
                McpConfigInstaller.Apply(vsPath, @"C:\tia\v21\TiaMcpServer.exe", 21, McpConfigInstaller.HostStyle.VsCode);
                McpConfigInstaller.Apply(vsPath, @"C:\tia\v19\TiaMcpServer.exe", 19, McpConfigInstaller.HostStyle.VsCode, serverKey: McpConfigInstaller.VersionedServerKey(19));

                var vsHost = new McpConfigInstaller.Host("VS Code", vsPath, McpConfigInstaller.HostStyle.VsCode);
                var vsCmds = McpConfigInstaller.RegisteredCommands(vsHost);
                check(vsCmds.Count == 2 && vsCmds.ContainsKey("tia-portal") && vsCmds.ContainsKey("tia-portal-v19"),
                    "VS Code servers keeps default tia-portal and tia-portal-v19 side-by-side");
                check(McpConfigInstaller.RegisteredCommand(vsHost) == @"C:\tia\v21\TiaMcpServer.exe",
                    "RegisteredCommand prefers default tia-portal when multiple exist");

                // ---- Codex TOML style: side-by-side V19/V20 + unrelated server + default upsert safety ----
                string tomlPath = Path.Combine(tmpDir, "config.toml");
                File.WriteAllText(tomlPath, "[mcp_servers.other]\ncommand = 'C:\\other\\srv.exe'\n");
                McpConfigInstaller.Apply(tomlPath, @"C:\tia\v19\TiaMcpServer.exe", 19, McpConfigInstaller.HostStyle.CodexToml, serverKey: McpConfigInstaller.VersionedServerKey(19));
                McpConfigInstaller.Apply(tomlPath, @"C:\tia\v20\TiaMcpServer.exe", 20, McpConfigInstaller.HostStyle.CodexToml, serverKey: McpConfigInstaller.VersionedServerKey(20));
                // Upserting default "tia-portal" must NOT drop "tia-portal-v19" or "tia-portal-v20".
                McpConfigInstaller.Apply(tomlPath, @"C:\tia\v21\TiaMcpServer.exe", 21, McpConfigInstaller.HostStyle.CodexToml);

                var tomlText = File.ReadAllText(tomlPath);
                check(tomlText.Contains("[mcp_servers.other]"), "Codex TOML preserves unrelated server");
                check(tomlText.Contains("[mcp_servers.tia-portal-v19]"), "Codex TOML preserves tia-portal-v19");
                check(tomlText.Contains("[mcp_servers.tia-portal-v20]"), "Codex TOML preserves tia-portal-v20");
                check(tomlText.Contains("[mcp_servers.tia-portal]"), "Codex TOML writes default tia-portal");

                var codexHost = new McpConfigInstaller.Host("Codex", tomlPath, McpConfigInstaller.HostStyle.CodexToml);
                var codexCmds = McpConfigInstaller.RegisteredCommands(codexHost);
                check(codexCmds.Count == 3
                      && codexCmds["tia-portal-v19"] == @"C:\tia\v19\TiaMcpServer.exe"
                      && codexCmds["tia-portal-v20"] == @"C:\tia\v20\TiaMcpServer.exe"
                      && codexCmds["tia-portal"] == @"C:\tia\v21\TiaMcpServer.exe",
                    "RegisteredCommands parses all 3 side-by-side Codex TOML entries without ignoring versioned keys");
            }
            finally
            {
                try { Directory.Delete(tmpDir, true); } catch { }
            }
        }
    }
}
