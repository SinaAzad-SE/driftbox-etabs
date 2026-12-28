// Drift Box - entry point.
//
//   DriftBox.exe                 connects to the ETABS that is open
//   DriftBox.exe --pid 1234      connects to the ETABS with this process id (used by the plugin)

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DriftBox
{
    static class Program
    {
        [DllImport("user32.dll")]
        static extern bool SetProcessDPIAware();

        [STAThread]
        static int Main(string[] args)
        {
            SetProcessDPIAware();
            Dictionary<string, string> a = new Dictionary<string, string>();
            for (int i = 0; i + 1 < args.Length; i += 2) a[args[i].TrimStart('-')] = args[i + 1];
            string s;
            int pid = 0;
            if (a.TryGetValue("pid", out s)) int.TryParse(s, out pid);
            Etabs.HookApiAssembly(pid);
            Application.SetUnhandledExceptionMode(UnhandledExceptionMode.CatchException);
            Application.ThreadException += delegate(object o, System.Threading.ThreadExceptionEventArgs e) { Unexpected(e.Exception); };
            AppDomain.CurrentDomain.UnhandledException += delegate(object o, UnhandledExceptionEventArgs e)
            {
                Unexpected(e.ExceptionObject as Exception);
            };
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) App.Scale = g.DpiX / 96f;
            if (a.TryGetValue("scale", out s)) App.Scale = float.Parse(s, System.Globalization.CultureInfo.InvariantCulture);
            return Start(pid, a);
        }

        static void Unexpected(Exception ex)
        {
            if (ex != null) MessageBox.Show("Something went wrong: " + ex.Message + "\r\n\r\n" + App.Log(ex), App.Name, MessageBoxButtons.OK,
                MessageBoxIcon.Warning);
        }

        [MethodImpl(MethodImplOptions.NoInlining)]          // the API assembly must be hooked before this is compiled
        static int Start(int pid, Dictionary<string, string> a)
        {
            if (a.ContainsKey("shots")) return Shots.Take(pid, a);
            Application.Run(new MainForm(pid));
            return 0;
        }
    }
}
