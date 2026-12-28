using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace TiaMcpServer.ModelContextProtocol
{
    // ───────────────────────────────────────────────────────────────────────────
    //  Large-response staging store — decision and slicing logic, zero-dependency, unit-testable. Wiring layer is McpServer.Exports.cs.
    //
    //  Previously the engine had nothing for oversized responses: the host truncated at its limit and discarded the rest,
    //  leaving the model with no way to read the remainder except re-running the whole tool call with a narrower filter —
    //  a single GetBlocks or ExportBlocksAsDocuments retry costs tens of seconds, and the model cannot even know how narrow to go.
    //  Observed on a real crane PLC GetBlocks: payload cut off at 20k chars, with **no way** to retrieve the rest.
    //
    //  Here "truncate" is replaced by "stage + paginate": over-threshold responses are stored whole here, returning a head slice
    //  plus an exportId; the model pages forward with GetExport(exportId, offset) or writes the whole file with SaveExport.
    //  Context usage is capped at the threshold with zero content loss.
    //
    //  Why memory-only and not on disk: the engine lives and dies with the session, so handle lifetime should not exceed the session.
    //  Persisting to disk would require cleanup, concurrency handling, and stale cross-session handles — none of which this needs.
    //
    //  Id embeds the creation timestamp so "expired" and "never issued" can be reported separately. To the model these are
    //  two different actions: the former means re-run the original tool; the latter means it mistyped the id.
    // ───────────────────────────────────────────────────────────────────────────

    /// <summary>A full staged response.</summary>
    public sealed class ExportEntry
    {
        public string Id { get; set; } = "";
        /// <summary>Tool that produced it.</summary>
        public string Tool { get; set; } = "";
        /// <summary>Short target summary (block path / device name, etc.) to make ListExports readable.</summary>
        public string Target { get; set; } = "";
        public DateTime CreatedUtc { get; set; }
        /// <summary>Last time this entry was read. Eviction orders by this (LRU), **never by CreatedUtc**:
        /// the typical usage is "stage one huge response and page through it while working", so the entry currently
        /// being read is naturally the oldest — evicting by CreatedUtc would delete the active handle first.</summary>
        public DateTime LastTouchUtc { get; set; }
        public string Content { get; set; } = "";
        public int Length => Content.Length;
    }

    /// <summary>Result of a single paginated read. Remaining fields are meaningless when Error is non-null.</summary>
    public sealed class ExportSlice
    {
        public string Id { get; set; } = "";
        public string Text { get; set; } = "";
        public int Offset { get; set; }
        public int Returned { get; set; }
        public int TotalLength { get; set; }
        /// <summary>Offset of the next slice when more remains; null at end of content.</summary>
        public int? NextOffset { get; set; }
        public bool Eof { get; set; }
        /// <summary>"expired" (past TTL) / "evicted" (pushed out when store filled up; not expired, but discarded) /
        /// "unknown" (never issued by this engine) / null (ok). These imply different next steps for the model:
        /// expired and evicted mean re-run the original tool; unknown means mistyped id — do not conflate them.</summary>
        public string? Error { get; set; }
        public string? Message { get; set; }
    }

    public static class ExportStore
    {
        public const int DefaultTtlHours = 24;

        /// <summary>Maximum characters returned by a single GetExport call. Larger defeats pagination.</summary>
        public const int MaxSliceChars = 20000;

        // Total cap: handles hold whole responses in memory; without a ceiling a long session could OOM the process.
        // Evict the least recently used entry when over budget — the model has likely finished or abandoned it.
        private const int MaxEntries = 32;
        private const int MaxTotalChars = 8_000_000;

        private static readonly object _lock = new object();
        private static readonly Dictionary<string, ExportEntry> _entries =
            new Dictionary<string, ExportEntry>(StringComparer.Ordinal);
        private static int _counter;

        // Tombstones: remember evicted/deleted ids so Slice can report "evicted" instead of "unknown".
        // "Your handle was evicted; re-run the original tool" vs "unknown id; you mistyped it" lead to very different next steps;
        // the latter sends the model into ListExports looking for something guaranteed not to be there.
        private const int MaxTombstones = 512;
        private static readonly HashSet<string> _tombstones = new HashSet<string>(StringComparer.Ordinal);
        private static readonly Queue<string> _tombstoneOrder = new Queue<string>();

        /// <summary>Injectable clock so unit tests can simulate expiry. Always UtcNow in production.</summary>
        internal static Func<DateTime> NowUtc = () => DateTime.UtcNow;

        // ── Write ───────────────────────────────────────────────────────────

        /// <summary>Stage content and return its handle id. Null content is treated as empty string.</summary>
        public static string Put(string tool, string target, string? content)
        {
            lock (_lock) { return PutLocked(tool, target, content); }
        }

        private static string PutLocked(string tool, string target, string? content)
        {
            var now = NowUtc();
            PurgeExpiredLocked(now);
            var id = "ex_" + now.ToString("yyyyMMddHHmmss", CultureInfo.InvariantCulture)
                   + "_" + (++_counter).ToString("D4", CultureInfo.InvariantCulture);
            _entries[id] = new ExportEntry
            {
                Id = id,
                Tool = tool ?? "",
                Target = target ?? "",
                CreatedUtc = now,
                LastTouchUtc = now,
                Content = content ?? ""
            };
            // Evict after inserting, and never evict the entry just inserted — otherwise a single huge response
            // would evict itself and return an id that is immediately missing.
            EvictLocked(id);
            return id;
        }

        /// <summary>Stage content and slice the head **under the same lock**.
        ///
        /// Why this atomic operation exists: Put followed by Slice acquires the lock twice; in the gap another thread
        /// calling Put could evict what we just inserted (its guard only protects its own insertion),
        /// leaving Slice with Error!=null and Text="". An unchecked caller would hand a **successful but empty** response
        /// to the model — original lost from both context and store with no error.
        /// Combining them eliminates that race window completely.</summary>
        public static (string id, ExportSlice head) PutAndSlice(
            string tool, string target, string? content, int headLength)
        {
            lock (_lock)
            {
                var id = PutLocked(tool, target, content);
                return (id, SliceLocked(id, 0, headLength, NowUtc()));
            }
        }

        // ── Read ────────────────────────────────────────────────────────────

        /// <summary>Read one slice. Out-of-range offset/length are clamped without throwing — pagination callers
        /// frequently miscalculate bounds, and throwing forces another guess.</summary>
        public static ExportSlice Slice(string? id, int offset, int length)
        {
            lock (_lock) { return SliceLocked(id, offset, length, NowUtc()); }
        }

        private static ExportSlice SliceLocked(string? id, int offset, int length, DateTime now)
        {
            PurgeExpiredLocked(now);
            _entries.TryGetValue(id ?? "", out ExportEntry? entry);

            if (entry == null)
            {
                // Three states, three distinct next steps — do not conflate:
                //   evicted : pushed out because the store was full (not expired, but gone) -> re-run original tool
                //   expired : past TTL                                                      -> re-run original tool
                //   unknown : never issued by this engine                                   -> id was mistyped
                // Previously only the latter two existed; evicted entries fell into unknown, telling the model
                // it mistyped the id and wasting 2-3 round-trips searching ListExports for a missing handle.
                string err = _tombstones.Contains(id ?? "") ? "evicted"
                           : LooksLikeIssuedId(id, now) ? "expired" : "unknown";
                return new ExportSlice
                {
                    Id = id ?? "",
                    Error = err,
                    Message = err == "evicted"
                        ? $"Handle {id} was evicted: the staging store was full and the least recently used entry was dropped. Content had not expired but was discarded; "
                          + "re-run the tool that produced it, or use SaveExport to write the full response to disk instead of paging."
                        : err == "expired"
                        ? $"Handle {id} has expired (staged entries are kept for {DefaultTtlHours} hours). Content was discarded; "
                          + "re-run the tool that produced it to retrieve the full output."
                        : $"Handle {id} not found. Use ListExports to see active handles, "
                          + "or re-run the producing tool to obtain a new one."
                };
            }

            entry.LastTouchUtc = now;      // LRU: reading marks it as recently used
            int total = entry.Content.Length;
            if (offset < 0) offset = 0;
            if (offset > total) offset = total;
            if (length <= 0) length = MaxSliceChars;
            if (length > MaxSliceChars) length = MaxSliceChars;

            // Surrogate pairs: back up one char if offset lands on a low surrogate, shrink end by one if it lands on a high surrogate.
            // Splitting a surrogate pair produces an invalid UTF-8 sequence on serialization, breaking the whole response
            // with an error that looks completely unrelated to pagination.
            if (offset > 0 && offset < total
                && char.IsLowSurrogate(entry.Content[offset])
                && char.IsHighSurrogate(entry.Content[offset - 1]))
            {
                offset--;
            }
            int end = offset + length;
            if (end > total) end = total;
            if (end > offset && end < total
                && char.IsHighSurrogate(entry.Content[end - 1])
                && char.IsLowSurrogate(entry.Content[end]))
            {
                end--;
            }

            // Zero-progress guard: when length=1 lands on a surrogate pair, shrinking end pulls it back to offset —
            // Returned=0 and NextOffset==Offset, so callers paging by NextOffset **loop forever**.
            // In that case emit the full 2-char surrogate pair rather than returning a non-advancing NextOffset.
            if (end == offset && offset < total)
            {
                end = Math.Min(total, offset + 2);   // A surrogate pair is 2 chars; return them together
            }

            int returned = end - offset;
            bool eof = end >= total;
            return new ExportSlice
            {
                Id = entry.Id,
                Text = entry.Content.Substring(offset, returned),
                Offset = offset,
                Returned = returned,
                TotalLength = total,
                NextOffset = eof ? (int?)null : end,
                Eof = eof
            };
        }

        /// <summary>Full content, or null if missing/expired. Used by SaveExport.</summary>
        public static ExportEntry? Get(string? id)
        {
            var now = NowUtc();
            lock (_lock)
            {
                PurgeExpiredLocked(now);
                _entries.TryGetValue(id ?? "", out var e);
                if (e != null) e.LastTouchUtc = now;   // LRU: reading via SaveExport also counts as use
                return e;
            }
        }

        /// <summary>Currently active handles, newest first.</summary>
        public static IList<ExportEntry> List(string? toolFilter, int limit)
        {
            var now = NowUtc();
            if (limit <= 0) limit = 20;
            lock (_lock)
            {
                PurgeExpiredLocked(now);
                IEnumerable<ExportEntry> q = _entries.Values;
                if (!string.IsNullOrWhiteSpace(toolFilter))
                    q = q.Where(e => e.Tool.IndexOf(toolFilter!.Trim(),
                                     StringComparison.OrdinalIgnoreCase) >= 0);
                return q.OrderByDescending(e => e.CreatedUtc).ThenByDescending(e => e.Id)
                        .Take(limit).ToList();
            }
        }

        // ── Cleanup ─────────────────────────────────────────────────────────

        /// <summary>Delete one entry; returns true if it existed and was removed.</summary>
        public static bool Delete(string? id)
        {
            lock (_lock)
            {
                if (!_entries.Remove(id ?? "")) return false;
                TombstoneLocked(id ?? "");
                return true;
            }
        }

        /// <summary>Delete entries older than olderThanHours; 0 or negative clears all. Returns count deleted.</summary>
        public static int Clear(int olderThanHours)
        {
            var now = NowUtc();
            lock (_lock)
            {
                var doomed = olderThanHours <= 0
                    ? _entries.Keys.ToList()
                    : _entries.Where(kv => (now - kv.Value.CreatedUtc).TotalHours >= olderThanHours)
                              .Select(kv => kv.Key).ToList();
                foreach (var k in doomed) { _entries.Remove(k); TombstoneLocked(k); }
                return doomed.Count;
            }
        }

        /// <summary>Current handle count and total character count, for admin status reporting.</summary>
        public static (int count, long chars) Stats()
        {
            lock (_lock)
            {
                PurgeExpiredLocked(NowUtc());
                return (_entries.Count, _entries.Values.Sum(e => (long)e.Length));
            }
        }

        /// <summary>Unit tests only: clear all entries and reset counters.</summary>
        internal static void ResetForTests()
        {
            lock (_lock) { _entries.Clear(); _tombstones.Clear(); _tombstoneOrder.Clear(); _counter = 0; }
        }

        // ── Internals ───────────────────────────────────────────────────────

        private static void PurgeExpiredLocked(DateTime now)
        {
            var doomed = _entries.Where(kv => (now - kv.Value.CreatedUtc).TotalHours >= DefaultTtlHours)
                                 .Select(kv => kv.Key).ToList();
            foreach (var k in doomed) _entries.Remove(k);   // No tombstone for expiry: LooksLikeIssuedId infers expired from timestamp
        }

        /// <summary>Record a tombstone so subsequent Slice calls can report "evicted" instead of "unknown".
        /// FIFO within cap — this is only for better diagnostics and does not need to grow unbounded.</summary>
        private static void TombstoneLocked(string id)
        {
            if (string.IsNullOrEmpty(id) || !_tombstones.Add(id)) return;
            _tombstoneOrder.Enqueue(id);
            while (_tombstoneOrder.Count > MaxTombstones)
                _tombstones.Remove(_tombstoneOrder.Dequeue());
        }

        private static void EvictLocked(string keepId)
        {
            while (_entries.Count > MaxEntries
                   || (_entries.Count > 1 && _entries.Values.Sum(e => (long)e.Length) > MaxTotalChars))
            {
                // Order by **last touch time**, not creation time: the entry being paged is naturally oldest,
                // so evicting by CreatedUtc would delete the active handle mid-read.
                var oldest = _entries.Values.Where(e => e.Id != keepId)
                                     .OrderBy(e => e.LastTouchUtc).ThenBy(e => e.Id)
                                     .FirstOrDefault();
                if (oldest == null) break;
                _entries.Remove(oldest.Id);
                TombstoneLocked(oldest.Id);
            }
        }

        /// <summary>Whether this id matches the format issued by this engine and its timestamp is past expiry.
        /// Used to distinguish "expired" from "mistyped".</summary>
        private static bool LooksLikeIssuedId(string? id, DateTime now)
        {
            if (string.IsNullOrEmpty(id) || !id!.StartsWith("ex_", StringComparison.Ordinal)) return false;
            var parts = id.Split('_');
            if (parts.Length != 3) return false;
            if (!DateTime.TryParseExact(parts[1], "yyyyMMddHHmmss", CultureInfo.InvariantCulture,
                                        DateTimeStyles.None, out var created)) return false;
            return (now - created).TotalHours >= DefaultTtlHours;
        }
    }
}
