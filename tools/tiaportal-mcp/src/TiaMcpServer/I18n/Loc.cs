using System;
using System.Globalization;

namespace TiaMcpServer.I18n
{
    /// <summary>
    /// Zero-dependency bilingual (English / Spanish) localization helper.
    /// Precedence: CLI --lang flag &gt; TIA_MCP_LANG env var &gt; OS UI culture (es -&gt; es, otherwise en).
    /// </summary>
    public static class Loc
    {
        private static string? _cliOverride;

        public static string? Normalize(string? raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return null;
            var s = raw!.Trim().ToLowerInvariant();
            if (s == "es" || s.StartsWith("es-", StringComparison.Ordinal) || s.StartsWith("es_", StringComparison.Ordinal) || s == "spanish" || s == "español" || s == "espanol")
                return "es";
            if (s == "en" || s.StartsWith("en-", StringComparison.Ordinal) || s.StartsWith("en_", StringComparison.Ordinal) || s == "english")
                return "en";
            return null;
        }

        public static void SetFromCli(string? lang)
        {
            var normalized = Normalize(lang);
            if (normalized != null) _cliOverride = normalized;
        }

        public static void ResetForTests()
        {
            _cliOverride = null;
        }

        public static string Current
        {
            get
            {
                if (_cliOverride != null) return _cliOverride;
                var env = Normalize(Environment.GetEnvironmentVariable("TIA_MCP_LANG"));
                if (env != null) return env;
                var ui = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName;
                return ui.Equals("es", StringComparison.OrdinalIgnoreCase) ? "es" : "en";
            }
        }

        public static bool IsSpanish => Current == "es";

        public static string T(string en, string es) => IsSpanish ? es : en;

        public static string F(string enFormat, string esFormat, params object?[] args)
            => string.Format(IsSpanish ? CultureInfo.GetCultureInfo("es-ES") : CultureInfo.InvariantCulture,
                             IsSpanish ? esFormat : enFormat, args);
    }
}
