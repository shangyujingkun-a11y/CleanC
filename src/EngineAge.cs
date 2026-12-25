// CleanC EngineAge.cs -- file-age filter (only files older than N days), rule detail preview, age-aware measure/clean.
using System;
using System.Collections.Generic;
using System.IO;

namespace CleanC
{
    /// <summary>One file that a rule would remove (detail preview row).</summary>
    public class PreviewEntry
    {
        public string Path = "";
        public long Bytes = 0;
        public DateTime Modified;
    }

    public static partial class Engine
    {
        // ------------------------------------------------------------ capability checks

        /// <summary>Age filter only makes sense for per-file rule types (files / delete / clear).</summary>
        public static bool RuleTypeSupportsAge(string type)
        {
            string t = type ?? "";
            return t.Length == 0 || t == "clear" || t == "files" || t == "delete";
        }

        public static bool RuleSupportsAge(Rule rule)
        {
            return rule != null && RuleTypeSupportsAge(rule.Type);
        }

        public static bool RuleSupportsPreview(Rule rule)
        {
            return RuleSupportsAge(rule);
        }

        // ------------------------------------------------------------ eligible file walking

        private static bool IsOldEnough(DateTime write, DateTime cutoff)
        {
            return write <= cutoff;
        }

        private static bool IsReparsePoint(string path)
        {
            try { return (File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0; }
            catch { return true; }
        }

        /// <summary>Files under a directory (or a single file) whose LastWriteTime is at or before cutoff. Reparse folders are never followed.</summary>
        public static List<FileInfo> TreeFilesOlderThan(string root, DateTime cutoff)
        {
            var res = new List<FileInfo>();
            try
            {
                if (File.Exists(root))
                {
                    FileInfo one = new FileInfo(root);
                    if (IsOldEnough(one.LastWriteTime, cutoff)) res.Add(one);
                    return res;
                }
            }
            catch { return res; }
            if (!Directory.Exists(root)) return res;
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string d = stack.Pop();
                string[] files = null;
                try { files = Directory.GetFiles(LongPath(d)); } catch { }
                if (files != null)
                {
                    foreach (string f in files)
                    {
                        try
                        {
                            FileInfo fi = new FileInfo(f);
                            if (IsOldEnough(fi.LastWriteTime, cutoff)) res.Add(fi);
                        }
                        catch { }
                    }
                }
                string[] dirs = null;
                try { dirs = Directory.GetDirectories(LongPath(d)); } catch { }
                if (dirs != null)
                {
                    foreach (string sd in dirs)
                    {
                        if (IsReparsePoint(sd)) continue;
                        stack.Push(sd);
                    }
                }
            }
            return res;
        }

        /// <summary>Eligible files for one resolved target: old files with the rule filter ("files"), or every old file in the tree (clear / delete).</summary>
        private static List<FileInfo> AgeEligibleFiles(Rule rule, string target, DateTime cutoff)
        {
            string type = rule.Type ?? "";
            if (type == "files")
            {
                var res = new List<FileInfo>();
                string flt = rule.Filter ?? "";
                if (string.IsNullOrEmpty(flt) || flt == "*" || flt == "*.*") return res;
                foreach (FileInfo f in GetFilesFast(target, flt, rule.Recurse))
                {
                    try { if (IsOldEnough(f.LastWriteTime, cutoff)) res.Add(f); }
                    catch { }
                }
                return res;
            }
            return TreeFilesOlderThan(target, cutoff);
        }

        // ------------------------------------------------------------ empty directory cleanup

        /// <summary>Remove empty subdirectories bottom-up; the root itself is only removed when removeRootIfEmpty is true.</summary>
        private static void PruneEmptyDirs(string root, bool removeRootIfEmpty)
        {
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return;
            string fullRoot = root;
            try { fullRoot = Path.GetFullPath(root).TrimEnd('\\'); } catch { }
            var dirs = new List<string>();
            var stack = new Stack<string>();
            stack.Push(fullRoot);
            while (stack.Count > 0)
            {
                string d = stack.Pop();
                dirs.Add(d);
                string[] subs = null;
                try { subs = Directory.GetDirectories(LongPath(d)); } catch { }
                if (subs == null) continue;
                foreach (string sd in subs)
                {
                    if (IsReparsePoint(sd)) continue;
                    stack.Push(sd);
                }
            }
            for (int i = dirs.Count - 1; i >= 0; i--)
            {
                string d = dirs[i];
                bool isRoot = (i == 0);
                if (isRoot && !removeRootIfEmpty) continue;
                try
                {
                    if (Directory.GetFileSystemEntries(LongPath(d)).Length == 0)
                    {
                        try { File.SetAttributes(LongPath(d), FileAttributes.Directory); } catch { }
                        Directory.Delete(LongPath(d), false);
                    }
                }
                catch { }
            }
        }

        // ------------------------------------------------------------ age-aware measure

        public static MeasureResult MeasureRule(Rule rule, int minAgeDays)
        {
            if (minAgeDays <= 0 || !RuleSupportsAge(rule)) return MeasureRule(rule);
            var res = new MeasureResult();
            DateTime cutoff = DateTime.Now.AddDays(-minAgeDays);
            double total = 0;
            foreach (string t in GetRuleTargets(rule))
            {
                foreach (FileInfo f in AgeEligibleFiles(rule, t, cutoff))
                {
                    try { total += f.Length; } catch { }
                }
            }
            res.MB = Math.Round(total / 1048576.0, 1);
            res.Known = true;
            return res;
        }

        // ------------------------------------------------------------ age-aware clean

        public static RuleResult InvokeCleanRule(Rule rule, bool apply, Action<string, double> onProgress, int minAgeDays)
        {
            if (minAgeDays <= 0 || !RuleSupportsAge(rule)) return InvokeCleanRule(rule, apply, onProgress);
            string label = rule.Desc;
            if (string.IsNullOrEmpty(label)) label = rule.Id;
            var outRes = new RuleResult();
            outRes.Label = label;
            string type = rule.Type ?? "";
            DateTime cutoff = DateTime.Now.AddDays(-minAgeDays);
            bool fileOp = (type == "files");
            List<string> tgs = ResolveTargets(rule);
            if (tgs.Count == 0) { outRes.Skipped = 1; outRes.Note = "no path"; return outRes; }
            double wasMB = 0;
            double freedTotal = 0;
            int lockedTotal = 0;
            foreach (string t in tgs)
            {
                string reason = TestTargetSafe(t, rule.AllowOtherDrives, rule.AllowJunction, fileOp);
                if (reason != null)
                {
                    if (reason != "missing") outRes.Note = reason;
                    outRes.Skipped++;
                    continue;
                }
                List<FileInfo> eligible = AgeEligibleFiles(rule, t, cutoff);
                double before1 = 0;
                foreach (FileInfo f in eligible) { try { before1 += f.Length; } catch { } }
                if (before1 <= 0) continue;
                wasMB += before1 / 1048576.0;
                if (!apply) continue;
                double freed = 0;
                int locked = 0;
                foreach (FileInfo f in eligible)
                {
                    long len = 0;
                    try { len = f.Length; } catch { }
                    DeleteFileForce(f.FullName);
                    if (File.Exists(f.FullName)) locked++;
                    else freed += len;
                }
                if (type != "files")
                {
                    // clear keeps the target folder itself; delete may drop it when everything inside was old
                    PruneEmptyDirs(t, type == "delete");
                }
                freedTotal += freed;
                lockedTotal += locked;
            }
            if (apply) outRes.FreedMB = Math.Round(freedTotal / 1048576.0, 1);
            else outRes.FreedMB = Math.Round(wasMB, 1);
            outRes.Locked = lockedTotal;
            if (onProgress != null) onProgress(label, outRes.FreedMB);
            return outRes;
        }

        // ------------------------------------------------------------ detail preview

        private static void PushTopPreview(List<PreviewEntry> top, PreviewEntry e, int limit)
        {
            int n = top.Count;
            if (n >= limit && limit > 0 && e.Bytes <= top[0].Bytes) return;
            // binary search insert position by Bytes (list stays ascending; smallest at index 0)
            int lo = 0, hi = n;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                if (top[mid].Bytes <= e.Bytes) lo = mid + 1;
                else hi = mid;
            }
            top.Insert(lo, e);
            if (top.Count > limit && limit > 0) top.RemoveAt(0);
        }

        /// <summary>
        /// Files that InvokeCleanRule would remove right now (same target safety checks).
        /// Returns the largest 'limit' entries sorted by size descending; totalCount/totalBytes cover everything eligible.
        /// Returns an empty list for rule types without per-file preview.
        /// </summary>
        public static List<PreviewEntry> PreviewRule(Rule rule, int minAgeDays, int limit, out int totalCount, out double totalBytes)
        {
            totalCount = 0;
            totalBytes = 0;
            var top = new List<PreviewEntry>();
            if (rule == null || !RuleSupportsPreview(rule)) return top;
            if (limit < 1) limit = 500;
            DateTime cutoff = minAgeDays > 0 ? DateTime.Now.AddDays(-minAgeDays) : DateTime.MaxValue;
            string type = rule.Type ?? "";
            bool fileOp = (type == "files");
            foreach (string t in ResolveTargets(rule))
            {
                string reason = TestTargetSafe(t, rule.AllowOtherDrives, rule.AllowJunction, fileOp);
                if (reason != null) continue;
                List<FileInfo> fs;
                if (minAgeDays > 0)
                {
                    fs = AgeEligibleFiles(rule, t, cutoff);
                }
                else if (type == "files")
                {
                    fs = new List<FileInfo>();
                    string flt = rule.Filter ?? "";
                    if (string.IsNullOrEmpty(flt) || flt == "*" || flt == "*.*") continue;
                    foreach (FileInfo f in GetFilesFast(t, flt, rule.Recurse)) fs.Add(f);
                }
                else
                {
                    fs = TreeFilesOlderThan(t, cutoff);
                }
                foreach (FileInfo f in fs)
                {
                    var e = new PreviewEntry();
                    try
                    {
                        e.Path = f.FullName;
                        e.Bytes = f.Length;
                        e.Modified = f.LastWriteTime;
                    }
                    catch { continue; }
                    totalCount++;
                    totalBytes += e.Bytes;
                    PushTopPreview(top, e, limit);
                }
            }
            // descending by size for display
            var res = new List<PreviewEntry>();
            for (int i = top.Count - 1; i >= 0; i--) res.Add(top[i]);
            return res;
        }
    }
}
