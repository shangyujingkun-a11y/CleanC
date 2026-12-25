// CleanC DriverStore.cs -- third-party driver package helpers (pnputil based):
// enumerate packages with size / device usage / old-version state, delete and export them.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace CleanC
{
    public static class DriverStore
    {
        // Device setup classes Windows needs during boot; packages of these classes are never
        // deletable from the driver packages page (Hard Disk Controller / storage stack / volumes).
        private static readonly string[] BootCriticalClasses = new string[]
        {
            "SCSIAdapter", "HDC", "Volume", "VolumeSnapshot"
        };

        public static bool IsBootCriticalClass(string cls)
        {
            if (string.IsNullOrEmpty(cls)) return false;
            foreach (string c in BootCriticalClasses)
            {
                if (string.Equals(c, cls, StringComparison.OrdinalIgnoreCase)) return true;
            }
            return false;
        }

        // ------------------------------------------------------------ enumeration

        /// <summary>
        /// Enumerate all OEM driver packages with device associations (one pnputil call), detect
        /// old versions inside each original-INF family, resolve the FileRepository folder and size.
        /// </summary>
        public static List<DriverPackage> Enumerate()
        {
            List<DriverPackage> list = new List<DriverPackage>();
            List<List<string>> rows = new List<List<string>>();
            Dictionary<string, int> col = null;
            try
            {
                int rc;
                string text = Engine.RunCapture("pnputil.exe", "/enum-drivers /devices /format csv", 60000, out rc);
                if (string.IsNullOrEmpty(text)) return list;
                string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
                foreach (string raw in lines)
                {
                    if (raw.Trim().Length == 0) continue;
                    List<string> f = SplitCsv(raw);
                    if (f.Count == 0) continue;
                    if (col == null)
                    {
                        col = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                        for (int i = 0; i < f.Count; i++)
                        {
                            string name = (f[i] ?? "").Trim();
                            if (name.Length > 0 && !col.ContainsKey(name)) col[name] = i;
                        }
                        continue;
                    }
                    rows.Add(f);
                }
            }
            catch { }
            if (col == null) return list;

            Dictionary<string, DriverPackage> byPub = new Dictionary<string, DriverPackage>(StringComparer.OrdinalIgnoreCase);
            foreach (List<string> f in rows)
            {
                string pub = Field(f, col, "DriverName");
                string orig = Field(f, col, "OriginalName");
                if (pub.Length == 0 || orig.Length == 0) continue;
                DriverPackage p = new DriverPackage();
                p.PublishedName = pub.ToLowerInvariant();
                p.OriginalName = orig.ToLowerInvariant();
                p.Provider = Field(f, col, "ProviderName");
                p.ClassName = Field(f, col, "ClassName");
                p.ClassGuid = Field(f, col, "ClassGuid");
                p.ExtensionId = Field(f, col, "ExtensionId");
                p.RawVersion = Field(f, col, "DriverVersion");
                p.Signer = Field(f, col, "SignerName");
                p.CatalogAttr = Field(f, col, "CatalogAttributes");
                p.WhcpVersion = Field(f, col, "WhcpVersion");
                ParseVersion(p);
                p.Blocked = IsBootCriticalClass(p.ClassName);
                byPub[p.PublishedName] = p;
                list.Add(p);
            }
            foreach (List<string> f in rows)
            {
                string pub = Field(f, col, "DriverName");
                string orig = Field(f, col, "OriginalName");
                string dev = Field(f, col, "Device");
                if (pub.Length == 0 || orig.Length > 0 || dev.Length == 0) continue;
                DriverPackage p;
                if (!byPub.TryGetValue(pub, out p)) continue;
                string desc = Field(f, col, "DeviceDescription");
                if (desc.Length == 0) desc = dev;
                string st = Field(f, col, "DeviceStatus");
                string prob = Field(f, col, "ProblemCode");
                string line = desc;
                if (st.Length > 0) line += " [" + st + "]";
                if (prob.Length > 0) line += " (" + prob + ")";
                p.Devices.Add(line);
                if (string.Equals(st, "Started", StringComparison.OrdinalIgnoreCase)) p.StartedDevices++;
            }
            foreach (DriverPackage p in list)
            {
                p.InUse = p.Devices.Count > 0;
            }
            MarkOld(list);
            MapFolders(list);
            return list;
        }

        private static void ParseVersion(DriverPackage p)
        {
            string raw = p.RawVersion ?? "";
            string datePart = "";
            string verPart = "";
            int sp = raw.IndexOf(' ');
            if (sp > 0)
            {
                datePart = raw.Substring(0, sp).Trim();
                verPart = raw.Substring(sp + 1).Trim();
            }
            else
            {
                verPart = raw.Trim();
            }
            p.Version = verPart;
            DateTime dt;
            if (DateTime.TryParseExact(datePart, "MM/dd/yyyy", CultureInfo.InvariantCulture, DateTimeStyles.None, out dt))
            {
                p.DateTicks = dt.Ticks;
                p.Date = dt.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            }
            else
            {
                p.Date = datePart;
                p.DateTicks = 0;
            }
        }

        // ------------------------------------------------------------ old version detection

        private static int[] VerNums(string ver)
        {
            int[] nums = new int[4];
            string[] parts = (ver ?? "").Split('.');
            for (int i = 0; i < 4 && i < parts.Length; i++)
            {
                int v;
                if (int.TryParse(parts[i].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out v)) nums[i] = v;
            }
            return nums;
        }

        private static int ComparePkg(DriverPackage x, DriverPackage y)
        {
            // Windows ranks driver packages by DriverVer: the date is compared first, then the version.
            if (x.DateTicks != y.DateTicks) return x.DateTicks < y.DateTicks ? -1 : 1;
            int[] a = VerNums(x.Version);
            int[] b = VerNums(y.Version);
            for (int i = 0; i < 4; i++)
            {
                if (a[i] != b[i]) return a[i] < b[i] ? -1 : 1;
            }
            return 0;
        }

        /// <summary>Within one OriginalName family every package older than the newest one is "old".</summary>
        private static void MarkOld(List<DriverPackage> list)
        {
            Dictionary<string, List<DriverPackage>> groups = new Dictionary<string, List<DriverPackage>>(StringComparer.OrdinalIgnoreCase);
            foreach (DriverPackage p in list)
            {
                List<DriverPackage> g;
                if (!groups.TryGetValue(p.OriginalName, out g))
                {
                    g = new List<DriverPackage>();
                    groups[p.OriginalName] = g;
                }
                g.Add(p);
            }
            foreach (KeyValuePair<string, List<DriverPackage>> kv in groups)
            {
                if (kv.Value.Count < 2) continue;
                DriverPackage newest = kv.Value[0];
                foreach (DriverPackage p in kv.Value)
                {
                    if (ComparePkg(p, newest) > 0) newest = p;
                }
                foreach (DriverPackage p in kv.Value)
                {
                    if (p == newest) continue;
                    if (ComparePkg(p, newest) < 0) p.IsOld = true;
                }
            }
        }

        // ------------------------------------------------------------ folder mapping and size

        /// <summary>
        /// The published INF (Windows\INF\oemNN.inf) is byte-identical to the INF stored inside
        /// DriverStore\FileRepository\&lt;orig&gt;_&lt;arch&gt;_&lt;hash&gt;\, so the folder is found by content.
        /// </summary>
        private static void MapFolders(List<DriverPackage> list)
        {
            string win = Environment.GetEnvironmentVariable("WINDIR");
            if (string.IsNullOrEmpty(win)) win = "C:\\Windows";
            string repo = Path.Combine(win, "System32\\DriverStore\\FileRepository");
            string infDir = Path.Combine(win, "INF");
            Dictionary<string, List<string>> byBase = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (!Directory.Exists(repo)) return;
                foreach (string d in Directory.GetDirectories(repo))
                {
                    string leaf = Path.GetFileName(d);
                    int k = leaf.IndexOf(".inf_", StringComparison.OrdinalIgnoreCase);
                    if (k <= 0) continue;
                    string baseName = leaf.Substring(0, k + 4).ToLowerInvariant();
                    List<string> l;
                    if (!byBase.TryGetValue(baseName, out l))
                    {
                        l = new List<string>();
                        byBase[baseName] = l;
                    }
                    l.Add(d);
                }
            }
            catch { }
            foreach (DriverPackage p in list)
            {
                List<string> cands;
                if (!byBase.TryGetValue(p.OriginalName, out cands) || cands.Count == 0) continue;
                string oemInf = Path.Combine(infDir, p.PublishedName);
                string chosen = "";
                foreach (string c in cands)
                {
                    string f = Path.Combine(c, p.OriginalName);
                    if (FilesEqual(oemInf, f))
                    {
                        chosen = c;
                        break;
                    }
                }
                if (chosen.Length == 0 && cands.Count == 1)
                {
                    if (File.Exists(Path.Combine(cands[0], p.OriginalName))) chosen = cands[0];
                }
                if (chosen.Length == 0) continue;
                p.Folder = chosen;
                double bytes = Engine.GetBytes(chosen);
                p.SizeBytes = bytes > 0 ? (long)Math.Round(bytes) : 0;
            }
        }

        private static bool FilesEqual(string a, string b)
        {
            try
            {
                FileInfo fa = new FileInfo(a);
                FileInfo fb = new FileInfo(b);
                if (!fa.Exists || !fb.Exists || fa.Length != fb.Length) return false;
                using (FileStream sa = fa.OpenRead())
                using (FileStream sb = fb.OpenRead())
                {
                    byte[] ba = new byte[8192];
                    byte[] bb = new byte[8192];
                    while (true)
                    {
                        int na = sa.Read(ba, 0, ba.Length);
                        int nb = sb.Read(bb, 0, bb.Length);
                        if (na != nb) return false;
                        if (na == 0) return true;
                        for (int i = 0; i < na; i++)
                        {
                            if (ba[i] != bb[i]) return false;
                        }
                    }
                }
            }
            catch { return false; }
        }

        // ------------------------------------------------------------ operations

        /// <summary>pnputil /delete-driver &lt;oemNN.inf&gt; [/force]; force is required when in use.</summary>
        public static bool DeletePackage(string publishedName, bool force, out string output)
        {
            int rc = -1;
            output = "";
            try
            {
                string args = "/delete-driver \"" + publishedName + "\"";
                if (force) args += " /force";
                output = Engine.RunCapture("pnputil.exe", args, 180000, out rc);
            }
            catch (Exception ex) { output = ex.Message; return false; }
            return rc == 0;
        }

        /// <summary>pnputil /export-driver &lt;oemNN.inf&gt; &lt;dir&gt; (flat copy of the package files).</summary>
        public static bool ExportPackage(string publishedName, string targetDir, out string output)
        {
            int rc = -1;
            output = "";
            try
            {
                if (!Directory.Exists(targetDir)) Directory.CreateDirectory(targetDir);
                string args = "/export-driver \"" + publishedName + "\" \"" + targetDir + "\"";
                output = Engine.RunCapture("pnputil.exe", args, 180000, out rc);
            }
            catch (Exception ex) { output = ex.Message; return false; }
            return rc == 0;
        }

        /// <summary>pnputil /add-driver &lt;folder&gt;\*.inf /install -- restore a package exported to a backup folder.</summary>
        public static bool AddPackage(string folder, out string output)
        {
            output = "";
            try
            {
                if (string.IsNullOrEmpty(folder) || !Directory.Exists(folder)) { output = "missing folder: " + folder; return false; }
                if (Directory.GetFiles(folder, "*.inf").Length == 0) { output = "no .inf in " + folder; return false; }
            }
            catch (Exception ex) { output = ex.Message; return false; }
            return AddDriver(Path.Combine(folder, "*.inf"), out output);
        }

        /// <summary>pnputil /add-driver &lt;file.inf&gt; /install -- install or update a driver from any INF file.</summary>
        public static bool AddInf(string infPath, out string output)
        {
            output = "";
            try
            {
                if (string.IsNullOrEmpty(infPath) || !File.Exists(infPath)) { output = "missing file: " + infPath; return false; }
            }
            catch (Exception ex) { output = ex.Message; return false; }
            return AddDriver(infPath, out output);
        }

        private static bool AddDriver(string infArg, out string output)
        {
            int rc = -1;
            output = "";
            try
            {
                string args = "/add-driver \"" + infArg + "\" /install";
                output = Engine.RunCapture("pnputil.exe", args, 180000, out rc);
            }
            catch (Exception ex) { output = ex.Message; return false; }
            // 259 (ERROR_NO_MORE_ITEMS): package was added but no device needed it (already up to date);
            // 3010 (ERROR_SUCCESS_REBOOT_REQUIRED): added, reboot to finish. Both are successes.
            return rc == 0 || rc == 259 || rc == 3010;
        }

        // ------------------------------------------------------------ system restore point

        /// <summary>Whether a restore point can be created here (system protection on, SR service not disabled).</summary>
        public static bool CanCreateRestorePoint(out string reason)
        {
            reason = "";
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Policies\Microsoft\Windows NT\SystemRestore"))
                {
                    if (k != null && Convert.ToInt32(k.GetValue("DisableSR", 0)) == 1) { reason = "system protection disabled by policy"; return false; }
                }
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore"))
                {
                    if (k != null && Convert.ToInt32(k.GetValue("DisableSR", 0)) == 1) { reason = "system protection disabled"; return false; }
                }
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Services\SR"))
                {
                    if (k != null && Convert.ToInt32(k.GetValue("Start", 3)) == 4) { reason = "system restore service disabled"; return false; }
                }
            }
            catch { }
            return true;
        }

        /// <summary>
        /// Create a system restore point via Checkpoint-Computer. The once-per-day throttle
        /// (SystemRestorePointCreationFrequency) is temporarily zeroed and restored afterwards.
        /// </summary>
        public static bool CreateRestorePoint(string description, out string output)
        {
            int rc = -1;
            output = "";
            string reason;
            if (!CanCreateRestorePoint(out reason)) { output = reason; return false; }
            string rsKey = @"SOFTWARE\Microsoft\Windows NT\CurrentVersion\SystemRestore";
            bool hadFreq = false;
            object oldFreq = null;
            try
            {
                using (RegistryKey k = Registry.LocalMachine.OpenSubKey(rsKey, true))
                {
                    if (k != null)
                    {
                        oldFreq = k.GetValue("SystemRestorePointCreationFrequency");
                        hadFreq = oldFreq != null;
                        if (!hadFreq || Convert.ToInt32(oldFreq) != 0) k.SetValue("SystemRestorePointCreationFrequency", 0, RegistryValueKind.DWord);
                    }
                }
            }
            catch { }
            try
            {
                string desc = (description ?? "CleanC").Replace("'", "").Replace("\"", "");
                if (desc.Length > 200) desc = desc.Substring(0, 200);
                // errors go to stderr normally; print them to stdout so RunCapture returns the reason
                string ps = "$ErrorActionPreference='Stop'; try { Checkpoint-Computer -Description '" + desc + "' -RestorePointType 'MODIFY_SETTINGS' -ErrorAction Stop } catch { Write-Output ('ERROR: ' + $_.Exception.Message); exit 1 }";
                output = Engine.RunCapture("powershell.exe", "-NoProfile -NonInteractive -ExecutionPolicy Bypass -Command \"" + ps + "\"", 300000, out rc);
            }
            catch (Exception ex) { output = ex.Message; }
            finally
            {
                try
                {
                    using (RegistryKey k = Registry.LocalMachine.OpenSubKey(rsKey, true))
                    {
                        if (k != null)
                        {
                            if (hadFreq) k.SetValue("SystemRestorePointCreationFrequency", oldFreq, RegistryValueKind.DWord);
                            else k.DeleteValue("SystemRestorePointCreationFrequency", false);
                        }
                    }
                }
                catch { }
            }
            return rc == 0;
        }

        /// <summary>Last non-empty output line, trimmed -- pnputil prints the actual reason last.</summary>
        public static string LastLine(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string[] lines = text.Replace("\r\n", "\n").Replace('\r', '\n').Split('\n');
            for (int i = lines.Length - 1; i >= 0; i--)
            {
                string s = lines[i].Trim();
                if (s.Length == 0) continue;
                if (s.Length > 160) s = s.Substring(0, 160) + "...";
                return s;
            }
            return "";
        }

        // ------------------------------------------------------------ CSV helpers

        private static List<string> SplitCsv(string line)
        {
            List<string> f = new List<string>();
            StringBuilder cur = new StringBuilder();
            bool inQ = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (inQ)
                {
                    if (ch == '"')
                    {
                        if (i + 1 < line.Length && line[i + 1] == '"') { cur.Append('"'); i++; }
                        else inQ = false;
                    }
                    else cur.Append(ch);
                }
                else if (ch == '"') inQ = true;
                else if (ch == ',') { f.Add(cur.ToString()); cur.Length = 0; }
                else cur.Append(ch);
            }
            f.Add(cur.ToString());
            return f;
        }

        private static string Field(List<string> row, Dictionary<string, int> col, string name)
        {
            int i;
            if (!col.TryGetValue(name, out i)) return "";
            if (i < 0 || i >= row.Count) return "";
            return (row[i] ?? "").Trim();
        }
    }
}
