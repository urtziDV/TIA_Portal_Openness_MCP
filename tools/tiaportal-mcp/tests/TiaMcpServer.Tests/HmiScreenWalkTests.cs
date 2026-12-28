using System;
using System.Collections.Generic;
using System.Linq;
using TiaMcpServer.ModelContextProtocol;

namespace TiaMcpServer.Tests
{
    /// <summary>
    /// PR #41: screen tools previously only read root Screens on HMI software. Screens inside
    /// groups (Unified ScreenGroups, classic HMI ScreenFolder/Folders) could not be listed, found,
    /// or exported, reporting only "not found". Feeds synthetic objects matching both Openness models.
    /// </summary>
    internal static class HmiScreenWalkTests
    {
        internal static void Run(Action<bool, string> check)
        {
            // Unified: root Screens + ScreenGroups, nested Groups (two levels deep, matching 00_ScreenLayout/PopUps/LogOff).
            var popUps = new FakeGroup("PopUps", new[] { new FakeScreen("LogOff"), new FakeScreen("ModeRequests") });
            var layout = new FakeGroup("00_ScreenLayout", new[] { new FakeScreen("Header") }, groups: new[] { popUps });
            var unified = new FakeUnifiedSoftware(new[] { new FakeScreen("Main") }, new[] { layout });

            var names = HmiScreenWalk.ListNames(unified);
            check(names.SequenceEqual(new[] { "Main", "Header", "LogOff", "ModeRequests" }),
                "Unified: root screens and two-level nested grouped screens must all be listed (got: " + string.Join(",", names) + ")");
            check(HmiScreenWalk.FindByName(unified, "LogOff") is FakeScreen s1 && s1.Name == "LogOff",
                "Unified: screen nested two levels deep must be found by name");
            check(HmiScreenWalk.FindByName(unified, "logoff") is FakeScreen,
                "name lookup remains case-insensitive (matching original TryFindByNameInCollection)");

            // Classic HMI: root ScreenFolder is a single folder object, with subfolders under Folders.
            var sub = new FakeFolder(new[] { new FakeScreen("Alarms") });
            var classic = new FakeClassicTarget(new FakeFolder(new[] { new FakeScreen("Root") }, new[] { sub }));
            check(HmiScreenWalk.ListNames(classic).SequenceEqual(new[] { "Root", "Alarms" }),
                "Classic HMI: screens in ScreenFolder and subfolders must all be listed");
            check(HmiScreenWalk.FindByName(classic, "Alarms") != null, "Classic HMI: screen in subfolder must be found by name");

            // Reverse sentinels: missing names must return null.
            check(HmiScreenWalk.FindByName(unified, "PopUps") == null,
                "group names must not be returned as screens");
            check(HmiScreenWalk.FindByName(unified, "NoSuchScreen") == null, "missing screen must return null");

            // Exception during enumeration: best-effort list, null lookup, never throw.
            var broken = new FakeThrowingSoftware();
            check(HmiScreenWalk.ListNames(broken).SequenceEqual(new[] { "Main" }),
                "when enumeration throws mid-way, ListNames returns items collected so far without throwing");
            check(HmiScreenWalk.FindByName(broken, "Other") == null,
                "when enumeration throws mid-way, FindByName returns null without throwing");

            // Cycle: same group instance visited twice must not loop or duplicate entries.
            var loop = new FakeGroup("Loop", new[] { new FakeScreen("Once") });
            loop.Groups = new[] { loop };
            check(HmiScreenWalk.ListNames(new FakeUnifiedSoftware(Array.Empty<FakeScreen>(), new[] { loop })).Count == 1,
                "self-referencing group is visited only once");
        }

        private sealed class FakeScreen
        {
            public FakeScreen(string name) { Name = name; }
            public string Name { get; }
        }

        private sealed class FakeGroup
        {
            public FakeGroup(string name, FakeScreen[] screens, FakeGroup[]? groups = null)
            {
                Name = name; Screens = screens; Groups = groups ?? Array.Empty<FakeGroup>();
            }
            public string Name { get; }
            public FakeScreen[] Screens { get; }
            public FakeGroup[] Groups { get; set; }
        }

        private sealed class FakeUnifiedSoftware
        {
            public FakeUnifiedSoftware(FakeScreen[] screens, FakeGroup[] groups) { Screens = screens; ScreenGroups = groups; }
            public FakeScreen[] Screens { get; }
            public FakeGroup[] ScreenGroups { get; }
        }

        private sealed class FakeFolder
        {
            public FakeFolder(FakeScreen[] screens, FakeFolder[]? folders = null)
            {
                Screens = screens; Folders = folders ?? Array.Empty<FakeFolder>();
            }
            public FakeScreen[] Screens { get; }
            public FakeFolder[] Folders { get; }
        }

        private sealed class FakeClassicTarget
        {
            public FakeClassicTarget(FakeFolder folder) { ScreenFolder = folder; }
            public FakeFolder ScreenFolder { get; }
        }

        private sealed class FakeThrowingSoftware
        {
            public IEnumerable<FakeScreen> Screens => Throw();
            private static IEnumerable<FakeScreen> Throw()
            {
                yield return new FakeScreen("Main");
                throw new InvalidOperationException("Openness proxy disposed");
            }
        }
    }
}
