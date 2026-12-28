using System;
using System.Linq;

namespace TiaMcpServer.Cli
{
    /// <summary>
    /// Argument normalization for CLI verbs (issue #51).
    ///
    /// Keeps global flags allowed before the verb (e.g. `--tia-major-version 21 prewarm`)
    /// so the binary does not silently fall through to MCP server mode.
    /// Zero external dependencies so the offline test suite can exercise it directly.
    /// </summary>
    internal static class CliVerbArgs
    {
        /// <summary>Flags followed by a value argument (global + verb-specific).</summary>
        private static readonly string[] ValueFlags =
        {
            "--tia-major-version", "-tia-major-version",
            "--tia-portal-location", "-tia-portal-location",
            "--profile", "-profile",
            "--logging", "-logging",
            "--lang", "-lang",
            "--audit-log", "-audit-log",
            "--plc", "--out", "--block", "--from", "--host",
        };

        internal static bool TakesValue(string arg) => Array.IndexOf(ValueFlags, arg.ToLowerInvariant()) >= 0;

        /// <summary>
        /// When only flags precede a verb, move the verb to index 0 (moving preceding flags
        /// to the end so verbs still read them by name). Returns null when not a CLI verb call.
        /// </summary>
        internal static string[]? ExtractVerbArgs(string[] args, Func<string, bool> isVerb)
        {
            int i = 0;
            while (i < args.Length)
            {
                var a = args[i];
                if (isVerb(a))
                {
                    if (i == 0) return args;
                    return new[] { a }.Concat(args.Skip(i + 1)).Concat(args.Take(i)).ToArray();
                }
                if (!a.StartsWith("-")) return null;
                i += TakesValue(a) ? 2 : 1;
            }
            return null;
        }

        /// <summary>First positional argument after the verb, skipping flags and their values.</summary>
        internal static string? Positional(string[] args)
        {
            for (int i = 1; i < args.Length; i++)
            {
                if (args[i].StartsWith("-"))
                {
                    if (TakesValue(args[i])) i++;
                    continue;
                }
                return args[i];
            }
            return null;
        }
    }
}
