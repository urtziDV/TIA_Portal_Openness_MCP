using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Threading;
using TiaMcpServer.I18n;
using TiaMcpServer.ModelContextProtocol;

namespace TiaMcpServer.Cli
{
    /// <summary>
    /// Thin CLI front-end mapping verbs (gen/patch/compile/export/import/describe/prewarm/
    /// config/doctor/schema/version/help) onto the existing McpServer engine statics.
    /// </summary>
    public static class CliCommands
    {
        private static readonly string[] Verbs =
            { "gen", "patch", "compile", "export", "import", "describe", "prewarm", "config", "doctor", "schema", "version", "help", "--help", "-h" };

        public static bool IsVerb(string s) => Array.IndexOf(Verbs, s.ToLowerInvariant()) >= 0;

        public static int Run(string[] args)
        {
            Loc.SetFromCli(Opt(args, "--lang"));
            var verb = args[0].ToLowerInvariant();
            try
            {
                switch (verb)
                {
                    case "gen": return Gen(args);
                    case "patch": return Patch(args);
                    case "compile": return Compile(args);
                    case "export": return Export(args);
                    case "import": return Import(args);
                    case "describe": return Describe(args);
                    case "prewarm": return Prewarm(args);
                    case "config": return Config(args);
                    case "doctor": return DoctorCli(args);
                    case "schema": Console.WriteLine(SchemaText()); return 0;
                    case "version": Console.WriteLine("tia " + AssemblyVersion()); return 0;
                    default: PrintUsage(); return 0;
                }
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("ERROR: " + ex.Message);
                return 2;
            }
        }

        // ---- verbs ----

        private static int Gen(string[] args)
        {
            var json = SpecLoader.LoadAsJson(Positional(args));
            var resp = McpServer.ScaffoldProject(json, Flag(args, "--dry-run"));
            return Report(resp, Flag(args, "--json"));
        }

        private static int Patch(string[] args)
        {
            var json = SpecLoader.LoadAsJson(Positional(args));
            var resp = McpServer.PatchProject(json, Flag(args, "--dry-run"), Flag(args, "--no-overwrite"));
            return Report(resp, Flag(args, "--json"));
        }

        private static int Compile(string[] args)
        {
            EnsureConnectedOpen(Positional(args));
            var plc = Opt(args, "--plc") ?? "PLC_1";
            var c = McpServer.CompileAndDiagnosePlc(plc);
            // Three-state result: ErrorCount == null means compile diagnostics could not be read back, NOT zero errors.
            bool? clean = c.ErrorCount == null ? (bool?)null : c.ErrorCount.Value == 0;
            var errorsText = c.ErrorCount?.ToString() ?? Loc.T("(unreadable)", "(ilegible)");
            var warningsText = c.WarningCount?.ToString() ?? Loc.T("(unreadable)", "(ilegible)");
            if (Flag(args, "--json")) Console.WriteLine(Json(c));
            else if (clean == null)
                Console.WriteLine(Loc.F(
                    "compile {0}: state={1} errors={2} warnings={3} (compile result unreadable, NOT verified)",
                    "compilar {0}: estado={1} errores={2} advertencias={3} (resultado de compilación ilegible, NO verificado)",
                    plc, c.State, errorsText, warningsText));
            else
                Console.WriteLine(Loc.F(
                    "compile {0}: state={1} errors={2} warnings={3}",
                    "compilar {0}: estado={1} errores={2} advertencias={3}",
                    plc, c.State, errorsText, warningsText));
            return clean == true ? 0 : 1;
        }

        private static int Describe(string[] args)
        {
            EnsureConnectedOpen(Positional(args));
            var tree = McpServer.GetProjectTree();
            if (Flag(args, "--json")) { Console.WriteLine(Json(tree)); }
            else
            {
                Console.WriteLine(tree.Tree ?? tree.Message ?? Loc.T("(project tree)", "(árbol de proyecto)"));
                var plc = Opt(args, "--plc");
                if (!string.IsNullOrWhiteSpace(plc))
                {
                    var blocks = McpServer.GetBlocks(plc!, "");
                    Console.WriteLine();
                    Console.WriteLine(Loc.F("== {0} · Program blocks ==", "== {0} · Bloques de programa ==", plc));
                    if (blocks.Items != null)
                        foreach (var b in blocks.Items)
                            Console.WriteLine($"  {b.TypeName,-12} {b.Name}  [{b.ProgrammingLanguage}]");
                    else
                        Console.WriteLine(blocks.Message);
                }
            }
            return 0;
        }

        private static int Export(string[] args)
        {
            EnsureConnectedOpen(Positional(args));
            var plc = Opt(args, "--plc") ?? "PLC_1";
            var outDir = Opt(args, "--out") ?? throw new ArgumentException(Loc.T("export requires --out <dir>", "export requiere --out <carpeta>"));
            var block = Opt(args, "--block") ?? throw new ArgumentException(Loc.T("export requires --block <path> (single block; bulk export not yet wired)", "export requiere --block <ruta> (un solo bloque; exportación masiva aún no conectada)"));
            Directory.CreateDirectory(outDir);
            bool scl = Flag(args, "--scl");
            if (scl) McpServer.ExportAsDocuments(plc, block, outDir);
            else McpServer.ExportBlock(plc, block, outDir);
            Console.WriteLine(Loc.F("exported {0} ({1}) -> {2}", "exportado {0} ({1}) -> {2}", block, scl ? "SCL/documents" : "XML", outDir));
            return 0;
        }

        private static int Import(string[] args)
        {
            EnsureConnectedOpen(Positional(args));
            var plc = Opt(args, "--plc") ?? "PLC_1";
            var dir = Opt(args, "--from") ?? throw new ArgumentException(Loc.T("import requires --from <dir>", "import requiere --from <carpeta>"));
            bool overwrite = !Flag(args, "--no-overwrite");
            int n = 0;

            var xml = Directory.GetFiles(dir, "*.xml");
            if (xml.Length > 0)
            {
                var r = McpServer.ImportBlocksFromDirectory(plc, "", dir, "", overwrite);
                Console.WriteLine(r.Message);
                n += xml.Length;
            }
            var docs = Directory.GetFiles(dir, "*.s7dcl");
            foreach (var f in docs)
            {
                var name = Path.GetFileNameWithoutExtension(f);
                try
                {
                    McpServer.ImportFromDocuments(plc, "", dir, name, overwrite ? "Override" : "None");
                    Console.WriteLine(Loc.F("  imported {0}", "  importado {0}", name));
                    n++;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine(Loc.F("  skip {0}: {1}", "  omitido {0}: {1}", name, ex.Message));
                }
            }
            if (n == 0)
                Console.Error.WriteLine(Loc.F("no .xml or .s7dcl files found under {0}", "no se encontraron archivos .xml ni .s7dcl en {0}", dir));
            return n > 0 ? 0 : 1;
        }

        private static int Prewarm(string[] args)
        {
            if (Flag(args, "--stop"))
            {
                if (!McpServer.Portal.IsConnected()) McpServer.Connect();
                McpServer.Disconnect();
                Console.WriteLine(Loc.T("prewarm: stopped (headless instance disposed).", "prewarm: detenido (instancia headless cerrada)."));
                return 0;
            }

            Console.WriteLine(Loc.T(
                "prewarm: cold-starting headless TIA and holding it open. Press Ctrl+C to stop.",
                "prewarm: iniciando TIA Portal headless y manteniéndolo abierto. Pulsa Ctrl+C para detener."));
            McpServer.Connect();
            Console.WriteLine(Loc.F(
                "prewarm: ready ({0}). Subsequent `tia` commands will attach in ~1s.",
                "prewarm: listo ({0}). Los siguientes comandos `tia` conectarán en ~1s.",
                McpServer.GetState().Message ?? ""));

            var stop = new ManualResetEventSlim(false);
            Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Set(); };
            while (!stop.IsSet)
            {
                stop.Wait(60000);
                if (!stop.IsSet) { try { _ = McpServer.GetState(); } catch { } }
            }
            try { McpServer.Disconnect(); } catch { }
            Console.WriteLine(Loc.T("prewarm: stopped.", "prewarm: detenido."));
            return 0;
        }

        private static int Config(string[] args)
        {
            var installedVersions = TiaMcpServer.Siemens.Engineering.DetectAllTiaMajorVersions();
            int compiled = TiaMcpServer.Siemens.EngineRouter.CompiledTiaMajorVersion;
            int ver = int.TryParse(Opt(args, "--tia-major-version"), out var v) && v > 0
                ? v
                : (installedVersions.Contains(compiled) ? compiled : (installedVersions.Count > 0 ? installedVersions[0] : compiled));
            string exe = McpConfigInstaller.ExeForVersion(ver);
            bool full = Flag(args, "--full");
            bool allowWrite = Flag(args, "--allow-write");
            bool allowPlcDownload = Flag(args, "--allow-plc-download");
            string? lang = Loc.Normalize(Opt(args, "--lang"));
            string? auditLog = Opt(args, "--audit-log");
            string? rawName = Opt(args, "--name");
            string serverKey = !string.IsNullOrWhiteSpace(rawName)
                ? McpConfigInstaller.NormalizeServerKey(rawName)
                : (Flag(args, "--versioned-name") ? McpConfigInstaller.VersionedServerKey(ver) : McpConfigInstaller.ServerKey);

            if (Flag(args, "--print"))
            {
                Console.WriteLine($"Claude Desktop / Claude Code / Cursor (mcpServers) [{serverKey} — TIA V{ver}]:");
                Console.WriteLine(McpConfigInstaller.Snippet(exe, ver, McpConfigInstaller.HostStyle.McpServers, full, allowWrite, allowPlcDownload, lang, auditLog, serverKey));
                Console.WriteLine();
                Console.WriteLine($"VS Code — %APPDATA%\\Code\\User\\mcp.json (servers) [{serverKey} — TIA V{ver}]:");
                Console.WriteLine(McpConfigInstaller.Snippet(exe, ver, McpConfigInstaller.HostStyle.VsCode, full, allowWrite, allowPlcDownload, lang, auditLog, serverKey));
                Console.WriteLine();
                Console.WriteLine(Loc.T(
                    "Antigravity (~/.gemini/config/mcp_config.json), Gemini CLI, Windsurf, and Cline use the same mcpServers shape as the first snippet.",
                    "Antigravity (~/.gemini/config/mcp_config.json), Gemini CLI, Windsurf y Cline usan el mismo formato mcpServers del primer bloque."));
                Console.WriteLine();
                Console.WriteLine($"Codex — %USERPROFILE%\\.codex\\config.toml (TOML) [{serverKey} — TIA V{ver}]:");
                Console.WriteLine(McpConfigInstaller.Snippet(exe, ver, McpConfigInstaller.HostStyle.CodexToml, full, allowWrite, allowPlcDownload, lang, auditLog, serverKey));
                Console.WriteLine();
                Console.WriteLine($"DeepSeek Harness — %USERPROFILE%\\.dsh\\profiles\\web\\cordis.patch.yml (YAML) [{serverKey} — TIA V{ver}]:");
                Console.WriteLine(McpConfigInstaller.Snippet(exe, ver, McpConfigInstaller.HostStyle.DeepSeekHarnessYaml, full, allowWrite, allowPlcDownload, lang, auditLog, serverKey));
                return 0;
            }

            string? only = Opt(args, "--host");
            int done = 0, failed = 0;
            foreach (var h in McpConfigInstaller.KnownHosts())
            {
                bool targeted = !string.IsNullOrEmpty(only) && MatchesHost(h.Name, only!);
                if (!string.IsNullOrEmpty(only) && !targeted) continue;

                bool installed = File.Exists(h.ConfigPath) ||
                                 Directory.Exists(Path.GetDirectoryName(h.ConfigPath));
                if (!targeted && !installed)
                {
                    Console.WriteLine(Loc.F("  [skip]   {0} (not detected on this machine)", "  [omit]   {0} (no detectado en este equipo)", h.Name));
                    continue;
                }

                try
                {
                    Console.WriteLine("  [ok]     " + h.Name + ": " + McpConfigInstaller.Apply(h.ConfigPath, exe, ver, h.Style, full, allowWrite, allowPlcDownload, lang, auditLog, serverKey));
                    done++;
                }
                catch (Exception ex)
                {
                    Console.Error.WriteLine("  [failed] " + h.Name + ": " + ex.Message);
                    failed++;
                }
            }

            string safetyMode = allowPlcDownload
                ? Loc.T("live PLC download ENABLED", "descarga a PLC real HABILITADA")
                : (allowWrite
                    ? Loc.T("offline project write enabled (live PLC locked)", "escritura offline habilitada (PLC real bloqueado)")
                    : Loc.T("safe read-only (default)", "solo lectura seguro (por defecto)"));

            string profileDesc = full
                ? Loc.T("full profile: all tools — exceeds VS Code/Copilot 128 and Windsurf 100 caps", "perfil full: todas las herramientas — supera los límites de VS Code/Copilot 128 y Windsurf 100")
                : Loc.T("default lite profile: core tools; rest reachable via FindTools/CallTool", "perfil lite por defecto: herramientas clave; el resto accesible vía FindTools/CallTool");

            Console.WriteLine(done > 0
                ? Loc.F(
                    "Configured {0} host(s) as '{1}' for TIA V{2} -> {3} [{4}] [{5}]. Restart the AI client to load it. (original config backed up as *.bak)",
                    "Configurado(s) {0} cliente(s) como '{1}' para TIA V{2} -> {3} [{4}] [{5}]. Reinicia el cliente IA para cargarlo. (configuración previa guardada como *.bak)",
                    done, serverKey, ver, exe, profileDesc, safetyMode)
                : Loc.T(
                    "No host config written. Targeted host not found, or use `config --print` to copy the snippet manually.",
                    "No se escribió ninguna configuración. Cliente no encontrado; usa `config --print` para copiar el bloque manualmente."));
            Console.WriteLine(Loc.T(
                "For other hosts, run `config --print` and paste the matching snippet.",
                "Para otros clientes, ejecuta `config --print` y pega el bloque correspondiente."));
            return failed > 0 && done == 0 ? 1 : 0;
        }

        private static int DoctorCli(string[] args)
        {
            bool fix = Flag(args, "--fix");
            bool es = Runtime.EnvironmentDoctor.PreferSpanish;

            Console.WriteLine(es
                ? "tia doctor — comprobación de entorno" + (fix ? " (modo reparación)" : " (solo lectura; añade --fix para agregar el usuario al grupo Openness)")
                : "tia doctor — environment check" + (fix ? " (fix mode)" : " (read-only; pass --fix to auto-add the Openness group)"));

            bool ready = true;

            void Line(bool ok, string name, string detail, string? fixHint)
            {
                Console.WriteLine($"  [{(ok ? " ok " : "FAIL")}] {name}: {detail}");
                if (!ok && !string.IsNullOrEmpty(fixHint))
                    Console.WriteLine($"         {(es ? "solución" : "fix")}: {fixHint}");
            }

            var allInstalled = TiaMcpServer.Siemens.Engineering.DetectAllTiaMajorVersions();
            int? detected = allInstalled.Count > 0 ? allInstalled[0] : (int?)null;
            int compiled = TiaMcpServer.Siemens.EngineRouter.CompiledTiaMajorVersion;

            foreach (var c in Runtime.EnvironmentDoctor.Run(compiled, detected, allInstalled))
            {
                Line(c.Ok, c.Name(es), c.Detail(es), c.Fix(es));
                if (c.Gating) ready &= c.Ok;
            }

            bool groupOk; string groupDetail;
            try
            {
                groupOk = fix
                    ? TiaMcpServer.Siemens.Openness.IsUserInGroup().GetAwaiter().GetResult()
                    : TiaMcpServer.Siemens.Openness.IsUserInGroupNoFix();
                groupDetail = groupOk
                    ? (es ? "el usuario actual pertenece a 'Siemens TIA Openness'" : "current user is in 'Siemens TIA Openness'")
                    : (es ? "el usuario actual NO pertenece a 'Siemens TIA Openness'" : "current user NOT in 'Siemens TIA Openness'");
            }
            catch (Exception ex)
            {
                groupOk = false;
                groupDetail = (es ? "comprobación fallida: " : "check failed: ") + ex.Message;
            }
            Line(groupOk, es ? "Grupo de usuarios Openness" : "Openness user group", groupDetail,
                es ? "ejecuta `tia doctor --fix` (solicita UAC), o añade tu usuario de Windows al grupo local 'Siemens TIA Openness' (lusrmgr.msc), cierra sesión y vuelve a entrar."
                   : "run `tia doctor --fix` (prompts UAC), or add your Windows user to the local group 'Siemens TIA Openness' (lusrmgr.msc) and sign out/in.");
            ready &= groupOk;

            foreach (var h in McpConfigInstaller.KnownHosts())
            {
                var cmds = McpConfigInstaller.RegisteredCommands(h);
                if (cmds.Count == 0)
                {
                    Console.WriteLine($"  [ -- ] {(es ? "Configuración cliente IA" : "AI host config")} — {h.Name}: {(es ? "no registrado" : "not registered")}");
                    continue;
                }
                foreach (var kv in cmds.OrderBy(k => k.Key, StringComparer.OrdinalIgnoreCase))
                {
                    bool exeOk = File.Exists(kv.Value);
                    string mark = exeOk ? " ok " : "FAIL";
                    string state = exeOk
                        ? (es ? $"{kv.Key} registrado" : $"{kv.Key} registered")
                        : (es ? $"{kv.Key} registrado, pero el ejecutable no existe: {kv.Value}" : $"{kv.Key} registered, but the engine it points at is missing: {kv.Value}");
                    Console.WriteLine($"  [{mark}] {(es ? "Configuración cliente IA" : "AI host config")} — {h.Name}: {state}");
                    if (!exeOk)
                        Console.WriteLine("         " + (es
                            ? $"solución: ejecuta `tia config --host {h.Name.Split(' ')[0].ToLowerInvariant()} --name {kv.Key}` para apuntar al motor compilado."
                            : $"fix: run `tia config --host {h.Name.Split(' ')[0].ToLowerInvariant()} --name {kv.Key}` to repoint it at this bundle's engine."));
                }
            }
            Console.WriteLine(es
                ? "         (registrar en todos los clientes detectados: tia config)"
                : "         (register into all detected hosts with: tia config)");

            Console.WriteLine(ready
                ? (es ? "LISTO — entorno correcto. Siguiente paso: reinicia tu cliente IA y pide que ejecute Bootstrap."
                      : "READY — environment OK. Next: restart your AI client and ask it to call Bootstrap.")
                : (es ? "NO LISTO — corrige los elementos FAIL indicados arriba y vuelve a ejecutar `tia doctor`."
                      : "NOT READY — fix the FAIL items above, then run `tia doctor` again."));
            return ready ? 0 : 1;
        }

        private static bool MatchesHost(string hostName, string query)
        {
            string norm(string s) => s.Replace(" ", "").Replace("-", "").ToLowerInvariant();
            string q = norm(query);
            string h = norm(hostName);
            if (q == "agy" && h == "antigravity") return true;
            if (q == "dsh" && h == "deepseekharness") return true;
            return h.Contains(q);
        }

        // ---- helpers ----

        private static void EnsureConnectedOpen(string projectPath)
        {
            if (!McpServer.Portal.IsConnected()) McpServer.Connect();
            McpServer.OpenProject(Path.GetFullPath(projectPath));
        }

        private static int Report(ResponseScaffold resp, bool asJson)
        {
            if (asJson) { Console.WriteLine(Json(resp)); return resp.Ok ? 0 : 1; }
            foreach (var s in resp.Steps)
                Console.WriteLine($"  [{s.Status,-7}] {s.Step}{(string.IsNullOrEmpty(s.Detail) ? "" : " — " + s.Detail)}");
            Console.WriteLine(resp.Message);
            return resp.Ok ? 0 : 1;
        }

        private static string Json(object o) =>
            JsonSerializer.Serialize(o, new JsonSerializerOptions { WriteIndented = true });

        private static string Positional(string[] args)
            => CliVerbArgs.Positional(args)
               ?? throw new ArgumentException(Loc.F("`tia {0}` requires a path argument. Run `tia help` for usage.", "`tia {0}` requiere una ruta. Ejecuta `tia help` para ver el uso.", args[0]));

        private static string? Opt(string[] args, string name)
        {
            for (int i = 1; i < args.Length - 1; i++)
                if (args[i].Equals(name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        private static bool Flag(string[] args, string name) =>
            args.Skip(1).Any(a => a.Equals(name, StringComparison.OrdinalIgnoreCase));

        private static string AssemblyVersion() =>
            Assembly.GetExecutingAssembly().GetName().Version?.ToString() ?? "?";

        private static void PrintUsage() => Console.WriteLine(UsageText());

        private static string UsageText() => Loc.T(
@"tia — drive TIA Portal from a single spec. (Same engine as the MCP server.)

USAGE
  tia gen      <spec.yaml|json> [--dry-run] [--json]      Build a project from a spec
  tia patch    <spec.yaml|json> [--dry-run] [--json] [--no-overwrite]
                                                          Upsert spec into an EXISTING project (spec.projectPath)
  tia compile  <project.apXX> [--plc NAME] [--json]       Compile + diagnose a PLC
  tia describe <project.apXX> [--plc NAME] [--json]       Print project tree (and PLC blocks)
  tia export   <project.apXX> --plc NAME --out DIR --block PATH [--scl]
  tia import   <project.apXX> --plc NAME --from DIR [--no-overwrite]
  tia prewarm  [--stop]                                   Hold a headless instance open (~1s attach after)
  tia config   [--host claude|claude-code|cursor|vscode|codex|gemini|antigravity|deepseek|windsurf|cline]
               [--name KEY | --versioned-name] [--print] [--full] [--lang en|es]
               [--allow-write] [--allow-plc-download] [--audit-log PATH]
                                                          Register this MCP into detected AI hosts (safe read-only by default).
                                                          Use --versioned-name to register side-by-side (tia-portal-v19, tia-portal-v20, ...).
  tia doctor   [--fix] [--lang en|es]                     Environment check: TIA install, exe/version match, Openness
                                                          group, AI host configs. --fix auto-adds the Openness group.
  tia schema                                              Print the spec field reference
  tia version

GLOBAL FLAGS: --lang en|es, --with-ui, --tia-portal-location PATH, --tia-major-version N,
              --read-only, --allow-write, --allow-plc-download, --audit-log PATH|off
Exit code: 0 = success, 1 = completed with failed steps, 2 = error.",
@"tia — controla TIA Portal desde una sola especificación. (Mismo motor que el servidor MCP.)

USO
  tia gen      <spec.yaml|json> [--dry-run] [--json]      Genera un proyecto desde una especificación
  tia patch    <spec.yaml|json> [--dry-run] [--json] [--no-overwrite]
                                                          Actualiza un proyecto EXISTENTE (spec.projectPath)
  tia compile  <project.apXX> [--plc NAME] [--json]       Compila y diagnostica un PLC
  tia describe <project.apXX> [--plc NAME] [--json]       Muestra el árbol del proyecto (y bloques PLC)
  tia export   <project.apXX> --plc NAME --out DIR --block PATH [--scl]
  tia import   <project.apXX> --plc NAME --from DIR [--no-overwrite]
  tia prewarm  [--stop]                                   Mantiene una instancia headless abierta (~1s al reconectar)
  tia config   [--host claude|claude-code|cursor|vscode|codex|gemini|antigravity|deepseek|windsurf|cline]
               [--name KEY | --versioned-name] [--print] [--full] [--lang en|es]
               [--allow-write] [--allow-plc-download] [--audit-log RUTA]
                                                          Registra este MCP en clientes IA detectados (solo lectura por defecto).
                                                          Usa --versioned-name para registrar varias versiones a la vez (tia-portal-v19, tia-portal-v20...).
  tia doctor   [--fix] [--lang en|es]                     Comprobación de entorno: TIA, versión, grupo Openness y clientes IA.
  tia schema                                              Muestra la referencia de campos de especificación
  tia version

OPCIONES GLOBALES: --lang en|es, --with-ui, --tia-portal-location RUTA, --tia-major-version N,
                   --read-only, --allow-write, --allow-plc-download, --audit-log RUTA|off
Código de salida: 0 = éxito, 1 = completado con pasos fallidos, 2 = error.");

        private static string SchemaText() => Loc.T(
@"PROJECT SPEC (YAML or JSON). JSON is canonical; YAML is for humans.
Used by `tia gen` (build from zero) and `tia patch` (upsert into existing).

  projectName     string  gen: required. Project name.
  projectPath     string  patch: required. Path to the .apXX to open.
  directoryPath   string  gen: output folder (default %TEMP%).
  plcName         string  default PLC_1.
  plcFamily       string  default S7-1500.
  plcMlfb         string  exact order number (optional).
  hmiName         string  omit to skip all HMI.
  hmiFamily       string  default WinCCUnifiedPC.
  hmiSoftwarePath string  blank = auto-probe.
  connectionName  string  default HMI_Connection_1.
  udt[]           objects same shape as BuildPlcUdt / PlcBuildAndImport.
  globalDb[]      objects same shape as BuildPlcGlobalDb.
  tagTable[]      objects same shape as BuildPlcTagTable.
  sclSourceFiles[] strings .scl external-source file paths.
  ladDocs[]       {importPath, name}  S7DCL document import.
  hmiScreens[]    {screenName, width, height, designJson(object)}.
  hmiTags[]       {tagTableName?, tagName, hmiDataType?, plcTag?, address?}.
  compile         bool   default true.
  save            bool   default true.

NOTES
  * Set width/height to the panel's native resolution or the screen is clipped.
  * Use absolute addresses (%M..) for hmiTags to pass read-back verification.
  * patch --no-overwrite protects hand-edited LAD code blocks (imported as None);
    UDT/DB/tag tables always re-sync to the spec.",
@"ESPECIFICACIÓN DE PROYECTO (YAML o JSON). JSON es canónico; YAML es más legible.
Usado por `tia gen` (crear desde cero) y `tia patch` (actualizar existente).

  projectName     string  gen: obligatorio. Nombre del proyecto.
  projectPath     string  patch: obligatorio. Ruta al archivo .apXX.
  directoryPath   string  gen: carpeta de salida (por defecto %TEMP%).
  plcName         string  por defecto PLC_1.
  plcFamily       string  por defecto S7-1500.
  plcMlfb         string  referencia exacta (opcional).
  hmiName         string  omitir para no crear HMI.
  hmiFamily       string  por defecto WinCCUnifiedPC.
  hmiSoftwarePath string  vacío = autodetección.
  connectionName  string  por defecto HMI_Connection_1.
  udt[]           objects mismo formato que BuildPlcUdt / PlcBuildAndImport.
  globalDb[]      objects mismo formato que BuildPlcGlobalDb.
  tagTable[]      objects mismo formato que BuildPlcTagTable.
  sclSourceFiles[] strings rutas a archivos externos .scl.
  ladDocs[]       {importPath, name}  importación de documentos S7DCL.
  hmiScreens[]    {screenName, width, height, designJson(object)}.
  hmiTags[]       {tagTableName?, tagName, hmiDataType?, plcTag?, address?}.
  compile         bool   por defecto true.
  save            bool   por defecto true.

NOTAS
  * Usa la resolución nativa del panel en width/height o la pantalla se recortará.
  * Usa direcciones absolutas (%M..) en hmiTags para superar la verificación por lectura.
  * patch --no-overwrite protege bloques LAD editados a mano (importados como None);
    UDT/DB/tablas de variables siempre se sincronizan con la especificación.");
    }
}
