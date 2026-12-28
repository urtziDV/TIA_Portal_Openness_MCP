using System;
using System.Globalization;
using System.Linq;
using System.Text;

namespace TiaMcpServer.ModelContextProtocol
{
    // Translate Spanish/English domain terms once per query. Diacritics are stripped so
    // accented ("botón", "observación") and unaccented ("boton", "observacion") queries both match.
    internal sealed class ToolSearch
    {
        private static readonly (string Word, string Keywords)[] Aliases =
        {
            // Multi-word phrases first so shorter words do not partially replace them.
            ("referencias cruzadas", "cross reference"),
            ("referencia cruzada", "cross reference"),
            ("tabla de variables", "tag table"),
            ("tabla de simbolos", "tag table"),
            ("tabla de observacion", "watch table"),
            ("tabla de monitoreo", "watch table"),
            ("tabla de forzado", "force table"),
            ("bloque de datos optimizado", "optimized db"),
            ("db optimizado", "optimized db"),
            ("bloque de datos", "db"),
            ("unidad de software", "software unit"),
            ("control de versiones", "version control"),
            ("enlace hmi", "hmi connection"),
            ("conexion hmi", "hmi connection"),
            ("evento de boton", "button event"),
            ("compilar plc", "compile plc"),
            ("compilar hmi", "compile hmi"),
            ("leer valor en vivo", "read live"),
            ("valores en vivo", "live values"),
            ("tiempo real", "live"),
            ("optimizado", "optimized"),
            ("boton", "button"),
            ("pulsar", "down"),
            ("soltar", "up"),
            ("evento", "event"),
            ("eventos", "event"),
            ("guion", "script"),
            ("alarma", "alarm"),
            ("alarmas", "alarm"),
            ("pantalla", "screen"),
            ("pantallas", "screen"),
            ("hardware", "hardware"),
            ("bloque", "block"),
            ("bloques", "block"),
            ("proyecto", "project"),
            ("compilar", "compile"),
            ("compilacion", "compile"),
            ("diagnosticar", "diagnose"),
            ("diagnostico", "diagnose"),
            ("leer", "read"),
            ("ver", "get"),
            ("obtener", "get"),
            ("consultar", "get"),
            ("listar", "list"),
            ("crear", "create"),
            ("nuevo", "create"),
            ("nueva", "create"),
            ("eliminar", "delete"),
            ("borrar", "delete"),
            ("exportar", "export"),
            ("importar", "import"),
            ("escribir", "write"),
            ("modificar", "set"),
            ("establecer", "set"),
            ("descargar", "download"),
            ("conectar", "connect"),
            ("desconectar", "disconnect"),
            ("guardar", "save"),
            ("abrir", "open"),
            ("cerrar", "close"),
            ("renombrar", "rename"),
            ("archivar", "archive"),
            ("plc", "plc"),
            ("hmi", "hmi")
        };

        private readonly string[] terms;
        private readonly string? action;
        private readonly bool optimizedDb;

        public ToolSearch(string? query)
        {
            var text = StripDiacritics((query ?? "").ToLowerInvariant());
            foreach (var pair in Aliases)
                text = ReplaceWholePhrase(text, pair.Word, pair.Keywords);
            terms = text.Split(new[] { ' ', ',', ';', '\t', '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
                .Distinct().ToArray();
            action = terms.FirstOrDefault(t => t == "create" || t == "delete" || t == "export" ||
                t == "import" || t == "write" || t == "set" || t == "read" || t == "get");
            optimizedDb = terms.Contains("optimized") && terms.Contains("db");
        }

        public int Score(string name, string description)
        {
            if (terms.Length == 0) return 1;
            string n = StripDiacritics(name.ToLowerInvariant());
            string d = StripDiacritics(description.ToLowerInvariant());
            int score = 0;
            foreach (var term in terms)
            {
                if (n == term) return int.MaxValue;
                if (n.Contains(term)) score += 20;
                if (d.Contains(term)) score += 3;
            }
            if (score == 0) return 0;
            // Prefer inspection for bare object names. Explicit actions take priority.
            if (action != null && n.StartsWith(action, StringComparison.Ordinal)) score += 14;
            else if ((action == null || action == "get" || action == "read") &&
                (n.StartsWith("get", StringComparison.Ordinal) || n.StartsWith("describe", StringComparison.Ordinal) ||
                 n.StartsWith("read", StringComparison.Ordinal))) score += 5;

            if (optimizedDb && (action == null || action == "read" || action == "get") &&
                name == "ReadPlcSymbolsS7Plus") score += 45;
            if (name == "GetPlcTagTables" && terms.Contains("tag") && terms.Contains("table") &&
                !terms.Contains("hmi") && (action == null || action == "read" || action == "get")) score += 6;
            if (terms.Contains("compile") && name == "CompileSoftware") score += 10;
            return score;
        }

        private static string ReplaceWholePhrase(string text, string phrase, string replacement)
        {
            int idx = 0;
            while ((idx = text.IndexOf(phrase, idx, StringComparison.Ordinal)) >= 0)
            {
                bool leftOk = idx == 0 || !char.IsLetterOrDigit(text[idx - 1]);
                int end = idx + phrase.Length;
                bool rightOk = end == text.Length || !char.IsLetterOrDigit(text[end]);
                if (leftOk && rightOk)
                {
                    var rep = " " + replacement + " ";
                    text = text.Substring(0, idx) + rep + text.Substring(end);
                    idx += rep.Length;
                }
                else
                {
                    idx += phrase.Length;
                }
            }
            return text;
        }

        private static string StripDiacritics(string input)
        {
            if (string.IsNullOrEmpty(input)) return input;
            var normalized = input.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(normalized.Length);
            foreach (var c in normalized)
            {
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    sb.Append(c);
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }
    }
}
