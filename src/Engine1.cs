// CleanC Engine1.cs -- safety checks, path resolution, measuring, cleaning and relocation.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Management;
using System.Text;
using System.Text.RegularExpressions;

namespace CleanC
{
    public static partial class Engine
    {
        public const string AllowedDrive = "C:";

        private static readonly string[] Protected = new string[] {
            "c:\\windows", "c:\\program files", "c:\\program files (x86)", "c:\\programdata", "c:\\users",
            "c:\\windows\\system32", "c:\\windows\\syswow64", "c:\\windows\\winsxs", "c:\\windows\\installer",
            "c:\\windows\\fonts", "c:\\windows\\servicing", "c:\\windows\\assembly", "c:\\windows\\systemapps",
            "c:\\recovery", "c:\\$recycle.bin",
            "c:\\windows.old",
            "c:\\programdata\\riot games\\metadata",
            "c:\\programdata\\riot games\\riotclientinstalls.json"
        };

        // Whole trees that must never be touched, even their descendants.
        private static readonly string[] ProtectedTrees = new string[] {
            "c:\\windows\\installer", "c:\\windows\\winsxs", "c:\\windows\\system32",
            "c:\\windows\\syswow64", "c:\\windows\\systemapps", "c:\\windows\\servicing",
            "c:\\windows\\assembly", "c:\\windows\\fonts", "c:\\program files\\windowsapps",
            "c:\\$recycle.bin", "c:\\windows.old", "c:\\programdata\\riot games\\metadata"
        };

        // Top-level directories that are safe to clean (clear keeps the folder itself).
        private static readonly Regex SafeTopLevelDir = new Regex(@"^(temp|nvidia|amd|intel|diskgenius_winpe)$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

        private static string[] protectedUser = null;

        private static string[] ProtectedUser()
        {
            if (protectedUser != null) return protectedUser;
            string up = Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
            string lad = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            string ad = Environment.GetEnvironmentVariable("APPDATA") ?? "";
            var raw = new List<string>();
            raw.Add(up);
            raw.Add(Path.Combine(up, "Desktop")); raw.Add(Path.Combine(up, "Documents")); raw.Add(Path.Combine(up, "Pictures"));
            raw.Add(Path.Combine(up, "Videos")); raw.Add(Path.Combine(up, "Music")); raw.Add(Path.Combine(up, "Downloads"));
            raw.Add(Path.Combine(up, "OneDrive")); raw.Add(Path.Combine(up, "Favorites")); raw.Add(Path.Combine(up, "Contacts"));
            raw.Add(Path.Combine(up, "Saved Games")); raw.Add(Path.Combine(up, "Searches"));
            raw.Add(Path.Combine(up, "AppData")); raw.Add(lad); raw.Add(ad);
            raw.Add(Path.Combine(up, "AppData", "LocalLow"));
            raw.Add(Path.Combine(lad, "DLSS Swapper"));
            var res = new List<string>();
            foreach (string s in raw) { if (!string.IsNullOrEmpty(s)) res.Add(s.ToLowerInvariant()); }
            protectedUser = res.ToArray();
            return protectedUser;
        }

        public static bool PathExists(string path)
        {
            if (string.IsNullOrEmpty(path)) return false;
            try { return File.Exists(path) || Directory.Exists(path); }
            catch { return false; }
        }

        // ------------------------------------------------------------ process helpers

        public static string RunCapture(string file, string args, int timeoutMs, out int exitCode)
        {
            exitCode = -1;
            var sb = new StringBuilder();
            try
            {
                var psi = new ProcessStartInfo(file, args);
                psi.UseShellExecute = false;
                psi.CreateNoWindow = true;
                psi.RedirectStandardOutput = true;
                psi.RedirectStandardError = true;
                psi.RedirectStandardInput = true;
                psi.StandardOutputEncoding = Encoding.Default;
                psi.WorkingDirectory = Environment.CurrentDirectory;
                using (Process p = Process.Start(psi))
                {
                    p.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) { if (e.Data != null) { lock (sb) sb.AppendLine(e.Data); } };
                    p.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) { };
                    p.BeginOutputReadLine();
                    p.BeginErrorReadLine();
                    try { p.StandardInput.Close(); } catch { }
                    if (!p.WaitForExit(timeoutMs)) { try { p.Kill(); } catch { } }
                    exitCode = p.HasExited ? p.ExitCode : -1;
                    try { p.WaitForExit(2000); } catch { } // flush async output
                }
            }
            catch { }
            return sb.ToString();
        }

        public static void RunQuiet(string file, string args, int timeoutMs)
        {
            int rc;
            RunCapture(file, args, timeoutMs, out rc);
        }

        // ------------------------------------------------------------ sizes

        /// <summary>Bytes of a file or directory tree (junctions skipped, access errors swallowed). -1 when missing.</summary>
        private static string LongPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return p;
            if (p.StartsWith("\\\\?\\", StringComparison.Ordinal)) return p;
            try
            {
                string full = Path.GetFullPath(p);
                if (full.Length < 248) return full;
                if (full.StartsWith("\\\\", StringComparison.Ordinal)) return "\\\\?\\UNC\\" + full.Substring(2);
                return "\\\\?\\" + full;
            }
            catch { return p; }
        }

        public static double GetBytes(string path)
        {
            if (!PathExists(path)) return -1;
            try
            {
                if (File.Exists(path)) return new FileInfo(path).Length;
            }
            catch { return 0; }
            double sum = 0;
            var stack = new Stack<string>();
            stack.Push(path);
            while (stack.Count > 0)
            {
                string d = stack.Pop();
                string[] files;
                try { files = Directory.GetFiles(LongPath(d)); } catch { files = null; }
                if (files != null)
                {
                    foreach (string f in files)
                    {
                        try { sum += new FileInfo(f).Length; } catch { }
                    }
                }
                string[] dirs;
                try { dirs = Directory.GetDirectories(LongPath(d)); } catch { dirs = null; }
                if (dirs != null)
                {
                    foreach (string sd in dirs)
                    {
                        try
                        {
                            FileAttributes at = File.GetAttributes(sd);
                            if ((at & FileAttributes.ReparsePoint) != 0) continue;
                            stack.Push(sd);
                        }
                        catch { }
                    }
                }
            }
            return sum;
        }

        public static double GetFreeBytes(string drive)
        {
            try { return (double)new DriveInfo(drive).AvailableFreeSpace; }
            catch { return 0; }
        }

        /// <summary>Enumerate files matching the filter; reparse folders are never followed.</summary>
        public static List<FileInfo> GetFilesFast(string root, string filter, bool recurse)
        {
            var result = new List<FileInfo>();
            if (string.IsNullOrEmpty(filter)) return result;
            var stack = new Stack<string>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                string d = stack.Pop();
                try
                {
                    foreach (string f in Directory.EnumerateFiles(LongPath(d), filter))
                    {
                        try { result.Add(new FileInfo(f)); } catch { }
                    }
                }
                catch { }
                if (recurse)
                {
                    try
                    {
                        foreach (string sd in Directory.EnumerateDirectories(LongPath(d)))
                        {
                            try
                            {
                                FileAttributes at = File.GetAttributes(sd);
                                if ((at & FileAttributes.ReparsePoint) != 0) continue;
                                stack.Push(sd);
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
            }
            return result;
        }

        public static int CountFilesRecursive(string root)
        {
            return GetFilesFast(root, "*", true).Count;
        }

        // ------------------------------------------------------------ safety

        /// <summary>null = safe; otherwise a short reason.</summary>
        public static string TestTargetSafe(string path, bool allowOtherDrive, bool allowJunction, bool fileOp)
        {
            if (!PathExists(path)) return "missing";
            string full;
            try { full = Path.GetFullPath(path); } catch { return "bad path"; }
            bool isDir = Directory.Exists(full);
            if (full.Length > 3 && isDir) full = full.TrimEnd('\\');
            if (Regex.IsMatch(full, "^[A-Za-z]:\\\\?$")) return "drive root";
            if (!allowOtherDrive)
            {
                if (full.Length < 2 || full.Substring(0, 2).ToUpperInvariant() != AllowedDrive) return "other drive";
            }
            string low = full.TrimEnd('\\').ToLowerInvariant();
            foreach (string p in Protected) { if (p == low) return "protected system path"; }
            if (!fileOp)
            {
                foreach (string p in ProtectedUser()) { if (p == low) return "protected user path"; }
            }
            foreach (string p in ProtectedTrees)
            {
                if (low == p || low.StartsWith(p + "\\", StringComparison.Ordinal)) return "protected system path";
            }
            var parts = new List<string>();
            foreach (string seg in full.Split('\\')) { if (seg.Length > 0) parts.Add(seg); }
            if (parts.Count < 3)
            {
                bool allowedTop = parts.Count == 2 && SafeTopLevelDir.IsMatch(parts[1]);
                if (!allowedTop) return "too shallow";
            }
            foreach (string p in Protected) { if (p.StartsWith(low + "\\")) return "ancestor of protected path"; }
            foreach (string p in ProtectedUser()) { if (p.StartsWith(low + "\\")) return "ancestor of protected path"; }
            if (!allowJunction)
            {
                if (Native.IsReparse(full)) return "junction -> " + Native.GetLinkTarget(full);
            }
            return null;
        }

        public static string GetRealPath(string path)
        {
            string p = path;
            for (int i = 0; i < 10; i++)
            {
                if (!PathExists(p)) return p;
                if (!Native.IsReparse(p)) return p;
                string t = Native.GetLinkTarget(p);
                if (string.IsNullOrEmpty(t)) return p;
                if (!Path.IsPathRooted(t))
                {
                    string parent = Path.GetDirectoryName(p.TrimEnd('\\'));
                    try { t = Path.Combine(parent ?? "", t); } catch { return p; }
                }
                try { p = Path.GetFullPath(t); } catch { return p; }
            }
            return p;
        }

        // ------------------------------------------------------------ rule paths

        public static List<string> RulePathList(Rule rule)
        {
            var res = new List<string>();
            if (!string.IsNullOrEmpty(rule.Path)) res.Add(rule.Path);
            if (rule.Paths != null)
            {
                foreach (string p in rule.Paths) { if (!string.IsNullOrEmpty(p)) res.Add(p); }
            }
            return res;
        }

        /// <summary>Expand cmd-style wildcards in directory path segments (mirrors Get-ChildItem -Path -Directory).</summary>
        public static List<string> ExpandDirWildcard(string pattern)
        {
            var cur = new List<string>();
            string root;
            string rest;
            try
            {
                root = Path.GetPathRoot(pattern) ?? "";
                rest = pattern.Substring(root.Length);
            }
            catch { return cur; }
            if (root.Length == 0) return cur;
            cur.Add(root);
            string[] segs = rest.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
            foreach (string seg in segs)
            {
                var next = new List<string>();
                bool wild = seg.IndexOf('*') >= 0 || seg.IndexOf('?') >= 0;
                foreach (string b in cur)
                {
                    if (!Directory.Exists(b)) continue;
                    if (wild)
                    {
                        try
                        {
                            foreach (string m in Directory.GetDirectories(b, seg))
                            {
                                try
                                {
                                    FileAttributes at = File.GetAttributes(m);
                                    // Get-ChildItem -Force still returns junctions; keep them
                                    next.Add(m);
                                }
                                catch { }
                            }
                        }
                        catch { }
                    }
                    else
                    {
                        string c = Path.Combine(b, seg);
                        if (Directory.Exists(c)) next.Add(c);
                    }
                }
                cur = next;
                if (cur.Count == 0) break;
            }
            cur.Sort(StringComparer.OrdinalIgnoreCase);
            return cur;
        }

        public static List<string> ResolveTargets(Rule rule)
        {
            var res = new List<string>();
            foreach (string raw in RulePathList(rule))
            {
                string path = Environment.ExpandEnvironmentVariables(raw);
                if (string.IsNullOrEmpty(path)) continue;
                if (path.IndexOf('*') >= 0 || path.IndexOf('?') >= 0)
                {
                    foreach (string d in ExpandDirWildcard(path)) res.Add(d);
                    continue;
                }
                if (rule.AllowJunction) res.Add(GetRealPath(path));
                else res.Add(path);
            }
            return res;
        }

        public static List<string> GetRuleTargets(Rule rule)
        {
            bool allowOther = rule.AllowOtherDrives;
            bool allowJunction = rule.AllowJunction;
            bool fileOp = rule.Type == "files" || rule.Type == "updater-scan";
            var ok = new List<string>();
            foreach (string t in ResolveTargets(rule))
            {
                string reason = TestTargetSafe(t, allowOther, allowJunction, fileOp);
                if (reason == null) ok.Add(t);
            }
            return ok;
        }

        public static List<TargetInfo> GetRuleTargetInfo(Rule rule)
        {
            var res = new List<TargetInfo>();
            string type = rule.Type ?? "";
            if (type == "raw-dir")
            {
                foreach (string t in GetRawDirTargets(rule)) res.Add(new TargetInfo { Path = t, Ok = true, Reason = "" });
                return res;
            }
            if (type == "recyclebin")
            {
                string p = GetRecyclePath(rule);
                res.Add(new TargetInfo { Path = p, Ok = PathExists(p), Reason = "" });
                return res;
            }
            if (type == "eventlogs" || type == "restorepoints" || type == "flushdns" || type == "reg-mru" || type == "driverstore" || type == "dism")
            {
                res.Add(new TargetInfo { Path = "[" + type + "]", Ok = true, Reason = "" });
                return res;
            }
            bool allowOther = rule.AllowOtherDrives;
            bool allowJunction = rule.AllowJunction;
            bool fileOp = rule.Type == "files" || rule.Type == "updater-scan";
            foreach (string t in ResolveTargets(rule))
            {
                string reason = TestTargetSafe(t, allowOther, allowJunction, fileOp);
                if (reason == "missing") continue;
                res.Add(new TargetInfo { Path = t, Ok = reason == null, Reason = reason ?? "" });
            }
            return res;
        }

        public static bool TestRawDirAllowed(string path)
        {
            string leaf = Path.GetFileName(path.TrimEnd('\\'));
            return Regex.IsMatch(leaf, @"^(windows\.old(\.\d+)?|\$windows\.~bt|\$windows\.~ws|\$sysreset)$", RegexOptions.IgnoreCase);
        }

        public static List<string> GetRawDirTargets(Rule rule)
        {
            var res = new List<string>();
            foreach (string raw in RulePathList(rule))
            {
                string p = Environment.ExpandEnvironmentVariables(raw);
                if (string.IsNullOrEmpty(p)) continue;
                if (p.IndexOf('*') >= 0 || p.IndexOf('?') >= 0)
                {
                    foreach (string d in ExpandDirWildcard(p)) { if (TestRawDirAllowed(d)) res.Add(d); }
                }
                else if (PathExists(p) && TestRawDirAllowed(p)) res.Add(p);
            }
            return res;
        }

        public static string GetRecyclePath(Rule rule)
        {
            string p = "";
            if (rule != null && !string.IsNullOrEmpty(rule.Path)) p = Environment.ExpandEnvironmentVariables(rule.Path);
            if (string.IsNullOrEmpty(p)) p = "C:\\$Recycle.Bin";
            return p;
        }

        public static double GetEventLogMB()
        {
            string dir = Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? "C:\\Windows", "System32\\winevt\\Logs");
            double b = 0;
            try
            {
                foreach (string f in Directory.GetFiles(dir, "*.evtx")) { try { b += new FileInfo(f).Length; } catch { } }
            }
            catch { }
            return Math.Round(b / 1048576.0, 1);
        }

        public static double GetShadowBytes()
        {
            double sum = 0;
            try
            {
                using (var s = new ManagementObjectSearcher("SELECT UsedSpace FROM Win32_ShadowStorage"))
                {
                    foreach (ManagementObject o in s.Get()) { try { sum += Convert.ToDouble(o["UsedSpace"]); } catch { } }
                }
            }
            catch { }
            return Math.Round(sum / 1048576.0, 1);
        }

        public static DriverStoreInfo GetDriverStoreInfo()
        {
            var res = new DriverStoreInfo();
            try
            {
                int rc;
                string outText = RunCapture("pnputil.exe", "/enum-drivers", 30000, out rc);
                if (string.IsNullOrEmpty(outText)) return res;
                var lines = outText.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries);
                var usedInf = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                try
                {
                    using (var s = new ManagementObjectSearcher("SELECT InfName FROM Win32_PnPSignedDriver"))
                    {
                        foreach (ManagementObject o in s.Get())
                        {
                            try
                            {
                                object v = o["InfName"];
                                if (v != null && !string.IsNullOrEmpty(v.ToString())) usedInf.Add(v.ToString().ToLowerInvariant());
                            }
                            catch { }
                        }
                    }
                }
                catch { }
                var blocks = new List<UnusedDriver>();
                UnusedDriver cur = null;
                foreach (string ln in lines)
                {
                    string t = ln.Trim();
                    Match m = Regex.Match(t, @"\b(oem\d+\.inf)\b", RegexOptions.IgnoreCase);
                    if (m.Success)
                    {
                        cur = new UnusedDriver { Pub = m.Groups[1].Value.ToLowerInvariant(), Orig = "" };
                        blocks.Add(cur);
                        continue;
                    }
                    if (cur != null && cur.Orig.Length == 0)
                    {
                        Match m2 = Regex.Match(t, @"\b([A-Za-z0-9_.\-]+\.inf)\b", RegexOptions.IgnoreCase);
                        if (m2.Success)
                        {
                            string nm = m2.Groups[1].Value.ToLowerInvariant();
                            if (!Regex.IsMatch(nm, @"^oem\d+\.inf$")) cur.Orig = nm;
                        }
                    }
                }
                if (blocks.Count == 0) return res;
                res.Known = true;
                double tot = 0;
                string repo = Path.Combine(Environment.GetEnvironmentVariable("WINDIR") ?? "C:\\Windows", "System32\\DriverStore\\FileRepository");
                foreach (UnusedDriver b in blocks)
                {
                    if (usedInf.Contains(b.Pub)) continue;
                    double mb = 0;
                    if (!string.IsNullOrEmpty(b.Orig))
                    {
                        string baseName = Regex.Replace(b.Orig, @"\.inf$", "");
                        try
                        {
                            if (Directory.Exists(repo))
                            {
                                foreach (string d in Directory.GetDirectories(repo, baseName + ".inf*"))
                                {
                                    try { if (Native.IsReparse(d)) continue; } catch { continue; }
                                    double bytes = GetBytes(d);
                                    if (bytes > 0) mb += bytes / 1048576.0;
                                }
                            }
                        }
                        catch { }
                    }
                    b.MB = Math.Round(mb, 1);
                    res.Unused.Add(b);
                    tot += mb;
                }
                res.MB = Math.Round(tot, 1);
            }
            catch { }
            return res;
        }

        public static void ClearMru()
        {
            string[] keys = new string[] {
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\RunMRU",
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\TypedPaths",
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\WordWheelQuery",
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\RecentDocs",
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\LastVisitedPidlMRU",
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\OpenSavePidlMRU",
                @"Software\Microsoft\Windows\CurrentVersion\Explorer\ComDlg32\CIDSizeMRU"
            };
            foreach (string sub in keys)
            {
                try
                {
                    using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(sub, true))
                    {
                        if (k == null) continue;
                        foreach (string vn in k.GetValueNames())
                        {
                            if (!string.IsNullOrEmpty(vn)) { try { k.DeleteValue(vn, false); } catch { } }
                        }
                        foreach (string sk in k.GetSubKeyNames())
                        {
                            try { k.DeleteSubKeyTree(sk, false); } catch { }
                        }
                    }
                }
                catch { }
            }
        }

        // ------------------------------------------------------------ delete helpers

        public static void DeleteFileForce(string path)
        {
            try { File.Delete(path); }
            catch
            {
                try { File.SetAttributes(path, FileAttributes.Normal); File.Delete(path); } catch { }
            }
        }

        /// <summary>Robust recursive delete: clears attributes, optional takeown/icacls fallback.</summary>
        public static void RemoveTree(string path, bool escalate)
        {
            if (!PathExists(path)) return;
            try
            {
                if (File.Exists(path)) { DeleteFileForce(path); return; }
                ClearAttributesRecursive(path);
                Directory.Delete(path, true);
            }
            catch { }
            if (PathExists(path) && escalate)
            {
                try
                {
                    RunQuiet("takeown.exe", "/F \"" + path + "\" /R /D Y", 120000);
                    RunQuiet("icacls.exe", "\"" + path + "\" /grant *S-1-5-32-544:(OI)(CI)F /T /C /Q", 120000);
                }
                catch { }
                try
                {
                    ClearAttributesRecursive(path);
                    Directory.Delete(path, true);
                }
                catch { }
            }
        }

        private static void ClearAttributesRecursive(string root)
        {
            try
            {
                var stack = new Stack<string>();
                stack.Push(root);
                while (stack.Count > 0)
                {
                    string d = stack.Pop();
                    string[] dirs = null;
                    string[] files = null;
                    try { dirs = Directory.GetDirectories(d); } catch { }
                    try { files = Directory.GetFiles(d); } catch { }
                    if (dirs != null)
                    {
                        foreach (string sd in dirs)
                        {
                            try
                            {
                                FileAttributes at = File.GetAttributes(sd);
                                if ((at & FileAttributes.ReparsePoint) != 0) continue;
                                if ((at & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
                                    File.SetAttributes(sd, FileAttributes.Directory);
                                stack.Push(sd);
                            }
                            catch { }
                        }
                    }
                    if (files != null)
                    {
                        foreach (string f in files)
                        {
                            try
                            {
                                FileAttributes at = File.GetAttributes(f);
                                if ((at & FileAttributes.ReparsePoint) != 0) { try { File.Delete(f); } catch { } continue; }
                                if ((at & (FileAttributes.ReadOnly | FileAttributes.Hidden | FileAttributes.System)) != 0)
                                    File.SetAttributes(f, FileAttributes.Normal);
                            }
                            catch { }
                        }
                    }
                }
                try { File.SetAttributes(root, FileAttributes.Directory); } catch { }
            }
            catch { }
        }

        // ------------------------------------------------------------ measure

        public static MeasureResult MeasureRule(Rule rule)
        {
            var res = new MeasureResult();
            string type = rule.Type ?? "";
            if (type == "dism") return res;
            if (type == "recyclebin")
            {
                string p = GetRecyclePath(rule);
                double b = GetBytes(p);
                if (b < 0) b = 0;
                res.MB = Math.Round(b / 1048576.0, 1); res.Known = true;
                return res;
            }
            if (type == "raw-dir")
            {
                double tot = 0;
                foreach (string t in GetRawDirTargets(rule)) { double b = GetBytes(t); if (b > 0) tot += b; }
                res.MB = Math.Round(tot / 1048576.0, 1); res.Known = true;
                return res;
            }
            if (type == "eventlogs") { res.MB = GetEventLogMB(); res.Known = true; return res; }
            if (type == "restorepoints") { res.MB = GetShadowBytes(); res.Known = true; return res; }
            if (type == "driverstore")
            {
                DriverStoreInfo info = GetDriverStoreInfo();
                res.MB = Math.Round(info.MB, 1); res.Known = info.Known;
                return res;
            }
            if (type == "flushdns" || type == "reg-mru") return res;
            if (type == "updater-scan")
            {
                double tot = 0;
                string pat = "-updater$";
                if (!string.IsNullOrEmpty(rule.Pattern)) pat = rule.Pattern;
                Regex rx = new Regex(pat, RegexOptions.IgnoreCase);
                foreach (string d in GetRuleTargets(rule))
                {
                    foreach (string u in GetChildDirs(d))
                    {
                        if (!rx.IsMatch(Path.GetFileName(u))) continue;
                        double b = GetBytes(u);
                        if (b > 0) tot += b;
                    }
                }
                res.MB = Math.Round(tot / 1048576.0, 1); res.Known = true;
                return res;
            }
            double total = 0;
            foreach (string t in GetRuleTargets(rule))
            {
                if (type == "files")
                {
                    string flt = rule.Filter ?? "";
                    if (string.IsNullOrEmpty(flt) || flt == "*" || flt == "*.*") continue;
                    List<FileInfo> fs = GetFilesFast(t, flt, rule.Recurse);
                    foreach (FileInfo f in fs) total += f.Length;
                }
                else if (type == "keepnewest")
                {
                    int keep = rule.HasKeep ? rule.Keep : 1;
                    foreach (FileSystemInfo k in SortedChildrenDesc(t, keep))
                    {
                        double b = GetBytes(k.FullName);
                        if (b > 0) total += b;
                    }
                }
                else
                {
                    double b = GetBytes(t);
                    if (b > 0) total += b;
                }
            }
            res.MB = Math.Round(total / 1048576.0, 1); res.Known = true;
            return res;
        }

        /// <summary>Child files+dirs sorted by LastWriteTime desc, skipping the first 'keep' entries.</summary>
        public static List<FileSystemInfo> SortedChildrenDesc(string dir, int keep)
        {
            var items = new List<FileSystemInfo>();
            try
            {
                var di = new DirectoryInfo(dir);
                if (!di.Exists) return items;
                items.AddRange(di.GetFileSystemInfos());
            }
            catch { return items; }
            items.Sort(delegate(FileSystemInfo a, FileSystemInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
            if (keep > 0 && items.Count > keep) items.RemoveRange(0, keep);
            else if (keep > 0 && items.Count <= keep) items.Clear();
            return items;
        }

        public static List<string> GetChildDirs(string dir)
        {
            var res = new List<string>();
            try
            {
                if (!Directory.Exists(dir)) return res;
                res.AddRange(Directory.GetDirectories(dir));
            }
            catch { }
            return res;
        }

        // ------------------------------------------------------------ clean actions

        public static CleanResult InvokeCleanAction(string dir, string type, string filter, bool recurse, int keep)
        {
            var result = new CleanResult();
            if (type == "files")
            {
                List<FileInfo> fs = GetFilesFast(dir, filter, recurse);
                double before = 0;
                foreach (FileInfo f in fs) { try { before += f.Length; } catch { } }
                foreach (FileInfo f in fs)
                {
                    DeleteFileForce(f.FullName);
                    if (File.Exists(f.FullName)) result.Locked++;
                }
                result.Freed = before;
                return result;
            }
            if (type == "keepnewest")
            {
                var kids = new List<FileSystemInfo>();
                try
                {
                    var di = new DirectoryInfo(dir);
                    if (di.Exists) kids.AddRange(di.GetFileSystemInfos());
                }
                catch { }
                if (kids.Count <= keep) return result;
                kids.Sort(delegate(FileSystemInfo a, FileSystemInfo b) { return b.LastWriteTime.CompareTo(a.LastWriteTime); });
                double before = 0;
                for (int i = keep; i < kids.Count; i++) { double b = GetBytes(kids[i].FullName); if (b > 0) before += b; }
                for (int i = keep; i < kids.Count; i++) RemoveTree(kids[i].FullName, false);
                result.Freed = before;
                return result;
            }
            if (type == "delete")
            {
                double before = GetBytes(dir);
                if (before <= 0) return result;
                RemoveTree(dir, false);
                if (PathExists(dir))
                {
                    double after = GetBytes(dir);
                    if (after < 0) after = 0;
                    result.Freed = before - after;
                    result.Locked = 1;
                }
                else result.Freed = before;
                return result;
            }
            // default: clear contents
            {
                double before = GetBytes(dir);
                if (before <= 0) return result;
                int locked = 0;
                List<string> entries = new List<string>();
                try
                {
                    if (Directory.Exists(dir))
                    {
                        entries.AddRange(Directory.GetFiles(dir));
                        entries.AddRange(Directory.GetDirectories(dir));
                    }
                }
                catch { }
                foreach (string e in entries)
                {
                    RemoveTree(e, false);
                    if (PathExists(e)) locked++;
                }
                if (locked == 0) result.Freed = before;
                else
                {
                    double after = GetBytes(dir);
                    if (after < 0) after = 0;
                    result.Freed = before - after;
                    result.Locked = locked;
                }
                return result;
            }
        }

        public static RuleResult InvokeCleanRule(Rule rule, bool apply, Action<string, double> onProgress)
        {
            string label = rule.Desc;
            if (string.IsNullOrEmpty(label)) label = rule.Id;
            var outRes = new RuleResult();
            outRes.Label = label;
            string type = rule.Type ?? "";

            if (type == "dism")
            {
                if (onProgress != null) onProgress(label, 0);
                if (apply)
                {
                    string cmd = "dism /Online /Cleanup-Image /StartComponentCleanup";
                    if (rule.ResetBase) cmd += " /ResetBase";
                    RunQuiet("cmd.exe", "/c " + cmd, 1800000);
                }
                return outRes;
            }
            if (type == "recyclebin")
            {
                string rp = GetRecyclePath(rule);
                double b = GetBytes(rp);
                if (b < 0) b = 0;
                if (onProgress != null) onProgress(label, Math.Round(b / 1048576.0, 1));
                if (apply && b > 0)
                {
                    string root = rp.Length >= 2 ? rp.Substring(0, 2) + "\\" : "C:\\";
                    try { Native.SHEmptyRecycleBin(IntPtr.Zero, root, 7); } catch { }
                    outRes.FreedMB = Math.Round(b / 1048576.0, 1);
                }
                return outRes;
            }
            if (type == "raw-dir")
            {
                List<string> targets = GetRawDirTargets(rule);
                double tot = 0;
                foreach (string t in targets) { double b = GetBytes(t); if (b > 0) tot += b; }
                if (apply)
                {
                    double freed = 0;
                    foreach (string t in targets)
                    {
                        double before = GetBytes(t);
                        if (before <= 0) continue;
                        RemoveTree(t, true);
                        if (PathExists(t))
                        {
                            double after = GetBytes(t);
                            if (after < 0) after = 0;
                            freed += before - after;
                            outRes.Locked++;
                        }
                        else freed += before;
                    }
                    outRes.FreedMB = Math.Round(freed / 1048576.0, 1);
                }
                else outRes.FreedMB = Math.Round(tot / 1048576.0, 1);
                if (onProgress != null) onProgress(label, outRes.FreedMB);
                return outRes;
            }
            if (type == "eventlogs")
            {
                double b = GetEventLogMB();
                if (onProgress != null) onProgress(label, b);
                if (apply)
                {
                    try
                    {
                        foreach (EventLog log in EventLog.GetEventLogs())
                        {
                            try
                            {
                                if (log.Entries.Count > 0)
                                {
                                    try { log.Clear(); }
                                    catch { RunQuiet("wevtutil.exe", "cl \"" + log.LogDisplayName + "\"", 60000); }
                                }
                            }
                            catch { }
                        }
                    }
                    catch { }
                }
                outRes.FreedMB = b;
                return outRes;
            }
            if (type == "restorepoints")
            {
                double b = GetShadowBytes();
                if (onProgress != null) onProgress(label, b);
                if (apply && b > 0)
                {
                    RunQuiet("vssadmin.exe", "delete shadows /for=" + AllowedDrive + " /all /quiet", 300000);
                }
                outRes.FreedMB = b;
                return outRes;
            }
            if (type == "flushdns")
            {
                if (apply) RunQuiet("ipconfig.exe", "/flushdns", 30000);
                return outRes;
            }
            if (type == "reg-mru")
            {
                if (apply) ClearMru();
                return outRes;
            }
            if (type == "driverstore")
            {
                DriverStoreInfo info = GetDriverStoreInfo();
                if (onProgress != null) onProgress(label, Math.Round(info.MB, 1));
                if (!apply) { outRes.FreedMB = Math.Round(info.MB, 1); return outRes; }
                foreach (UnusedDriver u in info.Unused)
                {
                    RunQuiet("pnputil.exe", "/delete-driver " + u.Pub + " /force", 120000);
                }
                DriverStoreInfo after = GetDriverStoreInfo();
                outRes.FreedMB = Math.Round(Math.Max(0.0, info.MB - after.MB), 1);
                return outRes;
            }

            bool allowOther = rule.AllowOtherDrives;
            bool allowJunction = rule.AllowJunction;
            bool fileOp = rule.Type == "files" || rule.Type == "updater-scan";
            List<string> tgs = ResolveTargets(rule);
            if (tgs.Count == 0) { outRes.Skipped = 1; outRes.Note = "no path"; return outRes; }

            double wasMB = 0;
            double freedTotal = 0;
            int lockedTotal = 0;
            foreach (string t in tgs)
            {
                string reason = TestTargetSafe(t, allowOther, allowJunction, fileOp);
                if (reason != null)
                {
                    if (reason != "missing") outRes.Note = reason;
                    outRes.Skipped++;
                    continue;
                }
                if (type == "updater-scan")
                {
                    string pat = "-updater$";
                    if (!string.IsNullOrEmpty(rule.Pattern)) pat = rule.Pattern;
                    Regex rx = new Regex(pat, RegexOptions.IgnoreCase);
                    foreach (string u in GetChildDirs(t))
                    {
                        if (!rx.IsMatch(Path.GetFileName(u))) continue;
                        string r2 = TestTargetSafe(u, allowOther, allowJunction, false);
                        if (r2 != null) continue;
                        double before = GetBytes(u);
                        if (before <= 0) continue;
                        if (apply)
                        {
                            RemoveTree(u, false);
                            if (PathExists(u))
                            {
                                double after = GetBytes(u);
                                if (after < 0) after = 0;
                                freedTotal += before - after;
                                lockedTotal++;
                            }
                            else freedTotal += before;
                        }
                        else wasMB += before / 1048576.0;
                    }
                    continue;
                }
                double before1 = 0;
                if (type == "files")
                {
                    string flt = rule.Filter ?? "";
                    if (string.IsNullOrEmpty(flt) || flt == "*" || flt == "*.*") { outRes.Note = "unsafe filter"; outRes.Skipped++; continue; }
                    List<FileInfo> fs = GetFilesFast(t, flt, rule.Recurse);
                    foreach (FileInfo f in fs) { try { before1 += f.Length; } catch { } }
                }
                else
                {
                    double b = GetBytes(t);
                    if (b > 0) before1 = b;
                }
                if (before1 <= 0) continue;
                wasMB += before1 / 1048576.0;
                if (apply)
                {
                    int keep = rule.HasKeep ? rule.Keep : 1;
                    CleanResult r3 = InvokeCleanAction(t, rule.Type ?? "", rule.Filter ?? "", rule.Recurse, keep);
                    freedTotal += r3.Freed;
                    lockedTotal += r3.Locked;
                }
            }
            if (apply) outRes.FreedMB = Math.Round(freedTotal / 1048576.0, 1);
            else outRes.FreedMB = Math.Round(wasMB, 1);
            outRes.Locked = lockedTotal;
            if (onProgress != null) onProgress(label, outRes.FreedMB);
            return outRes;
        }

        // ------------------------------------------------------------ relocation

        private class NestedReparseLink
        {
            public string Rel = "";
            public string Target = "";
            public bool IsDir = true;
        }

        private static List<NestedReparseLink> SnapshotNestedReparse(string root)
        {
            var res = new List<NestedReparseLink>();
            string fullRoot = "";
            try { fullRoot = Path.GetFullPath(root).TrimEnd('\\'); } catch { return res; }
            var stack = new Stack<string>();
            stack.Push(fullRoot);
            while (stack.Count > 0)
            {
                string d = stack.Pop();
                string[] dirs = null;
                string[] files = null;
                try { dirs = Directory.GetDirectories(d); } catch { }
                try { files = Directory.GetFiles(d); } catch { }
                if (dirs != null)
                {
                    foreach (string sd in dirs)
                    {
                        try
                        {
                            FileAttributes at = File.GetAttributes(sd);
                            if ((at & FileAttributes.ReparsePoint) != 0)
                            {
                                string t = Native.GetLinkTarget(sd);
                                if (string.IsNullOrEmpty(t)) continue;
                                if (!Path.IsPathRooted(t))
                                {
                                    try { t = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sd), t)); } catch { }
                                }
                                var l = new NestedReparseLink();
                                l.Rel = sd.StartsWith(fullRoot + "\\", StringComparison.OrdinalIgnoreCase) ? sd.Substring(fullRoot.Length + 1) : sd;
                                l.Target = t.TrimEnd('\\');
                                l.IsDir = true;
                                res.Add(l);
                                continue;
                            }
                            stack.Push(sd);
                        }
                        catch { }
                    }
                }
                if (files != null)
                {
                    foreach (string sf in files)
                    {
                        try
                        {
                            FileAttributes at = File.GetAttributes(sf);
                            if ((at & FileAttributes.ReparsePoint) != 0)
                            {
                                string t = Native.GetLinkTarget(sf);
                                if (string.IsNullOrEmpty(t)) continue;
                                if (!Path.IsPathRooted(t))
                                {
                                    try { t = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(sf), t)); } catch { }
                                }
                                var l = new NestedReparseLink();
                                l.Rel = sf.StartsWith(fullRoot + "\\", StringComparison.OrdinalIgnoreCase) ? sf.Substring(fullRoot.Length + 1) : sf;
                                l.Target = t.TrimEnd('\\');
                                l.IsDir = false;
                                res.Add(l);
                            }
                        }
                        catch { }
                    }
                }
            }
            return res;
        }

        private static bool RecreateNestedReparse(List<NestedReparseLink> links, string fromRoot, string destRoot, string mapToRoot)
        {
            if (links == null || links.Count == 0) return true;
            string from = "";
            try { from = Path.GetFullPath(fromRoot).TrimEnd('\\'); } catch { from = fromRoot.TrimEnd('\\'); }
            foreach (NestedReparseLink l in links)
            {
                if (!l.IsDir) return false;
                string linkPath = Path.Combine(destRoot, l.Rel);
                string parent = "";
                try { parent = Path.GetDirectoryName(linkPath); } catch { }
                try { if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) Directory.CreateDirectory(parent); } catch { return false; }
                try
                {
                    if (Native.IsReparse(linkPath)) Directory.Delete(linkPath, false);
                    else if (Directory.Exists(linkPath)) return false;
                }
                catch { return false; }
                string tgt = l.Target ?? "";
                if (string.Equals(tgt.TrimEnd('\\'), from, StringComparison.OrdinalIgnoreCase)) tgt = mapToRoot;
                else if (tgt.StartsWith(from + "\\", StringComparison.OrdinalIgnoreCase)) tgt = mapToRoot.TrimEnd('\\') + tgt.Substring(from.Length);
                if (!Native.CreateJunction(linkPath, tgt)) return false;
            }
            return true;
        }

        private static void RemoveNestedReparseLinks(string root)
        {
            if (string.IsNullOrEmpty(root)) return;
            List<NestedReparseLink> links = SnapshotNestedReparse(root);
            links.Sort(delegate(NestedReparseLink x, NestedReparseLink y) { return y.Rel.Length.CompareTo(x.Rel.Length); });
            foreach (NestedReparseLink l in links)
            {
                string p = Path.Combine(root, l.Rel);
                try
                {
                    if (l.IsDir) { if (Native.IsReparse(p)) Directory.Delete(p, false); }
                    else { File.Delete(p); }
                }
                catch { }
            }
        }

        private static void RemoveTreeWithLinks(string path)
        {
            RemoveNestedReparseLinks(path);
            RemoveTree(path, false);
        }

        public static MoveResult MoveDirectory(string source, string target, bool apply, bool merge, string label)
        {
            var r = new MoveResult();
            r.Label = label ?? "";
            r.Source = source ?? "";
            r.Target = target ?? "";
            if (string.IsNullOrEmpty(source) || string.IsNullOrEmpty(target)) { r.Message = "missing path"; return r; }
            string src = source.TrimEnd('\\');
            string dst = target.TrimEnd('\\');
            if (string.Equals(src, dst, StringComparison.OrdinalIgnoreCase)) { r.Message = "source equals target"; return r; }
            if (dst.StartsWith(src + "\\", StringComparison.OrdinalIgnoreCase)) { r.Message = "target is inside source"; return r; }
            string reason = TestTargetSafe(src, true, true, false);
            if (reason != null) { r.Status = "failed"; r.Message = reason; return r; }

            string copyFrom = src;
            bool wasLink = false;
            string oldTarget = "";
            if (Native.IsReparse(src))
            {
                wasLink = true;
                oldTarget = Native.GetLinkTarget(src);
                if (!string.IsNullOrEmpty(oldTarget) && string.Equals(oldTarget.TrimEnd('\\'), dst, StringComparison.OrdinalIgnoreCase))
                {
                    r.Status = "already"; r.Message = oldTarget; return r;
                }
                if (!string.IsNullOrEmpty(oldTarget)) copyFrom = oldTarget;
            }
            string leaf = Path.GetFileName(src);
            if (string.IsNullOrEmpty(leaf)) { r.Message = "bad source"; return r; }
            List<NestedReparseLink> nestedLinks = SnapshotNestedReparse(copyFrom);
            foreach (NestedReparseLink nl in nestedLinks)
            {
                if (!nl.IsDir) { r.Status = "failed"; r.Message = "nested file links are not supported: " + nl.Rel; return r; }
            }
            r.MB = Math.Round(GetBytes(copyFrom) / 1048576.0, 1);
            if (!apply) { r.Status = "would"; return r; }
            if (!PathExists(copyFrom)) { r.Status = "failed"; r.Message = "current location is missing: " + copyFrom; return r; }

            string parent = "";
            try { parent = Path.GetDirectoryName(dst); } catch { }
            if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) { try { Directory.CreateDirectory(parent); } catch { } }

            bool dstExisted = Directory.Exists(dst);
            bool dstHasContent = false;
            int dstFilesBefore = 0;
            if (dstExisted)
            {
                int probe = 0;
                try { probe = Directory.GetFileSystemEntries(dst).Length; } catch { }
                if (probe > 0)
                {
                    dstHasContent = true;
                    dstFilesBefore = CountFilesRecursive(dst);
                    if (!merge)
                    {
                        r.Status = "failed";
                        r.Message = "target already has content (" + dstFilesBefore + " files) - enable merge";
                        return r;
                    }
                }
            }
            string rcArgs = "\"" + copyFrom + "\" \"" + dst + "\" /E /XJ " + (dstHasContent ? "/XO " : "") + "/COPY:DAT /DCOPY:DAT /R:1 /W:1 /MT:16 /NFL /NDL /NJH /NJS /NP";
            int rc;
            RunCapture("robocopy.exe", rcArgs, 1800000, out rc);
            if (rc < 0)
            {
                if (!dstExisted) RemoveTreeWithLinks(dst);
                r.Status = "failed"; r.Message = "could not start robocopy or it did not finish"; return r;
            }
            if (rc >= 8)
            {
                if (!dstExisted) RemoveTreeWithLinks(dst);
                r.Status = "failed";
                r.Message = "copy failed (robocopy " + rc + ") - files are in use" + (dstHasContent ? "; existing target was left in place" : "");
                return r;
            }

            if (dstHasContent)
            {
                string root = copyFrom.TrimEnd('\\');
                int checkedFiles = 0;
                int bad = 0;
                foreach (FileInfo f in GetFilesFast(root, "*", true))
                {
                    checkedFiles++;
                    string rel = f.FullName.Substring(root.Length).TrimStart('\\');
                    string tgtFile = Path.Combine(dst, rel);
                    bool ok = false;
                    try { var fi = new FileInfo(tgtFile); ok = fi.Exists && fi.Length == f.Length; } catch { }
                    if (!ok) bad++;
                }
                int badTol = Math.Max(3, (int)(checkedFiles * 0.01));
                if (bad > badTol)
                {
                    r.Status = "failed"; r.Message = "merge incomplete (" + bad + "/" + checkedFiles + " files missing in target)"; return r;
                }
            }
            else
            {
                double srcMB = Math.Round(GetBytes(copyFrom) / 1048576.0, 1);
                double dstMB = Math.Round(GetBytes(dst) / 1048576.0, 1);
                double tol = Math.Max(2.0, srcMB * 0.02);
                if (Math.Abs(srcMB - dstMB) > tol)
                {
                    if (!dstExisted) RemoveTreeWithLinks(dst);
                    r.Status = "failed"; r.Message = "copy incomplete (" + srcMB + " vs " + dstMB + " MB)"; return r;
                }
            }

            if (nestedLinks.Count > 0 && !RecreateNestedReparse(nestedLinks, copyFrom, dst, dst))
            {
                if (!dstExisted) RemoveTreeWithLinks(dst);
                r.Status = "failed"; r.Message = "could not recreate nested links in target"; return r;
            }

            if (wasLink)
            {
                try { Directory.Delete(src, false); }
                catch (Exception ex) { r.Status = "failed"; r.Message = "cannot drop old junction: " + ex.Message; return r; }
                if (!Native.CreateJunction(src, dst))
                {
                    if (!string.IsNullOrEmpty(oldTarget)) Native.CreateJunction(src, oldTarget);
                    r.Status = "failed"; r.Message = "junction failed: could not create junction"; return r;
                }
                bool okProbe = false;
                try
                {
                    File.WriteAllText(Path.Combine(src, ".cleanc-probe"), "ok", Encoding.ASCII);
                    okProbe = File.Exists(Path.Combine(dst, ".cleanc-probe"));
                }
                catch { }
                try { File.Delete(Path.Combine(src, ".cleanc-probe")); } catch { }
                if (!okProbe)
                {
                    try { Directory.Delete(src, false); } catch { }
                    if (!string.IsNullOrEmpty(oldTarget)) Native.CreateJunction(src, oldTarget);
                    r.Status = "failed"; r.Message = "junction is not writable"; return r;
                }
                string extra = "";
                if (dstHasContent)
                {
                    int dstFilesAfter = CountFilesRecursive(dst);
                    extra = "  (merged " + Math.Max(0, dstFilesAfter - dstFilesBefore) + " files)";
                }
                r.Status = "moved"; r.Message = dst + extra + "  (old copy kept at " + oldTarget + ")";
                return r;
            }

            string bak = src + ".bak-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            bool renamed = false;
            for (int i = 0; i < 30; i++)
            {
                try { Directory.Move(src, bak); renamed = true; break; }
                catch { System.Threading.Thread.Sleep(20); }
            }
            if (!renamed)
            {
                r.Status = "failed"; r.Message = "folder is in use - close the app (or games/driver panel), then retry"; return r;
            }
            if (!Native.CreateJunction(src, dst))
            {
                bool restored = false;
                try { Directory.Move(bak, src); restored = true; } catch { }
                r.Status = "failed";
                r.Message = "junction failed: could not create junction" + (restored ? "" : "; original folder left at " + bak);
                return r;
            }
            bool probeOk = false;
            string probeFile = Path.Combine(src, ".cleanc-probe");
            try
            {
                File.WriteAllText(probeFile, "ok", Encoding.ASCII);
                probeOk = File.Exists(Path.Combine(dst, ".cleanc-probe"));
            }
            catch { }
            try { File.Delete(probeFile); } catch { }
            if (!probeOk)
            {
                bool putBack = false;
                try { Directory.Delete(src, false); } catch { }
                try { Directory.Move(bak, src); putBack = true; } catch { }
                r.Status = "failed";
                r.Message = "junction is not writable" + (putBack ? "" : "; original folder left at " + bak);
                return r;
            }
            RemoveTreeWithLinks(bak);
            string extra2 = "";
            if (dstHasContent)
            {
                int dstFilesAfter2 = CountFilesRecursive(dst);
                extra2 = "  (merged " + Math.Max(0, dstFilesAfter2 - dstFilesBefore) + " files)";
            }
            r.Status = "moved"; r.Message = dst + extra2;
            return r;
        }

        /// <summary>Undo a data-directory migration: copy target data back to the original path, replace the junction with the real folder, then delete the target copy.</summary>
        public static MoveResult UndoDirectoryMigration(string source, bool apply, string label)
        {
            var r = new MoveResult();
            r.Label = label ?? "";
            r.Source = source ?? "";
            if (string.IsNullOrEmpty(source)) { r.Status = "failed"; r.Message = "missing path"; return r; }
            string src = source.TrimEnd('\\');
            bool isLink = false;
            try { isLink = Native.IsReparse(src); } catch { }
            if (!isLink)
            {
                bool exists = PathExists(src);
                r.Status = exists ? "skipped" : "failed";
                r.Message = exists ? "not a migrated link" : "source path is missing";
                return r;
            }
            string tgt = "";
            try { tgt = (Native.GetLinkTarget(src) ?? "").TrimEnd('\\'); } catch { }
            r.Target = tgt;
            if (string.IsNullOrEmpty(tgt) || !Path.IsPathRooted(tgt)) { r.Status = "failed"; r.Message = "link target is not an absolute path"; return r; }
            string srcFull, tgtFull;
            try { srcFull = Path.GetFullPath(src).TrimEnd('\\'); tgtFull = Path.GetFullPath(tgt).TrimEnd('\\'); }
            catch { r.Status = "failed"; r.Message = "bad path"; return r; }
            r.Source = srcFull;
            r.Target = tgtFull;
            if (string.Equals(srcFull, tgtFull, StringComparison.OrdinalIgnoreCase)) { r.Status = "failed"; r.Message = "link target equals source"; return r; }
            if (!Directory.Exists(tgtFull)) { r.Status = "failed"; r.Message = "migration target is missing: " + tgtFull; return r; }
            if (srcFull.StartsWith(tgtFull + "\\", StringComparison.OrdinalIgnoreCase) || tgtFull.StartsWith(srcFull + "\\", StringComparison.OrdinalIgnoreCase)) { r.Status = "failed"; r.Message = "source and target are nested"; return r; }
            string reason = TestTargetSafe(srcFull, true, true, false);
            if (reason != null) { r.Status = "failed"; r.Message = reason; return r; }
            string tgtReason = TestTargetSafe(tgtFull, true, false, false);
            if (tgtReason != null) { r.Status = "failed"; r.Message = "target not safe: " + tgtReason; return r; }
            double targetBytes = GetBytes(tgtFull);
            r.MB = Math.Round(Math.Max(0, targetBytes) / 1048576.0, 1);
            List<NestedReparseLink> nestedLinks = SnapshotNestedReparse(tgtFull);
            foreach (NestedReparseLink nl in nestedLinks)
            {
                if (!nl.IsDir) { r.Status = "failed"; r.Message = "nested file links are not supported: " + nl.Rel; return r; }
            }
            if (!apply) { r.Status = "would"; return r; }

            string root = "";
            try { root = Path.GetPathRoot(srcFull) ?? ""; } catch { }
            if (!string.IsNullOrEmpty(root))
            {
                double free = GetFreeBytes(root);
                if (free > 0 && targetBytes > free) { r.Status = "failed"; r.Message = "not enough free space on source drive"; return r; }
            }
            string parent = "";
            try { parent = Path.GetDirectoryName(srcFull); } catch { }
            if (!string.IsNullOrEmpty(parent) && !Directory.Exists(parent)) { try { Directory.CreateDirectory(parent); } catch { } }
            string staging = !string.IsNullOrEmpty(root) ? root + ".cr-" + Guid.NewGuid().ToString("N").Substring(0, 8) : srcFull + ".cleanc-restore-" + Guid.NewGuid().ToString("N").Substring(0, 8);
            if (PathExists(staging)) { r.Status = "failed"; r.Message = "staging path already exists"; return r; }

            string rcArgs = "\"" + tgtFull + "\" \"" + staging + "\" /E /XJ /COPY:DAT /DCOPY:DAT /R:1 /W:1 /MT:16 /NFL /NDL /NJH /NJS /NP";
            int rc;
            RunCapture("robocopy.exe", rcArgs, 1800000, out rc);
            if (rc < 0 || rc >= 8)
            {
                RemoveTreeWithLinks(staging);
                r.Status = "failed";
                r.Message = "copy back failed (robocopy " + rc + ") - files are in use";
                return r;
            }
            int srcCount = CountFilesRecursive(tgtFull);
            int stagingCount = CountFilesRecursive(staging);
            double stagingBytes = GetBytes(staging);
            if (stagingCount != srcCount || Math.Abs(stagingBytes - targetBytes) > 1.0)
            {
                RemoveTreeWithLinks(staging);
                r.Status = "failed";
                r.Message = "copy back verification failed (" + stagingCount + "/" + srcCount + " files)";
                return r;
            }
            if (nestedLinks.Count > 0 && !RecreateNestedReparse(nestedLinks, tgtFull, staging, srcFull))
            {
                RemoveTreeWithLinks(staging);
                r.Status = "failed";
                r.Message = "could not recreate nested links in restored folder";
                return r;
            }

            try { Directory.Delete(srcFull, false); }
            catch (Exception ex)
            {
                RemoveTreeWithLinks(staging);
                r.Status = "failed";
                r.Message = "cannot remove old junction: " + ex.Message;
                return r;
            }
            bool moved = false;
            for (int i = 0; i < 30; i++)
            {
                try { Directory.Move(staging, srcFull); moved = true; break; }
                catch { System.Threading.Thread.Sleep(50); }
            }
            if (!moved)
            {
                bool relink = Native.CreateJunction(srcFull, tgtFull);
                RemoveTreeWithLinks(staging);
                r.Status = "failed";
                r.Message = "could not put data back at source" + (relink ? "; junction restored" : "; data is still at target but junction restore failed");
                return r;
            }
            bool restoredOk = false;
            try { restoredOk = !Native.IsReparse(srcFull) && Directory.Exists(srcFull) && CountFilesRecursive(srcFull) == srcCount; }
            catch { }
            if (!restoredOk)
            {
                r.Status = "failed";
                r.Message = "restored folder verification failed; target copy kept at " + tgtFull;
                return r;
            }
            RemoveTreeWithLinks(tgtFull);
            bool tgtGone = !Directory.Exists(tgtFull);
            r.Status = "restored";
            r.Message = tgtGone ? ("restored to " + srcFull) : ("restored to " + srcFull + "; target copy could not be removed: " + tgtFull);
            return r;
        }

        public static LinkState GetLinkState(string path)
        {
            var st = new LinkState();
            if (!string.IsNullOrEmpty(path) && PathExists(path))
            {
                st.Exists = true;
                if (Native.IsReparse(path))
                {
                    st.IsLink = true;
                    st.Target = Native.GetLinkTarget(path);
                }
                string mp = path;
                if (st.IsLink && !string.IsNullOrEmpty(st.Target)) mp = st.Target;
                double b = GetBytes(mp);
                if (b < 0) b = 0;
                st.MB = Math.Round(b / 1048576.0, 1);
            }
            return st;
        }
    }
}
