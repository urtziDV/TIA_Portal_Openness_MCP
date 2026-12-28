using System;
using System.Collections.Generic;
using System.Linq;

namespace TiaMcpServer.Siemens
{
    /// <summary>
    /// **Local pre-check** before writing a Unified discrete alarm — zero Openness dependencies,
    /// linked directly into the offline test suite.
    ///
    /// Why pre-check (2026-09-17 real hardware, V21 MTP1200, TankStationDemo copy): the following three inputs
    /// are **accepted silently by Openness setters and read back identically**, failing only during
    /// CompileAndDiagnoseHmi after the alarm has already been created in the project:
    ///   - Non-existent alarm class name -> "The alarm class property of alarm X is invalid."
    ///   - Real trigger tag              -> "Trigger tag: The data type of the tag is not permitted for this type of alarm."
    ///   - Duplicate tag+bit across 2 alarms -> "Trigger tag: The tag/bit combination is also used for other HMI alarms." (both fail)
    /// Out-of-range bit numbers (Bool=1, Word=16, DInt=32, Byte=8) are rejected by the setter, but only after
    /// the alarm object has already been created (leaving a half-built alarm). So bit width is checked here too.
    /// </summary>
    public static class HmiDiscreteAlarmSpec
    {
        /// <summary>Tag types allowed as discrete alarm triggers and their bit widths: only Bool and bit-string types.</summary>
        private static readonly Dictionary<string, int> BitWidth = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase)
        {
            ["Bool"] = 1, ["Byte"] = 8, ["Word"] = 16, ["DWord"] = 32, ["LWord"] = 64,
        };

        /// <summary>Types confirmed on real hardware not to be allowed as discrete alarm triggers (V21, for both internal and PLC tags,
        /// verified per type 2026-10-26): all signed/unsigned integers (SInt/USInt/Int/UInt/DInt/UDInt/LInt/ULInt), floats, and strings are rejected.
        /// Reject only these — unknown types pass through for TIA to decide.</summary>
        private static readonly string[] NotPermittedPrefixes =
            { "Real", "LReal", "String", "WString", "SInt", "USInt", "Int", "UInt", "DInt", "UDInt", "LInt", "ULInt" };

        /// <summary>Checks whether the bit number is valid for the given data type. Returns null if valid (including unknown types left for TIA).</summary>
        public static string? CheckTrigger(string? dataType, int bitNumber)
        {
            var dt = (dataType ?? "").Trim();
            if (dt.Length == 0) return null;

            if (BitWidth.TryGetValue(dt, out var width))
            {
                if (bitNumber < 0 || bitNumber >= width)
                    return width == 1
                        ? $"trigger tag is {dt}, so bitNumber can only be 0 (got {bitNumber})"
                        : $"trigger tag is {dt} ({width}-bit), so bitNumber must be in 0..{width - 1} (got {bitNumber})";
                return null;
            }

            if (NotPermittedPrefixes.Any(p => dt.StartsWith(p, StringComparison.OrdinalIgnoreCase)))
                return $"trigger tag is {dt}, which is not permitted for discrete alarms (TIA compile error: 'The data type of the tag is not permitted for this type of alarm'). "
                     + "Use a Bool or bit-string tag (Byte/Word/DWord/LWord); to trigger alarms from integer bits, change the HMI tag data type to a Word/DWord of the same width";
            return null;
        }

        /// <summary>Finds an alarm class by name. TIA class names are case-insensitive (writing "warning" reads back "Warning");
        /// returns the canonical spelling in the project, or null if not found.</summary>
        public static string? ResolveAlarmClass(IEnumerable<string> existingClasses, string wanted)
        {
            var list = (existingClasses ?? Enumerable.Empty<string>()).ToList();
            return list.FirstOrDefault(c => string.Equals(c, wanted, StringComparison.Ordinal))
                ?? list.FirstOrDefault(c => string.Equals(c, wanted, StringComparison.OrdinalIgnoreCase));
        }

        public sealed class Trigger
        {
            public string AlarmName = "";
            public string Tag = "";
            public long Bit;
        }

        /// <summary>Finds *another* alarm already using the same tag+bit (excludes self).</summary>
        public static Trigger? FindTriggerConflict(IEnumerable<Trigger> existing, string alarmName, string tag, long bit)
        {
            if (string.IsNullOrWhiteSpace(tag)) return null;
            return (existing ?? Enumerable.Empty<Trigger>()).FirstOrDefault(t =>
                t != null
                && !string.Equals(t.AlarmName, alarmName, StringComparison.OrdinalIgnoreCase)
                && string.Equals(t.Tag, tag, StringComparison.OrdinalIgnoreCase)
                && t.Bit == bit);
        }
    }
}
