// CleanC SelfUpdate.cs -- download, validate, and apply GitHub release updates.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace CleanC
{
    public static class SelfUpdate
    {
        private const string TempPrefix = "CleanC-update-";

        public static string QuoteArg(string s)
        {
            if (s == null) return "\"\"";
            if (s.Length > 0 && s.IndexOfAny(new char[] { ' ', '\t', '"' }) < 0) return s;
            StringBuilder sb = new StringBuilder();
            sb.Append('"');
            int bs = 0;
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (c == '\\') { bs++; continue; }
                if (c == '"')
                {
                    sb.Append('\\', bs * 2 + 1);
                    sb.Append('"');
                    bs = 0;
                    continue;
                }
                if (bs > 0) { sb.Append('\\', bs); bs = 0; }
                sb.Append(c);
            }
            if (bs > 0) sb.Append('\\', bs * 2);
            sb.Append('"');
            return sb.ToString();
        }

        private static string SafeName(string s)
        {
            if (string.IsNullOrEmpty(s)) return "update";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                if (char.IsLetterOrDigit(c) || c == '.' || c == '-' || c == '_') sb.Append(c);
            }
            return sb.Length > 0 ? sb.ToString() : "update";
        }

        public static string CreateTempRoot(string tag)
        {
            return Path.Combine(Path.GetTempPath(), TempPrefix + SafeName(tag) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
        }

        public static void DownloadZip(string url, string dest, string currentVersion, Action<int> progress)
        {
            UpdateChecker.EnableTls();
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            string ver = (currentVersion ?? "").Trim().TrimStart('v', 'V');
            req.UserAgent = "CleanC/" + (ver.Length > 0 ? ver : "unknown");
            req.Timeout = 15000;
            req.ReadWriteTimeout = 30000;
            req.AllowAutoRedirect = true;
            using (WebResponse resp = req.GetResponse())
            using (Stream src = resp.GetResponseStream())
            using (FileStream dst = new FileStream(dest, FileMode.Create, FileAccess.Write, FileShare.None))
            {
                long total = resp.ContentLength;
                byte[] buf = new byte[65536];
                long got = 0;
                int last = -1;
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    dst.Write(buf, 0, n);
                    got += n;
                    if (total > 0)
                    {
                        int pct = (int)(got * 100 / total);
                        if (pct > 100) pct = 100;
                        if (pct != last)
                        {
                            last = pct;
                            if (progress != null) { try { progress(pct); } catch { } }
                        }
                    }
                }
            }
            if (progress != null) { try { progress(100); } catch { } }
        }

        public static string Sha256File(string path)
        {
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (SHA256 sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(fs);
                StringBuilder sb = new StringBuilder();
                for (int i = 0; i < hash.Length; i++) sb.Append(hash[i].ToString("x2", CultureInfo.InvariantCulture));
                return sb.ToString();
            }
        }

        public static void VerifyZip(string zipPath, UpdateInfo info)
        {
            if (info == null) throw new InvalidDataException("missing release info");
            if (!File.Exists(zipPath)) throw new FileNotFoundException("update zip missing", zipPath);
            FileInfo fi = new FileInfo(zipPath);
            if (fi.Length <= 0) throw new InvalidDataException("update zip is empty");
            if (info.ZipSize > 0 && fi.Length != info.ZipSize)
                throw new InvalidDataException("zip size mismatch: expected " + info.ZipSize.ToString(CultureInfo.InvariantCulture) + ", got " + fi.Length.ToString(CultureInfo.InvariantCulture));
            string expected = (info.ZipDigest ?? "").Trim();
            if (expected.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)) expected = expected.Substring(7).Trim();
            if (expected.Length > 0)
            {
                string actual = Sha256File(zipPath);
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("zip digest mismatch");
            }
        }

        public static void ExtractZip(string zipPath, string destDir)
        {
            string root = Path.GetFullPath(destDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            Directory.CreateDirectory(root);
            string rootPrefix = root + Path.DirectorySeparatorChar;
            using (FileStream fs = new FileStream(zipPath, FileMode.Open, FileAccess.Read, FileShare.Read))
            using (ZipArchive zip = new ZipArchive(fs, ZipArchiveMode.Read))
            {
                foreach (ZipArchiveEntry entry in zip.Entries)
                {
                    string name = entry.FullName.Replace('/', Path.DirectorySeparatorChar);
                    if (string.IsNullOrEmpty(name)) continue;
                    string full = Path.GetFullPath(Path.Combine(root, name));
                    if (!full.StartsWith(rootPrefix, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("unsafe zip entry: " + entry.FullName);
                    if (name.EndsWith(Path.DirectorySeparatorChar.ToString()))
                    {
                        Directory.CreateDirectory(full);
                        continue;
                    }
                    string parent = Path.GetDirectoryName(full);
                    if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                    using (Stream src = entry.Open())
                    using (FileStream dst = new FileStream(full, FileMode.Create, FileAccess.Write, FileShare.None))
                    {
                        byte[] buf = new byte[65536];
                        int n;
                        while ((n = src.Read(buf, 0, buf.Length)) > 0) dst.Write(buf, 0, n);
                    }
                }
            }
        }

        public static void ValidateExtracted(string dir, string expectedTag)
        {
            if (!Directory.Exists(dir)) throw new InvalidDataException("update folder missing");
            if (!File.Exists(Path.Combine(dir, "CleanC.exe"))) throw new InvalidDataException("CleanC.exe missing in update");
            string vf = Path.Combine(dir, "version.txt");
            if (!File.Exists(vf)) throw new InvalidDataException("version.txt missing in update");
            string ver = File.ReadAllText(vf).Trim();
            if (!string.Equals(ver, (expectedTag ?? "").Trim(), StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException("update version mismatch: expected " + expectedTag + ", got " + ver);
        }

        public static Process StartApplyHelper(string targetDir, string newDir, string tempRoot, int oldPid)
        {
            string args = "-ApplyUpdate " + oldPid.ToString(CultureInfo.InvariantCulture)
                + " " + QuoteArg(targetDir) + " " + QuoteArg(newDir) + " " + QuoteArg(tempRoot);
            ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(newDir, "CleanC.exe"), args);
            psi.WorkingDirectory = newDir;
            psi.UseShellExecute = false;
            return Process.Start(psi);
        }

        private static void AppendLog(string message)
        {
            try
            {
                string dir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CleanC");
                Directory.CreateDirectory(dir);
                File.AppendAllText(Path.Combine(dir, "update.log"), DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + " " + message + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        private static string ReadVersion(string path)
        {
            try { if (File.Exists(path)) return File.ReadAllText(path).Trim(); } catch { }
            return "";
        }

        private static string UiText(string dir, string key, string fallback, string arg)
        {
            try
            {
                object ui = Json.ParseFile(Path.Combine(dir, "ui-text.json"));
                object cur = ui;
                foreach (string part in key.Split('.'))
                {
                    Dictionary<string, object> d = cur as Dictionary<string, object>;
                    if (d == null) { cur = null; break; }
                    object v;
                    if (!d.TryGetValue(part, out v)) { cur = null; break; }
                    cur = v;
                }
                if (cur != null)
                {
                    string txt = Json.ToStr(cur);
                    txt = System.Text.RegularExpressions.Regex.Replace(txt, "(?<!\\r)\\n", "\\r\\n");
                    if (arg != null) txt = string.Format(txt, arg);
                    return txt;
                }
            }
            catch { }
            return arg != null ? fallback.Replace("{0}", arg) : fallback;
        }

        private static void CopyDirectory(string srcDir, string dstDir)
        {
            Directory.CreateDirectory(dstDir);
            string[] files = Directory.GetFiles(srcDir, "*", SearchOption.AllDirectories);
            string srcRoot = Path.GetFullPath(srcDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            for (int i = 0; i < files.Length; i++)
            {
                string src = files[i];
                string rel = src.Substring(srcRoot.Length).TrimStart('\\', '/');
                string dst = Path.Combine(dstDir, rel);
                string parent = Path.GetDirectoryName(dst);
                if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                File.Copy(src, dst, true);
            }
        }

        private static void Rollback(string targetDir, string backupDir, List<string> addedFiles)
        {
            if (addedFiles != null)
            {
                for (int i = 0; i < addedFiles.Count; i++)
                {
                    try
                    {
                        string p = Path.Combine(targetDir, addedFiles[i]);
                        if (File.Exists(p)) File.Delete(p);
                    }
                    catch { }
                }
            }
            CopyDirectory(backupDir, targetDir);
        }

        private static void PruneBackups(int keep)
        {
            try
            {
                string baseDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "CleanC", "backup");
                if (!Directory.Exists(baseDir)) return;
                List<string> dirs = new List<string>(Directory.GetDirectories(baseDir));
                dirs.Sort(delegate(string a, string b)
                {
                    return Directory.GetLastWriteTimeUtc(b).CompareTo(Directory.GetLastWriteTimeUtc(a));
                });
                for (int i = keep; i < dirs.Count; i++)
                {
                    try { Directory.Delete(dirs[i], true); } catch { }
                }
            }
            catch { }
        }

        private static bool IsUnder(string child, string parent)
        {
            string c = Path.GetFullPath(child).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            string p = Path.GetFullPath(parent).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            return c.Length > p.Length && c.StartsWith(p + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
        }

        public static int ApplyUpdate(string oldPidText, string targetDir, string newDir, string tempRoot)
        {
            return ApplyUpdateCore(oldPidText, targetDir, newDir, tempRoot, true, true);
        }

        public static int ApplyUpdateCore(string oldPidText, string targetDir, string newDir, string tempRoot, bool showErrorUi, bool launchTarget)
        {
            string target = "";
            string nd = "";
            string tr = "";
            try
            {
                int pid;
                if (!int.TryParse(oldPidText, out pid)) throw new ArgumentException("bad old pid");
                try
                {
                    Process old = Process.GetProcessById(pid);
                    if (old.Id == Process.GetCurrentProcess().Id) throw new InvalidOperationException("helper pid mismatch");
                    bool exited = old.WaitForExit(60000);
                    old.Dispose();
                    if (!exited) throw new TimeoutException("previous CleanC process did not exit");
                }
                catch (ArgumentException) { }

                target = Path.GetFullPath(targetDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                nd = Path.GetFullPath(newDir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                tr = Path.GetFullPath(tempRoot).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                if (!Directory.Exists(target)) throw new DirectoryNotFoundException("target dir missing");
                if (!Directory.Exists(nd)) throw new DirectoryNotFoundException("new dir missing");
                if (!File.Exists(Path.Combine(target, "CleanC.exe"))) throw new FileNotFoundException("target CleanC.exe missing");
                if (!File.Exists(Path.Combine(nd, "CleanC.exe"))) throw new FileNotFoundException("new CleanC.exe missing");
                string newVer = ReadVersion(Path.Combine(nd, "version.txt"));
                if (newVer.Length == 0) throw new InvalidDataException("new version.txt missing");
                if (!IsUnder(nd, tr)) throw new InvalidDataException("update folder outside temp root");
                if (string.Equals(target, nd, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException("target equals update folder");
                if (IsUnder(tr, target) || IsUnder(target, tr)) throw new InvalidDataException("temp/target overlap");
                string oldVer = ReadVersion(Path.Combine(target, "version.txt"));
                if (oldVer.Length == 0) oldVer = "unknown";

                string localApp = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
                if (string.IsNullOrEmpty(localApp)) localApp = Path.GetTempPath();
                string backupRoot = Path.Combine(localApp, "CleanC", "backup");
                string backupDir = Path.Combine(backupRoot, SafeName(oldVer) + "-" + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
                Directory.CreateDirectory(backupRoot);
                CopyDirectory(target, backupDir);
                if (!File.Exists(Path.Combine(backupDir, "CleanC.exe"))) throw new IOException("backup did not contain CleanC.exe");

                List<string> added = new List<string>();
                bool changed = false;
                try
                {
                    string[] files = Directory.GetFiles(nd, "*", SearchOption.AllDirectories);
                    string ndRoot = nd;
                    for (int i = 0; i < files.Length; i++)
                    {
                        string src = files[i];
                        string rel = src.Substring(ndRoot.Length).TrimStart('\\', '/');
                        string dst = Path.Combine(target, rel);
                        string parent = Path.GetDirectoryName(dst);
                        if (!string.IsNullOrEmpty(parent)) Directory.CreateDirectory(parent);
                        bool existed = File.Exists(dst);
                        changed = true;
                        File.Copy(src, dst, true);
                        if (!existed) added.Add(rel);
                        long sl = new FileInfo(src).Length;
                        if (new FileInfo(dst).Length != sl) throw new IOException("copy size mismatch: " + rel);
                    }
                    if (!string.Equals(ReadVersion(Path.Combine(target, "version.txt")), newVer, StringComparison.OrdinalIgnoreCase))
                        throw new IOException("version verify failed after copy");
                    if (launchTarget)
                    {
                        ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(target, "CleanC.exe"), "-UpdateCleanup " + QuoteArg(tr));
                        psi.WorkingDirectory = target;
                        psi.UseShellExecute = false;
                        Process.Start(psi);
                    }
                }
                catch
                {
                    if (changed)
                    {
                        try
                        {
                            Rollback(target, backupDir, added);
                            AppendLog("rolled back failed update; backup=" + backupDir);
                        }
                        catch (Exception rex)
                        {
                            AppendLog("rollback FAILED: " + rex.Message + " backup=" + backupDir);
                            throw new Exception("update failed and rollback failed: " + rex.Message);
                        }
                    }
                    throw;
                }
                AppendLog("updated " + oldVer + " -> " + newVer + " backup=" + backupDir);
                PruneBackups(3);
                return 0;
            }
            catch (Exception ex)
            {
                AppendLog("apply failed: " + ex.Message);
                if (showErrorUi)
                {
                    string msg = UiText(nd, "settings.applyFailed", "CleanC update failed; previous version was kept.\r\n\r\n{0}", ex.Message);
                    try { MessageBox.Show(msg, "CleanC", MessageBoxButtons.OK, MessageBoxIcon.Error); } catch { }
                }
                if (launchTarget && target.Length > 0)
                {
                    try
                    {
                        if (File.Exists(Path.Combine(target, "CleanC.exe")))
                        {
                            ProcessStartInfo psi = new ProcessStartInfo(Path.Combine(target, "CleanC.exe"));
                            psi.WorkingDirectory = target;
                            psi.UseShellExecute = false;
                            Process.Start(psi);
                        }
                    }
                    catch { }
                }
                return 1;
            }
        }

        public static void StartCleanup(string dir)
        {
            try
            {
                if (string.IsNullOrEmpty(dir)) return;
                string full = Path.GetFullPath(dir).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string temp = Path.GetTempPath();
                if (!IsUnder(full, temp)) return;
                if (!Path.GetFileName(full).StartsWith(TempPrefix, StringComparison.OrdinalIgnoreCase)) return;
                ThreadPool.QueueUserWorkItem(delegate(object state)
                {
                    for (int i = 0; i < 40; i++)
                    {
                        try { if (Directory.Exists(full)) Directory.Delete(full, true); } catch { }
                        if (!Directory.Exists(full)) return;
                        Thread.Sleep(250);
                    }
                });
            }
            catch { }
        }

        public static void CleanupStale()
        {
            try
            {
                string temp = Path.GetTempPath();
                string[] dirs = Directory.GetDirectories(temp, TempPrefix + "*");
                for (int i = 0; i < dirs.Length; i++)
                {
                    try
                    {
                        if ((DateTime.Now - Directory.GetLastWriteTime(dirs[i])).TotalHours >= 24)
                            Directory.Delete(dirs[i], true);
                    }
                    catch { }
                }
            }
            catch { }
        }
    }
}
