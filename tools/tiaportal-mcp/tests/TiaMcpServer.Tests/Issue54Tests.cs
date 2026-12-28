using System;
using System.Collections.Generic;
using TiaMcpServer.Siemens;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// issue #54: local preflight check before writing Unified discrete alarms. Type matrix verified
    /// by per-type compilation on TIA V21 (2026-10-26): only Bool and bit-string types are permitted
    /// as trigger tags; integers (signed or unsigned), floats, and strings all fail compile with
    /// 'The data type of the tag is not permitted for this type of alarm'.
    /// </summary>
    internal static class Issue54Tests
    {
        internal static void Run(Action<bool, string> check)
        {
            foreach (var t in new[] { "Bool", "Byte", "Word", "DWord", "LWord", "word" })
                check(HmiDiscreteAlarmSpec.CheckTrigger(t, 0) == null, "[reverse sentinel] " + t + " bit 0 must be allowed");

            foreach (var t in new[] { "SInt", "USInt", "Int", "UInt", "DInt", "UDInt", "LInt", "ULInt", "Real", "LReal", "String", "WString" })
            {
                var r = HmiDiscreteAlarmSpec.CheckTrigger(t, 0);
                check(r != null && r.Contains("Byte/Word/DWord/LWord"), t + " must be rejected before write with allowed types, got " + (r ?? "<allowed>"));
            }

            check(HmiDiscreteAlarmSpec.CheckTrigger("Word", 15) == null, "Word bit 15 is valid");
            check(HmiDiscreteAlarmSpec.CheckTrigger("Word", 16) != null, "Word bit 16 is out of range");
            check(HmiDiscreteAlarmSpec.CheckTrigger("Bool", 1) != null, "Bool only permits bit 0");
            check(HmiDiscreteAlarmSpec.CheckTrigger("LWord", 63) == null, "LWord bit 63 is valid");
            check(HmiDiscreteAlarmSpec.CheckTrigger("SomeFutureType", 3) == null, "[reverse sentinel] unknown type is left to TIA instead of inventing a rule");
            check(HmiDiscreteAlarmSpec.CheckTrigger("", 0) == null, "[reverse sentinel] unreadable type is not blocked");

            var existing = new List<HmiDiscreteAlarmSpec.Trigger>
            {
                new HmiDiscreteAlarmSpec.Trigger { AlarmName = "A1", Tag = "AlmWord", Bit = 0 },
            };
            check(HmiDiscreteAlarmSpec.FindTriggerConflict(existing, "A2", "almword", 0)?.AlarmName == "A1",
                "same tag and bit conflicts (tag name case-insensitive)");
            check(HmiDiscreteAlarmSpec.FindTriggerConflict(existing, "A1", "AlmWord", 0) == null,
                "[reverse sentinel] updating the same alarm is not a conflict");
            check(HmiDiscreteAlarmSpec.FindTriggerConflict(existing, "A2", "AlmWord", 1) == null,
                "[reverse sentinel] same tag with different bit is not a conflict");

            var classes = new[] { "Alarm", "Warning" };
            check(HmiDiscreteAlarmSpec.ResolveAlarmClass(classes, "warning") == "Warning",
                "alarm class normalizes case to project spelling");
            check(HmiDiscreteAlarmSpec.ResolveAlarmClass(classes, "NoSuchClass") == null,
                "unknown alarm class returns null");
        }
    }
}
