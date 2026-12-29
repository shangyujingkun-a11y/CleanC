// CleanC Program.cs -- entry point: GUI, -SelfTest (with optional -ShotDir), -AutoClean, -Root.
using System;
using System.IO;
using System.Windows.Forms;

namespace CleanC
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object sender, System.Threading.ThreadExceptionEventArgs e)
            {
                try
                {
                    File.AppendAllText(Path.Combine(Path.GetTempPath(), "cleanc-start.log"), "UI exception: " + e.Exception.ToString() + "\r\n");
                }
                catch { }
            };

            bool selfTest = false;
            bool autoClean = false;
            string shotDir = "";
            string root = "";
            string cleanupDir = "";
            for (int i = 0; i < args.Length; i++)
            {
                string a = args[i].ToLowerInvariant();
                if (a == "-applyupdate" || a == "/applyupdate")
                {
                    if (i + 4 < args.Length)
                        return SelfUpdate.ApplyUpdate(args[i + 1], args[i + 2], args[i + 3], args[i + 4]);
                }
                else if (a == "-selftest" || a == "/selftest") selfTest = true;
                else if (a == "-autoclean" || a == "/autoclean") autoClean = true;
                else if ((a == "-shotdir" || a == "/shotdir") && i + 1 < args.Length) shotDir = args[++i];
                else if ((a == "-root" || a == "/root") && i + 1 < args.Length) root = args[++i];
                else if ((a == "-updatecleanup" || a == "/updatecleanup") && i + 1 < args.Length) cleanupDir = args[++i];
            }

            string here = root;
            if (string.IsNullOrEmpty(here))
            {
                try { here = Path.GetDirectoryName(typeof(Program).Assembly.Location); } catch { }
            }
            if (string.IsNullOrEmpty(here)) here = AppDomain.CurrentDomain.BaseDirectory;
            here = here.TrimEnd('\\');

            string flag = Path.Combine(here, "selftest.flag");
            if (File.Exists(flag))
            {
                selfTest = true;
                try { File.Delete(flag); } catch { }
            }

            // headless mode used by the scheduled task: CleanC.exe -AutoClean [-Tier N] [-Age N]
            if (autoClean) return AutoClean.Run(here, args);

            if (!string.IsNullOrEmpty(cleanupDir)) SelfUpdate.StartCleanup(cleanupDir);
            if (!selfTest) SelfUpdate.CleanupStale();

            App app;
            try { app = new App(here, selfTest, shotDir); }
            catch (Exception ex)
            {
                MessageBox.Show(ex.Message, "CleanC", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
            if (selfTest) return app.RunSelfTest();

            app.ShowPage("clean");
            app.ApplyTheme(true);
            app.LogStart("boot: theme applied, showing form");
            Application.Run(app.Form);
            return 0;
        }
    }
}
