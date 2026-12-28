using System;
using TiaMcpServer.I18n;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Central recovery-hint translator (EN / ES). Turns a raw Openness/runtime exception into a short,
    /// actionable suffix appended to tool error messages so callers know what to do next.
    /// Returns "" when nothing useful can be inferred.
    /// </summary>
    public static class McpHints
    {
        public static string Recovery(Exception? ex)
        {
            string m = Flatten(ex);
            if (m.Length == 0) return "";

            // not connected
            if (Has(m, "not connected") || Has(m, "connect first") || Has(m, "_portal") || Has(m, "no tia portal"))
                return Tip(Loc.T(
                    "call Connect first (the server also auto-connects when a TIA Portal is already running).",
                    "llama primero a Connect (el servidor también conecta automáticamente si TIA Portal ya está abierto)."));

            // no project bound
            if (Has(m, "no project is open") || Has(m, "project is null"))
                return Tip(Loc.T(
                    "open a project first: AttachToOpenProject(projectName) if it is already open in the TIA UI, else OpenProject(path) or CreateProject.",
                    "abre primero un proyecto: AttachToOpenProject(projectName) si ya está abierto en la interfaz de TIA, o OpenProject(path) / CreateProject."));

            // project already open by another session/UI
            if (Has(m, "already open") || Has(m, "opened by") || Has(m, "in use by another"))
                return Tip(Loc.T(
                    "the project is already open elsewhere — use AttachToOpenProject(projectName) instead of OpenProject.",
                    "el proyecto ya está abierto en otra sesión — usa AttachToOpenProject(projectName) en lugar de OpenProject."));

            // stale handle after project switch / TIA UI opened the project
            if (Has(m, "disposed"))
                return Tip(Loc.T(
                    "the software/project handle went stale (you switched project, or the TIA UI opened it). Re-bind with AttachToOpenProject(projectName) or GetProjectTree, then retry — do not reuse the old handle.",
                    "la referencia al proyecto/software quedó obsoleta (cambiaste de proyecto o lo abrió la interfaz de TIA). Vuelve a enlazar con AttachToOpenProject(projectName) o GetProjectTree y reintenta."));

            // online-mode lock (export/import/compile require offline)
            if (Has(m, "online mode") || Has(m, "not permitted in online") || Has(m, "supported in online"))
                return Tip(Loc.T(
                    "this operation needs the target offline. Call GoOfflineAll (releases the UI's online session and all others) or GoOffline(softwarePath), then retry.",
                    "esta operación requiere el objetivo en modo offline. Llama a GoOfflineAll o GoOffline(softwarePath) y reintenta."));

            // name / path not found
            if (Has(m, "not found") || Has(m, "does not exist") || Has(m, "could not be found") ||
                Has(m, "no such") || Has(m, "unable to locate") || Has(m, "cannot find"))
                return Tip(Loc.T(
                    "the name/path may be wrong — call GetProjectTree / GetSoftwareTree / GetBlocks to read the REAL names (plc software path defaults to 'PLC_1', HMI to 'HMI_RT_1') instead of guessing.",
                    "el nombre o ruta puede ser incorrecto — llama a GetProjectTree / GetSoftwareTree / GetBlocks para leer los nombres reales ('PLC_1', 'HMI_RT_1') en lugar de adivinarlos."));

            // version mismatch (V19 vs V20 vs V21)
            if (Has(m, "engineering version") || (Has(m, "version") && Has(m, "not supported")))
                return Tip(Loc.T(
                    "TIA version mismatch — run the exe that matches the installed TIA (V19 / V20 / V21), and ensure imported XML's <Engineering version> matches.",
                    "versión de TIA incompatible — ejecuta el binario acorde al TIA instalado (V19 / V20 / V21) y comprueba que <Engineering version> del XML coincida."));

            // openness group / permissions
            if (Has(m, "openness") && (Has(m, "group") || Has(m, "permission") || Has(m, "denied")))
                return Tip(Loc.T(
                    "add the Windows user to the 'Siemens TIA Openness' group (call EnsureOpennessUserGroup), then retry.",
                    "añade el usuario de Windows al grupo 'Siemens TIA Openness' (llama a EnsureOpennessUserGroup), cierra sesión y vuelve a entrar."));

            // know-how protected blocks
            if (Has(m, "know-how") || Has(m, "knowhow") || Has(m, "protected"))
                return Tip(Loc.T(
                    "the block is know-how protected and cannot be read/exported via Openness; unprotect it in the TIA UI.",
                    "el bloque tiene protección Know-How y no puede leerse ni exportarse vía Openness; desprotégelo en TIA Portal."));

            // download blocked because an interface/static-var change needs the CPU stopped
            if (Has(m, "stopmodules") || (Has(m, "download") && Has(m, "unhandled")))
                return Tip(Loc.T(
                    "the change alters a block interface (e.g. a new static VAR -> instance DB rebuild), so a RUN download is refused. Call DownloadToPlc(stopBeforeDownload=true) for a brief stop-download, or do 'download software (changes only)' in the TIA UI to stay in RUN.",
                    "el cambio modifica la interfaz del bloque (p. ej. una variable estática nueva), por lo que se rechaza la descarga en RUN. Usa DownloadToPlc(stopBeforeDownload=true) o descarga solo cambios desde TIA Portal."));

            // export refused because the software/block is inconsistent
            if (Has(m, "not consistent") || Has(m, "inconsistent") || Has(m, "isconsistent"))
                return Tip(Loc.T(
                    "the block/software is inconsistent and cannot be exported — call CompileSoftware first to make it consistent, then retry the export.",
                    "el bloque o software es inconsistente y no puede exportarse — ejecuta CompileSoftware primero y reintenta la exportación."));

            return "";
        }

        private static string Tip(string s) => Loc.T("  ▶ RECOVERY: ", "  ▶ SOLUCIÓN: ") + s;

        private static bool Has(string haystack, string needle) =>
            haystack.IndexOf(needle, StringComparison.OrdinalIgnoreCase) >= 0;

        private static string Flatten(Exception? ex)
        {
            if (ex == null) return "";
            var sb = new System.Text.StringBuilder();
            for (var e = ex; e != null; e = e.InnerException)
            {
                if (sb.Length > 0) sb.Append(" | ");
                sb.Append(e.Message);
            }
            return sb.ToString();
        }
    }
}
