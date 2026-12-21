using System;
using System.Threading;
using System.Windows.Forms;

namespace UrlMonitor
{
    internal static class Program
    {
        private const string MutexName = @"Local\UrlMonitorTrayApp-7c3d5e1a-2b4f-4e6d-9a8c-1f2e3d4c5b6a";

        [STAThread]
        private static void Main()
        {
            bool createdNew = true;
            Mutex mutex = null;

            try
            {
                try
                {
                    mutex = new Mutex(true, MutexName, out createdNew);
                }
                catch (UnauthorizedAccessException)
                {
                    // If the mutex cannot be opened, carry on rather than refusing to start.
                    createdNew = true;
                }

                if (!createdNew)
                {
                    MessageBox.Show(
                        "URL Monitor is already running.\nLook for its icon in the system tray.",
                        "URL Monitor",
                        MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    return;
                }

                Application.EnableVisualStyles();
                Application.SetCompatibleTextRenderingDefault(false);
                Application.Run(new UrlMonitorContext());
            }
            finally
            {
                if (mutex != null)
                {
                    if (createdNew)
                    {
                        try
                        {
                            mutex.ReleaseMutex();
                        }
                        catch (ApplicationException)
                        {
                        }
                    }

                    mutex.Dispose();
                }
            }
        }
    }
}
