// CleanC Engine2.cs -- catalogs, shader items, software profiles, installed apps, drives.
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

        private static string WildcardBaseDir(string pattern)
        {
            if (string.IsNullOrEmpty(pattern)) return "";
            try
            {
                string root = Path.GetPathRoot(pattern) ?? "";
                if (root.Length == 0) return "";
                string rest = pattern.Substring(root.Length);
                string[] segs = rest.Split(new char[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries);
                var keep = new List<string>();
                foreach (string seg in segs)
                {
                    if (seg.IndexOf('*') >= 0 || seg.IndexOf('?') >= 0) break;
                    keep.Add(seg);
                }
                if (keep.Count == 0) return "";
                return (root.TrimEnd('\\') + "\\" + string.Join("\\", keep.ToArray())).TrimEnd('\\');
            }
            catch { return ""; }
        }

        private static string UniqueMigrateName(string first, string second, HashSet<string> used)
        {
            string nm = first ?? "";
            if (nm.Length > 0 && used.Add(nm)) return nm;
            nm = second ?? "";
            if (nm.Length > 0 && used.Add(nm)) return nm;
            string stem = (first ?? (second ?? "data")).Length > 0 ? (first ?? second) : "data";
            for (int i = 2; i < 100; i++)
            {
                string cand = stem + "-" + i;
                if (used.Add(cand)) return cand;
            }
            string fallback = stem + "-" + Guid.NewGuid().ToString("N").Substring(0, 6);
            used.Add(fallback);
            return fallback;
        }

        public static List<MigrateItem> ProfileMigrateList(Profile profile)
        {
            var res = new List<MigrateItem>();
            if (profile == null) return res;
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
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
                if (usedNames.Contains(nm)) nm = UniqueMigrateName(nm, profile.Id + "-" + mid, usedNames);
                else usedNames.Add(nm);
                res.Add(new MigrateItem { Id = mid, Desc = Json.Str(m, "desc", ""), Path = p, Name = nm });
            }
            foreach (string root in profile.ChromiumRoots)
            {
                if (string.IsNullOrEmpty(root)) continue;
                bool wild = root.IndexOf('*') >= 0 || root.IndexOf('?') >= 0;
                string p = Environment.ExpandEnvironmentVariables(root);
                if (wild)
                {
                    p = WildcardBaseDir(p);
                    if (string.IsNullOrEmpty(p)) continue;
                }
                if (!seen.Add(p)) continue;
                if (!PathExists(p)) continue;
                string leaf = "";
                try { leaf = Path.GetFileName(p.TrimEnd('\\')); } catch { }
                string leafSafe = Regex.Replace(leaf ?? "", @"[\\/:*?""<>|]", "-").Trim();
                string name = wild
                    ? UniqueMigrateName(profile.Id + "-" + leafSafe, profile.Id + "-data", usedNames)
                    : UniqueMigrateName(profile.Id + "-data", profile.Id + "-" + leafSafe, usedNames);
                res.Add(new MigrateItem { Id = "root", Desc = leaf, Path = p, Name = name });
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

        private static bool IsVersionLikeDir(string leaf)
        {
            if (string.IsNullOrEmpty(leaf)) return false;
            return Regex.IsMatch(leaf, @"^v?\d+([._-]\d+)*$", RegexOptions.IgnoreCase)
                || Regex.IsMatch(leaf, @"^version[-_ ]?\d", RegexOptions.IgnoreCase);
        }

        private static string RefineInstallHintDir(string full)
        {
            string p = full;
            for (int i = 0; i < 3; i++)
            {
                string leaf = "";
                try { leaf = Path.GetFileName(p.TrimEnd('\\')); } catch { break; }
                if (string.IsNullOrEmpty(leaf)) break;
                string low = leaf.ToLowerInvariant();
                bool junk = low == "utility" || low == "utilities" || low == "bin" || low == "x86" || low == "x64"
                    || low == "win32" || low == "win64" || low == "application" || low == "versions"
                    || low == "uninstall" || low == "uninstaller" || IsVersionLikeDir(low);
                if (!junk) break;
                string parent = "";
                try { parent = Path.GetDirectoryName(p); } catch { break; }
                if (string.IsNullOrEmpty(parent) || parent.Length <= 3) break;
                try { if (!Directory.Exists(parent)) break; } catch { break; }
                p = parent;
            }
            return p;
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
                    if (Directory.Exists(loc)) locDir = RefineInstallHintDir(Path.GetFullPath(loc).TrimEnd('\\'));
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
                try { full = RefineInstallHintDir(Path.GetFullPath(d).TrimEnd('\\')); } catch { }
                if (seen.Add(full)) res.Add(full);
            }
            return res;
        }

        private static bool IsSafeInstallCandidate(string full, string winDir)
        {
            try
            {
                if (string.IsNullOrEmpty(full) || !Directory.Exists(full)) return false;
                string norm = Path.GetFullPath(full).TrimEnd('\\');
                string low = norm.ToLowerInvariant();
                if (low.Length <= 3) return false;
                if (!string.IsNullOrEmpty(winDir))
                {
                    string wl = winDir.TrimEnd('\\').ToLowerInvariant();
                    if (low == wl || low.StartsWith(wl + "\\")) return false;
                }
                if (low.Contains("\\windowsapps\\") || low.Contains("\\systemapps\\")
                    || low.Contains("\\package cache\\") || low.Contains("\\windows\\installer")
                    || low.Contains("\\programdata\\microsoft\\")) return false;
                if (TestTargetSafe(norm, true, false, false) != null) return false;
                return true;
            }
            catch { return false; }
        }

        public static InstallMigrationInfo GetInstallMigrationInfo(SoftwareApp app)
        {
            var info = new InstallMigrationInfo();
            if (app == null) return info;
            List<string> hints = GetAppInstallDirHints(app);
            if (hints.Count == 0) return info;
            string winDir = "";
            string sysRoot = "";
            try
            {
                winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
                if (!string.IsNullOrEmpty(winDir)) sysRoot = Path.GetPathRoot(winDir) ?? "";
            }
            catch { }
            bool foundOther = false;
            string localCandidate = "";
            foreach (string full in hints)
            {
                string p = full;
                for (int level = 0; level < 4 && !string.IsNullOrEmpty(p) && p.Length > 3; level++)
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
                if (localCandidate.Length == 0 && IsSafeInstallCandidate(full, winDir))
                {
                    localCandidate = Path.GetFullPath(full).TrimEnd('\\');
                }
            }
            if (foundOther) return info;
            if (localCandidate.Length > 0)
            {
                info.CanMigrate = true;
                info.Source = localCandidate;
                info.Target = localCandidate;
            }
            else if (!string.IsNullOrEmpty(info.Source))
            {
                info.Target = info.Source;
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
                @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall",
                @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion\Uninstall"
            };
            RegistryKey[] roots = new RegistryKey[] { Registry.LocalMachine, Registry.LocalMachine, Registry.CurrentUser, Registry.CurrentUser };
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
                                    app.RegistryHive = (ki >= 2) ? "HKCU" : "HKLM";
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

        public static bool IsSteamGameApp(SoftwareApp app)
        {
            if (app == null) return false;
            try
            {
                if (string.Equals(app.Source, "store", StringComparison.OrdinalIgnoreCase)) return false;
                string hay = GetAppHaystack(app);
                return hay.Contains("\\steam\\steam\\games\\") || hay.Contains("steamapps\\common")
                    || hay.Contains("steamapps\\downloading") || hay.Contains("steamapps\\workshop")
                    || hay.Contains("steam://uninstall/");
            }
            catch { return false; }
        }

        public static List<SoftwareApp> GetSoftwareList(List<Profile> profiles, bool includeStore)
        {
            List<SoftwareApp> installed = GetInstalledApps(includeStore);
            List<SoftwareApp> apps = new List<SoftwareApp>();
            var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SoftwareApp a in installed)
            {
                if (IsSteamGameApp(a)) continue;
                apps.Add(a);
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

        private static readonly string[] GenericStopTokens = new string[] {
            "game", "games", "launcher", "client", "server", "service", "services", "driver", "drivers",
            "runtime", "desktop", "windows", "microsoft", "visual", "redistributable", "framework",
            "software", "installer", "install", "manager", "version", "edition", "setup", "update", "updater",
            "tool", "tools", "utility", "utilities", "studio", "studios", "interactive", "entertainment",
            "corporation", "corp", "ltd", "limited", "inc", "the", "and", "for", "with", "plus", "pro",
            "premium", "free", "demo", "beta", "alpha", "cheat", "anti", "easy", "login", "engine",
            "platform", "platforms", "official", "release", "online", "network", "mobile", "classic",
            "remastered", "director", "cut", "definitive", "complete", "collection", "pack", "bundle",
            "basic", "home", "personal", "professional", "ultimate", "advanced", "standard", "supporter",
            "community", "steam", "epic", "local", "roaming", "programs", "programfiles",
            "programfilesx86", "programdata", "users", "appdata", "documents", "commonfiles", "public",
            "default", "allusers", "system", "system32", "syswow64", "temp", "tmp", "cache"
        };

        private static bool HasCjk(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s) { if (c >= 0x4e00 && c <= 0x9fff) return true; }
            return false;
        }

        private static string NormKey(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            var sb = new StringBuilder();
            foreach (char c in s)
            {
                if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
            }
            return sb.ToString();
        }

        private static bool IsGenericStrongToken(string t)
        {
            if (string.IsNullOrEmpty(t)) return false;
            if (HasCjk(t)) return t.Length >= 2;
            if (t.Length < 4) return false;
            if (Regex.IsMatch(t, @"^v?\d+([._-]\d+)*$")) return false;
            if (!Regex.IsMatch(t, "[a-z]")) return false;
            return Array.IndexOf(GenericStopTokens, t) < 0;
        }

        private static bool IsGenericStopWord(string t)
        {
            if (string.IsNullOrEmpty(t)) return true;
            return Array.IndexOf(GenericStopTokens, t) >= 0;
        }

        private static bool GenericDirHit(string dnNorm, List<string> keys, List<string> tokens)
        {
            if (string.IsNullOrEmpty(dnNorm)) return false;
            foreach (string k in keys)
            {
                if (k.Length < 4) continue;
                if (dnNorm == k) return true;
                if (k.Length >= 5 && (dnNorm.StartsWith(k) || dnNorm.EndsWith(k))) return true;
                if (k.Length >= 6 && dnNorm.Contains(k)) return true;
            }
            foreach (string t in tokens)
            {
                if (HasCjk(t))
                {
                    if (dnNorm == t) return true;
                    if (t.Length >= 3 && dnNorm.Contains(t)) return true;
                    continue;
                }
                if (t.Length < 4) continue;
                if (dnNorm == t) return true;
                if (t.Length >= 5 && (dnNorm.StartsWith(t) || dnNorm.EndsWith(t))) return true;
                if (t.Length >= 6 && dnNorm.Contains(t)) return true;
                if (dnNorm.Length >= 5 && t.StartsWith(dnNorm)) return true;
            }
            return false;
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
                    if (!IsGenericStrongToken(t)) continue;
                    if (!tokens.Contains(t)) tokens.Add(t);
                }
            }
            catch { }
            var keys = new List<string>();
            try
            {
                string appKey = NormKey(app.Name);
                if (appKey.Length >= 4) keys.Add(appKey);
                foreach (string h in GetAppInstallDirHints(app))
                {
                    string cur = h;
                    for (int level = 0; level < 2 && !string.IsNullOrEmpty(cur); level++)
                    {
                        string leaf = "";
                        try { leaf = Path.GetFileName(cur.TrimEnd('\\')); } catch { }
                        string lk = NormKey(leaf);
                        if (lk.Length >= 3 && !IsGenericStopWord(lk) && !keys.Contains(lk)) keys.Add(lk);
                        string parent = "";
                        try { parent = Path.GetDirectoryName(cur); } catch { break; }
                        if (string.IsNullOrEmpty(parent) || parent.Length <= 3) break;
                        string pleaf = "";
                        try { pleaf = Path.GetFileName(parent.TrimEnd('\\')); } catch { }
                        if (IsGenericStopWord(NormKey(pleaf))) break;
                        cur = parent;
                    }
                }
            }
            catch { }
            if (tokens.Count == 0 && keys.Count == 0) return info;

            string appData = Environment.GetEnvironmentVariable("APPDATA") ?? "";
            string localAppData = Environment.GetEnvironmentVariable("LOCALAPPDATA") ?? "";
            string programData = Environment.GetEnvironmentVariable("PROGRAMDATA") ?? "";
            string userProfile = Environment.GetEnvironmentVariable("USERPROFILE") ?? "";
            string[] roots = new string[] { appData, localAppData, programData, Path.Combine(userProfile, "Documents") };
            string[] rootTags = new string[] { "roaming", "local", "programdata", "docs" };
            string[] skip = new string[] { "microsoft", "packages", "temp", "programs", "common files", "windows", "google", "mozilla", "nvidia", "amd", "intel", "steam", "epic games", "application data", "backup", "cache", "local", "roaming", "tencent", "kingsoft" };
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var usedNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            string cacheRx = "^(cache|caches|code cache|gpucache|gpu_cache|shadercache|grshadercache|dawncache|cachestorage|service worker|crashpad|crashdumps|logs?|temp|tmp|mediasdk_log|htmlcache|webcache|filesystemcache)$";
            string pdLow = programData.ToLowerInvariant();
            string winDir = "";
            try { winDir = Environment.GetFolderPath(Environment.SpecialFolder.Windows); } catch { }
            for (int ri = 0; ri < roots.Length; ri++)
            {
                string root = roots[ri];
                if (string.IsNullOrEmpty(root) || !Directory.Exists(root)) continue;
                string[] children = null;
                try { children = Directory.GetDirectories(root); } catch { }
                if (children == null) continue;
                foreach (string full in children)
                {
                    string leaf = "";
                    try { leaf = Path.GetFileName(full); } catch { }
                    string dn = (leaf ?? "").ToLowerInvariant();
                    if (Array.IndexOf(skip, dn) >= 0) continue;
                    string dnNorm = NormKey(dn);
                    if (!GenericDirHit(dnNorm, keys, tokens)) continue;
                    string fk = full.ToLowerInvariant();
                    if (!seen.Add(fk)) continue;
                    bool dirIsLink = false;
                    try { dirIsLink = Native.IsReparse(full); } catch { }
                    info.Dirs.Add(full);
                    bool isProgramData = (pdLow.Length > 0 && fk.StartsWith(pdLow));
                    if (!isProgramData && IsSafeInstallCandidate(full, winDir))
                    {
                        string nm = UniqueMigrateName(dn + "-data", dn + "-" + rootTags[ri] + "-data", usedNames);
                        info.MigrateDirs.Add(new MigrateItem { Id = "dir", Desc = leaf, Path = full, Name = nm });
                    }
                    if (dirIsLink) continue;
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
