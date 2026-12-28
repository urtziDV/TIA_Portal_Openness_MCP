using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using TiaMcpServer.ModelContextProtocol;

// -----------------------------------------------------------------------------
//  Offline regression tests for two essential capabilities:
//  argument diagnostics and large-response export store paging.
//
//  Why they need dedicated tests:
//   - Broken argument diagnostics do not crash; they simply say less, pushing
//     callers (especially AI clients) back to vague "An error occurred" states.
//   - Broken paging slices do not crash either: splitting a surrogate pair
//     corrupts a single page's text silently.
//  Both fail silently, so each group includes reverse sentinels confirming valid
//  inputs continue to pass quietly.
//
//  Fully offline: no TIA Portal, no registry, no project writes.
// -----------------------------------------------------------------------------
internal static class ExportsAndArgDiagnosticsTests
{
    public static void Run(Action<bool, string> check)
    {
        void Check(bool ok, string what) => check(ok, what);

        // ---- Argument diagnostics (positive cases + false-positive sentinels) ----

        var known = new[] { "directoryPath", "projectName", "closeForeignProject" };
        var required = new[] { "directoryPath", "projectName" };

        // A correct call must stay silent.
        Check(ArgDiagnostics.Check("CreateProject", known, required,
                  new[] { "directoryPath", "projectName" }) == "",
            "argdiag: a correct call produces no complaint");

        // Missing required -> name it and show the signature.
        var missMsg = ArgDiagnostics.Check("CreateProject", known, required, new[] { "directoryPath" });
        Check(missMsg.Contains("projectName") && missMsg.Contains("Expected signature"),
            "argdiag: missing required argument is named with a signature");

        // Unknown name -> must say it would be silently ignored.
        var unkMsg = ArgDiagnostics.Check("CreateProject", known, required,
                         new[] { "directoryPath", "projectName", "overwrite" });
        Check(unkMsg.Contains("overwrite") && unkMsg.Contains("SILENTLY IGNORED"),
            "argdiag: an unknown argument is reported, not dropped");

        // THE REAL CASE that started this: CreateProject(name, path).
        var realMsg = ArgDiagnostics.Check("CreateProject", known, required, new[] { "name", "path" });
        Check(realMsg.Contains("directoryPath") && realMsg.Contains("projectName")
              && realMsg.Contains("name") && realMsg.Contains("path"),
            "argdiag: the measured CreateProject(name, path) failure is fully explained");

        // Typo close to a real name -> offer it.
        var typoMsg = ArgDiagnostics.Check("CreateProject", known, required,
                          new[] { "directoryPath", "projectNam" });
        Check(typoMsg.Contains("Did you mean") && typoMsg.Contains("projectName"),
            "argdiag: a near-miss name gets a suggestion");

        // SENTINEL 1 (most important): schema unreadable -> never block the call.
        Check(ArgDiagnostics.Check("Whatever", new string[0], new string[0],
                  new[] { "anything", "at", "all" }) == "",
            "argdiag sentinel: unknown schema never blocks a call");
        Check(ArgDiagnostics.Check("Whatever", null, null, new[] { "x" }) == "",
            "argdiag sentinel: null schema never blocks a call");

        // Case differences ARE errors on the direct path. This used to be a sentinel asserting
        // the opposite, on the belief that the SDK binds names case-insensitively. Measured on
        // 0.3.0-preview.4 it does not: FindTools({"Query":"watch table"}) ran with the query
        // silently dropped and listed the whole roster. So a PascalCase name must be reported,
        // with the exact spelling to use.
        var caseMsg = ArgDiagnostics.Check("CreateProject", known, required,
                          new[] { "DirectoryPath", "ProjectName" });
        Check(caseMsg.Contains("SILENTLY IGNORED") && caseMsg.Contains("DirectoryPath -> directoryPath")
              && caseMsg.Contains("case-sensitive"),
            "argdiag: a wrong-case name is reported with the exact spelling (SDK binding is case-sensitive)");
        Check(ArgDiagnostics.Check("CreateProject", known, required,
                  new[] { "directoryPath", "projectName", "CloseForeignProject" }).Contains("CloseForeignProject -> closeForeignProject"),
            "argdiag: a wrong-case OPTIONAL name is reported too - that is the silently-ignored case");

        // SENTINEL 3: omitting an OPTIONAL argument is not an error.
        Check(ArgDiagnostics.Check("CreateProject", known, required,
                  new[] { "directoryPath", "projectName" }) == "",
            "argdiag sentinel: omitting an optional argument is fine");

        // SENTINEL 4: no suggestion when nothing is actually close - a confidently wrong
        // suggestion sends the caller down another dead end.
        Check(ArgDiagnostics.NearestName("zzzzzzzzzz", known) == null,
            "argdiag sentinel: no suggestion when nothing is close");
        Check(ArgDiagnostics.NearestName("projectNam", known) == "projectName",
            "argdiag: a one-edit typo is matched");

        // ---- Large-response export store and paging ----
        RunExportStore(Check);
    }

    private static void RunExportStore(Action<bool, string> Check)
    {
        ExportStore.ResetForTests();
        var fixedNow = new DateTime(2026, 9, 2, 10, 0, 0, DateTimeKind.Utc);
        ExportStore.NowUtc = () => fixedNow;

        // -- Paging round-trip --
        var big = string.Concat(Enumerable.Range(0, 5000).Select(i => "L\u00ednea_" + i + "\n"));
        var id = ExportStore.Put("GetCrossReferences", "blockPath=A3_4_Hoist", big);

        var sb = new StringBuilder();
        int off = 0, pages = 0;
        while (true)
        {
            var s = ExportStore.Slice(id, off, 1000);
            Check(s.Error == null, "paged read must not return an error");
            sb.Append(s.Text);
            pages++;
            if (s.Eof) { Check(s.NextOffset == null, "NextOffset must be null at EOF"); break; }
            Check(s.NextOffset.HasValue && s.NextOffset.Value > off, "NextOffset must advance (otherwise infinite loop)");
            off = s.NextOffset!.Value;
            if (pages > 200) break;   // infinite-loop guard; page count check below verifies it did not trigger
        }
        Check(sb.ToString() == big, "reassembled pages match the original text exactly");
        Check(pages <= 200, "paging did not enter an infinite loop");
        Check(ExportStore.Slice(id, 0, 10).TotalLength == big.Length, "TotalLength reports full length");

        // -- Boundaries: out-of-range, negative, zero length --
        var past = ExportStore.Slice(id, big.Length + 999, 100);
        Check(past.Error == null && past.Returned == 0 && past.Eof,
              "out-of-range offset clamps to an empty slice instead of throwing");
        var neg = ExportStore.Slice(id, -50, -1);
        Check(neg.Error == null && neg.Offset == 0 && neg.Returned > 0,
              "negative offset/length clamp to valid range");
        Check(ExportStore.Slice(id, 0, 999999).Returned <= ExportStore.MaxSliceChars,
              "single page length is capped by MaxSliceChars");

        // -- Surrogate pairs must never be split (splitting corrupts JSON serialization) --
        // U+1D11E is a surrogate pair occupying two UTF-16 chars. Cutting in the middle leaves half a pair.
        var musical = "\U0001D11E";
        var pairText = "AB" + musical + "CD";          // char indices: A0 B1 hi2 lo3 C4 D5
        var pid = ExportStore.Put("t", "", pairText);
        var cut = ExportStore.Slice(pid, 0, 3);         // would otherwise split between hi and lo
        // Check non-empty before indexing so a broken implementation fails one check instead of aborting the run.
        Check(cut.Returned == 2 && cut.Text.Length > 0
              && !char.IsHighSurrogate(cut.Text[cut.Text.Length - 1]),
              "slice end never leaves a trailing half surrogate pair");
        var mid = ExportStore.Slice(pid, 3, 10);        // offset lands on low surrogate
        Check(mid.Offset == 2 && mid.Text.StartsWith(musical, StringComparison.Ordinal),
              "offset on low surrogate steps back one char to keep the pair intact");
        // Reverse sentinel: pure BMP text must not shift by even one char.
        var bmpId = ExportStore.Put("t", "", "Estación_Válvula");
        var bmp = ExportStore.Slice(bmpId, 3, 4);
        Check(bmp.Offset == 3 && bmp.Returned == 4,
              "[sentinel] pure BMP non-ASCII UTF-8 text boundaries are untouched");

        // -- Zero-progress protection: paging must never spin in place --
        // When length=1 and the cut lands on a surrogate pair, shrinking end collapses it to offset:
        // Returned=0 with NextOffset==Offset would loop forever.
        var spin = ExportStore.Slice(pid, 2, 1);   // pid = "AB<musical>CD", index 2 is high surrogate
        Check(spin.Returned > 0, "must return at least one full character/pair instead of 0 length");
        Check(spin.NextOffset == null || spin.NextOffset.Value > spin.Offset,
              "[sentinel] NextOffset must strictly advance (otherwise infinite paging loop)");
        int spinOff = 0, spinRounds = 0;
        while (spinRounds++ < 50)
        {
            var sp = ExportStore.Slice(pid, spinOff, 1);
            if (sp.Eof) break;
            spinOff = sp.NextOffset!.Value;
        }
        Check(spinRounds < 50, "length=1 char-by-char paging reaches EOF without looping");

        // -- Expired vs unknown handle --
        Check(ExportStore.Slice("ex_20260101000000_0001", 0, 10).Error == "expired",
              "well-formed handle older than 24h reports expired");
        Check(ExportStore.Slice("invalid_handle", 0, 10).Error == "unknown",
              "malformed handle reports unknown");
        Check(ExportStore.Slice(null, 0, 10).Error == "unknown", "null handle reports unknown without throwing");
        // Reverse sentinel: well-formed handle that has NOT expired must report unknown, not expired.
        Check(ExportStore.Slice("ex_20260902095900_0009", 0, 10).Error == "unknown",
              "[sentinel] well-formed non-expired unknown handle reports unknown, not expired");

        // -- TTL expiration actually evicts --
        Check(ExportStore.Get(id) != null, "handle remains present before TTL expires");
        ExportStore.NowUtc = () => fixedNow.AddHours(ExportStore.DefaultTtlHours + 1);
        Check(ExportStore.Get(id) == null, "handle is purged after TTL expires");
        Check(ExportStore.Slice(id, 0, 10).Error == "expired", "purged handle reports expired");
        ExportStore.NowUtc = () => fixedNow;

        // -- Eviction: entry count cap --
        // Assert exact count AND which boundary entries survive/evict.
        ExportStore.ResetForTests();
        var ids = new List<string>();
        for (int i = 0; i < 60; i++) ids.Add(ExportStore.Put("t" + i, "", new string('x', 1000)));
        Check(ExportStore.Get(ids[59]) != null, "newest handle remains available after exceeding count cap");
        Check(ExportStore.Stats().count == 32, "eviction retains exactly 32 entries");
        Check(ExportStore.Get(ids[0]) == null, "oldest handle was evicted");
        // 60 inserted, 32 kept -> ids[0..27] evicted, ids[28..59] retained.
        Check(ExportStore.Get(ids[27]) == null && ExportStore.Get(ids[28]) != null,
              "eviction boundary lies exactly between ids[27] and ids[28]");
        Check(ExportStore.Slice(ids[0], 0, 10).Error == "evicted",
              "evicted handle reports evicted (not unknown)");

        // -- Eviction: total char cap --
        ExportStore.ResetForTests();
        var big1 = ExportStore.Put("big1", "", new string('x', 3_000_000));
        var big2 = ExportStore.Put("big2", "", new string('y', 3_000_000));
        var big3 = ExportStore.Put("big3", "", new string('z', 3_000_000));
        Check(ExportStore.Stats().chars <= 8_000_000, "total character count is capped");
        Check(ExportStore.Get(big3) != null && ExportStore.Get(big2) != null, "two newest large entries survive");
        Check(ExportStore.Get(big1) == null, "oldest large entry is evicted when total char cap is exceeded");

        // -- LRU: actively paged handle must not be evicted before older idle handles --
        // Must use an advancing clock so LastTouchUtc timestamps actually differ.
        ExportStore.ResetForTests();
        var tick = fixedNow;
        ExportStore.NowUtc = () => { tick = tick.AddSeconds(1); return tick; };
        var lruA = ExportStore.Put("A", "", new string('a', 3_000_000));
        var lruB = ExportStore.Put("B", "", new string('b', 3_000_000));
        ExportStore.Slice(lruA, 0, 10);                  // A was just read -> must not be next victim
        ExportStore.Put("C", "", new string('c', 3_000_000));
        Check(ExportStore.Get(lruA) != null, "recently read entry A survives (LRU eviction)");
        Check(ExportStore.Get(lruB) == null, "least recently read entry B is evicted");

        // -- PutAndSlice: storing and slicing head must be atomic --
        ExportStore.ResetForTests();
        var (atomId, atomHead) = ExportStore.PutAndSlice("t", "", new string('q', 5000), 1000);
        Check(atomHead.Error == null && atomHead.Returned == 1000 && atomHead.TotalLength == 5000,
              "PutAndSlice returns initial slice atomically");
        Check(ExportStore.Get(atomId) != null, "PutAndSlice handle can be retrieved afterwards");

        // -- List / Delete / Clear --
        ExportStore.ResetForTests();
        var a = ExportStore.Put("GetCrossReferences", "x", "aaa");
        ExportStore.Put("ExportBlocksAsDocuments", "y", "bbb");
        Check(ExportStore.List(null, 20).Count == 2, "List returns all handles");
        Check(ExportStore.List("CrossRef", 20).Single().Id == a, "List filters by tool name");
        Check(ExportStore.Delete(a) && !ExportStore.Delete(a), "Delete returns true only when actually deleted");
        Check(ExportStore.Clear(0) == 1 && ExportStore.Stats().count == 0, "Clear(0) removes all entries");

        ExportStore.ResetForTests();
        ExportStore.NowUtc = () => DateTime.UtcNow;
    }
}
