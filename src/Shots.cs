// Drift Box - pictures of the window for the documentation and the tests.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows.Forms;

namespace DriftBox
{
    /// <summary>
    /// Pictures of the window: --shots FOLDER [--size 1240x800] [--code ID] [--R 3] [--base STORY] [--tower NAME]
    /// [--use CASE;CASE] [--dialogs setup,factors,base,gravity,stories] [--do setup|remove|run|factors].
    /// The window stays outside the screen and does not take the keyboard.
    /// </summary>
    static class Shots
    {
        [DllImport("user32.dll")]
        static extern bool PrintWindow(IntPtr window, IntPtr dc, uint flags);
        [DllImport("user32.dll")]
        static extern IntPtr SendMessage(IntPtr window, int message, IntPtr w, IntPtr l);
        [DllImport("dwmapi.dll")]
        static extern int DwmGetWindowAttribute(IntPtr window, int attribute, out Box box, int size);
        struct Box { public int Left, Top, Right, Bottom; }

        /// <summary>The window as Windows draws it, title bar included, without the invisible border around it.</summary>
        static void Save(Form f, string file)
        {
            Box r;
            SendMessage(f.Handle, 0x86, IntPtr.Zero, IntPtr.Zero);          // the light title bar of a window in the background
            using (Bitmap b = new Bitmap(f.Width, f.Height))
            {
                using (Graphics g = Graphics.FromImage(b)) { IntPtr dc = g.GetHdc(); PrintWindow(f.Handle, dc, 2); g.ReleaseHdc(dc); }
                if (DwmGetWindowAttribute(f.Handle, 9, out r, 16) != 0) { b.Save(file); return; }
                using (Bitmap c = b.Clone(new Rectangle(r.Left - f.Left, r.Top - f.Top, r.Right - r.Left, r.Bottom - r.Top),
                    b.PixelFormat)) c.Save(file);
            }
        }

        public static int Take(int pid, Dictionary<string, string> a)
        {
            string folder = a["shots"], s;
            Directory.CreateDirectory(folder);
            int code = 1;
            MainForm f = new MainForm(pid) { StartPosition = FormStartPosition.Manual, Location = new Point(-6000, 0), ShowInTaskbar = false };
            if (a.TryGetValue("size", out s)) f.ClientSize = new Size(int.Parse(s.Split('x')[0]), int.Parse(s.Split('x')[1]));
            Action<string> shot = delegate(string name) { Application.DoEvents(); Save(f, Path.Combine(folder, name + ".png")); };
            MainForm.Automatic = delegate
            {
                Action again = null;
                again = delegate
                {
                    if (a.TryGetValue("code", out s)) { f.Choices.Code = SeismicCode.Find(s); f.Choices.LimitRow = f.Choices.Code.Limits.DefaultRow; }
                    if (a.TryGetValue("tower", out s) && f.Model.Tower != s) { a.Remove("tower"); f.AfterRead = again; f.ReadTower(s); return; }
                    if (a.TryGetValue("base", out s)) f.Choices.BaseStory = s;
                    if (a.TryGetValue("R", out s))
                    {
                        f.Choices.X.R = f.Choices.Y.R = double.Parse(s, CultureInfo.InvariantCulture);
                        f.Choices.DefaultFactors = false;
                    }
                    if (a.TryGetValue("use", out s)) { f.Choices.Use.Clear(); foreach (string q in s.Split(';')) f.Choices.Use.Add(q); }
                    f.Choices.LimitCol = Guess.Column(f.Choices.Code, f.Model, f.Choices);
                    f.Refill();
                    if (a.TryGetValue("pick", out s)) f.Pick(s);          // as with the mouse in the list
                    if (a.TryGetValue("do", out s))
                    {
                        // presses a button and says yes to its question, then goes on when the model has been checked again
                        a.Remove("do");
                        string press = s;
                        Action go = delegate
                        {
                            shot("before");
                            Ask.Instead = q => DialogResult.OK;
                            bool started = false;
                            Timer wait = new Timer { Interval = 300 };
                            wait.Tick += delegate
                            {
                                if (f.Busy) { started = true; return; }
                                if (!started || f.Result == null && f.Model.AnyResults) return;
                                wait.Stop();
                                Ask.Instead = null;
                                for (int t = 0; t < 5; t++) { f.Tabs.Active = t; shot("after" + t); }
                                File.WriteAllText(Path.Combine(folder, "after.txt"),
                                    f.Says + "\r\n" + (f.Result == null ? "" : Report.Csv(f.Result, new Units())));
                                if (f.Result != null) File.WriteAllText(Path.Combine(folder, "report.html"), f.Page(),
                                    new System.Text.UTF8Encoding(true));
                                code = 0;
                                f.Close();
                            };
                            f.Press(press);
                            wait.Start();
                        };
                        if (f.Model.AnyResults) { f.AfterCheck = go; f.StartCheck(); } else go();
                        return;
                    }
                    f.AfterCheck = delegate
                    {
                        for (int t = 0; t < 5; t++) { f.Tabs.Active = t; shot("tab" + t); }
                        if (f.ShowWind()) shot("wind");
                        if (a.TryGetValue("dialogs", out s))
                        {
                            Ask.Instead = delegate(Ask q)
                            {
                                q.StartPosition = FormStartPosition.Manual; q.Location = new Point(-6000, 0);
                                q.Show(); Application.DoEvents();
                                Save(q, Path.Combine(folder, "dialog_" + Directory.GetFiles(folder, "dialog_*.png").Length + ".png"));
                                return DialogResult.Cancel;
                            };
                            foreach (string p in Directory.GetFiles(folder, "dialog_*.png")) File.Delete(p);
                            foreach (string d in s.Split(','))
                            {
                                f.Press(d);
                                DateTime until = DateTime.Now.AddSeconds(d == "setup" ? 6 : 1);
                                while (DateTime.Now < until) { Application.DoEvents(); System.Threading.Thread.Sleep(30); }
                            }
                        }
                        File.WriteAllText(Path.Combine(folder, "report.html"), f.Page(), new System.Text.UTF8Encoding(true));
                        File.WriteAllText(Path.Combine(folder, "table.csv"), Report.Csv(f.Result, new Units()), new System.Text.UTF8Encoding(true));
                        code = 0;
                        f.Close();
                    };
                    f.StartCheck();
                    if (f.AfterCheck != null && !f.UseWaitCursor) { shot("tab0"); f.Close(); }
                };
                f.AfterRead = again;
                f.StartRead();
            };
            Timer limit = new Timer { Interval = 580000 };
            limit.Tick += delegate { shot("timeout"); f.Close(); };
            limit.Start();
            Application.Run(f);
            return code;
        }
    }
}
