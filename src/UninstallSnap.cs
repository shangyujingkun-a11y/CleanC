// CleanC UninstallSnap.cs -- pre-uninstall snapshots (uninstall registry keys + watched folders)
// and snapshot-diff based leftover detection.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CleanC
{
    public static partial class Engine
    {
        private static readonly string[] SnapUninstallPaths = new string[]
        {
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
            @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
        };

        /// <summary>Every uninstall entry (4 registry views): full key path -> DisplayName + "\n" + normalized InstallLocation.</summary>
        public static Dictionary<string, string> SnapshotUninstallKeys()
        {
            var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.LocalMachine, Registry.CurrentUser, Registry.CurrentUser };
            string[] hives = new string[] { "HKLM", "HKLM", "HKCU", "HKCU" };
            for (int i = 0; i < SnapUninstallPaths.Length; i++)
            {
                try
                {
                    using (RegistryKey baseKey = roots[i].OpenSubKey(SnapUninstallPaths[i]))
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
                                    if (nm.Length == 0) continue;
                                    string loc = CleanText(Json.ToStr(k.GetValue("InstallLocation")));
                                    map[hives[i] + "\\" + SnapUninstallPaths[i] + "\\" + sub] = nm + "\n" + SnapLocNorm(loc);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            return map;
        }

        private static string SnapLocNorm(string p)
        {
            if (string.IsNullOrEmpty(p)) return "";
            string s = p.Trim();
            try { s = Environment.ExpandEnvironmentVariables(s); } catch { }
            s = s.Trim().Trim('"').TrimEnd('\\');
            if (s.Length < 4) return "";
            try { s = Path.GetFullPath(s).TrimEnd('\\'); } catch { }
            return s.ToLowerInvariant();
        }

        private static void SplitSnapVal(string val, out string name, out string loc)
        {
            name = ""; loc = "";
            if (string.IsNullOrEmpty(val)) return;
            int at = val.IndexOf('\n');
            if (at < 0) { name = val; return; }
            name = val.Substring(0, at);
            loc = val.Substring(at + 1);
        }

        /// <summary>Top-level folders whose immediate children are compared before/after an uninstall.</summary>
        public static List<string> SnapshotWatchRoots()
        {
            var roots = new List<string>();
            try
            {
                string local = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
                string roam = Environment.GetEnvironmentVariable("APPDATA") ?? "";
                string pd = Environment.GetEnvironmentVariable("PROGRAMDATA") ?? "";
                string up = Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
                SnapAddRoot(roots, local);
                if (local.Length > 0) SnapAddRoot(roots, Path.Combine(local, "Programs"));
                SnapAddRoot(roots, roam);
                SnapAddRoot(roots, pd);
                if (pd.Length > 0) SnapAddRoot(roots, Path.Combine(pd, @"Microsoft\Windows\Start Menu\Programs"));
                if (roam.Length > 0) SnapAddRoot(roots, Path.Combine(roam, @"Microsoft\Windows\Start Menu\Programs"));
                if (up.Length > 0) SnapAddRoot(roots, Path.Combine(up, "Desktop"));
            }
            catch { }
            return roots;
        }

        private static void SnapAddRoot(List<string> roots, string path)
        {
            if (string.IsNullOrEmpty(path)) return;
            string full = "";
            try { full = Path.GetFullPath(path).TrimEnd('\\'); } catch { return; }
            if (full.Length < 4 || !Directory.Exists(full)) return;
            foreach (string r in roots) { if (string.Equals(r, full, StringComparison.OrdinalIgnoreCase)) return; }
            roots.Add(full);
        }

        /// <summary>Immediate child folders and files of one watched root (no recursion, links kept as-is).</summary>
        public static List<string> SnapshotChildren(string root)
        {
            var res = new List<string>();
            if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) return res;
            try { foreach (string d in Directory.GetDirectories(root)) res.Add(d); } catch { }
            try { foreach (string f in Directory.GetFiles(root)) res.Add(f); } catch { }
            res.Sort(StringComparer.OrdinalIgnoreCase);
            return res;
        }

        public static UninstallSnapshot TakeSnapshot(SoftwareApp app)
        {
            var snap = new UninstallSnapshot();
            snap.Taken = DateTime.Now;
            if (app != null) { snap.AppName = app.Name ?? ""; snap.AppId = app.Id ?? ""; }
            snap.RegBefore = SnapshotUninstallKeys();
            snap.Roots = SnapshotWatchRoots();
            snap.RootChildrenBefore = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            foreach (string root in snap.Roots) snap.RootChildrenBefore[root] = SnapshotChildren(root);
            snap.RegBackup = BackupAppUninstallKey(app);
            try { snap.SnapshotFile = SaveSnapshotFile(snap); } catch { }
            return snap;
        }

        private static string BackupAppUninstallKey(SoftwareApp app)
        {
            if (app == null) return "";
            if (string.Equals(app.Source, "store", StringComparison.OrdinalIgnoreCase)) return "";
            if (string.IsNullOrEmpty(app.RegistryKeyPath) || string.IsNullOrEmpty(app.RegistryHive)) return "";
            return ExportUninstallKeyReg(app.RegistryHive + "\\" + app.RegistryKeyPath, SafeFileToken(app.Name, 40) + "-key");
        }

        /// <summary>Export one uninstall registry key to backups\uninstall-*.reg (same naming as leftover removal).</summary>
        public static string ExportUninstallKeyReg(string fullKey, string nameToken)
        {
            if (string.IsNullOrEmpty(fullKey)) return "";
            try
            {
                string dir = BackupsDir();
                string safe = Regex.Replace(nameToken ?? "key", "[^A-Za-z0-9._-]+", "_").Trim('_');
                if (safe.Length == 0) safe = "key";
                if (safe.Length > 56) safe = safe.Substring(0, 56);
                string backup = Path.Combine(dir, "uninstall-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + safe + ".reg");
                int rc;
                RunCapture("reg.exe", "export \"" + fullKey + "\" \"" + backup + "\" /y", 30000, out rc);
                if (rc == 0 && File.Exists(backup)) return backup;
            }
            catch { }
            return "";
        }

        private static string SafeFileToken(string s, int max)
        {
            string t = Regex.Replace((s ?? "").Trim(), "[^A-Za-z0-9._-]+", "_").Trim('_');
            if (t.Length == 0) t = "app";
            if (t.Length > max) t = t.Substring(0, max);
            return t;
        }

        private static string SnapJson(string s)
        {
            var sb = new StringBuilder();
            foreach (char c in (s ?? ""))
            {
                if (c == '\\') sb.Append("\\\\");
                else if (c == '"') sb.Append("\\\"");
                else if (c == '\n') sb.Append("\\n");
                else if (c == '\r') sb.Append("\\r");
                else if (c == '\t') sb.Append("\\t");
                else if (c < 32) sb.Append("\\u").Append(((int)c).ToString("x4"));
                else sb.Append(c);
            }
            return sb.ToString();
        }

        private static string SaveSnapshotFile(UninstallSnapshot snap)
        {
            try
            {
                string dir = Path.Combine(BackupsDir(), "uninstall-snapshots");
                Directory.CreateDirectory(dir);
                string file = Path.Combine(dir, snap.Taken.ToString("yyyyMMdd-HHmmss") + "-" + SafeFileToken(snap.AppName, 32) + ".json");
                var sb = new StringBuilder();
                sb.Append("{\r\n");
                sb.Append("  \"app\": \"" + SnapJson(snap.AppName) + "\",\r\n");
                sb.Append("  \"appId\": \"" + SnapJson(snap.AppId) + "\",\r\n");
                sb.Append("  \"taken\": \"" + snap.Taken.ToString("yyyy-MM-dd HH:mm:ss") + "\",\r\n");
                sb.Append("  \"regBackup\": \"" + SnapJson(snap.RegBackup) + "\",\r\n");
                sb.Append("  \"uninstallKeysBefore\": [");
                bool first = true;
                foreach (KeyValuePair<string, string> kv in snap.RegBefore)
                {
                    string nm = "", loc = "";
                    SplitSnapVal(kv.Value, out nm, out loc);
                    sb.Append(first ? "\r\n" : ",\r\n");
                    sb.Append("    {\"key\": \"" + SnapJson(kv.Key) + "\", \"name\": \"" + SnapJson(nm) + "\", \"location\": \"" + SnapJson(loc) + "\"}");
                    first = false;
                }
                sb.Append("\r\n  ],\r\n");
                sb.Append("  \"foldersBefore\": [");
                first = true;
                foreach (string root in snap.Roots)
                {
                    List<string> kids;
                    if (!snap.RootChildrenBefore.TryGetValue(root, out kids)) kids = new List<string>();
                    sb.Append(first ? "\r\n" : ",\r\n");
                    sb.Append("    {\"root\": \"" + SnapJson(root) + "\", \"children\": [");
                    for (int i = 0; i < kids.Count; i++)
                    {
                        if (i > 0) sb.Append(", ");
                        sb.Append("\"" + SnapJson(Path.GetFileName(kids[i].TrimEnd('\\'))) + "\"");
                    }
                    sb.Append("]}");
                    first = false;
                }
                sb.Append("\r\n  ]\r\n}\r\n");
                File.WriteAllText(file, sb.ToString(), new UTF8Encoding(false));
                return file;
            }
            catch { return ""; }
        }

        private static void SnapBuildTokens(SoftwareApp app, List<string> tokens, List<string> keys)
        {
            if (app == null) return;
            try
            {
                foreach (Match m in Regex.Matches(app.Name ?? "", @"[\p{L}\p{N}]+"))
                {
                    string t = m.Value.ToLowerInvariant();
                    if (!IsGenericStrongToken(t)) continue;
                    if (!tokens.Contains(t)) tokens.Add(t);
                }
                string whole = NormKey(app.Name);
                if (whole.Length >= 3 && !IsGenericStopWord(whole) && !keys.Contains(whole)) keys.Add(whole);
            }
            catch { }
            var cand = new List<string>();
            try { if (!string.IsNullOrEmpty(app.InstallLocation)) cand.Add(Path.GetFileName(app.InstallLocation.TrimEnd('\\'))); } catch { }
            try { if (!string.IsNullOrEmpty(app.IconPath)) cand.Add(Path.GetFileNameWithoutExtension(app.IconPath)); } catch { }
            try
            {
                if (!string.IsNullOrEmpty(app.RegistryKeyPath))
                {
                    string[] segs = app.RegistryKeyPath.Split('\\');
                    string leaf = segs.Length > 0 ? segs[segs.Length - 1] : "";
                    if (leaf.Length > 0 && !leaf.StartsWith("{")) cand.Add(leaf);
                }
            }
            catch { }
            foreach (string c in cand)
            {
                string nk = NormKey(c);
                if (nk.Length < 3) continue;
                if (IsGenericStopWord(nk)) continue;
                if (!keys.Contains(nk)) keys.Add(nk);
            }
        }

        private static bool SnapNameHit(string leaf, List<string> tokens, List<string> keys)
        {
            if (string.IsNullOrEmpty(leaf)) return false;
            string dn = NormKey(leaf);
            if (dn.Length < 2) return false;
            foreach (string k in keys) { if (dn == k) return true; }
            foreach (string t in tokens) { if (dn == NormKey(t)) return true; }
            return GenericDirHit(dn, keys, tokens);
        }

        /// <summary>Leftovers after a finished uninstall: rule-based scan plus snapshot diff.</summary>
        public static List<LeftoverItem> ScanLeftoversAfter(SoftwareApp app, UninstallSnapshot snap)
        {
            return ScanLeftoversWithSnapshot(app, snap, false);
        }

        /// <summary>Force clean (no uninstaller): same scan, but the app's own uninstall key counts as a leftover.</summary>
        public static List<LeftoverItem> ScanLeftoversForceClean(SoftwareApp app, UninstallSnapshot snap)
        {
            return ScanLeftoversWithSnapshot(app, snap, true);
        }

        private static List<LeftoverItem> ScanLeftoversWithSnapshot(SoftwareApp app, UninstallSnapshot snap, bool force)
        {
            List<LeftoverItem> res = ScanLeftovers(app);
            if (app == null || snap == null) return res;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (LeftoverItem it in res) { if (!string.IsNullOrEmpty(it.Path)) seen.Add(it.Path); }

            // 1) Registry: entries that existed before the snapshot and are still registered now.
            try
            {
                Dictionary<string, string> now = SnapshotUninstallKeys();
                bool hasOwn = !string.Equals(app.Source, "store", StringComparison.OrdinalIgnoreCase)
                    && !string.IsNullOrEmpty(app.RegistryKeyPath) && !string.IsNullOrEmpty(app.RegistryHive);
                string ownFull = hasOwn ? (app.RegistryHive + "\\" + app.RegistryKeyPath) : "";
                string appLoc = SnapLocNorm(app.InstallLocation);
                foreach (KeyValuePair<string, string> kv in now)
                {
                    if (!snap.RegBefore.ContainsKey(kv.Key)) continue;
                    string nm = "", loc = "";
                    SplitSnapVal(kv.Value, out nm, out loc);
                    bool isOwn = hasOwn && string.Equals(kv.Key, ownFull, StringComparison.OrdinalIgnoreCase);
                    bool sameName = nm.Length > 0 && string.Equals(nm, app.Name ?? "", StringComparison.OrdinalIgnoreCase);
                    bool sameLoc = appLoc.Length >= 4 && loc.Length >= 4 && string.Equals(loc, appLoc, StringComparison.Ordinal);
                    bool add = false; string note = "registry"; bool chk = true;
                    if (isOwn)
                    {
                        if (!force) continue;
                        add = true; note = "registry"; chk = true;
                    }
                    else if (sameLoc && !sameName)
                    {
                        add = true; note = "snapreg"; chk = false;
                    }
                    if (!add || seen.Contains(kv.Key)) continue;
                    var it = new LeftoverItem();
                    it.IsRegistry = true; it.Kind = "registry"; it.Path = kv.Key; it.Note = note; it.MB = 0; it.Checked = chk;
                    res.Add(it); seen.Add(kv.Key);
                }
            }
            catch { }

            // 2) Folders/files: existed before the snapshot, still exist now, name matches the app.
            try
            {
                var tokens = new List<string>();
                var keys = new List<string>();
                SnapBuildTokens(app, tokens, keys);
                if (tokens.Count > 0 || keys.Count > 0)
                {
                    foreach (string root in snap.Roots)
                    {
                        List<string> before;
                        if (!snap.RootChildrenBefore.TryGetValue(root, out before)) continue;
                        foreach (string p in before)
                        {
                            if (string.IsNullOrEmpty(p) || seen.Contains(p) || !PathExists(p)) continue;
                            bool isDir = Directory.Exists(p);
                            bool isLink = false;
                            try { isLink = Native.IsReparse(p); } catch { }
                            if (isLink) continue;
                            string leaf = "";
                            try { leaf = isDir ? Path.GetFileName(p.TrimEnd('\\')) : Path.GetFileNameWithoutExtension(p); } catch { }
                            if (!SnapNameHit(leaf, tokens, keys)) continue;
                            string why = TestTargetSafe(p, true, false, !isDir);
                            if (why != null) continue;
                            var it = new LeftoverItem();
                            it.Path = p; it.Kind = isDir ? "dir" : "file"; it.IsRegistry = false; it.IsLink = false; it.Note = "snapshot"; it.Checked = true;
                            if (isDir) { double b = GetBytes(p); if (b > 0) it.MB = Math.Round(b / 1048576.0, 1); }
                            else { try { it.MB = Math.Round(new FileInfo(p).Length / 1048576.0, 1); } catch { } }
                            res.Add(it); seen.Add(p);
                        }
                    }
                }
            }
            catch { }
            return res;
        }
    }
}
