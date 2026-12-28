namespace TiaMcpServer
{
    /// <summary>
    /// Production CLI options for TiaMcpServer (MCP stdio/HTTP host and declarative CLI).
    /// Legacy one-off development probes were removed to minimize the executable attack surface.
    /// </summary>
    public class CliOptions
    {
        public int? TiaMajorVersion { get; set; }
        public string? TiaPortalLocation { get; set; } // Explicit install root, e.g. C:\Program Files\Siemens\Automation\Portal V19
        public int? Logging { get; set; } // 0=none, 1=stderr, 2=Debug, 3=EventLog
        // Tool roster size: "lite" (default core tools) or "full" (all 239 tools).
        public string? Profile { get; set; }
        // Language override: "en" or "es". null = TIA_MCP_LANG env var or OS UI culture (default "en").
        public string? Language { get; set; }
        // --read-only: force strict read-only mode (overrides --allow-write and --allow-plc-download).
        public bool ReadOnly { get; set; }
        // --allow-write: opt in to Tier 1 offline project writes (safe read-only is default).
        public bool AllowWrite { get; set; }
        // --allow-plc-download: opt in to Tier 2 live PLC downloads/online mutations.
        public bool AllowPlcDownload { get; set; }
        // --audit-log: custom path for audit.jsonl (or "off" to disable).
        public string? AuditLogPath { get; set; }
        public string? Transport { get; set; } // "stdio" (default) or "http"
        public string? HttpPrefix { get; set; } // e.g. "http://127.0.0.1:8765/"
        public string? HttpApiKey { get; set; } // optional X-API-Key header value (or TIA_MCP_HTTP_API_KEY)
        public int? HttpTimeoutSeconds { get; set; } // HTTP request timeout
        public int? TiaStepTimeoutSeconds { get; set; }
        public bool PortalWithUserInterface { get; set; } // --with-ui: launch TIA with full GUI instead of headless

        public static CliOptions ParseArgs(string[] args)
        {
            var options = new CliOptions();
            for (int i = 0; i < args.Length; i++)
            {
                switch (args[i].ToLowerInvariant())
                {
                    case "-tia-major-version":
                    case "--tia-major-version":
                        if (i + 1 < args.Length && int.TryParse(args[i + 1], out int v))
                        {
                            options.TiaMajorVersion = v;
                            i++;
                        }
                        break;

                    case "-tia-portal-location":
                    case "--tia-portal-location":
                        if (i + 1 < args.Length)
                        {
                            options.TiaPortalLocation = args[i + 1];
                            i++;
                        }
                        break;

                    case "-lang":
                    case "--lang":
                        if (i + 1 < args.Length)
                        {
                            options.Language = args[i + 1];
                            i++;
                        }
                        break;

                    case "-read-only":
                    case "--read-only":
                        options.ReadOnly = true;
                        break;

                    case "-allow-write":
                    case "--allow-write":
                        options.AllowWrite = true;
                        break;

                    case "-allow-plc-download":
                    case "--allow-plc-download":
                        options.AllowPlcDownload = true;
                        break;

                    case "-audit-log":
                    case "--audit-log":
                        if (i + 1 < args.Length)
                        {
                            options.AuditLogPath = args[i + 1];
                            i++;
                        }
                        break;

                    case "-profile":
                    case "--profile":
                        if (i + 1 < args.Length)
                        {
                            options.Profile = args[i + 1];
                            i++;
                        }
                        break;

                    case "-logging":
                    case "--logging":
                        if (i + 1 < args.Length && int.TryParse(args[i + 1], out int l))
                        {
                            options.Logging = l;
                            i++;
                        }
                        break;

                    case "--tia-step-timeout-seconds":
                        if (i + 1 < args.Length && int.TryParse(args[i + 1], out int stepTimeoutSeconds))
                        {
                            options.TiaStepTimeoutSeconds = stepTimeoutSeconds;
                            i++;
                        }
                        break;

                    case "-with-ui":
                    case "--with-ui":
                        options.PortalWithUserInterface = true;
                        break;

                    case "--transport":
                        if (i + 1 < args.Length)
                        {
                            options.Transport = args[i + 1].ToLowerInvariant();
                            i++;
                        }
                        break;

                    case "--http-prefix":
                        if (i + 1 < args.Length)
                        {
                            options.HttpPrefix = args[i + 1];
                            i++;
                        }
                        break;

                    case "--http-api-key":
                        if (i + 1 < args.Length)
                        {
                            options.HttpApiKey = args[i + 1];
                            i++;
                        }
                        break;

                    case "--http-timeout-seconds":
                        if (i + 1 < args.Length)
                        {
                            if (int.TryParse(args[i + 1], out var seconds) && seconds > 0)
                                options.HttpTimeoutSeconds = seconds;
                            i++;
                        }
                        break;
                }
            }
            return options;
        }
    }
}
