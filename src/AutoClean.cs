// CleanC AutoClean.cs -- headless mode for the scheduled task: CleanC.exe -AutoClean [-Tier 1|2|3] [-Age N].
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Principal;
using System.Text;

namespace CleanC
{
    public static class AutoClean
    {
        public static int Run(string here, string[] args)
        {
            int tier = 1;
            int ageDays = 0;
            if (args != null)
            {
                for (int i = 0; i < args.Length; i++)
                {
                    string a = (args[i] ?? "").ToLowerInvariant();
                    if ((a == "-tier" || a == "/tier") && i + 1 < args.Length) tier = Engine.IntValue(args[i + 1], 1);
                    else if ((a == "-age" || a == "/age") && i + 1 < args.Length) ageDays = Engine.IntValue(args[i + 1], 0);
                }
            }
            if (tier < 1) tier = 1;
            if (tier > 3) tier = 3;
            if (ageDays < 0) ageDays = 0;

            var logLines = new List<string>();
            string logPath = Path.Combine(here, "clean-log.txt");
            try
            {
                Catalog cat = Engine.LoadCatalog(Path.Combine(here, "rules.default.json"), Path.Combine(here, "rules.local.json"));
                if (cat.Rules == null || cat.Rules.Count == 0)
                {
                    File.AppendAllText(logPath, "==== CleanC auto clean: no rules found in " + here + " ====\r\n", new UTF8Encoding(true));
                    return 3;
                }
                bool admin = false;
                try
                {
                    using (WindowsIdentity wi = WindowsIdentity.GetCurrent())
                        admin = new WindowsPrincipal(wi).IsInRole(WindowsBuiltInRole.Administrator);
                }
                catch { }

                bool allowNotice = tier >= 2;
                bool allowCaution = tier >= 3;
                var selected = new List<Rule>();
                foreach (Rule r in cat.Rules)
                {
                    if (!r.Enabled) continue;
                    bool want = r.DefaultCheck;
                    if (r.Risk == "notice" && allowNotice) want = true;
                    if (r.Risk == "caution" && allowCaution) want = true;
                    if (r.Risk == "caution" && !allowCaution && r.DefaultCheck) want = false;
                    if (want) selected.Add(r);
                }

                double freeBefore = Engine.GetFreeBytes("C:");
                logLines.Add("==== CleanC auto clean " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") +
                             " tier=" + tier + " age=" + ageDays + " admin=" + admin + " selected=" + selected.Count + " ====");
                logLines.Add("Free before: " + (freeBefore / 1073741824.0).ToString("N2") + " GB");

                int i = 0;
                double totalFreed = 0;
                int totalLocked = 0;
                int errors = 0;
                foreach (Rule r in selected)
                {
                    i++;
                    string id = r.Id ?? "";
                    string desc = r.Desc ?? "";
                    try
                    {
                        RuleResult res = Engine.InvokeCleanRule(r, true, null, ageDays);
                        totalFreed += res.FreedMB;
                        totalLocked += res.Locked;
                        logLines.Add(string.Format("[{0}] {1}  freed={2} MB  locked={3}  note={4}", id, desc, res.FreedMB, res.Locked, res.Note ?? ""));
                    }
                    catch (Exception ex)
                    {
                        errors++;
                        logLines.Add(string.Format("[{0}] ERROR {1}", id, ex.Message));
                    }
                }
                double freeAfter = Engine.GetFreeBytes("C:");
                logLines.Add(string.Format("---- total freed {0} MB, locked {1}, errors {2}", Math.Round(totalFreed, 1), totalLocked, errors));
                logLines.Add("Free after: " + (freeAfter / 1073741824.0).ToString("N2") + " GB");

                string text = string.Join("\r\n", logLines.ToArray()) + "\r\n";
                try { File.AppendAllText(logPath, text, new UTF8Encoding(true)); } catch { }
                try
                {
                    string repDir = Path.Combine(here, "reports");
                    if (!Directory.Exists(repDir)) Directory.CreateDirectory(repDir);
                    string rbase = "autoclean-" + DateTime.Now.ToString("yyyyMMdd-HHmmss");
                    string rf = Path.Combine(repDir, rbase + ".txt");
                    int n = 2;
                    while (File.Exists(rf)) { rf = Path.Combine(repDir, rbase + "-" + n + ".txt"); n++; }
                    File.WriteAllText(rf, text, new UTF8Encoding(true));
                }
                catch { }
                return 0;
            }
            catch (Exception ex)
            {
                try { File.AppendAllText(logPath, "[fatal] " + ex.Message + "\r\n", new UTF8Encoding(true)); } catch { }
                return 2;
            }
        }
    }
}
