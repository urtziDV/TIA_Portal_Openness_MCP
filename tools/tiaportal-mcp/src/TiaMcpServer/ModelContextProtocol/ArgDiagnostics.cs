using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;

namespace TiaMcpServer.ModelContextProtocol
{
    /// <summary>
    /// Turns "wrong argument name" into an actionable message showing how to fix it.
    ///
    /// WHY: calling a registered tool with the wrong parameter name only returns
    /// "An error occurred invoking 'GetSoftwareTree'." — without saying which argument is missing or what the valid name is.
    /// The SDK fails during parameter binding, before the tool body ever runs, so validation inside the method never executes.
    /// For an AI client that says nothing, forcing repeated trial-and-error guessing of parameter names.
    ///
    /// Also reports parameters that would be **silently dropped**: thinking an option took effect when it was ignored
    /// is more dangerous than rejecting the call outright.
    ///
    /// Intentionally zero-dependency (no MCP types, no I/O) so it can be unit-tested without starting the server.
    /// </summary>
    public static class ArgDiagnostics
    {
        /// <summary>
        /// Returns "" when there is nothing to complain about; otherwise returns a sentence stating the problem + correct signature.
        /// </summary>
        /// <param name="known">All parameter names accepted by the tool. Empty = schema could not be read, in which case this layer steps aside
        /// — never block a call we cannot judge.</param>
        /// <param name="required">Required parameter names.</param>
        /// <param name="supplied">Parameter names actually sent by the caller.</param>
        /// <param name="typeOf">Optional name -> JSON type map, used only to render the signature.</param>
        public static string Check(
            string toolName,
            IReadOnlyList<string>? known,
            IReadOnlyList<string>? required,
            IReadOnlyList<string>? supplied,
            IReadOnlyDictionary<string, string>? typeOf = null)
        {
            if (known == null || known.Count == 0) return "";

            var req = required ?? Array.Empty<string>();
            var got = supplied ?? Array.Empty<string>();

            // Case-sensitive: the SDK binds parameter names **exact-match** (observed on 0.3.0-preview.4: FindTools given
            // {"Query":...} does not error; query is silently dropped and the whole table is listed as an empty query).
            // Allowing a different casing here would let through exactly the silently-ignored case.
            var unknown = got
                .Where(g => !string.IsNullOrEmpty(g))
                .Where(g => !known.Any(k => string.Equals(k, g, StringComparison.Ordinal)))
                .ToList();

            var missing = req
                .Where(r => !got.Any(g => string.Equals(g, r, StringComparison.Ordinal)))
                .ToList();

            if (unknown.Count == 0 && missing.Count == 0) return "";

            var sb = new StringBuilder();
            sb.Append(toolName).Append(": ");

            if (missing.Count > 0)
            {
                sb.Append("missing required argument(s): ").Append(string.Join(", ", missing)).Append('.');
                if (unknown.Count > 0) sb.Append(' ');
            }

            if (unknown.Count > 0)
            {
                sb.Append("unknown argument(s) that would have been SILENTLY IGNORED: ")
                  .Append(string.Join(", ", unknown)).Append('.');
                var hints = unknown
                    .Select(u => new { u, near = NearestName(u, known) })
                    .Where(x => x.near != null)
                    .Select(x => x.u + " -> " + x.near)
                    .ToList();
                if (hints.Count > 0)
                    sb.Append(" Did you mean: ").Append(string.Join(", ", hints)).Append('?');
                if (unknown.Any(u => known.Any(k => string.Equals(k, u, StringComparison.OrdinalIgnoreCase))))
                    sb.Append(" Argument names are case-sensitive.");
            }

            sb.Append(" Expected signature: ").Append(RenderSignature(toolName, known, req, typeOf));
            // "Nothing was executed" guarantees zero side effects to the caller: diagnostics happen before the tool body,
            // so the caller knows nothing was written to disk or modified in the project and can safely retry.
            sb.Append(" (nothing was executed).");
            return sb.ToString();
        }

        /// <summary>'Tool(a: string, b?: integer)' — put the fix directly in the error so nobody has to check docs.</summary>
        public static string RenderSignature(
            string toolName,
            IReadOnlyList<string> known,
            IReadOnlyList<string> required,
            IReadOnlyDictionary<string, string>? typeOf = null)
        {
            var parts = new List<string>(known.Count);
            foreach (var k in known)
            {
                bool isReq = required.Any(r => string.Equals(r, k, StringComparison.OrdinalIgnoreCase));
                string type = "";
                if (typeOf != null && typeOf.TryGetValue(k, out var t) && !string.IsNullOrEmpty(t)) type = t;
                parts.Add(k + (isReq ? "" : "?") + (type.Length > 0 ? ": " + type : ""));
            }
            return toolName + "(" + string.Join(", ", parts) + ")";
        }

        /// <summary>Find the closest known name for a misspelled one; return null if too far away.
        /// Intentionally conservative: a confident wrong suggestion sends the caller down another dead end, worse than no suggestion.</summary>
        public static string? NearestName(string candidate, IReadOnlyList<string> known)
        {
            if (string.IsNullOrEmpty(candidate) || known == null || known.Count == 0) return null;

            string best = "";
            int bestScore = int.MaxValue;
            foreach (var k in known)
            {
                int d = Distance(candidate.ToLowerInvariant(), (k ?? "").ToLowerInvariant());
                if (d < bestScore) { bestScore = d; best = k ?? ""; }
            }
            if (best.Length == 0) return null;

            // Roughly allow one edit per three characters, minimum two.
            int limit = Math.Max(2, candidate.Length / 3);
            return bestScore <= limit ? best : null;
        }

        /// <summary>Levenshtein edit distance.</summary>
        public static int Distance(string a, string b)
        {
            a ??= "";
            b ??= "";
            if (a.Length == 0) return b.Length;
            if (b.Length == 0) return a.Length;

            var prev = new int[b.Length + 1];
            var cur = new int[b.Length + 1];
            for (int j = 0; j <= b.Length; j++) prev[j] = j;

            for (int i = 1; i <= a.Length; i++)
            {
                cur[0] = i;
                for (int j = 1; j <= b.Length; j++)
                {
                    int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                    cur[j] = Math.Min(Math.Min(cur[j - 1] + 1, prev[j] + 1), prev[j - 1] + cost);
                }
                Array.Copy(cur, prev, cur.Length);
            }
            return prev[b.Length];
        }
    }
}
