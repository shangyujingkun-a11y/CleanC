// CleanC UiAsync.cs -- run long work on a background thread and post UI updates back safely,
// so the window message pump never stalls (no "Not Responding") during clean / uninstall.
using System;
using System.Windows.Forms;

namespace CleanC
{
    public static class UiAsync
    {
        /// <summary>Run work on a background thread; onError (optional) is delivered on the UI thread.</summary>
        public static void Run(Form form, Action work, Action<Exception> onError)
        {
            System.Threading.Thread th = new System.Threading.Thread(delegate()
            {
                try
                {
                    if (work != null) work();
                }
                catch (Exception ex)
                {
                    if (onError != null) Post(form, delegate { onError(ex); });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        public static void Run(Form form, Action work)
        {
            Run(form, work, null);
        }

        /// <summary>Queue an action on the UI thread. Silently skipped when the form is closing or gone.</summary>
        public static void Post(Form form, MethodInvoker action)
        {
            if (action == null) return;
            try
            {
                if (form == null || form.IsDisposed || !form.IsHandleCreated) return;
                form.BeginInvoke(action);
            }
            catch { }
        }
    }
}
