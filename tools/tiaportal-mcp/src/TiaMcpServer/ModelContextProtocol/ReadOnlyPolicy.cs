using System;
using System.Collections.Generic;
using TiaMcpServer.I18n;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Two-tier safe-by-default execution policy for the MCP server.
    ///
    /// Tier 0 (read-only, default ON): reads, exports (written to caller path, never modifying
    /// the project), the export store, and session selection tools (excluding closeForeignProject=true).
    ///
    /// Tier 1 (offline project writes): requires explicit opt-in via --allow-write or
    /// TIA_MCP_ALLOW_WRITE=1. Still blocks live PLC download/online mutation tools.
    ///
    /// Tier 2 (live PLC writes/downloads): DownloadToPlc, GoOnline, SetWatchTableModifyValue,
    /// and reflection InvokeObject/InvokeService with allowWrite=true require explicit opt-in via
    /// --allow-plc-download or TIA_MCP_ALLOW_PLC_DOWNLOAD=1.
    ///
    /// Hard override: --read-only (or TIA_MCP_READ_ONLY=1) forces strict read-only mode even if
    /// --allow-write or --allow-plc-download were also supplied.
    ///
    /// Zero Siemens/MCP dependencies so the offline test suite can pin every rule.
    /// </summary>
    public static class ReadOnlyPolicy
    {
        private static bool _cliForceReadOnly;
        private static bool _cliAllowWrite;
        private static bool _cliAllowPlcDownload;

        /// <summary>Backward-compatible CLI setter for --read-only.</summary>
        public static void EnableFromCli(bool on) { if (on) _cliForceReadOnly = true; }

        /// <summary>Applies all CLI safety flags. Call before building the MCP host.</summary>
        public static void Configure(bool forceReadOnly, bool allowWrite, bool allowPlcDownload)
        {
            _cliForceReadOnly = forceReadOnly;
            _cliAllowWrite = allowWrite;
            _cliAllowPlcDownload = allowPlcDownload;
        }

        public static void ResetForTests()
        {
            _cliForceReadOnly = false;
            _cliAllowWrite = false;
            _cliAllowPlcDownload = false;
        }

        public static bool IsForcedReadOnly =>
            _cliForceReadOnly || IsTrueText(Environment.GetEnvironmentVariable("TIA_MCP_READ_ONLY"));

        public static bool AllowWrite =>
            !IsForcedReadOnly && (_cliAllowWrite || IsTrueText(Environment.GetEnvironmentVariable("TIA_MCP_ALLOW_WRITE")));

        public static bool AllowPlcDownload =>
            !IsForcedReadOnly && (_cliAllowPlcDownload || IsTrueText(Environment.GetEnvironmentVariable("TIA_MCP_ALLOW_PLC_DOWNLOAD")));

        /// <summary>True whenever offline project writes are blocked (the safe default).</summary>
        public static bool Enabled => !AllowWrite;

        /// <summary>Live PLC operations gated behind Tier 2 (--allow-plc-download).</summary>
        private static readonly HashSet<string> LivePlcWriteTools = new HashSet<string>(StringComparer.Ordinal)
        {
            "DownloadToPlc", "GoOnline", "SetWatchTableModifyValue",
        };

        // Session tools only change which project / instance is open, never its content.
        // Their option to close a project the user opened is refused separately below.
        private static readonly HashSet<string> SessionTools = new HashSet<string>(StringComparer.Ordinal)
        {
            "Connect", "ConnectIsolated", "AttachToOpenProject", "OpenProject", "CloseProject", "Disconnect",
        };

        // Read-only despite a verb the classifier does not know; checked one by one.
        private static readonly HashSet<string> ExtraAllowed = new HashSet<string>(StringComparer.Ordinal)
        {
            "Bootstrap",            // environment / connection orientation
            "FindTools",            // roster search
            "CallTool",             // target is checked again inside CallTool
            "SaveExport",           // writes an already-read export into a file
        };

        public static bool IsLivePlcWrite(string? toolName, Func<string, bool?> argBool)
        {
            string name = toolName ?? "";
            if (LivePlcWriteTools.Contains(name)) return true;
            if ((name == "InvokeObject" || name == "InvokeService") && argBool("allowWrite") == true) return true;
            return false;
        }

        /// <summary>Returns the audit tier label: "read-only", "project-write", or "plc-live".</summary>
        public static string SafetyTier(string? toolName, Func<string, bool?> argBool)
        {
            if (IsLivePlcWrite(toolName, argBool)) return "plc-live";
            if (Refusal(toolName, argBool) == null) return "read-only";
            return "project-write";
        }

        /// <summary>
        /// Runtime gate that enforces the active two-tier flags.
        /// Returns null if the call is allowed; otherwise a localized refusal message.
        /// </summary>
        public static string? Evaluate(string? toolName, Func<string, bool?> argBool)
        {
            string name = toolName ?? "";

            // Tier 2: live PLC download / online mutation gate applies even when --allow-write is set.
            if (IsLivePlcWrite(name, argBool))
            {
                if (AllowPlcDownload) return null;
                if (IsForcedReadOnly)
                    return RefusedReadOnly(name, Loc.T(
                        "live PLC operation is blocked while --read-only (or TIA_MCP_READ_ONLY=1) is forced",
                        "la operación en PLC real está bloqueada mientras --read-only (o TIA_MCP_READ_ONLY=1) esté forzado"));
                return RefusedPlcLive(name);
            }

            // Tier 1: offline project writes require explicit --allow-write opt-in.
            if (AllowWrite) return null;

            return Refusal(name, argBool);
        }

        /// <summary>
        /// Pure read-only policy table: null = allowed in read-only mode; otherwise refusal text.
        /// <paramref name="argBool"/> returns a boolean argument of the call, or null when omitted.
        /// </summary>
        public static string? Refusal(string? toolName, Func<string, bool?> argBool)
        {
            string name = toolName ?? "";
            if (name == "Doctor")
            {
                // fix defaults to true and adds the Windows user to the Openness group.
                return argBool("fix") == false ? null
                    : RefusedReadOnly(name, Loc.T(
                        "it changes Windows group membership unless fix=false is passed",
                        "modifica la pertenencia a grupos de Windows salvo que se pase fix=false"));
            }
            if (SessionTools.Contains(name))
            {
                return argBool("closeForeignProject") == true
                    ? RefusedReadOnly(name, Loc.T(
                        "closeForeignProject=true would close a project the user opened",
                        "closeForeignProject=true cerraría un proyecto abierto por el usuario"))
                    : null;
            }
            if (ExtraAllowed.Contains(name)) return null;
            if (IsExport(name)) return null;
            if (ToolSafety.Classify(name).ReadOnly) return null;
            return RefusedReadOnly(name, Loc.T(
                "it is not on the read-only list (project changes, compile, save, download, online writes and unknown tools are refused)",
                "no está en la lista de solo lectura (cambios de proyecto, compilación, guardado, descarga, escrituras online y herramientas desconocidas se rechazan)"));
        }

        private static bool IsExport(string name)
            => name.Length > "Export".Length && name.StartsWith("Export", StringComparison.Ordinal) && char.IsUpper(name["Export".Length]);

        private static string RefusedReadOnly(string name, string why)
            => Loc.T(
                $"READ-ONLY MODE: '{name}' was refused because {why}. Nothing was executed. " +
                "Safe read-only mode is enabled by default; pass --allow-write (or TIA_MCP_ALLOW_WRITE=1) for offline project changes, and remove --read-only / TIA_MCP_READ_ONLY=1 if set.",
                $"MODO SOLO LECTURA: '{name}' fue rechazada porque {why}. No se ejecutó nada. " +
                "El modo seguro de solo lectura está activo por defecto; pasa --allow-write (o TIA_MCP_ALLOW_WRITE=1) para cambios en proyecto offline y quita --read-only / TIA_MCP_READ_ONLY=1 si está activo.");

        private static string RefusedPlcLive(string name)
            => Loc.T(
                $"PLC SAFETY LOCK: '{name}' was refused because live PLC download/online modification is disabled by default. Nothing was executed. " +
                "Restart the server with --allow-plc-download (or TIA_MCP_ALLOW_PLC_DOWNLOAD=1) only after verifying on a test PLC.",
                $"BLOQUEO DE SEGURIDAD PLC: '{name}' fue rechazada porque la descarga/modificación online en PLC real está desactivada por defecto. No se ejecutó nada. " +
                "Reinicia el servidor con --allow-plc-download (o TIA_MCP_ALLOW_PLC_DOWNLOAD=1) solo tras verificarlo en un PLC de pruebas.");

        private static bool IsTrueText(string? s)
        {
            s = s?.Trim();
            return string.Equals(s, "1", StringComparison.Ordinal)
                || string.Equals(s, "true", StringComparison.OrdinalIgnoreCase)
                || string.Equals(s, "yes", StringComparison.OrdinalIgnoreCase);
        }
    }
}
