// CleanC App.cs -- main window shell: theme, header, sidebar, status bar, settings, helpers.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Security.Principal;
using System.Text;
using System.Windows.Forms;

namespace CleanC
{
    public class App
    {
        public string Here = "";
        public Dictionary<string, object> Ui = null;
        private readonly Dictionary<string, string> uiCache = new Dictionary<string, string>();
        public readonly List<string> MissingUiKeys = new List<string>();

        public List<Rule> CleanRules = new List<Rule>();
        public List<Dictionary<string, object>> Categories = new List<Dictionary<string, object>>();
        public List<ShaderItem> ShaderItems = new List<ShaderItem>();
        public List<Profile> Profiles = new List<Profile>();

        public Dictionary<string, object> Settings = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
        public bool IsAdmin = false;
        public bool IsBuiltExe = false;
        public string LogPath = "";
        public string SetPath = "";
        public string ReportDir = "";
        public Stopwatch BootSw = Stopwatch.StartNew();
        public string VersionText = "";

        public Form Form = null;
        public Panel Header = null;
        public Panel Sidebar = null;
        public Panel ContentHost = null;
        public PictureBox LogoBox = null;
        public Label LblTitle = null;
        public Label LblSub = null;
        public Label LblFree = null;
        public Label LblAdmin = null;
        public Label LblVer = null;
        public LinkLabel LblUpdate = null;
        public UpdateInfo LatestUpdate = null;
        public bool UpdateChecking = false;
        public bool UpdateChecked = false;
        public string UpdateError = "";
        public bool UpdateBusy = false;
        public string UpdateBusyPhase = "";
        public int UpdatePercent = 0;
        public bool CanSelfUpdate
        {
            get
            {
                if (SelfTest || !IsBuiltExe) return false;
                try
                {
                    string exe = Process.GetCurrentProcess().MainModule.FileName;
                    string dir = Path.GetDirectoryName(exe);
                    if (string.IsNullOrEmpty(dir)) return false;
                    return string.Equals(dir.TrimEnd('\\'), (Here ?? "").TrimEnd('\\'), StringComparison.OrdinalIgnoreCase)
                        && File.Exists(Path.Combine(Here, "CleanC.exe"));
                }
                catch { return false; }
            }
        }
        public bool UpdateAvailable
        {
            get
            {
                return LatestUpdate != null && !string.IsNullOrEmpty(LatestUpdate.Tag) && UpdateChecker.IsNewer(LatestUpdate.Tag, VersionText);
            }
        }
        public Button BtnElevate = null;
        public StatusStrip Status = null;
        public ToolStripStatusLabel LblStatus = null;
        public Panel Bar = null;
        public double BarVal = 0;
        public Color BarFill = Color.FromArgb(255, 0, 120, 215);

        public Dictionary<string, Control> PagePanels = new Dictionary<string, Control>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Button> NavButtons = new Dictionary<string, Button>(StringComparer.OrdinalIgnoreCase);
        public string PageName = "";
        public string[] NavKeys = new string[] { "clean", "shader", "apps", "drives", "drivers", "settings" };

        public Dictionary<string, Color> ColorCache = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, Color> Pal = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
        public bool? LastDark = null;
        public List<ListView> ThemedLists = new List<ListView>();
        private readonly Dictionary<string, bool> pageThemedDark = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        public Timer ThemeTimer = null;

        public Font FontBase = null;
        public Font FontNav = null;
        public Font FontBold = null;
        public Font FontBoldBig = null;

        public CleanPage Clean = null;
        public ShaderPage Shader = null;
        public AppsPage Apps = null;
        public DrivesPage Drives = null;
        public DriverStorePage DriverStorePage = null;
        public SettingsPage SettingsPage = null;

        public bool SelfTest = false;
        public string ShotDir = "";

        // ---------------------------------------------------------------- startup

        public App(string here, bool selfTest, string shotDir)
        {
            Here = here;
            SelfTest = selfTest;
            ShotDir = shotDir ?? "";
            LogStart("--- start " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"));

            FontBase = new Font("Microsoft YaHei UI", 9f);
            FontNav = new Font("Microsoft YaHei UI", 10f);
            FontBold = new Font("Microsoft YaHei UI", 9f, FontStyle.Bold);
            FontBoldBig = new Font("Microsoft YaHei UI", 11f, FontStyle.Bold);

            // UI text
            string uiFile = Path.Combine(Here, "ui-text.json");
            if (!File.Exists(uiFile)) throw new Exception("ui-text.json missing");
            Ui = Json.ParseFile(uiFile) as Dictionary<string, object>;
            if (Ui == null) throw new Exception("ui-text.json missing");

            // data files
            Catalog cat = Engine.LoadCatalog(Path.Combine(Here, "rules.default.json"), Path.Combine(Here, "rules.local.json"));
            foreach (Rule r in cat.Rules) CleanRules.Add(r);
            foreach (Dictionary<string, object> c in cat.Categories) Categories.Add(c);
            var catIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (Dictionary<string, object> c in Categories) catIds.Add(Json.ToStr(c["id"]));
            foreach (Rule r in CleanRules)
            {
                if (!catIds.Contains(r.Category))
                {
                    var d = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
                    d["id"] = r.Category; d["name"] = r.Category; d["desc"] = "";
                    Categories.Add(d);
                    catIds.Add(r.Category);
                }
            }
            ShaderItems = Engine.LoadShaderItems(Path.Combine(Here, "shaders.json"));
            Profiles = Engine.LoadProfiles(Path.Combine(Here, "profiles.json"));
            LogStart("rules=" + CleanRules.Count + " categories=" + Categories.Count + " shaders=" + ShaderItems.Count + " profiles=" + Profiles.Count);
            if (CleanRules.Count == 0) throw new Exception("no rules loaded");

            LogPath = Path.Combine(Here, "clean-log.txt");
            SetPath = Path.Combine(Here, "settings.json");
            ReportDir = Path.Combine(Here, "reports");

            try
            {
                using (WindowsIdentity wi = WindowsIdentity.GetCurrent())
                {
                    IsAdmin = new WindowsPrincipal(wi).IsInRole(WindowsBuiltInRole.Administrator);
                }
            }
            catch { IsAdmin = false; }

            try
            {
                string exe = Process.GetCurrentProcess().MainModule.FileName;
                if (!string.IsNullOrEmpty(exe) && string.Equals(Path.GetFileName(exe), "CleanC.exe", StringComparison.OrdinalIgnoreCase)) IsBuiltExe = true;
            }
            catch { }

            try
            {
                string vf = Path.Combine(Here, "version.txt");
                if (File.Exists(vf)) VersionText = File.ReadAllText(vf).Trim();
            }
            catch { }

            LoadSettings();
            LogStart("selftest flag found: " + SelfTest);

            BuildShell();
            LogStart("shell built");
            Clean = new CleanPage(this);
            Shader = new ShaderPage(this);
            Apps = new AppsPage(this);
            Drives = new DrivesPage(this);
            DriverStorePage = new DriverStorePage(this);
            SettingsPage = new SettingsPage(this);
            LogStart("pages built");
            BuildNav();
        }

        // ---------------------------------------------------------------- text / settings

        public string T(string key)
        {
            string cached;
            if (uiCache.TryGetValue(key, out cached)) return cached;
            object cur = Ui;
            foreach (string part in key.Split('.'))
            {
                var d = cur as Dictionary<string, object>;
                if (d == null) { cur = null; break; }
                object v;
                if (!d.TryGetValue(part, out v)) { cur = null; break; }
                cur = v;
            }
            if (cur == null)
            {
                if (!MissingUiKeys.Contains(key)) MissingUiKeys.Add(key);
                return key;
            }
            string txt = Json.ToStr(cur);
            txt = System.Text.RegularExpressions.Regex.Replace(txt, "(?<!\r)\n", "\r\n");
            uiCache[key] = txt;
            return txt;
        }

        /// <summary>Like T(), but returns the fallback instead of recording a missing UI key.</summary>
        public string TOr(string key, string fallback)
        {
            string cached;
            if (uiCache.TryGetValue(key, out cached)) return cached;
            object cur = Ui;
            foreach (string part in key.Split('.'))
            {
                var d = cur as Dictionary<string, object>;
                if (d == null) { cur = null; break; }
                object v;
                if (!d.TryGetValue(part, out v)) { cur = null; break; }
                cur = v;
            }
            if (cur == null) return fallback;
            string txt = Json.ToStr(cur);
            uiCache[key] = txt;
            return txt;
        }

        public void LoadSettings()
        {
            Settings["showDisabled"] = false;
            Settings["theme"] = "auto";
            Settings["includeStore"] = false;
            Settings["shaderTarget"] = "";
            Settings["autoUpdateCheck"] = true;
            Settings["cleanAgeDays"] = 0;
            Settings["cleanRestorePt"] = true;
            Settings["schedFreq"] = 0;
            Settings["schedTime"] = "12:30";
            Settings["schedTier"] = 1;
            Settings["schedAgeDays"] = 0;
            try
            {
                if (!File.Exists(SetPath)) return;
                var s = Json.ParseFile(SetPath) as Dictionary<string, object>;
                if (s == null) return;
                if (s.ContainsKey("showDisabled") && Json.IsTrue(s, "showDisabled")) Settings["showDisabled"] = true;
                if (s.ContainsKey("theme") && Json.ToStr(s["theme"]).Length > 0) Settings["theme"] = Json.ToStr(s["theme"]);
                if (s.ContainsKey("includeStore") && Json.IsTrue(s, "includeStore")) Settings["includeStore"] = true;
                if (s.ContainsKey("shaderTarget") && Json.ToStr(s["shaderTarget"]).Length > 0) Settings["shaderTarget"] = Json.ToStr(s["shaderTarget"]);
                if (s.ContainsKey("autoUpdateCheck")) Settings["autoUpdateCheck"] = Json.IsTrue(s, "autoUpdateCheck");
                if (s.ContainsKey("cleanAgeDays")) Settings["cleanAgeDays"] = Engine.IntValue(s["cleanAgeDays"], 0);
                if (s.ContainsKey("cleanRestorePt")) Settings["cleanRestorePt"] = Json.IsTrue(s, "cleanRestorePt");
                if (s.ContainsKey("schedFreq")) Settings["schedFreq"] = Engine.IntValue(s["schedFreq"], 0);
                if (s.ContainsKey("schedTime") && Json.ToStr(s["schedTime"]).Length > 0) Settings["schedTime"] = Json.ToStr(s["schedTime"]);
                if (s.ContainsKey("schedTier")) Settings["schedTier"] = Engine.IntValue(s["schedTier"], 1);
                if (s.ContainsKey("schedAgeDays")) Settings["schedAgeDays"] = Engine.IntValue(s["schedAgeDays"], 0);
            }
            catch { }
        }

        public void SaveSettings()
        {
            try
            {
                var sb = new StringBuilder();
                sb.Append("{\r\n");
                sb.Append("    \"showDisabled\": " + (SettingBool("showDisabled") ? "true" : "false") + ",\r\n");
                sb.Append("    \"theme\": " + Json.Quote(SettingStr("theme")) + ",\r\n");
                sb.Append("    \"includeStore\": " + (SettingBool("includeStore") ? "true" : "false") + ",\r\n");
                sb.Append("    \"shaderTarget\": " + Json.Quote(SettingStr("shaderTarget")) + ",\r\n");
                sb.Append("    \"autoUpdateCheck\": " + (SettingBool("autoUpdateCheck") ? "true" : "false") + ",\r\n");
                sb.Append("    \"cleanAgeDays\": " + SettingInt("cleanAgeDays", 0) + ",\r\n");
                sb.Append("    \"cleanRestorePt\": " + (SettingBool("cleanRestorePt") ? "true" : "false") + ",\r\n");
                sb.Append("    \"schedFreq\": " + SettingInt("schedFreq", 0) + ",\r\n");
                sb.Append("    \"schedTime\": " + Json.Quote(SettingStr("schedTime")) + ",\r\n");
                sb.Append("    \"schedTier\": " + SettingInt("schedTier", 1) + ",\r\n");
                sb.Append("    \"schedAgeDays\": " + SettingInt("schedAgeDays", 0) + "\r\n");
                sb.Append("}");
                File.WriteAllText(SetPath, sb.ToString(), new UTF8Encoding(true));
            }
            catch { }
        }

        public bool SettingBool(string key)
        {
            object v;
            return Settings.TryGetValue(key, out v) && v is bool && (bool)v;
        }
        public string SettingStr(string key)
        {
            object v;
            if (Settings.TryGetValue(key, out v) && v != null) return Json.ToStr(v);
            return "";
        }
        public int SettingInt(string key, int def)
        {
            object v;
            if (!Settings.TryGetValue(key, out v) || v == null) return def;
            if (v is int) return (int)v;
            return Engine.IntValue(v, def);
        }
        public void SetSetting(string key, object val) { Settings[key] = val; }

        public void LogStart(string message)
        {
            try
            {
                string line = DateTime.Now.ToString("HH:mm:ss") + "  +" + BootSw.ElapsedMilliseconds.ToString().PadLeft(5) + "ms  " + message;
                string logFile = Path.Combine(Path.GetTempPath(), "cleanc-start.log");
                File.AppendAllText(logFile, line + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        // ---------------------------------------------------------------- colors / theme

        public Color C(string hex)
        {
            Color c;
            if (ColorCache.TryGetValue(hex, out c)) return c;
            c = ColorTranslator.FromHtml(hex);
            ColorCache[hex] = c;
            return c;
        }

        public Color P(string key)
        {
            Color c;
            if (Pal.TryGetValue(key, out c)) return c;
            return Color.Black;
        }

        public static bool GetSystemDark()
        {
            try
            {
                using (Microsoft.Win32.RegistryKey k = Microsoft.Win32.Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize"))
                {
                    if (k == null) return false;
                    object v = k.GetValue("AppsUseLightTheme");
                    if (v == null) return false;
                    return Convert.ToInt32(v) == 0;
                }
            }
            catch { return false; }
        }

        public Dictionary<string, Color> MakePalette(bool dark)
        {
            var p = new Dictionary<string, Color>(StringComparer.OrdinalIgnoreCase);
            if (dark)
            {
                p["bg"] = C("#1e1e1e"); p["panel"] = C("#252526"); p["field"] = C("#2d2d30");
                p["fg"] = C("#e6e6e6"); p["muted"] = C("#9a9a9a"); p["border"] = C("#454545");
                p["btn"] = C("#333337"); p["btnHover"] = C("#3f3f46"); p["sel"] = C("#0e639c");
                p["selFg"] = C("#ffffff"); p["head"] = C("#2d2d30"); p["navActive"] = C("#094771");
                p["navActiveFg"] = C("#ffffff"); p["accent"] = C("#0e639c"); p["accentHover"] = C("#1177bb");
                p["danger"] = C("#c586c0"); p["log"] = C("#181818");
            }
            else
            {
                p["bg"] = C("#f3f3f3"); p["panel"] = C("#ffffff"); p["field"] = C("#ffffff");
                p["fg"] = C("#1a1a1a"); p["muted"] = C("#666666"); p["border"] = C("#cfcfcf");
                p["btn"] = C("#e9e9e9"); p["btnHover"] = C("#f5f5f5"); p["sel"] = C("#0078d7");
                p["selFg"] = C("#ffffff"); p["head"] = C("#ececec"); p["navActive"] = C("#cce4f7");
                p["navActiveFg"] = C("#004578"); p["accent"] = C("#0067b8"); p["accentHover"] = C("#0078d4");
                p["danger"] = C("#a31515"); p["log"] = C("#ffffff");
            }
            return p;
        }

        public void ApplyTheme(bool force)
        {
            try
            {
                string mode = SettingStr("theme");
                bool dark;
                if (mode == "dark") dark = true;
                else if (mode == "light") dark = false;
                else dark = GetSystemDark();
                if (LastDark.HasValue && LastDark.Value == dark && !force) return;
                LastDark = dark;
                Pal = MakePalette(dark);
                Form.BackColor = P("bg");
                Form.ForeColor = P("fg");
                ApplyThemeRecurse(Form, P("bg"));
                foreach (ListView lv in ThemedLists)
                {
                    try { lv.BackColor = P("field"); lv.ForeColor = P("fg"); lv.Invalidate(); } catch { }
                }
                try
                {
                    int v = dark ? 1 : 0;
                    Native.DwmSetWindowAttribute(Form.Handle, 20, ref v, 4);
                }
                catch { }
                BarFill = P("accent");
                try { Bar.Invalidate(); } catch { }
                if (LblUpdate != null)
                {
                    LblUpdate.LinkColor = dark ? Color.FromArgb(106, 180, 255) : Color.FromArgb(0, 103, 184);
                    LblUpdate.ActiveLinkColor = dark ? Color.FromArgb(140, 200, 255) : Color.FromArgb(0, 120, 215);
                }
                if (PageName.Length > 0)
                {
                    UpdateNavStyle();
                    pageThemedDark[PageName] = dark;
                }
            }
            catch (Exception ex) { LogStart("theme error: " + ex.Message); }
        }

        private bool IsHiddenPage(Control c)
        {
            if (c.Visible) return false;
            foreach (KeyValuePair<string, Control> kv in PagePanels)
            {
                if (object.ReferenceEquals(kv.Value, c)) return true;
            }
            return false;
        }

        private void ApplyThemeRecurse(Control ctrl, Color parentBg)
        {
            foreach (Control c in ctrl.Controls)
            {
                if (IsHiddenPage(c)) continue;
                Color bg = parentBg;
                try
                {
                    string tag = c.Tag as string;
                    if (c is Panel)
                    {
                        if (tag == "header" || tag == "sidebar" || tag == "card" || tag == "status") { bg = P("panel"); c.BackColor = bg; }
                        else if (tag == "field") { bg = P("field"); c.BackColor = bg; }
                        else if (c == Bar) { c.BackColor = P("border"); }
                        else { bg = P("bg"); c.BackColor = bg; }
                        c.ForeColor = P("fg");
                    }
                    else if (c is Label)
                    {
                        if (tag == "muted") c.ForeColor = P("muted"); else c.ForeColor = P("fg");
                        c.BackColor = bg;
                    }
                    else if (c is Button)
                    {
                        Button b = (Button)c;
                        b.FlatStyle = FlatStyle.Flat;
                        b.FlatAppearance.BorderSize = 1;
                        if (tag == "nav")
                        {
                            b.BackColor = P("bg"); b.ForeColor = P("fg");
                            b.FlatAppearance.BorderColor = P("bg");
                            b.FlatAppearance.MouseOverBackColor = P("btnHover");
                        }
                        else if (tag == "accent")
                        {
                            b.BackColor = P("accent"); b.ForeColor = P("selFg");
                            b.FlatAppearance.BorderColor = P("accent");
                            b.FlatAppearance.MouseOverBackColor = P("accentHover");
                        }
                        else
                        {
                            b.BackColor = P("btn"); b.ForeColor = P("fg");
                            b.FlatAppearance.BorderColor = P("border");
                            b.FlatAppearance.MouseOverBackColor = P("btnHover");
                        }
                    }
                    else if (c is TextBox)
                    {
                        c.BackColor = P("field"); c.ForeColor = P("fg");
                        ((TextBox)c).BorderStyle = BorderStyle.FixedSingle;
                        bg = P("field");
                    }
                    else if (c is RichTextBox)
                    {
                        c.BackColor = P("field"); c.ForeColor = P("fg");
                        ((RichTextBox)c).BorderStyle = BorderStyle.FixedSingle;
                        bg = P("field");
                    }
                    else if (c is ComboBox)
                    {
                        c.BackColor = P("field"); c.ForeColor = P("fg");
                        ((ComboBox)c).FlatStyle = FlatStyle.Flat;
                        bg = P("bg");
                    }
                    else if (c is CheckBox)
                    {
                        c.BackColor = parentBg; c.ForeColor = P("fg");
                        bg = parentBg;
                    }
                    else if (c is ListView)
                    {
                        c.BackColor = P("field"); c.ForeColor = P("fg");
                        bg = P("field");
                    }
                    else if (c is StatusStrip)
                    {
                        c.BackColor = P("panel"); c.ForeColor = P("fg");
                        bg = P("panel");
                    }
                }
                catch { }
                if (c.HasChildren && !(c is ListView) && !(c is ComboBox))
                {
                    ApplyThemeRecurse(c, bg);
                }
            }
        }

        public void UpdateNavStyle()
        {
            if (Pal.Count == 0) return;
            foreach (KeyValuePair<string, Button> kv in NavButtons)
            {
                Button b = kv.Value;
                if (kv.Key == PageName)
                {
                    b.BackColor = P("navActive");
                    b.ForeColor = P("navActiveFg");
                    b.FlatAppearance.BorderColor = P("navActive");
                }
                else
                {
                    b.BackColor = P("bg");
                    b.ForeColor = P("fg");
                    b.FlatAppearance.BorderColor = P("bg");
                }
                b.FlatAppearance.MouseOverBackColor = P("btnHover");
            }
        }

        // ---------------------------------------------------------------- widgets

        public void AddComboTheme(ComboBox cmb)
        {
            cmb.DrawMode = DrawMode.OwnerDrawFixed;
            cmb.DrawItem += delegate(object sender, DrawItemEventArgs e)
            {
                try
                {
                    e.DrawBackground();
                    if (e.Index < 0) return;
                    ComboBox cb = (ComboBox)sender;
                    Color bg = P("field");
                    Color fg = P("fg");
                    using (SolidBrush br = new SolidBrush(bg)) { e.Graphics.FillRectangle(br, e.Bounds); }
                    string txt = Convert.ToString(cb.Items[e.Index]);
                    using (SolidBrush tb = new SolidBrush(fg))
                    using (StringFormat sf = new StringFormat())
                    {
                        sf.LineAlignment = StringAlignment.Center;
                        sf.FormatFlags = StringFormatFlags.NoWrap;
                        RectangleF rect = new RectangleF(e.Bounds.X + 4, e.Bounds.Y, e.Bounds.Width - 6, e.Bounds.Height);
                        e.Graphics.DrawString(txt, cb.Font, tb, rect, sf);
                    }
                }
                catch { }
            };
        }

        public void AddListViewHeaderTheme(ListView lv)
        {
            ThemedLists.Add(lv);
            try
            {
                PropertyInfo pi = typeof(ListView).GetProperty("DoubleBuffered", BindingFlags.Instance | BindingFlags.NonPublic);
                if (pi != null) pi.SetValue(lv, true, null);
            }
            catch { }
            lv.OwnerDraw = true;
            lv.DrawColumnHeader += delegate(object sender, DrawListViewColumnHeaderEventArgs e)
            {
                try
                {
                    e.DrawDefault = false;
                    Graphics g = e.Graphics;
                    Rectangle r = e.Bounds;
                    string sortTag = null;
                    try { sortTag = e.Header.Tag as string; } catch { }
                    using (SolidBrush br = new SolidBrush(P("head"))) { g.FillRectangle(br, r); }
                    using (Pen pen = new Pen(P("border"))) { g.DrawLine(pen, r.Left, r.Bottom - 1, r.Right, r.Bottom - 1); }
                    float reserve = string.IsNullOrEmpty(sortTag) ? 0f : 20f;
                    using (StringFormat sf = new StringFormat())
                    using (SolidBrush tb = new SolidBrush(P("fg")))
                    {
                        sf.LineAlignment = StringAlignment.Center;
                        RectangleF rect = new RectangleF(r.X + 8, r.Y, Math.Max(0f, r.Width - 12 - reserve), r.Height);
                        g.DrawString(e.Header.Text, ((ListView)sender).Font, tb, rect, sf);
                    }
                    if (!string.IsNullOrEmpty(sortTag)) DrawHeaderSortGlyph(g, r, sortTag);
                }
                catch { e.DrawDefault = true; }
            };
            lv.DrawItem += delegate(object sender, DrawListViewItemEventArgs e) { e.DrawDefault = true; };
            lv.DrawSubItem += delegate(object sender, DrawListViewSubItemEventArgs e) { e.DrawDefault = true; };
        }

        private void FillSortTriangle(Graphics g, Brush brush, int cx, int top, bool up)
        {
            int[] widths = up ? new int[] { 1, 3, 5, 7 } : new int[] { 7, 5, 3, 1 };
            for (int i = 0; i < widths.Length; i++)
            {
                g.FillRectangle(brush, cx - widths[i] / 2, top + i, widths[i], 1);
            }
        }

        private void DrawHeaderSortGlyph(Graphics g, Rectangle r, string tag)
        {
            bool showUp = tag == "asc" || tag == "both";
            bool showDown = tag == "desc" || tag == "both";
            if (!showUp && !showDown) return;
            int cx = r.Right - 15;
            int mid = r.Top + r.Height / 2;
            int topUp = mid - 5;
            int topDown = mid + 1;
            using (SolidBrush upBrush = new SolidBrush(tag == "asc" ? P("fg") : P("muted")))
            using (SolidBrush downBrush = new SolidBrush(tag == "desc" ? P("fg") : P("muted")))
            {
                if (showUp) FillSortTriangle(g, upBrush, cx, topUp, true);
                if (showDown) FillSortTriangle(g, downBrush, cx, topDown, false);
            }
        }

        public void SetStatus(string text)
        {
            try { if (LblStatus != null) LblStatus.Text = text; } catch { }
        }

        public void SetProgress(double val, double max)
        {
            if (max > 0) BarVal = Math.Min(1.0, Math.Max(0.0, val / max));
            else BarVal = 0;
            try { if (Bar != null) Bar.Invalidate(); } catch { }
        }

        public void ResetProgress()
        {
            BarVal = 0;
            try { if (Bar != null) Bar.Invalidate(); } catch { }
        }

        public static string FormatSize(double mb)
        {
            if (mb < 0) return "-";
            if (mb >= 1024) return string.Format("{0:N2} GB", mb / 1024.0);
            return string.Format("{0:N1} MB", mb);
        }

        public void ShowMsg(string text, string kind)
        {
            MessageBoxIcon icon = MessageBoxIcon.Information;
            if (kind == "warn") icon = MessageBoxIcon.Warning;
            if (kind == "error") icon = MessageBoxIcon.Error;
            MessageBox.Show(Form, text, Form.Text, MessageBoxButtons.OK, icon);
        }
        public void ShowMsg(string text) { ShowMsg(text, "info"); }

        public bool ShowAsk(string text, string kind)
        {
            MessageBoxIcon icon = MessageBoxIcon.Question;
            if (kind == "warn") icon = MessageBoxIcon.Warning;
            return MessageBox.Show(Form, text, Form.Text, MessageBoxButtons.YesNo, icon) == DialogResult.Yes;
        }
        public bool ShowAsk(string text) { return ShowAsk(text, "question"); }

        public void OpenPath(string path)
        {
            try
            {
                if (!string.IsNullOrEmpty(path) && Engine.PathExists(path))
                {
                    ProcessStartInfo psi = new ProcessStartInfo("explorer.exe", "\"" + path + "\"");
                    psi.UseShellExecute = true;
                    Process.Start(psi);
                }
            }
            catch { }
        }

        public void OpenReleasePage()
        {
            string url = (LatestUpdate != null && !string.IsNullOrEmpty(LatestUpdate.Url)) ? LatestUpdate.Url : UpdateChecker.ReleasesPage;
            try
            {
                ProcessStartInfo psi = new ProcessStartInfo(url);
                psi.UseShellExecute = true;
                Process.Start(psi);
            }
            catch (Exception ex) { LogStart("open release page error: " + ex.Message); }
        }

        public void CheckForUpdates(bool manual)
        {
            if (UpdateChecking)
            {
                if (manual) ShowMsg(T("settings.updateChecking"), "info");
                return;
            }
            UpdateChecking = true;
            UpdateError = "";
            LogStart("update check start manual=" + manual);
            if (SettingsPage != null) SettingsPage.SyncUpdate();
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                string ver = VersionText;
                UpdateInfo info = UpdateChecker.FetchLatest(ver);
                try
                {
                    if (Form == null || Form.IsDisposed || !Form.IsHandleCreated) return;
                    Form.BeginInvoke((MethodInvoker)delegate
                    {
                        UpdateChecking = false;
                        UpdateChecked = true;
                        LatestUpdate = info;
                        UpdateError = "";
                        if (info == null) UpdateError = "network";
                        else if (!string.IsNullOrEmpty(info.Error)) UpdateError = info.Error;
                        LogStart("update check done latest=" + (info != null ? info.Tag : "") + " current=" + VersionText + " available=" + UpdateAvailable + " error=" + UpdateError);
                        ApplyUpdateState(manual);
                    });
                }
                catch { }
            });
        }

        public void ApplyUpdateState(bool manual)
        {
            if (LblUpdate != null)
            {
                if (UpdateAvailable && LatestUpdate != null)
                {
                    LblUpdate.Text = string.Format(T("common.updateAvailable"), LatestUpdate.Tag);
                    LblUpdate.Visible = true;
                    try
                    {
                        LblUpdate.Links.Clear();
                        LblUpdate.Links.Add(0, LblUpdate.Text.Length);
                    }
                    catch { }
                }
                else
                {
                    LblUpdate.Visible = false;
                }
            }
            if (SettingsPage != null) SettingsPage.SyncUpdate();
            if (manual)
            {
                if (!string.IsNullOrEmpty(UpdateError))
                {
                    string msg = UpdateError == "network" ? T("settings.updateErrorNetwork") : UpdateError;
                    ShowMsg(string.Format(T("settings.updateError"), msg), "warn");
                }
                else if (UpdateAvailable && LatestUpdate != null)
                {
                    if (!CanSelfUpdate)
                    {
                        ShowMsg(T("settings.updateNotSupported"), "warn");
                        OpenReleasePage();
                    }
                    else if (ShowAsk(string.Format(T("settings.updateFoundAsk"), LatestUpdate.Tag, VersionText), "info"))
                    {
                        StartSelfUpdate();
                    }
                }
                else
                {
                    string latest = LatestUpdate != null ? LatestUpdate.Tag : "";
                    ShowMsg(string.Format(T("settings.updateLatestMsg"), VersionText, latest), "info");
                }
            }
        }

        public void PromptSelfUpdate()
        {
            if (UpdateBusy)
            {
                string tag = LatestUpdate != null ? LatestUpdate.Tag : "";
                ShowMsg(string.Format(T("settings.updateDownloading"), VersionText, tag, UpdatePercent), "info");
                return;
            }
            if (!UpdateAvailable || LatestUpdate == null)
            {
                OpenReleasePage();
                return;
            }
            if (!CanSelfUpdate)
            {
                ShowMsg(T("settings.updateNotSupported"), "warn");
                OpenReleasePage();
                return;
            }
            if (!ShowAsk(string.Format(T("settings.updateFoundAsk"), LatestUpdate.Tag, VersionText), "info")) return;
            StartSelfUpdate();
        }

        private void SetUpdatePhase(string phase)
        {
            try
            {
                if (Form != null && Form.IsHandleCreated && !Form.IsDisposed)
                {
                    Form.BeginInvoke((MethodInvoker)delegate
                    {
                        UpdateBusyPhase = phase;
                        if (SettingsPage != null) SettingsPage.SyncUpdate();
                    });
                }
            }
            catch { }
        }

        public void StartSelfUpdate()
        {
            if (UpdateBusy || !UpdateAvailable || LatestUpdate == null) return;
            if (!CanSelfUpdate)
            {
                ShowMsg(T("settings.updateNotSupported"), "warn");
                OpenReleasePage();
                return;
            }
            UpdateInfo info = LatestUpdate;
            UpdateBusy = true;
            UpdateBusyPhase = "download";
            UpdatePercent = 0;
            if (SettingsPage != null) SettingsPage.SyncUpdate();
            LogStart("self-update start tag=" + info.Tag + " url=" + info.ZipUrl);
            string targetDir = Here;
            string version = VersionText;
            int pid = Process.GetCurrentProcess().Id;
            System.Threading.ThreadPool.QueueUserWorkItem(delegate(object state)
            {
                string tempRoot = "";
                bool helperStarted = false;
                try
                {
                    tempRoot = SelfUpdate.CreateTempRoot(info.Tag);
                    Directory.CreateDirectory(tempRoot);
                    string zipPath = Path.Combine(tempRoot, "update.zip");
                    string appDir = Path.Combine(tempRoot, "app");
                    SelfUpdate.DownloadZip(info.ZipUrl, zipPath, version, delegate(int pct)
                    {
                        try
                        {
                            if (Form != null && Form.IsHandleCreated && !Form.IsDisposed)
                            {
                                Form.BeginInvoke((MethodInvoker)delegate
                                {
                                    UpdatePercent = pct;
                                    if (SettingsPage != null) SettingsPage.SyncUpdate();
                                });
                            }
                        }
                        catch { }
                    });
                    SetUpdatePhase("extract");
                    SelfUpdate.VerifyZip(zipPath, info);
                    SelfUpdate.ExtractZip(zipPath, appDir);
                    SelfUpdate.ValidateExtracted(appDir, info.Tag);
                    SelfUpdate.StartApplyHelper(targetDir, appDir, tempRoot, pid);
                    helperStarted = true;
                    LogStart("self-update helper started for " + info.Tag);
                    if (Form != null && Form.IsHandleCreated && !Form.IsDisposed)
                    {
                        Form.BeginInvoke((MethodInvoker)delegate
                        {
                            UpdateBusyPhase = "restart";
                            if (SettingsPage != null) SettingsPage.SyncUpdate();
                            try { Form.Close(); } catch { }
                        });
                    }
                }
                catch (Exception ex)
                {
                    LogStart("self-update failed: " + ex.Message);
                    if (!helperStarted && tempRoot.Length > 0)
                    {
                        try { if (Directory.Exists(tempRoot)) Directory.Delete(tempRoot, true); } catch { }
                    }
                    try
                    {
                        if (Form != null && Form.IsHandleCreated && !Form.IsDisposed)
                        {
                            Form.BeginInvoke((MethodInvoker)delegate
                            {
                                UpdateBusy = false;
                                UpdateBusyPhase = "";
                                UpdatePercent = 0;
                                if (SettingsPage != null) SettingsPage.SyncUpdate();
                                ShowMsg(string.Format(T("settings.updateInstallError"), ex.Message), "warn");
                            });
                        }
                    }
                    catch { }
                }
            });
        }

        // ---------------------------------------------------------------- shell

        private void BuildShell()
        {
            Form = new Form();
            Form.Text = T("title");
            if (VersionText.Length > 0) Form.Text = Form.Text + "  " + VersionText;
            Form.Size = new Size(1180, 760);
            Form.MinimumSize = new Size(980, 620);
            Form.StartPosition = FormStartPosition.CenterScreen;
            Form.Font = FontBase;
            Form.AutoScaleMode = AutoScaleMode.None;

            // icon: only for source runs; the compiled exe embeds the icon group
            try
            {
                if (!IsBuiltExe)
                {
                    string icoFile = Path.Combine(Here, "CleanC.ico");
                    if (File.Exists(icoFile)) Form.Icon = new Icon(icoFile, 32, 32);
                    else
                    {
                        string exePath = Process.GetCurrentProcess().MainModule.FileName;
                        if (!string.IsNullOrEmpty(exePath)) Form.Icon = Icon.ExtractAssociatedIcon(exePath);
                    }
                }
            }
            catch (Exception ex) { LogStart("icon: " + ex.Message); }

            Header = new Panel();
            Header.Tag = "header";
            Header.Dock = DockStyle.Top;
            Header.Height = 60;
            Form.Controls.Add(Header);

            LogoBox = new PictureBox();
            LogoBox.Location = new Point(16, 8);
            LogoBox.Size = new Size(44, 44);
            LogoBox.SizeMode = PictureBoxSizeMode.StretchImage;
            LogoBox.BackColor = Color.Transparent;
            LogoBox.TabStop = false;
            try
            {
                string logoPng = Path.Combine(Here, "logo64.png");
                if (File.Exists(logoPng))
                {
                    using (FileStream fs = new FileStream(logoPng, FileMode.Open, FileAccess.Read, FileShare.Read))
                    using (Image logoImg = Image.FromStream(fs))
                    {
                        LogoBox.Image = new Bitmap(logoImg);
                    }
                }
                else
                {
                    string logoIco = Path.Combine(Here, "CleanC.ico");
                    if (File.Exists(logoIco))
                    {
                        using (Icon lic = new Icon(logoIco, 64, 64)) { LogoBox.Image = lic.ToBitmap(); }
                    }
                    else
                    {
                        string lexe = Process.GetCurrentProcess().MainModule.FileName;
                        using (Icon lic = Icon.ExtractAssociatedIcon(lexe)) { if (lic != null) LogoBox.Image = lic.ToBitmap(); }
                    }
                }
            }
            catch { }
            Header.Controls.Add(LogoBox);

            LblTitle = new Label();
            LblTitle.Text = T("title");
            LblTitle.Font = new Font("Microsoft YaHei UI", 14f, FontStyle.Bold);
            LblTitle.Location = new Point(70, 10);
            LblTitle.Size = new Size(420, 26);
            Header.Controls.Add(LblTitle);

            LblSub = new Label();
            LblSub.Text = T("subtitle");
            LblSub.Tag = "muted";
            LblSub.Location = new Point(72, 36);
            LblSub.Size = new Size(520, 18);
            Header.Controls.Add(LblSub);

            LblFree = new Label();
            LblFree.Text = "";
            LblFree.Tag = "muted";
            LblFree.Size = new Size(300, 20);
            Header.Controls.Add(LblFree);

            LblAdmin = new Label();
            LblAdmin.Text = "";
            LblAdmin.Size = new Size(200, 20);
            Header.Controls.Add(LblAdmin);

            BtnElevate = new Button();
            BtnElevate.Text = T("common.elevate");
            BtnElevate.Size = new Size(130, 26);
            BtnElevate.Click += delegate { StartElevated(); };
            Header.Controls.Add(BtnElevate);

            Status = new StatusStrip();
            LblStatus = new ToolStripStatusLabel();
            LblStatus.Text = T("status.ready");
            LblStatus.AutoSize = false;
            LblStatus.Width = 860;
            LblStatus.TextAlign = ContentAlignment.MiddleLeft;
            Status.Items.Add(LblStatus);

            BarVal = 0;
            Bar = new Panel();
            Bar.Width = 220;
            Bar.Height = 12;
            Bar.Paint += delegate(object sender, PaintEventArgs e)
            {
                try
                {
                    Panel pnl = (Panel)sender;
                    e.Graphics.Clear(P("border"));
                    if (BarVal > 0)
                    {
                        int w = (int)((pnl.Width - 2) * BarVal);
                        if (w > 0)
                        {
                            using (SolidBrush br = new SolidBrush(BarFill))
                            {
                                e.Graphics.FillRectangle(br, 1, 1, w, pnl.Height - 3);
                            }
                        }
                    }
                }
                catch { }
            };
            ToolStripControlHost barTag = new ToolStripControlHost(Bar);
            barTag.Alignment = ToolStripItemAlignment.Right;
            Status.Items.Add(barTag);
            Form.Controls.Add(Status);

            Sidebar = new Panel();
            Sidebar.Tag = "sidebar";
            Sidebar.Dock = DockStyle.Left;
            Sidebar.Width = 196;
            Form.Controls.Add(Sidebar);

            LblVer = new Label();
            LblVer.Tag = "muted";
            LblVer.Dock = DockStyle.Bottom;
            LblVer.Height = 34;
            LblVer.TextAlign = ContentAlignment.MiddleCenter;
            LblVer.Text = T("common.version") + " " + VersionText;
            Sidebar.Controls.Add(LblVer);

            LblUpdate = new LinkLabel();
            LblUpdate.Tag = "muted";
            LblUpdate.Dock = DockStyle.Bottom;
            LblUpdate.Height = 26;
            LblUpdate.TextAlign = ContentAlignment.MiddleCenter;
            LblUpdate.Visible = false;
            LblUpdate.Font = new Font("Microsoft YaHei UI", 8.5f);
            LblUpdate.LinkColor = Color.FromArgb(0, 103, 184);
            LblUpdate.ActiveLinkColor = Color.FromArgb(0, 120, 215);
            LblUpdate.LinkClicked += delegate { PromptSelfUpdate(); };
            Sidebar.Controls.Add(LblUpdate);

            ContentHost = new Panel();
            ContentHost.Dock = DockStyle.Fill;
            Form.Controls.Clear();
            Form.Controls.Add(ContentHost);
            Form.Controls.Add(Sidebar);
            Form.Controls.Add(Status);
            Form.Controls.Add(Header);

            Header.Resize += delegate { UpdateHeaderInfo(); };
            Form.Shown += delegate
            {
                LogStart("form shown");
                UpdateHeaderInfo();
                UpdateNavStyle();
                if (!SelfTest && SettingBool("autoUpdateCheck")) CheckForUpdates(false);
                try
                {
                    if (IsBuiltExe)
                    {
                        string icoPath = Path.Combine(Here, "CleanC.ico");
                        if (File.Exists(icoPath))
                        {
                            Icon iconSmall = new Icon(icoPath, 24, 24);
                            Icon iconBig = new Icon(icoPath, 64, 64);
                            Native.SendMessage(Form.Handle, 0x0080, IntPtr.Zero, iconSmall.Handle);
                            Native.SendMessage(Form.Handle, 0x0080, new IntPtr(1), iconBig.Handle);
                        }
                    }
                }
                catch { }
            };

            ThemeTimer = new Timer();
            ThemeTimer.Interval = 3000;
            ThemeTimer.Tick += delegate { if (SettingStr("theme") == "auto") ApplyTheme(false); };
            ThemeTimer.Start();
        }

        private void BuildNav()
        {
            int navY = 12;
            foreach (string nk in NavKeys)
            {
                Button nb = new Button();
                nb.Tag = "nav";
                nb.Text = "  " + T("nav." + nk + ".title");
                nb.TextAlign = ContentAlignment.MiddleLeft;
                nb.FlatStyle = FlatStyle.Flat;
                nb.FlatAppearance.BorderSize = 0;
                nb.Font = FontNav;
                nb.Location = new Point(8, navY);
                nb.Size = new Size(180, 42);
                nb.Anchor = AnchorStyles.Top | AnchorStyles.Left;
                string pageKey = nk;
                nb.Click += delegate { ShowPage(pageKey); };
                NavButtons[nk] = nb;
                Sidebar.Controls.Add(nb);
                navY += 46;
            }
            Sidebar.Controls.SetChildIndex(LblVer, 0);
            if (LblUpdate != null) Sidebar.Controls.SetChildIndex(LblUpdate, 0);
            Sidebar.Controls.SetChildIndex(LblVer, 1);
        }

        public void ShowPage(string name)
        {
            if (!PagePanels.ContainsKey(name)) return;
            PageName = name;
            foreach (KeyValuePair<string, Control> kv in PagePanels)
            {
                kv.Value.Visible = string.Equals(kv.Key, name, StringComparison.OrdinalIgnoreCase);
            }
            if (Pal.Count > 0 && PagePanels.ContainsKey(name))
            {
                bool curDark = LastDark.HasValue && LastDark.Value;
                bool wasDark;
                if (!pageThemedDark.TryGetValue(name, out wasDark) || wasDark != curDark)
                {
                    ApplyThemeRecurse(PagePanels[name], P("bg"));
                    pageThemedDark[name] = curDark;
                }
            }
            UpdateNavStyle();
            SetStatus(T("nav." + name + ".desc"));
            ResetProgress();
            try
            {
                if (name == "clean") Clean.OnShow();
                else if (name == "shader") Shader.OnShow();
                else if (name == "apps") Apps.OnShow();
                else if (name == "drives") Drives.OnShow();
                else if (name == "drivers") DriverStorePage.OnShow();
                else if (name == "settings") SettingsPage.OnShow();
            }
            catch (Exception ex) { LogStart("page show error " + name + ": " + ex.Message); }
        }

        public void UpdateHeaderInfo()
        {
            try
            {
                double free = 0, total = 0;
                try
                {
                    DriveInfo di = new DriveInfo("C");
                    free = (double)di.AvailableFreeSpace;
                    total = (double)di.TotalSize;
                }
                catch { }
                LblFree.Text = string.Format(T("common.freeC"), Math.Round(free / 1073741824.0, 2), Math.Round(total / 1073741824.0, 0));
                LblAdmin.Text = IsAdmin ? T("common.adminYes") : T("common.adminNo");
                LblAdmin.Tag = "muted";
                BtnElevate.Visible = !IsAdmin;
                int w = Header.ClientSize.Width;
                BtnElevate.Location = new Point(w - 146, 17);
                LblAdmin.Location = new Point(w - 356, 20);
                LblAdmin.Size = new Size(200, 20);
                LblAdmin.TextAlign = ContentAlignment.MiddleRight;
                LblFree.Location = new Point(w - 620, 20);
                LblFree.Size = new Size(250, 20);
                LblFree.TextAlign = ContentAlignment.MiddleRight;
            }
            catch { }
        }

        public void StartElevated()
        {
            try
            {
                string exePath = Application.ExecutablePath;
                ProcessStartInfo psi;
                if (!string.IsNullOrEmpty(exePath) && exePath.ToLowerInvariant().EndsWith(".exe"))
                {
                    psi = new ProcessStartInfo(exePath);
                }
                else
                {
                    string ps = Process.GetCurrentProcess().MainModule.FileName;
                    psi = new ProcessStartInfo(ps, "-NoProfile -ExecutionPolicy Bypass -File \"" + Application.StartupPath + "\"");
                }
                psi.Verb = "runas";
                psi.UseShellExecute = true;
                Process.Start(psi);
                Form.Close();
            }
            catch
            {
                ShowMsg(T("msg.elevateFailed"), "error");
            }
        }

        // ---------------------------------------------------------------- self test

        public int RunSelfTest()
        {
            bool ok = true;
            Stopwatch sw = Stopwatch.StartNew();
            int pageCount = 0;
            if (ShotDir.Length > 0)
            {
                try
                {
                    Form.Show();
                    ApplyTheme(true);
                    Application.DoEvents();
                    if (!Directory.Exists(ShotDir)) Directory.CreateDirectory(ShotDir);
                    foreach (string nk in NavKeys)
                    {
                        if (PagePanels.ContainsKey(nk))
                        {
                            ShowPage(nk);
                            Application.DoEvents();
                            System.Threading.Thread.Sleep(150);
                            Application.DoEvents();
                            Bitmap bmp = new Bitmap(Form.Width, Form.Height);
                            Form.DrawToBitmap(bmp, new Rectangle(0, 0, Form.Width, Form.Height));
                            bmp.Save(Path.Combine(ShotDir, "page-" + nk + ".png"), System.Drawing.Imaging.ImageFormat.Png);
                            bmp.Dispose();
                        }
                    }
                }
                catch (Exception ex) { LogStart("shot error: " + ex.Message); }
            }
            try
            {
                foreach (string nk in NavKeys)
                {
                    if (PagePanels.ContainsKey(nk)) { ShowPage(nk); pageCount++; Application.DoEvents(); }
                }
                ShowPage("clean");
                UpdateHeaderInfo();
                ApplyTheme(true);
                Application.DoEvents();
            }
            catch (Exception ex)
            {
                ok = false;
                LogStart("selftest exception: " + ex.ToString());
            }
            int rows = 0;
            try { if (Clean != null) rows = Clean.RowCount; } catch { }
            string guardReason = Engine.TestTargetSafe(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "System32\\drivers"), false, false, false);
            if (guardReason != "protected system path")
            {
                ok = false;
                LogStart("selftest guard failed: " + (guardReason ?? "allowed"));
            }
            string res;
            if (ok && MissingUiKeys.Count == 0)
            {
                res = "selftest ok rules=" + CleanRules.Count + " rows=" + rows + " categories=" + Categories.Count +
                      " shaders=" + ShaderItems.Count + " profiles=" + Profiles.Count + " pages=" + pageCount +
                      " admin=" + IsAdmin + " ms=" + sw.ElapsedMilliseconds;
            }
            else
            {
                res = "selftest FAIL ok=" + ok + " missing=" + string.Join(",", MissingUiKeys.ToArray()) + " rows=" + rows;
            }
            LogStart(res);
            try { File.WriteAllText(Path.Combine(Here, "selftest-result.txt"), res, new UTF8Encoding(true)); } catch { }
            try { Form.Dispose(); } catch { }
            return 0;
        }
    }
}
