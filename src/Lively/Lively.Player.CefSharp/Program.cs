using Lively.Common;
using System;
using System.IO;
using System.Windows.Forms;

namespace Lively.Player.CefSharp
{
    internal static class Program
    {
        /// <summary>
        /// The main entry point for the application.
        /// </summary>
        [STAThread]
        static void Main()
        {
            // Preserve the former Framework App.config DPI policy before creating windows.
            Application.SetHighDpiMode(HighDpiMode.PerMonitorV2);
            try
            {
                //Deleting old CEF logfile if any.
                File.Delete(Path.Combine(Constants.CommonPaths.TempCefDir, "logfile.txt"));
            }
            catch { }

            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Form1());
        }
    }
}
