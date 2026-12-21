// CleanC Engine2.cs -- catalogs, shader items, software profiles, installed apps, drives.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace CleanC
{
    public static partial class Engine
    {
        // ------------------------------------------------------------ json -> model

        public static int IntValue(object v, int def)
        {
            if (v == null) return def;
            if (v is double) return (int)Math.Truncate((double)v);
            if (v is bool) return ((bool)v) ? 1 : 0;
            if (v is string)
            {
                int n;
                if (int.TryParse(((string)v).Trim(), out n)) return n;
            }
            return def;
        }

        public static Rule RuleFromJson(Dictionary<string, object> j)
        {
            var r = new Rule();
            r.Raw = j;
            r.Id = Json.Str(j, "id", "");
            r.Category = Json.HasKey(j, "category") ? Json.Str(j, "category", "") : "system";
            r.Risk = Json.HasKey(j, "risk") ? Json.Str(j, "risk", "") : "safe";
            r.Enabled = Json.HasKey(j, "enabled") ? !Json.IsFalse(j, "enabled") : true;
            if (Json.HasKey(j, "defaultCheck")) r.DefaultCheck = Json.IsTrue(j, "defaultCheck");
            else r.DefaultCheck = (r.Risk == "safe");
            r.Type = Json.Str(j, "type", "");
            r.Path = Json.Str(j, "path", "");
            r.Filter = Json.Str(j, "filter", "");
            r.Detail = Json.Str(j, "detail", "");
            r.Pattern = Json.Str(j, "pattern", "");
            r.Desc = Json.Str(j, "desc", "");
            if (string.IsNullOrEmpty(r.Desc)) r.Desc = r.Id;
            r.Recurse = Json.IsTrue(j, "recurse");
            r.AllowJunction = Json.IsTrue(j, "allowJunction");
            r.AllowOtherDrives = Json.IsTrue(j, "allowOtherDrives");
            r.ResetBase = Json.IsTrue(j, "resetBase");
            r.Keep = 1;
            if (Json.HasKey(j, "keep"))
            {
                object kv;
                if (j.TryGetValue("keep", out kv) && Json.IsTruthyValue(kv))
                {
                    r.HasKeep = true;
                    r.Keep = IntValue(kv, 1);
                }
            }
            if (Json.HasKey(j, "paths"))
            {
                var pl = new List<string>();
                foreach (string p in Json.StrList(j, "paths")) { if (!string.IsNullOrEmpty(p)) pl.Add(p); }
                r.Paths = pl;
            }
            return r;
        }

        public static List<Rule> LoadRules(string defaultFile, string localFile, object defaultObj)
        {
            var rules = new List<Rule>();
            var index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            string[] files = new string[] { defaultFile, localFile };
            foreach (string f in files)
            {
                if (string.IsNullOrEmpty(f)) continue;
                bool isLocal = (f == localFile);
                object obj = null;
                if (!isLocal && defaultObj != null) obj = defaultObj;
                else
                {
                    if (!File.Exists(f)) continue;
                    string raw;
                    try { raw = File.ReadAllText(f); } catch { continue; }
                    if (string.IsNullOrEmpty(raw)) continue;
                    try { obj = Json.Parse(raw); } catch { continue; }
                }
                if (obj == null) continue;
                List<object> list;
                var dict = obj as Dictionary<string, object>;
                if (dict != null && dict.ContainsKey("rules")) list = Json.Arr(dict, "rules");
                else if (dict != null) { list = new List<object>(); list.Add(dict); }
                else
                {
                    var arr = obj as List<object>;
                    list = arr ?? new List<object>();
                }
                foreach (object o in list)
                {
                    var rd = o as Dictionary<string, object>;
                    if (rd == null) continue;
                    Rule r = RuleFromJson(rd);
                    if (string.IsNullOrEmpty(r.Id)) continue;
                    int at;
                    if (index.TryGetValue(r.Id, out at))
                    {
                        if (isLocal) rules[at] = r;
                        // default duplicates are ignored
                    }
                    else
                    {
                        index[r.Id] = rules.Count;
                        rules.Add(r);
                    }
                }
            }
            return rules;
        }

        public static Catalog LoadCatalog(string defaultFile, string localFile)
        {
            var cat = new Catalog();
            object defObj = null;
            if (!string.IsNullOrEmpty(defaultFile) && File.Exists(defaultFile))
            {
                try
                {
                    string raw = File.ReadAllText(defaultFile);
                    defObj = Json.Parse(raw);
                    var d = defObj as Dictionary<string, object>;
                    if (d != null && d.ContainsKey("categories"))
                    {
                        foreach (object c in Json.Arr(d, "categories"))
                        {
                            var cd = c as Dictionary<string, object>;
                            if (cd != null) { cat.Categories.Add(cd); continue; }
                            string nm = Json.ToStr(c);
                            if (nm.Length == 0) continue;
                            var k = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                            k["id"] = nm; k["name"] = nm; k["desc"] = "";
                            cat.Categories.Add(k);
                        }
                    }
                }
                catch { }
            }
            cat.Rules = LoadRules(defaultFile, localFile, defObj);
            return cat;
        }

        public static List<ShaderItem> LoadShaderItems(string file)
        {
            var res = new List<ShaderItem>();
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return res;
            string raw = "";
            try { raw = File.ReadAllText(file); } catch { return res; }
            if (string.IsNullOrEmpty(raw)) return res;
            object obj = null;
            try { obj = Json.Parse(raw); } catch { return res; }
            if (obj == null) return res;
            List<object> list;
            var dict = obj as Dictionary<string, object>;
            if (dict != null && dict.ContainsKey("items")) list = Json.Arr(dict, "items");
            else if (dict != null) { list = new List<object>(); list.Add(dict); }
            else list = (obj as List<object>) ?? new List<object>();
            foreach (object o in list)
            {
                var it = o as Dictionary<string, object>;
                if (it == null) continue;
                string id = Json.Str(it, "id", "");
                if (string.IsNullOrEmpty(id)) continue;
                var s = new ShaderItem();
                s.Id = id;
                string name = Json.HasKey(it, "name") ? Json.Str(it, "name", "") : "";
                string rawPath = Json.HasKey(it, "path") ? Json.Str(it, "path", "") : "";
                if (string.IsNullOrEmpty(name) && !string.IsNullOrEmpty(rawPath))
                {
                    try { name = Path.GetFileName(Environment.ExpandEnvironmentVariables(rawPath).TrimEnd('\\')); } catch { name = ""; }
                }
                if (string.IsNullOrEmpty(name)) name = Json.Str(it, "desc", "");
                s.Name = name;
                s.Desc = Json.HasKey(it, "desc") ? Json.Str(it, "desc", "") : name;
                s.Detail = Json.HasKey(it, "detail") ? Json.Str(it, "detail", "") : "";
                s.Type = Json.HasKey(it, "type") ? Json.Str(it, "type", "") : "clear";
                if (string.IsNullOrEmpty(s.Type)) s.Type = "clear";
                s.Path = rawPath;
                s.Filter = Json.HasKey(it, "filter") ? Json.Str(it, "filter", "") : "";
                s.Recurse = Json.IsTrue(it, "recurse");
                s.AllowJunction = Json.IsTrue(it, "allowJunction");
                s.AllowOtherDrives = Json.IsTrue(it, "allowOtherDrives");
                s.Migratable = Json.IsTrue(it, "migratable");
                s.Group = Json.HasKey(it, "group") ? Json.Str(it, "group", "") : "game";
                if (string.IsNullOrEmpty(s.Group)) s.Group = "game";
                s.Enabled = !Json.IsFalse(it, "enabled");
                if (Json.HasKey(it, "paths"))
                {
                    var pl = new List<string>();
                    foreach (string p in Json.StrList(it, "paths")) { if (!string.IsNullOrEmpty(p)) pl.Add(p); }
                    s.Paths = pl;
                }
                res.Add(s);
            }
            return res;
        }

        public static Rule ShaderRule(ShaderItem item)
        {
            var r = new Rule();
            r.Id = "sh-" + item.Id;
            r.Category = "shader";
            r.Type = item.Type ?? "";
            r.Path = item.Path ?? "";
            r.Filter = item.Filter ?? "";
            r.Recurse = item.Recurse;
            r.Keep = 1;
            r.AllowJunction = item.AllowJunction;
            r.AllowOtherDrives = item.AllowOtherDrives;
            r.Desc = item.Desc ?? "";
            r.Detail = item.Detail ?? "";
            r.Risk = "safe";
            r.Enabled = true;
            r.DefaultCheck = false;
            r.Paths = item.Paths;
            return r;
        }

        public static MoveResult MoveShaderItem(ShaderItem item, string targetRoot, bool apply, bool merge)
        {
            if (item == null || !item.Migratable)
                return new MoveResult { Label = "not migratable", Source = "", Target = "", Status = "skipped", Message = "not migratable" };
            if (string.IsNullOrEmpty(targetRoot))
                return new MoveResult { Label = item.Name, Source = "", Target = "", Status = "failed", Message = "no target" };
            string src = Environment.ExpandEnvironmentVariables(item.Path);
            string tgt = Path.Combine(targetRoot.TrimEnd('\\'), item.Name);
            return MoveDirectory(src, tgt, apply, merge, item.Name);
        }

        public static List<Profile> LoadProfiles(string file)
        {
            var res = new List<Profile>();
            if (string.IsNullOrEmpty(file) || !File.Exists(file)) return res;
            string raw = "";
            try { raw = File.ReadAllText(file); } catch { return res; }
            if (string.IsNullOrEmpty(raw)) return res;
            object obj = null;
            try { obj = Json.Parse(raw); } catch { return res; }
            if (obj == null) return res;
            List<object> list;
            var dict = obj as Dictionary<string, object>;
            if (dict != null && dict.ContainsKey("profiles")) list = Json.Arr(dict, "profiles");
            else if (dict != null) { list = new List<object>(); list.Add(dict); }
            else list = (obj as List<object>) ?? new List<object>();
            foreach (object o in list)
            {
                var j = o as Dictionary<string, object>;
                if (j == null) continue;
                string id = Json.Str(j, "id", "");
                if (string.IsNullOrEmpty(id)) continue;
                var p = new Profile();
                p.Raw = j;
                p.Id = id;
                p.Name = Json.HasKey(j, "name") ? Json.Str(j, "name", "") : id;
                p.Match = Json.StrList(j, "match");
                p.Exe = Json.StrList(j, "exe");
                p.NotMatch = Json.StrList(j, "notMatch");
                p.DetectPaths = Json.StrList(j, "detectPaths");
                p.ChromiumRoots = Json.StrList(j, "chromiumRoots");
                p.ChromiumSkip = Json.StrList(j, "chromiumSkip");
                foreach (object c in Json.Arr(j, "extraClean"))
                {
                    var cd = c as Dictionary<string, object>;
                    if (cd != null) p.ExtraClean.Add(cd);
                }
                res.Add(p);
            }
            return res;
        }

        public static readonly string[] ChromiumCaches = new string[] {
            "Cache", "Code Cache", "GPUCache", "GrShaderCache", "ShaderCache", "DawnCache",
            "DawnGraphiteCache", "DawnWebGPUCache", "Service Worker", "logs", "Crashpad", "crash-reports"
        };

        public static List<Rule> ProfileCleanRules(Profile profile)
        {
            var res = new List<Rule>();
            if (profile == null) return res;
            foreach (Dictionary<string, object> c in profile.ExtraClean)
            {
                if (c == null) continue;
                string cid = Json.Str(c, "id", "");
                if (string.IsNullOrEmpty(cid)) continue;
                var r = new Rule();
                r.Id = "app-" + profile.Id + "-" + cid;
                r.Category = "apps";
                r.Type = Json.Str(c, "type", "");
                r.Path = Json.Str(c, "path", "");
                r.Filter = Json.Str(c, "filter", "");
                r.Recurse = Json.IsTrue(c, "recurse");
                r.Keep = 1;
                r.AllowJunction = Json.IsTrue(c, "allowJunction");
                r.AllowOtherDrives = Json.IsTrue(c, "allowOtherDrives");
                r.Desc = Json.Str(c, "desc", "");
                r.Detail = Json.Str(c, "detail", "");
                r.Risk = "safe";
                r.Enabled = true;
                r.DefaultCheck = true;
                if (Json.HasKey(c, "keep"))
                {
                    object kv;
                    if (c.TryGetValue("keep", out kv) && Json.IsTruthyValue(kv)) { r.HasKeep = true; r.Keep = IntValue(kv, 1); }
                }
                if (Json.HasKey(c, "paths"))
                {
                    var pl = new List<string>();
                    foreach (string p in Json.StrList(c, "paths")) { if (!string.IsNullOrEmpty(p)) pl.Add(p); }
                    r.Paths = pl;
                }
                res.Add(r);
            }
            int i = 0;
            var skipC = new List<string>();
            foreach (string sk in profile.ChromiumSkip) { if (!string.IsNullOrEmpty(sk)) skipC.Add(sk.ToLowerInvariant()); }
            foreach (string root in profile.ChromiumRoots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                string rr = Environment.ExpandEnvironmentVariables(root);
                foreach (string cn in ChromiumCaches)
                {
                    i++;
                    if (skipC.Contains(cn.ToLowerInvariant())) continue;
                    var r = new Rule();
                    r.Id = "app-" + profile.Id + "-cc" + i.ToString();
                    r.Category = "apps";
                    r.Type = "clear";
                    r.Path = Path.Combine(rr, cn);
                    r.Filter = "";
                    r.Recurse = false;
                    r.Keep = 1;
                    r.AllowJunction = false;
                    r.AllowOtherDrives = false;
                    r.Desc = profile.Name + " - " + cn;
                    r.Detail = "Chromium/Electron cache: " + Path.Combine(rr, cn);
                    r.Risk = "safe";
                    r.Enabled = true;
                    r.DefaultCheck = true;
                    res.Add(r);
                }
            }
            return res;
        }

        public static List<MigrateItem> ProfileMigrateList(Profile profile)
        {
            var res = new List<MigrateItem>();
            if (profile == null) return res;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (object mo in Json.Arr(profile.Raw, "migrate"))
            {
                var m = mo as Dictionary<string, object>;
                if (m == null) continue;
                string rawPath = Json.Str(m, "path", "");
                if (string.IsNullOrEmpty(rawPath)) continue;
                string p = Environment.ExpandEnvironmentVariables(rawPath);
                if (!seen.Add(p)) continue;
                string nm = Json.HasKey(m, "name") ? Json.Str(m, "name", "") : "";
                string mid = Json.Str(m, "id", "");
                if (string.IsNullOrEmpty(nm)) nm = profile.Id + "-" + mid;
                res.Add(new MigrateItem { Id = mid, Desc = Json.Str(m, "desc", ""), Path = p, Name = nm });
            }
            foreach (string root in profile.ChromiumRoots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                if (root.IndexOf('*') >= 0 || root.IndexOf('?') >= 0) continue;
                string p = Environment.ExpandEnvironmentVariables(root);
                if (!seen.Add(p)) continue;
                if (!PathExists(p)) continue;
                string leaf = "";
                try { leaf = Path.GetFileName(p.TrimEnd('\\')); } catch { }
                res.Add(new MigrateItem { Id = "root", Desc = leaf, Path = p, Name = profile.Id + "-data" });
            }
            return res;
        }

        public static List<AppMigrateEntry> GetAppMigrateState(Profile profile, bool measure)
        {
            var res = new List<AppMigrateEntry>();
            foreach (MigrateItem m in ProfileMigrateList(profile))
            {
                var e = new AppMigrateEntry();
                e.Id = m.Id; e.Desc = m.Desc; e.Path = m.Path; e.Name = m.Name;
                if (!string.IsNullOrEmpty(m.Path) && PathExists(m.Path))
                {
                    e.Exists = true;
                    if (Native.IsReparse(m.Path)) { e.IsLink = true; e.Target = Native.GetLinkTarget(m.Path); }
                    if (measure)
                    {
                        string mp = m.Path;
                        if (e.IsLink && !string.IsNullOrEmpty(e.Target)) mp = e.Target;
                        double b = GetBytes(mp);
                        if (b >= 0) e.MB = Math.Round(b / 1048576.0, 1);
                    }
                }
                res.Add(e);
            }
            return res;
        }

        public static bool HasMigratedData(SoftwareApp app)
        {
            if (app == null) return false;
            List<MigrateItem> list;
            if (app.Profile != null) list = ProfileMigrateList(app.Profile);
            else list = GetGenericAppInfo(app).MigrateDirs;
            foreach (MigrateItem m in list)
            {
                if (string.IsNullOrEmpty(m.Path)) continue;
                try
                {
                    if (PathExists(m.Path) && Native.IsReparse(m.Path)) return true;
                }
                catch { }
            }
            return false;
        }

        public static bool HasMigratedContent(SoftwareApp app)
        {
            if (app == null) return false;
            if (HasMigratedData(app)) return true;
            try { return GetInstallMigrationInfo(app).IsMigrated; }
            catch { return false; }
        }

        private static string ProbeAppDir(string raw, bool isCommand)
        {
            if (string.IsNullOrEmpty(raw)) return "";
            string s = raw.Trim();
            if (s.Length == 0) return "";
            if (isCommand)
            {
                if (s[0] == '"')
                {
                    int q = s.IndexOf('"', 1);
                    if (q > 1) s = s.Substring(1, q - 1);
                    else s = s.Trim('"');
                }
                else
                {
                    Match m = Regex.Match(s, @"^(.+?\.exe)(\s|$)", RegexOptions.IgnoreCase);
                    if (m.Success) s = m.Groups[1].Value;
                    else
                    {
                        int sp = s.IndexOf(' ');
                        if (sp > 0) s = s.Substring(0, sp);
                    }
                }
            }
            else
            {
                s = s.Trim().Trim('"');
                int ci = s.LastIndexOf(',');
                if (ci > 0 && Regex.IsMatch(s.Substring(ci + 1), @"^\s*-?\d+\s*$")) s = s.Substring(0, ci).Trim().Trim('"');
            }
            s = Environment.ExpandEnvironmentVariables(s);
            if (s.Length == 0) return "";
            try
            {
                if (File.Exists(s))
                {
                    string d = Path.GetDirectoryName(s);
                    if (!string.IsNullOrEmpty(d) && Directory.Exists(d)) return d;
                }
                if (Directory.Exists(s)) return s;
            }
            catch { }
            return "";
        }

        private static List<string> GetAppInstallDirHints(SoftwareApp app)
        {
            var res = new List<string>();
            if (app == null) return res;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string locDir = "";
            if (!string.IsNullOrEmpty(app.InstallLocation))
            {
                try
                {
                    string loc = Environment.ExpandEnvironmentVariables(app.InstallLocation.Trim().Trim('"'));
                    if (Directory.Exists(loc)) locDir = Path.GetFullPath(loc).TrimEnd('\\');
                }
                catch { }
            }
            if (locDir.Length > 0)
            {
                res.Add(locDir);
                return res;
            }
            string[] dirs = new string[] {
                ProbeAppDir(app.IconPath, false),
                ProbeAppDir(app.UninstallString, true),
                ProbeAppDir(app.QuietUninstallString, true)
            };
            foreach (string d in dirs)
            {
                if (string.IsNullOrEmpty(d)) continue;
                string full = d;
                try { full = Path.GetFullPath(d).TrimEnd('\\'); } catch { }
                if (seen.Add(full)) res.Add(full);
            }
            return res;
        }

        public static InstallMigrationInfo GetInstallMigrationInfo(SoftwareApp app)
        {
            var info = new InstallMigrationInfo();
            if (app == null) return info;
            List<string> hints = GetAppInstallDirHints(app);
            if (hints.Count == 0) return info;
            info.Source = hints[0];
            info.Target = hints[0];
            string winDir = "";
            string sysRoot = "";
            try
            {
                winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (!string.IsNullOrEmpty(winDir)) sysRoot = Path.GetPathRoot(winDir) ?? "";
            }
            catch { }
            bool foundOther = false;
            foreach (string full in hints)
            {
                string p = full;
                while (!string.IsNullOrEmpty(p) && p.Length > 3)
                {
                    try
                    {
                        if (Directory.Exists(p) && Native.IsReparse(p))
                        {
                            string t = Native.GetLinkTarget(p);
                            if (!string.IsNullOrEmpty(t))
                            {
                                if (Path.IsPathRooted(t))
                                {
                                    info.IsMigrated = true; info.IsLink = true;
                                    info.OnOtherDrive = false;
                                    info.Source = p; info.Target = t;
                                    return info;
                                }
                            }
                        }
                    }
                    catch { }
                    try { p = Path.GetDirectoryName(p); } catch { break; }
                }
                if (!foundOther && sysRoot.Length >= 2 && Directory.Exists(full))
                {
                    try
                    {
                        string root = Path.GetPathRoot(full) ?? "";
                        if (root.Length >= 2 && !string.Equals(root, sysRoot, StringComparison.OrdinalIgnoreCase))
                        {
                            DriveInfo di = new DriveInfo(root);
                            if (di.DriveType == DriveType.Fixed)
                            {
                                foundOther = true;
                                info.IsMigrated = true; info.OnOtherDrive = true;
                                info.Source = full; info.Target = full;
                            }
                        }
                    }
                    catch { }
                }
            }
            return info;
        }

        // ------------------------------------------------------------ installed apps

        private static string CleanText(string s)
        {
            if (s == null) return "";
            return Regex.Replace(s, "[\\x00-\\x1f\\u200b-\\u200f\\ufeff]", "").Trim();
        }

        private static object RegGet(RegistryKey k, string name)
        {
            try { return k.GetValue(name, null, RegistryValueOptions.DoNotExpandEnvironmentNames); }
            catch { return null; }
        }

        public static List<SoftwareApp> GetInstalledApps(bool includeStore)
        {
            var res = new List<SoftwareApp>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string[] keyPaths = new string[] {
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.LocalMachine, Registry.CurrentUser };
            for (int ki = 0; ki < keyPaths.Length; ki++)
            {
                try
                {
                    using (RegistryKey baseKey = roots[ki].OpenSubKey(keyPaths[ki]))
                    {
                        if (baseKey == null) continue;
                        foreach (string sub in baseKey.GetSubKeyNames())
                        {
                            try
                            {
                                using (RegistryKey p = baseKey.OpenSubKey(sub))
                                {
                                    if (p == null) continue;
                                    string name = CleanText(Json.ToStr(RegGet(p, "DisplayName")));
                                    if (name.Length == 0) continue;
                                    if (name.Length > 120) name = name.Substring(0, 120);
                                    string publisher = CleanText(Json.ToStr(RegGet(p, "Publisher")));
                                    string dispVer = CleanText(Json.ToStr(RegGet(p, "DisplayVersion")));
                                    object sysComp = RegGet(p, "SystemComponent");
                                    bool isSys = (sysComp is int && (int)sysComp == 1) || (sysComp != null && sysComp.ToString() == "1");
                                    if (isSys) continue;
                                    string parentKey = Json.ToStr(RegGet(p, "ParentKeyName"));
                                    if (parentKey.Length > 0) continue;
                                    string rt = Json.ToStr(RegGet(p, "ReleaseType"));
                                    if (Regex.IsMatch(rt, "Update|Hotfix|Security", RegexOptions.IgnoreCase)) continue;
                                    if (Regex.IsMatch(name, "^(KB\\d{5,}|Update for |Security Update|Hotfix for )", RegexOptions.IgnoreCase)) continue;
                                    string loc = Json.ToStr(RegGet(p, "InstallLocation"));
                                    if (loc.Length > 0)
                                    {
                                        loc = Regex.Replace(loc, "[\\x00-\\x1f]", "").Trim().Trim('"').Trim('\\');
                                        if (loc.Length < 3 || !Regex.IsMatch(loc, "^[A-Za-z]:\\\\")) loc = "";
                                    }
                                    string iconRaw = Json.ToStr(RegGet(p, "DisplayIcon"));
                                    string icon = "";
                                    int iconIndex = 0;
                                    if (iconRaw.Length > 0)
                                    {
                                        iconRaw = Regex.Replace(iconRaw, "[\\x00-\\x1f\\u200b-\\u200f\\ufeff]", "").Trim();
                                        string iconPath = iconRaw;
                                        string iconRest = "";
                                        if (iconRaw.StartsWith("\""))
                                        {
                                            int endQ = iconRaw.IndexOf('"', 1);
                                            if (endQ > 1) { iconPath = iconRaw.Substring(1, endQ - 1); iconRest = iconRaw.Substring(endQ + 1).Trim(); }
                                            else iconPath = iconRaw.Trim('"');
                                        }
                                        else
                                        {
                                            int ci = iconRaw.LastIndexOf(',');
                                            if (ci > 0 && Regex.IsMatch(iconRaw.Substring(ci + 1), @"^\s*-?\d+\s*$"))
                                            {
                                                iconPath = iconRaw.Substring(0, ci);
                                                iconRest = iconRaw.Substring(ci);
                                            }
                                        }
                                        iconPath = Environment.ExpandEnvironmentVariables(iconPath.Trim().Trim('"'));
                                        if (iconRest.Length > 0)
                                        {
                                            Match im = Regex.Match(iconRest, @"^,?\s*(-?\d+)\s*$");
                                            if (im.Success) int.TryParse(im.Groups[1].Value, out iconIndex);
                                        }
                                        if (iconPath.Length > 0 && PathExists(iconPath)) icon = iconPath;
                                    }
                                    string key = (name + "|" + dispVer + "|" + loc).ToLowerInvariant();
                                    if (!seen.Add(key)) continue;
                                    double sz = 0;
                                    object esz = RegGet(p, "EstimatedSize");
                                    if (esz != null)
                                    {
                                        try { sz = Math.Round(Convert.ToDouble(esz) / 1024.0, 1); } catch { }
                                    }
                                    var app = new SoftwareApp();
                                    app.Id = key; app.Name = name; app.Version = dispVer; app.Publisher = publisher;
                                    app.InstallLocation = loc; app.IconPath = icon; app.IconIndex = iconIndex;
                                    app.UninstallString = Json.ToStr(RegGet(p, "UninstallString"));
                                    app.QuietUninstallString = Json.ToStr(RegGet(p, "QuietUninstallString"));
                                    app.InstallDate = Json.ToStr(RegGet(p, "InstallDate"));
                                    app.SizeMB = sz; app.Source = "registry"; app.Profile = null;
                                    app.RegistryHive = (ki == 2) ? "HKCU" : "HKLM";
                                    app.RegistryKeyPath = keyPaths[ki] + "\\" + sub;
                                    res.Add(app);
                                }
                            }
                            catch { }
                        }
                    }
                }
                catch { }
            }
            if (includeStore)
            {
                try
                {
                    int rc;
                    string cmd = "$ErrorActionPreference='SilentlyContinue'; Get-AppxPackage | ForEach-Object { '{0}|{1}|{2}|{3}' -f $_.Name,$_.Version,$_.Publisher,$_.InstallLocation }";
                    string outp = RunCapture("powershell.exe", "-NoProfile -NonInteractive -Command \"" + cmd + "\"", 60000, out rc);
                    foreach (string line in outp.Split(new char[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries))
                    {
                        string[] parts = line.Split(new char[] { '|' }, 4);
                        if (parts.Length < 4) continue;
                        string nm = parts[0].Trim();
                        string ver = parts[1].Trim();
                        string pub = parts[2].Trim();
                        string loc = parts[3].Trim();
                        if (nm.Length == 0 || loc.Length == 0) continue;
                        string key = ("store|" + nm + "|" + ver).ToLowerInvariant();
                        if (!seen.Add(key)) continue;
                        var app = new SoftwareApp();
                        app.Id = key; app.Name = nm; app.Version = ver; app.Publisher = pub;
                        app.InstallLocation = loc; app.IconPath = "";
                        app.UninstallString = ""; app.QuietUninstallString = "";
                        app.InstallDate = ""; app.SizeMB = 0; app.Source = "store"; app.Profile = null;
                        res.Add(app);
                    }
                }
                catch { }
            }
            return res;
        }

        public static string GetAppHaystack(SoftwareApp app)
        {
            return (app.Name + " | " + app.Publisher + " | " + app.InstallLocation + " | " + app.IconPath + " | " + app.UninstallString).ToLowerInvariant();
        }

        public static Profile FindProfile(SoftwareApp app, List<Profile> profiles)
        {
            if (app == null || profiles == null || profiles.Count == 0) return null;
            string hay = GetAppHaystack(app);
            string exe = "";
            if (!string.IsNullOrEmpty(app.IconPath))
            {
                try { exe = Path.GetFileName(app.IconPath).ToLowerInvariant(); } catch { }
            }
            foreach (Profile p in profiles)
            {
                bool blocked = false;
                foreach (string n in p.NotMatch)
                {
                    if (!string.IsNullOrEmpty(n) && hay.Contains(n.ToLowerInvariant())) { blocked = true; break; }
                }
                if (blocked) continue;
                if (exe.Length > 0 && p.Exe.Count > 0)
                {
                    foreach (string e in p.Exe) { if (string.Equals(e, exe, StringComparison.OrdinalIgnoreCase)) return p; }
                }
                foreach (string m in p.Match)
                {
                    if (!string.IsNullOrEmpty(m) && hay.Contains(m.ToLowerInvariant())) return p;
                }
            }
            return null;
        }

        public static List<SoftwareApp> GetSoftwareList(List<Profile> profiles, bool includeStore)
        {
            List<SoftwareApp> apps = GetInstalledApps(includeStore);
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SoftwareApp a in apps)
            {
                Profile p = FindProfile(a, profiles);
                if (p != null)
                {
                    a.Profile = p;
                    used.Add(p.Id.ToLowerInvariant());
                }
            }
            if (profiles != null)
            {
                foreach (Profile p in profiles)
                {
                    if (used.Contains(p.Id.ToLowerInvariant())) continue;
                    string hit = "";
                    foreach (string d in p.DetectPaths)
                    {
                        if (string.IsNullOrEmpty(d)) continue;
                        string ex = Environment.ExpandEnvironmentVariables(d);
                        if (!string.IsNullOrEmpty(ex) && PathExists(ex)) { hit = ex; break; }
                    }
                    if (string.IsNullOrEmpty(hit)) continue;
                    var app = new SoftwareApp();
                    app.Id = "detect|" + p.Id; app.Name = p.Name; app.Version = ""; app.Publisher = "";
                    app.InstallLocation = hit; app.IconPath = ""; app.UninstallString = ""; app.QuietUninstallString = "";
                    app.InstallDate = ""; app.SizeMB = 0; app.Source = "detect"; app.Profile = p;
                    apps.Add(app);
                }
            }
            return apps;
        }

        public static GenericInfo GetGenericAppInfo(SoftwareApp app)
        {
            var info = new GenericInfo();
            if (app == null || string.IsNullOrEmpty(app.Name)) return info;
            var tokens = new List<string>();
            try
            {
                foreach (Match m in Regex.Matches(app.Name, @"[\p{L}\p{N}]+"))
                {
                    string t = m.Value.ToLowerInvariant();
                    if (t.Length < 2) continue;
                    if (Regex.IsMatch(t, "^[a-z0-9]+$") && t.Length < 4) continue;
                    if (!tokens.Contains(t)) tokens.Add(t);
                }
            }
            catch { }
            if (tokens.Count == 0) return info;

            string appData = Environment.GetEnvironmentVariable("APPDATA") ?? "";
            string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            string programData = Environment.GetEnvironmentVariable("PROGRAMDATA") ?? "";
            string userProfile = Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
            string[] roots = new string[] { appData, localAppData, programData, Path.Combine(userProfile, "Documents") };
            string[] skip = new string[] { "microsoft", "packages", "temp", "programs", "common files", "windows", "google", "mozilla", "nvidia", "amd", "intel", "steam", "epic games", "application data", "backup", "cache", "local", "roaming" };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string cacheRx = "^(cache|caches|code cache|gpucache|gpu_cache|shadercache|grshadercache|dawncache|cachestorage|service worker|crashpad|crashdumps|logs?|temp|tmp|mediasdk_log|htmlcache|webcache|filesystemcache)$";
            string pdLow = programData.ToLowerInvariant();
            foreach (string root in roots)
            {
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                string[] children = null;
                try { children = Directory.GetDirectories(root); } catch { }
                if (children == null) continue;
                foreach (string full in children)
                {
                    string dn = Path.GetFileName(full).ToLowerInvariant();
                    if (Array.IndexOf(skip, dn) >= 0) continue;
                    try { if (Native.IsReparse(full)) continue; } catch { continue; }
                    bool hit = false;
                    foreach (string t in tokens)
                    {
                        if (dn.Contains(t)) { hit = true; break; }
                        if (dn.Length >= 4 && t.Length >= 4 && t.Contains(dn)) { hit = true; break; }
                    }
                    if (!hit) continue;
                    string fk = full.ToLowerInvariant();
                    if (!seen.Add(fk)) continue;
                    info.Dirs.Add(full);
                    bool isProgramData = (pdLow.Length > 0 && fk.StartsWith(pdLow));
                    if (!isProgramData)
                        info.MigrateDirs.Add(new MigrateItem { Id = "dir", Desc = Path.GetFileName(full), Path = full, Name = dn + "-data" });
                    string[] kids = null;
                    try { kids = Directory.GetDirectories(full); } catch { }
                    if (kids == null) continue;
                    foreach (string k in kids)
                    {
                        string kn = Path.GetFileName(k);
                        if (!Regex.IsMatch(kn, cacheRx, RegexOptions.IgnoreCase)) continue;
                        try { if (Native.IsReparse(k)) continue; } catch { continue; }
                        string rid = "gen-" + Regex.Replace(k.ToLowerInvariant(), "[^a-z0-9]+", "-");
                        if (rid.Length > 70) rid = rid.Substring(rid.Length - 70);
                        var r = new Rule();
                        r.Id = rid; r.Category = "apps"; r.Type = "clear"; r.Path = k;
                        r.Filter = ""; r.Recurse = false; r.Keep = 1;
                        r.AllowJunction = false; r.AllowOtherDrives = false;
                        r.Desc = Path.GetFileName(full) + " / " + kn; r.Detail = k;
                        r.Risk = "safe"; r.Enabled = true; r.DefaultCheck = true;
                        info.CleanRules.Add(r);
                    }
                }
            }
            return info;
        }

        // ------------------------------------------------------------ drives

        public static List<DriveEntry> GetFixedDrives()
        {
            var res = new List<DriveEntry>();
            try
            {
                foreach (DriveInfo d in DriveInfo.GetDrives())
                {
                    try
                    {
                        if (d.DriveType != DriveType.Fixed) continue;
                        string label = "";
                        try { label = d.VolumeLabel; } catch { }
                        var e = new DriveEntry();
                        e.Drive = d.Name.TrimEnd('\\');
                        e.Label = label;
                        e.TotalGB = Math.Round(d.TotalSize / 1073741824.0, 0);
                        e.FreeGB = Math.Round(d.AvailableFreeSpace / 1073741824.0, 1);
                        res.Add(e);
                    }
                    catch { }
                }
            }
            catch { }
            return res;
        }

        public static List<Rule> ExpandDriveRules(List<Rule> rules, string drive)
        {
            var res = new List<Rule>();
            string drv = (drive ?? "").TrimEnd('\\');
            if (drv.Length == 0) return res;
            string letter = drv.Substring(0, 1).ToLowerInvariant();
            foreach (Rule r in rules)
            {
                if (r.Category != "otherdrive") continue;
                if (!r.Enabled) continue;
                var nr = new Rule();
                nr.Id = r.Id + "-" + letter;
                nr.Category = "otherdrive";
                nr.Type = r.Type;
                nr.Path = (r.Path ?? "").Replace("@DRIVE@", drv);
                nr.Filter = r.Filter;
                nr.Pattern = (r.Pattern ?? "").Replace("@DRIVE@", drv);
                nr.Recurse = r.Recurse;
                nr.Keep = 1;
                nr.AllowJunction = r.AllowJunction;
                nr.AllowOtherDrives = true;
                nr.Desc = r.Desc; nr.Detail = r.Detail; nr.Risk = r.Risk;
                nr.Enabled = true; nr.DefaultCheck = r.DefaultCheck;
                if (r.HasKeep) { nr.HasKeep = true; nr.Keep = r.Keep; }
                if (r.Paths != null)
                {
                    var pl = new List<string>();
                    foreach (string p in r.Paths) pl.Add((p ?? "").Replace("@DRIVE@", drv));
                    nr.Paths = pl;
                }
                res.Add(nr);
            }
            return res;
        }

        public static List<string> GetDriveFolders(string drive)
        {
            var res = new List<string>();
            string root = (drive ?? "").TrimEnd('\\') + "\\";
            if (!Directory.Exists(root)) return res;
            try
            {
                foreach (string d in Directory.GetDirectories(root))
                {
                    string nm = Path.GetFileName(d);
                    if (Regex.IsMatch(nm, @"^\$recycle\.bin$|^system volume information$", RegexOptions.IgnoreCase)) continue;
                    try { if (Native.IsReparse(d)) continue; } catch { continue; }
                    res.Add(d);
                }
            }
            catch { }
            res.Sort(StringComparer.OrdinalIgnoreCase);
            return res;
        }
    }
}
