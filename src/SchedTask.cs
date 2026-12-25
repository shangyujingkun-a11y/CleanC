// CleanC SchedTask.cs -- create / query / delete / run the scheduled cleanup task via schtasks.exe (task XML for full control).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace CleanC
{
    public class SchedInfo
    {
        public bool Exists = false;
        public string NextRun = "";
        public string Status = "";
    }

    public static class SchedTask
    {
        public const string TaskName = "CleanC-AutoClean";

        public static string BuildArgs(int tier, int ageDays)
        {
            string args = "-AutoClean -Tier " + tier;
            if (ageDays > 0) args += " -Age " + ageDays;
            return args;
        }

        private static string Esc(string s)
        {
            string e = SecurityElement.Escape(s ?? "");
            return e ?? "";
        }

        private static List<string> SplitCsvLine(string line)
        {
            var res = new List<string>();
            var sb = new StringBuilder();
            bool inQ = false;
            for (int i = 0; i < line.Length; i++)
            {
                char ch = line[i];
                if (ch == '"')
                {
                    if (inQ && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                    else inQ = !inQ;
                }
                else if (ch == ',' && !inQ)
                {
                    res.Add(sb.ToString());
                    sb.Length = 0;
                }
                else sb.Append(ch);
            }
            res.Add(sb.ToString());
            for (int i = 0; i < res.Count; i++) res[i] = res[i].Trim();
            return res;
        }

        public static SchedInfo Query()
        {
            var info = new SchedInfo();
            try
            {
                int rc;
                string outText = Engine.RunCapture("schtasks.exe", "/Query /TN \"" + TaskName + "\" /FO CSV /NH", 15000, out rc);
                if (rc != 0) return info;
                string line = "";
                foreach (string l in outText.Split('\n'))
                {
                    string t = l.Trim();
                    if (t.Length > 0) { line = t; break; }
                }
                if (line.Length == 0) return info;
                List<string> f = SplitCsvLine(line);
                if (f.Count == 0 || f[0].Length == 0) return info;
                info.Exists = true;
                if (f.Count >= 2) info.NextRun = f[1];
                if (f.Count >= 3) info.Status = f[2];
            }
            catch { }
            return info;
        }

        private static string DayXml(int dayOfWeek)
        {
            // DayOfWeek: 0 = Sunday .. 6 = Saturday
            switch (dayOfWeek)
            {
                case 1: return "Monday";
                case 2: return "Tuesday";
                case 3: return "Wednesday";
                case 4: return "Thursday";
                case 5: return "Friday";
                case 6: return "Saturday";
                default: return "Sunday";
            }
        }

        public static bool Create(string exePath, string arguments, bool weekly, int dayOfWeek, int hour, int minute, out string output)
        {
            output = "";
            string xmlFile = "";
            try
            {
                DateTime start = DateTime.Today.AddHours(hour).AddMinutes(minute);
                while (start <= DateTime.Now) start = start.AddDays(1);
                string user = "";
                try { user = WindowsIdentity.GetCurrent().Name; } catch { }
                var sb = new StringBuilder();
                sb.Append("<?xml version=\"1.0\" encoding=\"UTF-16\"?>\r\n");
                sb.Append("<Task version=\"1.2\" xmlns=\"http://schemas.microsoft.com/windows/2004/02/mit/task\">\r\n");
                sb.Append("  <RegistrationInfo>\r\n");
                sb.Append("    <Description>CleanC automatic cleanup (created by CleanC)</Description>\r\n");
                sb.Append("  </RegistrationInfo>\r\n");
                sb.Append("  <Triggers>\r\n");
                sb.Append("    <CalendarTrigger>\r\n");
                sb.Append("      <StartBoundary>" + start.ToString("yyyy-MM-dd") + "T" + hour.ToString("00") + ":" + minute.ToString("00") + ":00</StartBoundary>\r\n");
                sb.Append("      <Enabled>true</Enabled>\r\n");
                if (weekly)
                {
                    sb.Append("      <ScheduleByWeek>\r\n");
                    sb.Append("        <WeeksInterval>1</WeeksInterval>\r\n");
                    sb.Append("        <DaysOfWeek><" + DayXml(dayOfWeek) + "/></DaysOfWeek>\r\n");
                    sb.Append("      </ScheduleByWeek>\r\n");
                }
                else
                {
                    sb.Append("      <ScheduleByDay>\r\n");
                    sb.Append("        <DaysInterval>1</DaysInterval>\r\n");
                    sb.Append("      </ScheduleByDay>\r\n");
                }
                sb.Append("    </CalendarTrigger>\r\n");
                sb.Append("  </Triggers>\r\n");
                sb.Append("  <Principals>\r\n");
                sb.Append("    <Principal id=\"Author\">\r\n");
                sb.Append("      <UserId>" + Esc(user) + "</UserId>\r\n");
                sb.Append("      <LogonType>InteractiveToken</LogonType>\r\n");
                sb.Append("      <RunLevel>HighestAvailable</RunLevel>\r\n");
                sb.Append("    </Principal>\r\n");
                sb.Append("  </Principals>\r\n");
                sb.Append("  <Settings>\r\n");
                sb.Append("    <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>\r\n");
                sb.Append("    <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>\r\n");
                sb.Append("    <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>\r\n");
                sb.Append("    <AllowHardTerminate>true</AllowHardTerminate>\r\n");
                sb.Append("    <StartWhenAvailable>true</StartWhenAvailable>\r\n");
                sb.Append("    <RunOnlyIfNetworkAvailable>false</RunOnlyIfNetworkAvailable>\r\n");
                sb.Append("    <IdleSettings>\r\n");
                sb.Append("      <StopOnIdleEnd>false</StopOnIdleEnd>\r\n");
                sb.Append("      <RestartOnIdle>false</RestartOnIdle>\r\n");
                sb.Append("    </IdleSettings>\r\n");
                sb.Append("    <AllowStartOnDemand>true</AllowStartOnDemand>\r\n");
                sb.Append("    <Enabled>true</Enabled>\r\n");
                sb.Append("    <Hidden>false</Hidden>\r\n");
                sb.Append("    <RunOnlyIfIdle>false</RunOnlyIfIdle>\r\n");
                sb.Append("    <WakeToRun>false</WakeToRun>\r\n");
                sb.Append("    <ExecutionTimeLimit>PT4H</ExecutionTimeLimit>\r\n");
                sb.Append("    <Priority>7</Priority>\r\n");
                sb.Append("  </Settings>\r\n");
                sb.Append("  <Actions Context=\"Author\">\r\n");
                sb.Append("    <Exec>\r\n");
                sb.Append("      <Command>" + Esc(exePath) + "</Command>\r\n");
                sb.Append("      <Arguments>" + Esc(arguments) + "</Arguments>\r\n");
                sb.Append("    </Exec>\r\n");
                sb.Append("  </Actions>\r\n");
                sb.Append("</Task>\r\n");

                xmlFile = Path.Combine(Path.GetTempPath(), "cleanc-sched-" + Process.GetCurrentProcess().Id + ".xml");
                File.WriteAllText(xmlFile, sb.ToString(), Encoding.Unicode);
                int rc;
                output = Engine.RunCapture("schtasks.exe", "/Create /TN \"" + TaskName + "\" /XML \"" + xmlFile + "\" /F", 30000, out rc);
                return rc == 0;
            }
            catch (Exception ex) { output = ex.Message; return false; }
            finally
            {
                try { if (xmlFile.Length > 0 && File.Exists(xmlFile)) File.Delete(xmlFile); } catch { }
            }
        }

        public static bool Delete(out string output)
        {
            int rc;
            output = Engine.RunCapture("schtasks.exe", "/Delete /TN \"" + TaskName + "\" /F", 30000, out rc);
            return rc == 0;
        }

        public static bool RunNow(out string output)
        {
            int rc;
            output = Engine.RunCapture("schtasks.exe", "/Run /TN \"" + TaskName + "\"", 30000, out rc);
            return rc == 0;
        }
    }
}
