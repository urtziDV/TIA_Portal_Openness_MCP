using Microsoft.Win32;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using TiaMcpServer.I18n;

namespace TiaMcpServer.Runtime
{
    /// <summary>
    /// Shared environment checks behind both `tia doctor` (CLI) and the Doctor MCP tool.
    ///
    /// Covers the failures that strand users on a fresh machine:
    ///   * Openness was never installed, so Siemens.Engineering cannot be resolved;
    ///   * downloaded files carry a Windows Zone.Identifier (MOTW) and .NET refuses to load them;
    ///   * .NET Framework 4.8 is missing.
    ///
    /// Each check carries English and Spanish text, driven by <see cref="Loc"/>.
    /// </summary>
    public static class EnvironmentDoctor
    {
        public sealed class Check
        {
            public string Id = "";
            public bool Ok;
            /// <summary>Informational checks never gate readiness.</summary>
            public bool Gating = true;
            public string NameEn = "", NameEs = "";
            public string DetailEn = "", DetailEs = "";
            public string? FixEn, FixEs;

            public string Name(bool es) => es ? NameEs : NameEn;
            public string Detail(bool es) => es ? DetailEs : DetailEn;
            public string? Fix(bool es) => es ? FixEs : FixEn;
        }

        public static bool PreferSpanish => Loc.IsSpanish;

        /// <summary>The supported TIA majors. Messages must not promise more than the product delivers.</summary>
        private const string SupportedVersions = "V19 / V20 / V21";

        public static List<Check> Run(int compiledTiaMajorVersion, int? detectedTiaMajorVersion, IReadOnlyList<int>? allInstalledVersions = null)
        {
            var checks = new List<Check>
            {
                TiaInstall(detectedTiaMajorVersion, allInstalledVersions),
                OpennessAssemblies(),
                EngineVersionMatch(compiledTiaMajorVersion, detectedTiaMajorVersion, allInstalledVersions),
                DotNetFramework48(),
                FilesNotBlocked(),
            };
            return checks;
        }

        private static Check TiaInstall(int? detected, IReadOnlyList<int>? allInstalledVersions)
        {
            bool ok = detected != null;
            string detailEn, detailEs;
            if (!ok)
            {
                detailEn = "no TIA Portal detected (registry / TiaPortalLocation / default folder)";
                detailEs = "no se detectó TIA Portal (registro / TiaPortalLocation / ruta predeterminada)";
            }
            else if (allInstalledVersions != null && allInstalledVersions.Count > 1)
            {
                string list = string.Join(", ", allInstalledVersions.Select(v => "V" + v));
                detailEn = $"detected {list} (active target: V{Siemens.Engineering.TiaMajorVersion})";
                detailEs = $"detectado {list} (objetivo activo: V{Siemens.Engineering.TiaMajorVersion})";
            }
            else
            {
                detailEn = $"detected V{detected}";
                detailEs = $"detectado V{detected}";
            }

            return new Check
            {
                Id = "tia-install",
                Ok = ok,
                NameEn = "TIA Portal installation",
                NameEs = "Instalación de TIA Portal",
                DetailEn = detailEn,
                DetailEs = detailEs,
                FixEn = ok ? null : $"Install TIA Portal {SupportedVersions} including the Openness option, or set the TiaPortalLocation environment variable to the install folder (e.g. C:\\Program Files\\Siemens\\Automation\\Portal V21).",
                FixEs = ok ? null : $"Instala TIA Portal {SupportedVersions} incluyendo el componente Openness, o define la variable de entorno TiaPortalLocation apuntando a la carpeta de instalación (p. ej. C:\\Program Files\\Siemens\\Automation\\Portal V21).",
            };
        }

        private static Check OpennessAssemblies()
        {
            var probe = Siemens.Engineering.ProbeOpennessAssemblies();
            return new Check
            {
                Id = "openness-dll",
                Ok = probe.Ok,
                NameEn = "Openness API assemblies",
                NameEs = "Ensamblados de la API Openness",
                DetailEn = probe.Ok ? "resolvable: " + probe.ResolvedDll : (probe.Problem ?? "not resolvable"),
                DetailEs = probe.Ok ? "resuelto: " + probe.ResolvedDll : ("no resoluble — " + (probe.Problem ?? "causa desconocida")),
                FixEn = probe.Ok ? null : "TIA can be installed without Openness. Re-run the TIA Portal setup and add the 'Openness' component, then confirm Siemens.Engineering.dll (V19/V20) or Siemens.Engineering.Base.dll (V21) exists under <install>\\PublicAPI\\V<version>\\.",
                FixEs = probe.Ok ? null : "TIA Portal puede instalarse sin Openness. Vuelve a ejecutar el instalador para añadir el componente 'Openness' y confirma que existe Siemens.Engineering.dll (V19/V20) o Siemens.Engineering.Base.dll (V21) en <instalación>\\PublicAPI\\V<versión>\\.",
            };
        }

        private static Check EngineVersionMatch(int compiled, int? detected, IReadOnlyList<int>? allInstalledVersions)
        {
            int active = Siemens.Engineering.TiaMajorVersion > 0 ? Siemens.Engineering.TiaMajorVersion : compiled;
            bool compiledInstalled = allInstalledVersions != null && allInstalledVersions.Contains(compiled);
            bool ok = (active == compiled && (compiledInstalled || detected == null || detected.Value == compiled))
                      || Siemens.EngineRouter.FindSiblingExe(active) != null
                      || (detected != null && Siemens.EngineRouter.FindSiblingExe(detected.Value) != null);
            return new Check
            {
                Id = "engine-version",
                Ok = ok,
                NameEn = "Engine exe / TIA version",
                NameEs = "Versión del motor / TIA Portal",
                DetailEn = $"exe built for V{compiled}" + (detected != null ? $", target V{active} (highest installed: V{detected})" : ", machine version unknown"),
                DetailEs = $"ejecutable compilado para V{compiled}" + (detected != null ? $", objetivo V{active} (máxima instalada: V{detected})" : ", versión del equipo desconocida"),
                FixEn = ok || detected == null ? null : $"Build the matching engine from source with: scripts\\Build-Server.ps1 -TiaVersion {active}, or pass --tia-major-version {compiled}.",
                FixEs = ok || detected == null ? null : $"Compila el motor correspondiente desde el código fuente con: scripts\\Build-Server.ps1 -TiaVersion {active}, o pasa --tia-major-version {compiled}.",
            };
        }

        private static Check DotNetFramework48()
        {
            int release = 0;
            try
            {
                using var key = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64)
                    .OpenSubKey(@"SOFTWARE\Microsoft\NET Framework Setup\NDP\v4\Full");
                release = (int)(key?.GetValue("Release") ?? 0);
            }
            catch { }

            // 528040 = .NET Framework 4.8 RTM; anything at or above it satisfies net48.
            bool ok = release >= 528040;
            return new Check
            {
                Id = "dotnet48",
                Ok = ok,
                NameEn = ".NET Framework 4.8",
                NameEs = ".NET Framework 4.8",
                DetailEn = ok ? $"present (release {release})" : (release > 0 ? $"too old (release {release}, need >= 528040)" : "not detected"),
                DetailEs = ok ? $"presente (release {release})" : (release > 0 ? $"demasiado antiguo (release {release}, se requiere >= 528040)" : "no detectado"),
                FixEn = ok ? null : "Install the .NET Framework 4.8 runtime (Windows 10 1903+ and Windows 11 ship it built in).",
                FixEs = ok ? null : "Instala el runtime de .NET Framework 4.8 (incluido en Windows 10 1903+ y Windows 11).",
            };
        }

        /// <summary>
        /// Windows tags files extracted from a downloaded .zip with a Zone.Identifier stream;
        /// .NET then refuses to load those assemblies.
        /// </summary>
        private static Check FilesNotBlocked()
        {
            var blocked = new List<string>();
            string dir = "";
            try
            {
                dir = Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location) ?? "";
                if (!string.IsNullOrEmpty(dir))
                {
                    foreach (var f in Directory.GetFiles(dir, "*.dll").Concat(Directory.GetFiles(dir, "*.exe")))
                    {
                        if (HasZoneIdentifier(f)) blocked.Add(Path.GetFileName(f));
                        if (blocked.Count >= 5) break;
                    }
                }
            }
            catch { }

            bool ok = blocked.Count == 0;
            string list = string.Join(", ", blocked);
            return new Check
            {
                Id = "motw",
                Ok = ok,
                NameEn = "Files not blocked by Windows (MOTW)",
                NameEs = "Archivos no bloqueados por Windows (MOTW)",
                DetailEn = ok ? "no zone identifier on the engine files" : $"blocked files present: {list}{(blocked.Count >= 5 ? ", ..." : "")}",
                DetailEs = ok ? "sin identificador de zona en los archivos del motor" : $"archivos bloqueados detectados: {list}{(blocked.Count >= 5 ? ", ..." : "")}",
                FixEn = ok ? null : $"Unblock the folder in PowerShell:  Get-ChildItem -Recurse '{dir}' | Unblock-File",
                FixEs = ok ? null : $"Desbloquea la carpeta en PowerShell:  Get-ChildItem -Recurse '{dir}' | Unblock-File",
            };
        }

        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode,
            SetLastError = true)]
        private static extern IntPtr CreateFileW(string lpFileName, uint dwDesiredAccess, uint dwShareMode,
            IntPtr lpSecurityAttributes, uint dwCreationDisposition, uint dwFlagsAndAttributes, IntPtr hTemplateFile);

        [System.Runtime.InteropServices.DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        /// <summary>
        /// Alternate data streams must be opened through the Win32 API: File.Exists() on a
        /// "file.dll:Zone.Identifier" path returns false even when the stream exists.
        /// </summary>
        private static bool HasZoneIdentifier(string path)
        {
            const uint GENERIC_READ = 0x80000000;
            const uint FILE_SHARE_READWRITE = 0x00000003;
            const uint OPEN_EXISTING = 3;
            var invalid = new IntPtr(-1);
            IntPtr h = invalid;
            try
            {
                h = CreateFileW(path + ":Zone.Identifier", GENERIC_READ, FILE_SHARE_READWRITE,
                                IntPtr.Zero, OPEN_EXISTING, 0, IntPtr.Zero);
                return h != invalid;
            }
            catch { return false; }
            finally { if (h != invalid && h != IntPtr.Zero) CloseHandle(h); }
        }
    }
}
