// CleanC Engine3.cs -- application uninstall, leftover scan and cleanup.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CleanC
{
    public static partial class Engine
    {
        private static readonly string[] UninstallKeyPaths = new string[]
        {
            "SOFTWARE\\Microsoft\\Windows\\CurrentVersion\\Uninstall",
            "SOFTWARE\\WOW6432Node\\Microsoft\\Windows\\CurrentVersion\\Uninstall"
        };

        private static void SplitUninstallCommand(string raw, out string exe, out string args)
        {
            exe = ""; args = "";
            string s = (raw ?? "").Trim();
            if (s.Length == 0) return;
            if (s[0] == '"')
            {
                int endQ = s.IndexOf('"', 1);
                if (endQ > 1)
                {
                    exe = s.Substring(1, endQ - 1).Trim();
                    args = s.Substring(endQ + 1).Trim();
                    return;
                }
                exe = s.Trim('"');
                return;
            }
            string[] exts = new string[] { ".exe", ".cmd", ".bat", ".com" };
            int best = -1; int bestLen = 0;
            foreach (string ext in exts)
            {
                int at = s.IndexOf(ext, StringComparison.OrdinalIgnoreCase);
                if (at > 0 && (at + ext.Length == s.Length || s[at + ext.Length] == ' ' || s[at + ext.Length] == '\t' || s[at + ext.Length] == '"'))
                {
                    if (best < 0 || at < best) { best = at; bestLen = ext.Length; }
                }
            }
            if (best > 0)
            {
                exe = s.Substring(0, best + bestLen).Trim().Trim('"');
                args = s.Substring(best + bestLen).Trim();
                return;
            }
            int sp = s.IndexOfAny(new char[] { ' ', '\t' });
            if (sp > 0)
            {
                exe = s.Substring(0, sp).Trim('"');
                args = s.Substring(sp + 1).Trim();
            }
            else exe = s.Trim('"');
        }

        /// <summary>Start the app's own uninstaller (or Remove-AppxPackage for Store apps).</summary>
        public static Process StartUninstaller(SoftwareApp app, out string error)
        {
            error = "";
            if (app == null) { error = "no app"; return null; }
            try
            {
                if (app.Source == "store")
                {
                    string pkg = (app.Name ?? "").Replace("'", "''");
                    var psi = new ProcessStartInfo("powershell.exe",
                        "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"Get-AppxPackage -Name '" + pkg + "' | Remove-AppxPackage\"");
                    psi.UseShellExecute = false;
                    psi.CreateNoWindow = true;
                    psi.WorkingDirectory = Environment.CurrentDirectory;
                    return Process.Start(psi);
                }
                string raw = app.UninstallString;
                if (string.IsNullOrEmpty(raw)) raw = app.QuietUninstallString;
                if (string.IsNullOrEmpty(raw)) { error = "no uninstall command"; return null; }
                raw = CleanText(raw);
                string exe, args;
                SplitUninstallCommand(raw, out exe, out args);
                if (string.IsNullOrEmpty(exe)) { error = "bad uninstall command"; return null; }
                string expandedExe = Environment.ExpandEnvironmentVariables(exe);
                if (Path.IsPathRooted(expandedExe) && !File.Exists(expandedExe))
                {
                    error = "uninstaller missing";
                    return null;
                }
                var psi2 = new ProcessStartInfo(expandedExe, args);
                psi2.UseShellExecute = true;
                string wd = "";
                try { if (Path.IsPathRooted(expandedExe)) wd = Path.GetDirectoryName(expandedExe); } catch { }
                if (string.IsNullOrEmpty(wd) && !string.IsNullOrEmpty(app.InstallLocation) && Directory.Exists(app.InstallLocation))
                    wd = app.InstallLocation;
                if (!string.IsNullOrEmpty(wd) && Directory.Exists(wd)) psi2.WorkingDirectory = wd;
                return Process.Start(psi2);
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return null;
            }
        }

        public static bool AppRegistryKeyExists(SoftwareApp app)
        {
            if (app == null || string.IsNullOrEmpty(app.RegistryKeyPath)) return false;
            try
            {
                RegistryKey root = app.RegistryHive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
                using (RegistryKey k = root.OpenSubKey(app.RegistryKeyPath)) return k != null;
            }
            catch { return false; }
        }

        /// <summary>True when the app still has a live uninstall registration (empty stub keys do not count).</summary>
        public static bool AppStillListed(SoftwareApp app)
        {
            if (app == null) return false;
            try
            {
                if (app.Source == "store")
                {
                    string pkg = (app.Name ?? "").Replace("'", "''");
                    int rc;
                    string outp = RunCapture("powershell.exe",
                        "-NoProfile -NonInteractive -Command \"@(Get-AppxPackage -Name '" + pkg + "').Count\"", 20000, out rc);
                    string t = (outp ?? "").Trim();
                    if (rc != 0 || t.Length == 0) return true;
                    int cnt;
                    if (!int.TryParse(t, out cnt)) return true;
                    return cnt > 0;
                }
                if (string.IsNullOrEmpty(app.RegistryKeyPath)) return false;
                RegistryKey root = app.RegistryHive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
                using (RegistryKey k = root.OpenSubKey(app.RegistryKeyPath))
                {
                    if (k == null) return false;
                    string nm = CleanText(Json.ToStr(k.GetValue("DisplayName")));
                    return nm.Length > 0;
                }
            }
            catch { return false; }
        }

        /// <summary>True when a just-finished uninstaller left a helper child (Inno/NSIS style) still running.</summary>
        public static bool UninstallerChildBusy(SoftwareApp app, DateTime notBefore)
        {
            Process[] all = null;
            try { all = Process.GetProcesses(); } catch { return false; }
            string loc = (app != null ? app.InstallLocation : "") ?? "";
            try { loc = loc.TrimEnd('\\').ToLowerInvariant(); } catch { loc = ""; }
            int me = Process.GetCurrentProcess().Id;
            foreach (Process p in all)
            {
                bool busy = false;
                try
                {
                    if (p.Id == me) continue;
                    string nm = (p.ProcessName ?? "").ToLowerInvariant();
                    if (nm.StartsWith("_iu") || nm.StartsWith("au_") || nm.Contains("unins")) busy = true;
                    else if (nm == "msiexec")
                    {
                        // The Windows Installer service process can outlive the UI; only wait while it has a window.
                        try { if (p.MainWindowHandle != IntPtr.Zero) busy = true; } catch { }
                    }
                    if (!busy && loc.Length > 2)
                    {
                        try
                        {
                            string fp = p.MainModule.FileName;
                            if (fp != null)
                            {
                                string flow = fp.ToLowerInvariant();
                                if (flow == loc || flow.StartsWith(loc + "\\")) busy = true;
                            }
                        }
                        catch { }
                    }
                    if (busy)
                    {
                        try { if (p.StartTime < notBefore) busy = false; } catch { busy = false; }
                    }
                }
                catch { busy = false; }
                finally { try { p.Dispose(); } catch { } }
                if (busy) return true;
            }
            return false;
        }

        private static string NormPath(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            try
            {
                string full = Path.GetFullPath(Environment.ExpandEnvironmentVariables(p.Trim().Trim('"')));
                if (full.Length > 3) full = full.TrimEnd('\\');
                return full;
            }
            catch { return p; }
        }

        private static bool IsUserDocPath(string path)
        {
            string low = (path ?? "").ToLowerInvariant();
            string[] marks = new string[] { "\\documents\\", "\\desktop\\", "\\downloads\\", "\\pictures\\", "\\videos\\", "\\music\\" };
            foreach (string m in marks) { if (low.IndexOf(m, StringComparison.Ordinal) >= 0) return true; }
            return false;
        }

        private static string CutWildcardParent(string pattern)
        {
            string p = pattern;
            int wi = p.IndexOfAny(new char[] { '*', '?' });
            if (wi < 0) return p;
            int cut = p.LastIndexOf('\\', wi);
            if (cut <= 2) return "";
            return p.Substring(0, cut);
        }

        private class RawCandidate
        {
            public string Path;
            public string Note;
            public bool Link;
        }

        private static void AddRawCandidate(List<RawCandidate> raw, HashSet<string> seen, string path, string note, bool allowLink)
        {
            string full = NormPath(path);
            if (full.Length < 4 || !PathExists(full)) return;
            bool isLink = false;
            try { isLink = Directory.Exists(full) && Native.IsReparse(full); } catch { }
            if (isLink && !allowLink) return;
            string why = TestTargetSafe(full, true, isLink, false);
            if (why != null) return;
            if (!seen.Add(full)) return;
            raw.Add(new RawCandidate { Path = full, Note = note, Link = isLink });
            if (isLink)
            {
                string target = Native.GetLinkTarget(full);
                if (!string.IsNullOrEmpty(target)) target = NormPath(target);
                if (target.Length > 3 && !string.Equals(target, full, StringComparison.OrdinalIgnoreCase) && PathExists(target))
                {
                    string why2 = TestTargetSafe(target, true, false, false);
                    if (why2 == null && seen.Add(target))
                        raw.Add(new RawCandidate { Path = target, Note = "target", Link = false });
                }
            }
        }

        private static void AddRawCandidateExpanded(List<RawCandidate> raw, HashSet<string> seen, string path, string note, bool allowLink)
        {
            string ex = "";
            try { ex = Environment.ExpandEnvironmentVariables((path ?? "").Trim().Trim('"')); } catch { ex = (path ?? "").Trim().Trim('"'); }
            if (string.IsNullOrEmpty(ex)) return;
            if (ex.IndexOf('*') >= 0 || ex.IndexOf('?') >= 0)
            {
                List<string> dirs = ExpandDirWildcard(ex);
                if (dirs == null) return;
                foreach (string dir in dirs) AddRawCandidate(raw, seen, dir, note, allowLink);
                return;
            }
            AddRawCandidate(raw, seen, ex, note, allowLink);
        }

        /// <summary>Find leftover folders/files and duplicate uninstall registry entries for an app.</summary>
        public static List<LeftoverItem> ScanLeftovers(SoftwareApp app)
        {
            var res = new List<LeftoverItem>();
            if (app == null) return res;
            var raw = new List<RawCandidate>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            AddRawCandidate(raw, seen, app.InstallLocation, "install", false);

            if (app.Profile != null)
            {
                foreach (MigrateItem m in ProfileMigrateList(app.Profile))
                    AddRawCandidate(raw, seen, m.Path, "migrate", true);
                foreach (string r in app.Profile.ChromiumRoots)
                {
                    if (string.IsNullOrEmpty(r)) continue;
                    string ex = Environment.ExpandEnvironmentVariables(r);
                    if (ex.IndexOf('*') >= 0 || ex.IndexOf('?') >= 0) ex = CutWildcardParent(ex);
                    AddRawCandidate(raw, seen, ex, "profile", true);
                }
                foreach (object o in Json.Arr(app.Profile.Raw, "extraClean"))
                {
                    var ed = o as Dictionary<string, object>;
                    if (ed == null) continue;
                    AddRawCandidateExpanded(raw, seen, Json.Str(ed, "path", ""), "profile", true);
                    foreach (string ep in Json.StrList(ed, "paths"))
                        AddRawCandidateExpanded(raw, seen, ep, "profile", true);
                }
            }
            else
            {
                GenericInfo gi = GetGenericAppInfo(app);
                foreach (string d in gi.Dirs) AddRawCandidate(raw, seen, d, "profile", true);
                foreach (MigrateItem m in gi.MigrateDirs) AddRawCandidate(raw, seen, m.Path, "migrate", true);
            }

            raw.Sort(delegate(RawCandidate a, RawCandidate b) { return a.Path.Length.CompareTo(b.Path.Length); });
            var acceptedPaths = new List<string>();
            foreach (RawCandidate c in raw)
            {
                bool covered = false;
                foreach (string ap in acceptedPaths)
                {
                    if (c.Path.Length > ap.Length + 1 && c.Path.StartsWith(ap + "\\", StringComparison.OrdinalIgnoreCase)) { covered = true; break; }
                }
                if (covered) continue;
                bool isDir = Directory.Exists(c.Path);
                var it = new LeftoverItem();
                it.Path = c.Path;
                it.Kind = c.Link ? "link" : (isDir ? "dir" : "file");
                it.IsLink = c.Link;
                it.IsRegistry = false;
                it.Note = c.Note;
                it.Checked = !IsUserDocPath(c.Path);
                if (isDir && !c.Link)
                {
                    double b = GetBytes(c.Path);
                    if (b > 0) it.MB = Math.Round(b / 1048576.0, 1);
                }
                else if (!isDir && !c.Link)
                {
                    try { it.MB = Math.Round(new FileInfo(c.Path).Length / 1048576.0, 1); } catch { }
                }
                res.Add(it);
                if (isDir && !c.Link) acceptedPaths.Add(c.Path);
            }

            // Duplicate uninstall entries left behind under either registry view.
            RegistryKey[] bases = new RegistryKey[] { Registry.LocalMachine, Registry.LocalMachine, Registry.CurrentUser };
            string[] hives = new string[] { "HKLM", "HKLM", "HKCU" };
            for (int bi = 0; bi < bases.Length; bi++)
            {
                string[] paths = bi == 2 ? new string[] { UninstallKeyPaths[0] } : new string[] { UninstallKeyPaths[bi] };
                foreach (string kp in paths)
                {
                    try
                    {
                        using (RegistryKey baseKey = bases[bi].OpenSubKey(kp))
                        {
                            if (baseKey == null) continue;
                            foreach (string sub in baseKey.GetSubKeyNames())
                            {
                                try
                                {
                                    using (RegistryKey k = baseKey.OpenSubKey(sub))
                                    {
                                        if (k == null) continue;
                                        string nm = CleanText(Json.ToStr(k.GetValue("DisplayName")));
                                        if (nm.Length == 0 || !string.Equals(nm, app.Name, StringComparison.OrdinalIgnoreCase)) continue;
                                        string full = hives[bi] + "\\" + kp + "\\" + sub;
                                        if (string.Equals(full, app.RegistryHive + "\\" + app.RegistryKeyPath, StringComparison.OrdinalIgnoreCase)) continue;
                                        var it = new LeftoverItem();
                                        it.IsRegistry = true;
                                        it.Kind = "registry";
                                        it.Path = full;
                                        it.Note = "registry";
                                        it.Checked = true;
                                        res.Add(it);
                                    }
                                }
                                catch { }
                            }
                        }
                    }
                    catch { }
                }
            }
            return res;
        }

        public static string BackupsDir()
        {
            string dir = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "backups");
            try { Directory.CreateDirectory(dir); } catch { }
            return dir;
        }

        private static bool RemoveRegistryLeftover(string fullPath, out string error)
        {
            error = "";
            try
            {
                int slash = fullPath.IndexOf('\\');
                if (slash <= 0) { error = "bad registry path"; return false; }
                string hive = fullPath.Substring(0, slash).ToUpperInvariant();
                string sub = fullPath.Substring(slash + 1);
                string safeName = Regex.Replace(fullPath, "[^A-Za-z0-9._-]+", "_");
                if (safeName.Length > 80) safeName = safeName.Substring(safeName.Length - 80);
                string backup = Path.Combine(BackupsDir(), "uninstall-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + safeName + ".reg");
                int rc;
                RunCapture("reg.exe", "export \"" + fullPath + "\" \"" + backup + "\" /y", 30000, out rc);
                if (rc != 0 || !File.Exists(backup)) { error = "registry backup failed"; return false; }
                RegistryKey root = hive == "HKCU" ? Registry.CurrentUser : Registry.LocalMachine;
                root.DeleteSubKeyTree(sub, false);
                return true;
            }
            catch (Exception ex)
            {
                error = ex.Message;
                return false;
            }
        }

        /// <summary>Delete one leftover: recycle files/folders, remove links only, backup+delete registry keys.</summary>
        public static bool RemoveLeftover(LeftoverItem item, IntPtr owner, out string error)
        {
            error = "";
            if (item == null) return false;
            if (item.IsRegistry) return RemoveRegistryLeftover(item.Path, out error);
            string why = TestTargetSafe(item.Path, true, item.IsLink, false);
            if (why != null) { error = why; return false; }
            if (item.IsLink)
            {
                try
                {
                    if (Directory.Exists(item.Path)) Directory.Delete(item.Path, false);
                    else if (File.Exists(item.Path)) File.Delete(item.Path);
                    if (PathExists(item.Path)) { error = "link delete failed"; return false; }
                    return true;
                }
                catch (Exception ex) { error = ex.Message; return false; }
            }
            int rc = Native.RecyclePath(item.Path, owner);
            if (rc != 0 || PathExists(item.Path))
            {
                error = "could not move to Recycle Bin (code " + rc + "), nothing was deleted";
                return false;
            }
            return true;
        }
    }
}
