using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using System;
using System.IO;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
using TiaMcpServer.ModelContextProtocol;
using TiaMcpServer.Siemens;

namespace TiaMcpServer
{
    public partial class Program
    {
        private static readonly string DiagLogPath = Path.Combine(Path.GetTempPath(), "TiaMcpServer.log");
        private static readonly string DiagLogPathLocal = Path.Combine(AppContext.BaseDirectory, "TiaMcpServer.startup.log");

        public static async Task Main(string[] args)
        {
            try
            {
                // Force stdin/stdout to UTF-8 (no BOM) so accented Spanish text, symbols,
                // project names, comments, and HMI labels survive JSON-RPC intact.
                try
                {
                    var utf8NoBom = new UTF8Encoding(false);
                    Console.InputEncoding = utf8NoBom;
                    Console.OutputEncoding = utf8NoBom;
                }
                catch (Exception encEx)
                {
                    LogDiag("WARN: failed to set Console UTF-8 encoding: " + encEx.Message);
                }

                AppDomain.CurrentDomain.AssemblyResolve += ResolveFromBaseDir;

                LogDiag($"=== {DateTime.Now:O} PID={System.Diagnostics.Process.GetCurrentProcess().Id} ===");
                LogDiag($"BaseDir: {AppContext.BaseDirectory}");
                LogDiag($"Exe: {Assembly.GetExecutingAssembly().Location}");
                // The HTTP API key must not end up in plain-text logs next to the exe.
                LogDiag($"Args: {HttpSecurity.RedactArgs(args)}");

                var options = CliOptions.ParseArgs(args);
                I18n.Loc.SetFromCli(options.Language);
                ModelContextProtocol.AuditLogger.Configure(options.AuditLogPath);

                // Default logging to stderr (mode 1) when the user doesn't pass --logging.
                if (options.Logging == null)
                {
                    options.Logging = 1;
                    LogDiag("Logging defaulted to stderr (--logging 1). Pass --logging 0 to silence, 2 for Debug output, 3 for EventLog.");
                }

                // Wire CLI --tia-portal-location before DetectTiaMajorVersion so override participates.
                if (!string.IsNullOrWhiteSpace(options.TiaPortalLocation))
                {
                    Engineering.TiaPortalLocationOverride = options.TiaPortalLocation;
                    LogDiag($"TIA Portal location (from CLI): {options.TiaPortalLocation}");
                }

                int tiaMajorVersion;
                bool tiaVersionReliable;
                if (options.TiaMajorVersion.HasValue)
                {
                    tiaMajorVersion = options.TiaMajorVersion.Value;
                    tiaVersionReliable = true;
                    LogDiag($"TIA major version (from CLI): {tiaMajorVersion}");
                }
                else
                {
                    var detected = Engineering.DetectTiaMajorVersion();
                    tiaMajorVersion = detected ?? EngineRouter.CompiledTiaMajorVersion;
                    tiaVersionReliable = detected.HasValue;
                    LogDiag(detected.HasValue
                        ? $"TIA major version (auto-detected): {tiaMajorVersion}"
                        : $"TIA major version (default fallback): {tiaMajorVersion} — install not detected, specify --tia-major-version if wrong");
                }
                Engineering.TiaMajorVersion = tiaMajorVersion;

                // Version-aware self-routing: re-exec matching sibling exe when compiled version differs.
                if (tiaVersionReliable && tiaMajorVersion != EngineRouter.CompiledTiaMajorVersion)
                {
                    if (EngineRouter.TryRedirect(tiaMajorVersion, args, LogDiag, out int routedExit))
                    {
                        Environment.Exit(routedExit);
                        return;
                    }
                    // Multi-version workstation safety: when no explicit --tia-major-version was requested
                    // and no sibling exe exists for the highest detected portal, fall back safely ONLY if
                    // this binary's own compiled version is actually installed on the machine.
                    if (!options.TiaMajorVersion.HasValue && Engineering.DetectAllTiaMajorVersions().Contains(EngineRouter.CompiledTiaMajorVersion))
                    {
                        int higherDetected = tiaMajorVersion;
                        tiaMajorVersion = EngineRouter.CompiledTiaMajorVersion;
                        Engineering.TiaMajorVersion = tiaMajorVersion;
                        LogDiag($"Multiple TIA versions detected (highest: V{higherDetected}), no V{higherDetected} engine built; using installed V{tiaMajorVersion} matching this exe.");
                    }
                    else
                    {
                        LogDiag($"WARN: TIA V{tiaMajorVersion} requested but this exe is built for V{EngineRouter.CompiledTiaMajorVersion} " +
                                $"and no V{tiaMajorVersion} sibling exe was found next to it — Siemens assembly load will likely fail. " +
                                $"Build the V{tiaMajorVersion} engine with scripts\\Build-Server.ps1 -TiaVersion {tiaMajorVersion}, or pass --tia-major-version {EngineRouter.CompiledTiaMajorVersion} to force.");
                    }
                }

                // Register only the assembly resolver here without initializing Openness or opening a TIA project.
                AppDomain.CurrentDomain.AssemblyResolve += Engineering.Resolver;

                // Tool roster size: --profile wins over TIA_MCP_PROFILE; default is lite.
                ModelContextProtocol.McpServer.SetProfileOverride(options.Profile);
                // Two-tier safe-by-default policy: read-only unless --allow-write / --allow-plc-download.
                // --read-only forces strict read-only even if opt-in flags are present.
                ModelContextProtocol.ReadOnlyPolicy.Configure(options.ReadOnly, options.AllowWrite, options.AllowPlcDownload);

                Engineering.LaunchWithUserInterface = options.PortalWithUserInterface;
                LogDiag(options.PortalWithUserInterface
                    ? "TIA Portal will launch WITH user interface (--with-ui); slower cold start."
                    : "TIA Portal will launch headless (WithoutUserInterface) for faster startup; pass --with-ui to show the GUI.");

                // CLI verb dispatch: `tia gen|patch|compile|export|import|describe|prewarm|config|doctor|schema|version`.
                var verbArgs = Cli.CliVerbArgs.ExtractVerbArgs(args, Cli.CliCommands.IsVerb);
                if (verbArgs != null)
                {
                    if (options.ReadOnly)
                    {
                        Console.Error.WriteLine(I18n.Loc.T(
                            "--read-only applies to the MCP server only; the CLI verbs (gen/patch/compile/import/...) do not check it. Nothing was run.",
                            "--read-only solo aplica al servidor MCP; los verbos CLI (gen/patch/compile/import/...) no lo comprueban. No se ejecutó nada."));
                        Environment.Exit(2);
                        return;
                    }
                    Environment.Exit(Cli.CliCommands.Run(verbArgs));
                    return;
                }

                if (Engineering.TiaMajorVersion >= 20)
                {
                    try
                    {
                        LogDiag($"Initializing TIA Openness API for V{Engineering.TiaMajorVersion}");
                        Openness.Initialize(Engineering.TiaMajorVersion);
                        LogDiag("TIA Openness API initialized");
                    }
                    catch (FileNotFoundException ex)
                    {
                        LogDiag("Openness.Initialize failed: FileNotFoundException");
                        LogDiag(I18n.Loc.T(
                            $"FIX: TIA Portal V{Engineering.TiaMajorVersion} (with the Openness option) was not found on this machine. Install it, or pass --tia-major-version <n> matching the installed version, or set the TiaPortalLocation environment variable to the install path. Run `tia.cmd doctor` for a full check.",
                            $"SOLUCIÓN: No se encontró TIA Portal V{Engineering.TiaMajorVersion} (con la opción Openness) en este equipo. Instálalo, pasa --tia-major-version <n> acorde a la versión instalada o configura la variable TiaPortalLocation con la ruta de instalación. Ejecuta `tia.cmd doctor` para una revisión completa."));
                        LogDiag($"FileName: {ex.FileName}");
                        if (!string.IsNullOrWhiteSpace(ex.FusionLog))
                        {
                            LogDiag("FusionLog:");
                            LogDiag(ex.FusionLog);
                        }
                        throw;
                    }
                    catch (BadImageFormatException ex)
                    {
                        LogDiag("Openness.Initialize failed: BadImageFormatException (x86/x64 mismatch or corrupt dll)");
                        LogDiag(ex.ToString());
                        throw;
                    }
                }

                // Ensure user is in Windows local group 'Siemens TIA Openness'.
                LogDiag("Checking Windows group membership: Siemens TIA Openness");
                var opennessUserOk = await Openness.IsUserInGroup();
                LogDiag($"Siemens TIA Openness group membership: {opennessUserOk}");
                if (opennessUserOk)
                {
                    if (string.Equals(options.Transport, "http", StringComparison.OrdinalIgnoreCase))
                    {
                        await RunHttpHost(options);
                    }
                    else
                    {
                        await RunStdioHost(options);
                    }
                }
                else
                {
                    LogDiag("User is not in the required group 'Siemens TIA Openness'. Exiting.");
                    LogDiag(I18n.Loc.T(
                        "FIX: run this exe with `doctor` (e.g. tia.cmd doctor --fix) or add your Windows user to the local group 'Siemens TIA Openness' (lusrmgr.msc), then sign out/in and restart the AI client.",
                        "SOLUCIÓN: ejecuta este ejecutable con `doctor` (p. ej. tia.cmd doctor --fix) o añade tu usuario de Windows al grupo local 'Siemens TIA Openness' (lusrmgr.msc), cierra sesión, vuelve a entrar y reinicia el cliente IA."));
                    Environment.ExitCode = 2;
                }
            }
            catch (Exception ex)
            {
                LogDiag("FATAL:");
                LogExceptionSafe(ex);
                if (ex is ReflectionTypeLoadException rtle && rtle.LoaderExceptions != null)
                {
                    foreach (var le in rtle.LoaderExceptions)
                    {
                        if (le == null) continue;
                        LogDiag("LoaderException:");
                        LogExceptionSafe(le);
                    }
                }
                throw;
            }
        }

        public static async Task RunStdioHost(CliOptions? options)
        {
            var builder = Host.CreateEmptyApplicationBuilder(settings: null);
            if (builder != null)
            {
                if (options != null && options.Logging != null)
                {
                    switch (options.Logging)
                    {
                        case 1:
                            // For STDIO transport, logs MUST go to stderr.
                            builder.Logging.AddConsole(o =>
                            {
                                o.LogToStandardErrorThreshold = LogLevel.Trace;
                            });
                            break;

                        case 2:
                            builder.Logging.AddDebug();
                            builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
                            builder.Logging.AddFilter("ModelContextProtocol", LogLevel.Information);
                            builder.Logging.AddFilter("TiaMcpServer", LogLevel.Debug);
                            builder.Logging.SetMinimumLevel(LogLevel.Debug);
                            break;

                        case 3:
                            builder.Logging.AddEventLog();
                            break;

                        default:
                            break;
                    }
                }

                try
                {
                    var mcp = builder.Services
                        .AddMcpServer(o =>
                        {
                            o.ServerInstructions = ModelContextProtocol.McpGuides.ServerInstructions;
                        })
                        .WithStdioServerTransport();

                    // Both branches go through WrapTools so policy, audit logging, arg diagnostics,
                    // serialization gate, and response paging apply identically to lite and full profiles.
                    mcp.WithTools(ModelContextProtocol.McpServer.WrapTools(
                        ModelContextProtocol.McpServer.IsLiteProfile()
                            ? ModelContextProtocol.McpServer.GetLiteTools()
                            : ModelContextProtocol.McpServer.GetAllTools()));
                    mcp.WithPromptsFromAssembly();
                }
                catch (ReflectionTypeLoadException ex)
                {
                    LogDiag("WithTools failed: ReflectionTypeLoadException");
                    LogDiag(ex.ToString());
                    if (ex.LoaderExceptions != null)
                    {
                        foreach (var le in ex.LoaderExceptions)
                        {
                            if (le == null) continue;
                            LogDiag("LoaderException:");
                            LogDiag(le.ToString());
                        }
                    }
                    throw;
                }

                builder.Services.AddSingleton<Portal>();

                var host = builder.Build();
                McpServer.SetServiceProvider(host.Services);
                McpServer.Logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("McpServer");

                if (options != null && options.Logging != null && options.Logging > 0)
                {
                    var logger = host.Services.GetRequiredService<ILogger<Program>>();
                    logger.LogInformation($"=== TIA Portal MCP Server '{DateTime.Now.ToShortTimeString()}' (V{EngineRouter.CompiledTiaMajorVersion}) ===");
                    switch (options.Logging)
                    {
                        case 1: logger.LogInformation("Logging to stderr"); break;
                        case 2: logger.LogInformation("Logging to debug output"); break;
                        case 3: logger.LogInformation("Logging to Windows event log"); break;
                    }
                }

                await host.RunAsync();
            }
        }

        public static async Task RunHttpHost(CliOptions? options)
        {
            var refusal = HttpMcpServer.StartupRefusal(options);
            if (refusal != null)
            {
                LogDiag(refusal);
                Environment.ExitCode = 2;
                return;
            }

            var httpToMcp = new McpBlockingStream();
            var mcpToHttp = new McpBlockingStream();

            var mcpTask = Task.Run(async () =>
            {
                var builder = Host.CreateEmptyApplicationBuilder(settings: null);

                if (options?.Logging != null)
                {
                    switch (options.Logging)
                    {
                        case 1: builder.Logging.AddConsole(o => o.LogToStandardErrorThreshold = LogLevel.Trace); break;
                        case 2: builder.Logging.AddDebug(); builder.Logging.SetMinimumLevel(LogLevel.Debug); break;
                        case 3: builder.Logging.AddEventLog(); break;
                    }
                }

                var mcpHttp = builder.Services
                    .AddMcpServer(o =>
                    {
                        o.ServerInstructions = ModelContextProtocol.McpGuides.ServerInstructions;
                    })
                    .WithStreamServerTransport(httpToMcp, mcpToHttp);

                // Same as stdio: wrap both lite and full profiles so HTTP keeps every safety layer.
                mcpHttp.WithTools(ModelContextProtocol.McpServer.WrapTools(
                    ModelContextProtocol.McpServer.IsLiteProfile()
                        ? ModelContextProtocol.McpServer.GetLiteTools()
                        : ModelContextProtocol.McpServer.GetAllTools()));
                mcpHttp.WithPromptsFromAssembly();

                builder.Services.AddSingleton<TiaMcpServer.Siemens.Portal>();

                var host = builder.Build();
                McpServer.SetServiceProvider(host.Services);
                McpServer.Logger = host.Services.GetRequiredService<ILoggerFactory>().CreateLogger("McpServer");

                await host.RunAsync();
            });

            _ = mcpTask.ContinueWith(t =>
            {
                LogDiag("MCP host (HTTP transport) stopped" + (t.IsFaulted ? ": " + t.Exception?.GetBaseException().Message : "."));
                mcpToHttp.CompleteWriting();
            }, TaskScheduler.Default);

            await HttpMcpServer.Run(options, httpToMcp, mcpToHttp, LogDiag).ConfigureAwait(false);
            await mcpTask.ConfigureAwait(false);
        }

        private static Assembly? ResolveFromBaseDir(object? sender, ResolveEventArgs args)
        {
            try
            {
                var requested = new AssemblyName(args.Name);
                var name = requested.Name ?? string.Empty;
                if (!name.StartsWith("Siemens.", StringComparison.OrdinalIgnoreCase))
                {
                    return null;
                }

                var candidate = Path.Combine(AppContext.BaseDirectory, name + ".dll");
                return File.Exists(candidate) ? Assembly.LoadFrom(candidate) : null;
            }
            catch
            {
                return null;
            }
        }

        private static void LogDiag(string message)
        {
            try { Console.Error.WriteLine(message); } catch { }
            try { File.AppendAllText(DiagLogPath, message + Environment.NewLine); } catch { }
            try { File.AppendAllText(DiagLogPathLocal, message + Environment.NewLine); } catch { }
        }

        private static void LogExceptionSafe(Exception ex)
        {
            try
            {
                LogDiag(ex.GetType().FullName + ": " + (ex.Message ?? ""));
                if (!string.IsNullOrWhiteSpace(ex.StackTrace))
                {
                    LogDiag(ex.StackTrace);
                }
                if (ex.InnerException != null)
                {
                    LogDiag("InnerException:");
                    LogExceptionSafe(ex.InnerException);
                }
            }
            catch
            {
                try { LogDiag("Exception logging failed; original exception type: " + ex.GetType().FullName); } catch { }
            }
        }
    }
}
