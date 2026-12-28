// Drift Box - the window.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Windows.Forms;

namespace DriftBox
{
    public class MainForm : Form
    {
        readonly Worker worker;
        Etabs etabs;                        // used on the worker thread only
        int pid;
        string tower = "";                  // the tower to be read; "" = the active one
        Reading data;
        Options opt = new Options();
        CheckResult result;
        double[] compareX, compareY;        // drift of the softened model, for the dashed line
        bool filling;                       // the controls are being set by the program
        bool typed;                         // the user has written into one of the factor fields

        // left side
        readonly Panel side = new Panel { Dock = DockStyle.Left, BackColor = Ink.Panel },
            scroll = new Panel { Dock = DockStyle.Fill, AutoScroll = true };
        readonly TableLayoutPanel form = new TableLayoutPanel { ColumnCount = 3, AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        readonly ComboBox cbEtabs = Look.Choice(296), cbCode = Look.Choice(296), cbRow = Look.Choice(296), cbCol = Look.Choice(296),
            cbSdc = Look.Choice(90), cbNu = Look.Choice(176), cbBase = Look.Choice(176), cbPlace = Look.Choice(176), cbTower = Look.Choice(176);
        readonly TextBox tRx = Look.Number(66), tRy = Look.Number(66), tCx = Look.Number(66), tCy = Look.Number(66), tIx = Look.Number(66),
            tRhoX = Look.Number(66), tRhoY = Look.Number(66), tLimit = Look.Number(66), tS1 = Look.Number(66), tWind = Look.Number(66);
        readonly ListView cases = new ListView { View = View.Details, CheckBoxes = true, FullRowSelect = true,
            HeaderStyle = ColumnHeaderStyle.Nonclickable, HideSelection = true, BorderStyle = BorderStyle.None, ShowItemToolTips = true };
        readonly CheckBox kPd = Tickbox("Multiply by 1/(1 \u2212 \u03B8) if P-Delta is missing"),
            kPar = Tickbox("Lateral system not parallel to X and Y");
        readonly LinkLabel lUnits = Linked(""), lManual = Linked("Manual"), lSkip = Linked(""), lGravity = Linked(""), lSuggest = Linked("Suggested"),
            lNone = Linked("None");
        readonly Label stiffness = Look.Text("", false, Ink.Text);
        readonly Button bSetup = Look.Push("Add full-stiffness cases...", false), bRemove = Look.Push("Remove", false),
            bCheck = Look.Push("Check drift", true), bRun = Look.Push("Run analysis", false);
        readonly Dictionary<string, List<Control>> rows = new Dictionary<string, List<Control>>();

        // right side
        readonly TabStrip tabs = new TabStrip { Dock = DockStyle.Top };
        readonly Panel page = new Panel { Dock = DockStyle.Fill, BackColor = Color.White };
        readonly VerdictBox vx = new VerdictBox(), vy = new VerdictBox();
        readonly ChartBox chartX = new ChartBox(), chartY = new ChartBox();
        readonly GridBox grid = new GridBox { Dock = DockStyle.Fill };
        readonly NotesBox notes = new NotesBox { Dock = DockStyle.Fill };
        readonly EmptyBox empty = new EmptyBox { Dock = DockStyle.Fill };
        readonly Banner banner = new Banner();
        Action next;                        // what the button of the banner does
        readonly TableLayoutPanel charts = new TableLayoutPanel { ColumnCount = 2, RowCount = 2, Dock = DockStyle.Fill, BackColor = Color.White };
        readonly Panel under = new Panel { Dock = DockStyle.Bottom, BackColor = Color.White };
        readonly ComboBox cbTable = Look.Choice(170);
        readonly GridBox lines = new GridBox { Dock = DockStyle.Fill };
        readonly FlowLayoutPanel tools = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, BackColor = Color.White,
            Padding = new Padding(8, 2, 8, 2) };
        readonly Button bFactor = Look.Push("Write factors to the model...", false), bReport = Look.Push("Report", false),
            bCsv = Look.Push("Save as CSV", false), bRead = Look.Push("Read model again", false);
        readonly Label model = new Label { AutoSize = false, AutoEllipsis = true, UseMnemonic = false },
            state = new Label { AutoSize = false, AutoEllipsis = true, UseMnemonic = false, Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleLeft };
        readonly ProgressBar busy = new ProgressBar { Style = ProgressBarStyle.Marquee, MarqueeAnimationSpeed = 30, Dock = DockStyle.Right,
            Visible = false };
        readonly Panel top = new Panel { Dock = DockStyle.Top, BackColor = Color.White },
            foot = new Panel { Dock = DockStyle.Bottom, BackColor = Ink.Panel };

        static CheckBox Tickbox(string s)
        {
            return new CheckBox { Text = s, AutoSize = true, UseMnemonic = false, Margin = new Padding(0, 2, 0, 2) };
        }
        static LinkLabel Linked(string s)
        {
            return new LinkLabel { Text = s, AutoSize = true, LinkColor = Ink.Accent, ActiveLinkColor = Ink.Over,
                LinkBehavior = LinkBehavior.HoverUnderline, UseMnemonic = false, Margin = new Padding(0, 4, 10, 4) };
        }

        public MainForm(int etabsPid)
        {
            pid = etabsPid;
            Text = App.Name; Font = new Font("Segoe UI", 9f); AutoScaleMode = AutoScaleMode.None; BackColor = Color.White;
            StartPosition = FormStartPosition.CenterScreen; KeyPreview = true;
            Rectangle screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            ClientSize = new Size(Math.Min(App.Px(1240), screen.Width - App.Px(40)), Math.Min(App.Px(800), screen.Height - App.Px(60)));
            MinimumSize = new Size(App.Px(940), App.Px(560));
            try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch (Exception) { }
            BuildSide();
            BuildPage();
            BuildFrame();
            Controls.Add(page); Controls.Add(tabs); Controls.Add(top); Controls.Add(side); Controls.Add(foot);
            worker = new Worker(this);
            ShowRows("many", false);
            FillAll();
            Enable();
            ShowTab();
        }

        // ---- layout -----------------------------------------------------------------------------------

        void Row(string id, params Control[] c)
        {
            for (int i = 0; i < c.Length; i++) if (c[i] is TextBox) c[i] = Look.Field((TextBox)c[i]);
            int r = form.RowCount++;
            for (int i = 0; i < c.Length; i++) if (c[i] != null) form.Controls.Add(c[i], i, r);
            if (c.Length == 1) form.SetColumnSpan(c[0], 3);
            if (c.Length == 2) form.SetColumnSpan(c[1], 2);
            if (id.Length > 0) { if (!rows.ContainsKey(id)) rows[id] = new List<Control>(); rows[id].AddRange(c.Where(q => q != null)); }
        }

        /// <summary>Title of a group of settings, with a line above it.</summary>
        void Head(string s)
        {
            Label l = new Label { Text = s, AutoSize = false, Size = new Size(App.Px(300), App.Px(33)), TextAlign = ContentAlignment.BottomLeft,
                ForeColor = Ink.Accent, Font = new Font("Segoe UI Semibold", 9.5f), Margin = new Padding(0, App.Px(6), 0, App.Px(4)),
                UseMnemonic = false };
            bool first = form.RowCount <= 3;
            if (!first) l.Paint += delegate(object o, PaintEventArgs e)
            {
                using (Pen p = new Pen(Ink.Line)) e.Graphics.DrawLine(p, 0, App.Px(6), l.Width, App.Px(6));
            };
            else { l.Height = App.Px(20); l.Margin = new Padding(0, App.Px(2), 0, App.Px(4)); }
            Row("", l);
        }

        readonly Label lbRow = Look.Text("", false, Ink.Soft), lbCol = Look.Text("", false, Ink.Soft), lbR = Look.Text("R", false, Ink.Text),
            lbCd = Look.Text("Cd", false, Ink.Text);

        void BuildSide()
        {
            side.Width = App.Px(352);
            scroll.HorizontalScroll.Maximum = 0; scroll.AutoScroll = false; scroll.VerticalScroll.Visible = false; scroll.AutoScroll = true;
            form.Padding = new Padding(App.Px(14), App.Px(2), App.Px(6), App.Px(12));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, App.Px(122)));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, App.Px(76)));
            form.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, App.Px(104)));
            Row("many", Look.Text("ETABS", true, Ink.Text)); Row("many", cbEtabs);
            Row("tower", Look.Text("Tower", true, Ink.Text), cbTower);
            Head("Code"); Row("", cbCode);
            Row("row", lbRow); Row("row", cbRow); Row("col", lbCol); Row("col", cbCol);
            Row("limit", Look.Text("Allowable drift, %", false, Ink.Text), tLimit);
            Row("sdc", Look.Text("Seismic category", false, Ink.Text), cbSdc);
            Row("nu", Look.Text("Reduction \u03BD", false, Ink.Text), cbNu);
            Head("Factors");
            Row("", null, Look.Text("X", false, Ink.Soft), Look.Text("Y", false, Ink.Soft));
            Row("r", lbR, tRx, tRy); Row("cd", lbCd, tCx, tCy); Row("ie", Look.Text("Importance Ie", false, Ink.Text), tIx);
            Row("rho", Look.Text("\u03C1, frames only", false, Ink.Text), tRhoX, tRhoY);
            Row("s1", Look.Text("S1, g", false, Ink.Text), tS1);
            Head("Load cases for drift");
            cases.Margin = new Padding(0, App.Px(1), 0, App.Px(4));
            cases.Columns.Add("Case", App.Px(132)); cases.Columns.Add("Type", App.Px(104)); cases.Columns.Add("Dir.", App.Px(40));
            Row("", new Frame(cases, App.Px(300), App.Px(178), new Padding(1)));
            FlowLayoutPanel f = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) }; f.Controls.Add(lSuggest); f.Controls.Add(lNone);
            Row("", f);
            Head("Stiffness for drift");
            stiffness.MaximumSize = new Size(App.Px(296), 0); Row("", stiffness);
            FlowLayoutPanel g = new FlowLayoutPanel { AutoSize = true, Margin = new Padding(0) }; g.Controls.Add(bSetup); g.Controls.Add(bRemove);
            Row("", g);
            Head("Range and method");
            Row("", Look.Text("Seismic base", false, Ink.Text), cbBase);
            Row("", Look.Text("Stories", false, Ink.Text), lSkip);
            Row("", Look.Text("Drift taken at", false, Ink.Text), cbPlace);
            Row("theta", Look.Text("Loads for \u03B8", false, Ink.Text), lGravity);
            Row("theta", kPd); Row("par", kPar);
            Row("wind", Look.Text("Wind limit, h /", false, Ink.Text), tWind);
            scroll.Controls.Add(form);
            Panel go = new Panel { Dock = DockStyle.Bottom, Height = App.Px(52), BackColor = Ink.Panel,
                Padding = new Padding(App.Px(14), App.Px(8), App.Px(14), App.Px(8)) };
            bCheck.AutoSize = false; bCheck.Dock = DockStyle.Fill; bCheck.Height = App.Px(36);
            bCheck.Font = new Font("Segoe UI", 10f, FontStyle.Bold); bCheck.Margin = new Padding(0);
            go.Controls.Add(bCheck);
            side.Controls.Add(scroll); side.Controls.Add(go); side.Controls.Add(Brand());
            side.Paint += delegate(object s, PaintEventArgs e)
            {
                using (Pen p = new Pen(Ink.Line)) e.Graphics.DrawLine(p, side.Width - 1, 0, side.Width - 1, side.Height);
            };

            foreach (SeismicCode c in SeismicCode.All) cbCode.Items.Add(c);
            cbSdc.Items.AddRange(new object[] { "A", "B", "C", "D", "E", "F" });
            cbNu.Items.AddRange(new object[] { "0.5  (class I, II)", "0.4  (class III, IV)" });
            cbPlace.Items.AddRange(new object[] { "As the code says", "Edges of the floor", "Center of mass" });

            cbCode.SelectedIndexChanged += delegate { if (!filling) PickCode((SeismicCode)cbCode.SelectedItem); };
            cbRow.SelectedIndexChanged += delegate { if (!filling) { opt.LimitRow = cbRow.SelectedIndex; Stale(); } };
            cbCol.SelectedIndexChanged += delegate { if (!filling) { opt.LimitCol = cbCol.SelectedIndex; Stale(); } };
            foreach (ComboBox c in new ComboBox[] { cbSdc, cbNu, cbBase, cbPlace }) c.SelectedIndexChanged += delegate { if (!filling) Stale(); };
            foreach (TextBox t in new TextBox[] { tRx, tRy, tCx, tCy, tIx, tRhoX, tRhoY, tLimit, tS1, tWind })
            {
                TextBox q = t;
                t.TextChanged += delegate
                {
                    double v;
                    q.BackColor = Look.Read(q.Text, out v) || (q == tS1 && q.Text.Trim().Length == 0) ? Color.White
                        : Color.FromArgb(0xFD, 0xE7, 0xE7);
                    if (!filling) Stale();
                };
            }
            foreach (TextBox t in new TextBox[] { tRx, tRy, tCx, tCy, tIx }) t.TextChanged += delegate { if (!filling) typed = true; };
            foreach (CheckBox k in new CheckBox[] { kPd, kPar }) k.CheckedChanged += delegate { if (!filling) Stale(); };
            cases.ItemChecked += delegate { if (!filling) { Stale(); ShowStiffness(); } };
            lSuggest.LinkClicked += delegate { if (data == null) return; Guess.Tick(data.Model, opt); FillCases(); Stale(); };
            lNone.LinkClicked += delegate { filling = true; foreach (ListViewItem i in cases.Items) i.Checked = false; filling = false; Stale(); };
            lSkip.LinkClicked += delegate { PickStories(); };
            lGravity.LinkClicked += delegate { EditGravity(); };
            bSetup.Click += delegate { StartSetup(); };
            banner.Go.Click += delegate { if (next != null) next(); };
            bRemove.Click += delegate { StartRemove(); };
            bCheck.Click += delegate { StartCheck(); };
            cbEtabs.SelectedIndexChanged += delegate
            {
                EtabsProcess p = cbEtabs.SelectedItem as EtabsProcess;
                if (!filling && p != null && p.Pid != pid) { pid = p.Pid; etabs = null; tower = ""; StartRead(); }
            };
            cbTower.SelectedIndexChanged += delegate
            {
                if (!filling && cbTower.SelectedItem != null && (string)cbTower.SelectedItem != data.Model.Tower)
                {
                    tower = (string)cbTower.SelectedItem;
                    StartRead();
                }
            };
        }

        /// <summary>Name and icon at the head of the side panel.</summary>
        Control Brand()
        {
            Panel p = new Panel { Dock = DockStyle.Top, Height = App.Px(50), BackColor = Ink.Panel };
            Bitmap picture = null;
            try
            {
                using (Icon i = new Icon(Icon.ExtractAssociatedIcon(Application.ExecutablePath), 32, 32)) picture = i.ToBitmap();
            } catch (Exception) { }
            p.Paint += delegate(object s, PaintEventArgs e)
            {
                e.Graphics.InterpolationMode = InterpolationMode.HighQualityBicubic;
                int x = App.Px(14), d = App.Px(26);
                if (picture != null) { e.Graphics.DrawImage(picture, x, App.Px(12), d, d); x += d + App.Px(8); }
                using (Font f = new Font("Segoe UI Semibold", 12.5f))
                {
                    TextRenderer.DrawText(e.Graphics, App.Name, f, new Point(x, App.Px(13)), Ink.Text, TextFormatFlags.NoPadding);
                    x += TextRenderer.MeasureText(e.Graphics, App.Name, f, Size.Empty, TextFormatFlags.NoPadding).Width + App.Px(8);
                }
                using (Font f = new Font("Segoe UI", 8.5f)) TextRenderer.DrawText(e.Graphics, "for ETABS   v" + App.Version, f,
                    new Point(x, App.Px(20)), Ink.Soft, TextFormatFlags.NoPadding);
                using (Pen q = new Pen(Ink.Line)) e.Graphics.DrawLine(q, 0, p.Height - 1, p.Width, p.Height - 1);
            };
            lManual.AutoSize = false; lManual.TextAlign = ContentAlignment.BottomRight;
            lManual.Bounds = new Rectangle(side.Width - App.Px(84), App.Px(14), App.Px(70), App.Px(22));
            lManual.LinkClicked += delegate { OpenManual(); };
            p.Controls.Add(lManual);
            return p;
        }

        void OpenManual()
        {
            try { Process.Start(App.Manual); }
            catch (Exception ex) { state.Text = App.Manual + "   " + ex.Message; state.ForeColor = Ink.Over; }
        }

        void BuildPage()
        {
            tabs.Height = App.Px(36); tabs.Set("Drift", "Base shear", "Torsion and \u03B8", "Seismic gap", "Notes"); tabs.Changed += ShowTab;
            foreach (int i in new int[] { 0, 1 }) charts.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
            charts.RowStyles.Add(new RowStyle(SizeType.Absolute, App.Px(70))); charts.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
            vx.Dock = vy.Dock = chartX.Dock = chartY.Dock = DockStyle.Fill; vx.Margin = vy.Margin = chartX.Margin = chartY.Margin = new Padding(0);
            charts.Controls.Add(vx, 0, 0); charts.Controls.Add(vy, 1, 0); charts.Controls.Add(chartX, 0, 1); charts.Controls.Add(chartY, 1, 1);
            under.Height = App.Px(262);
            Panel bar = new Panel { Dock = DockStyle.Top, Height = App.Px(34) };
            cbTable.Location = new Point(App.Px(12), App.Px(5));
            bar.Controls.Add(cbTable);
            under.Controls.Add(lines); under.Controls.Add(bar);
            cbTable.SelectedIndexChanged += delegate { if (!filling) ShowLines(); };
            chartX.Explain = i => Hint(true, i); chartY.Explain = i => Hint(false, i);
            tools.Controls.Add(bFactor);
            bFactor.Click += delegate { StartFactors(); };
        }

        void BuildFrame()
        {
            top.Height = App.Px(50); foot.Height = App.Px(26);
            FlowLayoutPanel b = new FlowLayoutPanel { Dock = DockStyle.Right, AutoSize = true, WrapContents = false,
                Padding = new Padding(0, App.Px(6), App.Px(8), 0), BackColor = Color.White };
            b.Controls.Add(bRun); b.Controls.Add(bRead); b.Controls.Add(bCsv); b.Controls.Add(bReport);
            model.Dock = DockStyle.Fill; model.Font = new Font("Segoe UI", 10f, FontStyle.Bold); model.TextAlign = ContentAlignment.MiddleLeft;
            model.Padding = new Padding(App.Px(12), 0, 0, 0);
            top.Controls.Add(model); top.Controls.Add(b);
            state.Padding = new Padding(App.Px(12), 0, 0, 0); state.ForeColor = Ink.Soft; busy.Width = App.Px(140);
            lUnits.AutoSize = false; lUnits.Dock = DockStyle.Right; lUnits.Width = App.Px(84); lUnits.TextAlign = ContentAlignment.MiddleRight;
            lUnits.Padding = new Padding(0, 0, App.Px(8), 0);
            lUnits.LinkClicked += delegate
            {
                ContextMenuStrip menu = new ContextMenuStrip();
                foreach (string q in Units.Choices)
                {
                    string f = q;
                    ToolStripMenuItem i = new ToolStripMenuItem(new Units(f).Name) { Checked = f == U.Force };
                    i.Click += delegate { opt.Force = f; lUnits.Text = U.Name; Remember(); if (result != null) StartCheck(); };
                    menu.Items.Add(i);
                }
                menu.Show(lUnits, new Point(0, 0), ToolStripDropDownDirection.AboveRight);
            };
            foot.Controls.Add(state); foot.Controls.Add(busy); foot.Controls.Add(lUnits);
            bRead.Click += delegate { StartRead(); };
            bRun.Click += delegate { StartRun(); };
            bReport.Click += delegate { SaveReport(); };
            bCsv.Click += delegate { SaveCsv(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.KeyCode == Keys.F5) { e.Handled = true; if (bCheck.Enabled) StartCheck(); }
                if (e.KeyCode == Keys.F1) { e.Handled = true; OpenManual(); }
            };
        }

        protected override void OnShown(EventArgs e) { base.OnShown(e); if (Automatic == null) StartRead(); else Automatic(this); }
        public static Action<MainForm> Automatic;           // used for the pictures only
        protected override bool ShowWithoutActivation { get { return Automatic != null; } }

        protected override void OnFormClosed(FormClosedEventArgs e) { Remember(); worker.Dispose(); base.OnFormClosed(e); }

        // ---- jobs --------------------------------------------------------------------------------------

        void Begin(string text)
        {
            state.Text = text;
            state.ForeColor = Ink.Soft;
            busy.Visible = true;
            UseWaitCursor = true;
            Enable();
            if (result == null) Guide();
        }
        void End(string text, bool bad)
        {
            state.Text = text;
            state.ForeColor = bad ? Ink.Over : Ink.Soft;
            busy.Visible = false;
            UseWaitCursor = false;
            Enable();
            if (result == null) Guide();
        }

        void Enable()
        {
            bool idle = worker == null || !worker.Busy, has = data != null;
            side.Enabled = idle; banner.Enabled = idle; bRead.Enabled = idle; bRun.Enabled = idle && has;
            bRun.Visible = has && !data.Model.AnyResults;
            bCheck.Enabled = idle && has && data.Model.AnyResults;
            bReport.Enabled = bCsv.Enabled = idle && result != null; tabs.Enabled = true;
            bFactor.Enabled = idle && result != null && result.Scales.Any(s => !s.Case.Own && !s.ForceOk);
        }

        void Fail(Exception ex)
        {
            End("Stopped.", true);
            string text = ex.Message;
            if (ex is System.Runtime.InteropServices.COMException || ex is System.Runtime.Remoting.RemotingException
                || ex.GetType().Name.Contains("Remot"))
            {
                etabs = null;
                text = "The connection to ETABS was lost. Press \"Read model again\".";
            }
            else if (ex is MissingMethodException
                || ex is TypeLoadException) text = "This version of ETABS does not have a function that Drift Box needs. Drift Box was made for "
                    + "ETABS 22.\r\n\r\n" + ex.Message;
            else if (!(ex is EtabsException)) text = "Something went wrong: " + ex.Message + "\r\n\r\n" + App.Log(ex);
            MessageBox.Show(this, text, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        Etabs Connection()
        {
            if (etabs == null) etabs = Etabs.Attach(pid);
            return etabs;
        }

        /// <summary>The connection, as long as the model that was read is still the open one.</summary>
        Etabs Connection(ModelInfo m)
        {
            Etabs e = Connection();
            e.MustBe(m);
            return e;
        }

        public Action AfterRead;

        public void StartRead()
        {
            List<EtabsProcess> all = Etabs.Running();
            if (all.Count == 0)
            {
                data = null; result = null; model.Text = "No model"; ShowResult();
                End("ETABS is not running. Open a model in ETABS, then press \"Read model again\".", true);
                return;
            }
            if (!all.Any(p => p.Pid == pid)) { pid = all[0].Pid; etabs = null; }
            filling = true;
            cbEtabs.Items.Clear(); foreach (EtabsProcess p in all) cbEtabs.Items.Add(p);
            cbEtabs.SelectedIndex = all.FindIndex(p => p.Pid == pid);
            filling = false;
            foreach (Control c in rows["many"]) c.Visible = all.Count > 1;
            if (data != null) { Collect(); Remember(); }
            Begin("Reading the model...");
            string t = tower;
            worker.Run(() => ReadModel(Connection(), t), delegate(Reading r) { TakeModel(r); }, delegate(Exception ex) { etabs = null; Fail(ex); });
        }

        static Reading ReadModel(Etabs e, string tower)
        {
            ModelInfo m = ModelReader.Read(e, tower);
            Reading r = new Reading { Model = m, EtabsVersion = e.Version };
            e.InMeters(delegate { r.Geometry = Geometry.Read(e, m); });
            r.Setup = Setup.State(e, m);
            m.Outdated = r.Setup.Outdated;
            r.Reduction = ReductionState.Read(e, m);
            r.Fingerprint = e.Fingerprint();
            return r;
        }

        void TakeModel(Reading r)
        {
            bool same = data != null && data.Model.Path == r.Model.Path;
            bool newSetup = same && r.Setup.Exists != data.Setup.Exists;
            data = r;
            if (!same) typed = false;
            if (!same) { opt = Settings.Load(r.Model) ?? Guess.For(r.Model); Guess.Factors(r.Model, opt); result = null; }
            else if (newSetup) Guess.Tick(r.Model, opt);
            // factors that were changed in the load patterns of the model go before the remembered ones
            if (opt.Source != Guess.Source(r.Model, opt.Code)) { Guess.Values(r.Model, opt); typed = false; }
            opt.Use.RemoveWhere(q => r.Model.Case(q) == null);
            opt.Skip.RemoveWhere(q => r.Model.Stories.All(s => s.Name != q));
            if (r.Model.Stories.All(s => s.Name != opt.BaseStory)) opt.BaseStory = "";
            string name = Path.GetFileName(r.Model.Path);
            model.Text = (name.Length == 0 ? "Untitled model" : name) + "     " + r.Model.Stories.Count
                + (r.Model.Stories.Count == 1 ? " story" : " stories") + (r.Model.Tower.Length > 0 ? ", tower " + r.Model.Tower : "")
                + (r.Model.AnyResults ? "" : ", not analyzed");
            result = null;
            FillAll();
            ShowResult();
            if (r.Model.Stories.Count == 0) End("The model has no stories.", true);
            else if (!r.Model.AnyResults) End("The model has no results yet. Run the analysis, in ETABS or here.", false);
            else End("Ready. Choose the code and the load cases, then press Check drift.", false);
            if (AfterRead != null) { Action a = AfterRead; AfterRead = null; a(); }
            else if (r.Model.AnyResults && opt.Use.Count > 0) StartCheck();
        }

        void Stale() { if (result != null) { state.Text = "Settings have changed. Press Check drift (F5)."; state.ForeColor = Ink.Warn; } }

        public Action AfterCheck;

        public void StartCheck()
        {
            if (data == null || worker.Busy || !data.Model.AnyResults) return;
            string bad = Collect();
            if (bad != null) { state.Text = bad; state.ForeColor = Ink.Over; return; }
            if (opt.Use.Count == 0) { state.Text = "Select at least one load case."; state.ForeColor = Ink.Over; return; }
            Remember();
            Options o = opt;
            Reading d = data;
            Begin("Checking the drift...");
            worker.Run(delegate
            {
                Etabs e = Connection();
                if (e.Fingerprint() != d.Fingerprint) throw new ModelChanged("");
                CheckResult c = Checker.Run(e, d.Model, d.Geometry, o);
                compareX = compareY = null;
                if (c.Reduction.Active) Compare(e, d, o, c);
                return c;
            }, delegate(CheckResult c)
            {
                result = c;
                data.Reduction = c.Reduction;
                ShowStiffness();
                End("Checked " + DateTime.Now.ToString("HH:mm:ss") + " with " + o.Code.Name + ".", false);
                ShowResult();
                if (AfterCheck != null) { Action a = AfterCheck; AfterCheck = null; a(); }
            }, delegate(Exception ex) { if (ex is ModelChanged) StartRead(); else Fail(ex); });     // reading ends with a new check
        }

        /// <summary>With full-stiffness cases in use, the drift of their originals is shown beside them.</summary>
        void Compare(Etabs e, Reading d, Options o, CheckResult c)
        {
            List<string> originals = c.Steps.Where(r => r.Case.Own
                && o.Use.Contains(r.Case.Name)).Select(r => r.Case.Name.Substring(ModelReader.OwnPrefix.Length)).Distinct().Where(n =>
                { CaseInfo k = d.Model.Case(n); return k != null && k.Done; }).ToList();
            if (originals.Count == 0) return;
            Options q = new Options { Code = o.Code, LimitRow = o.LimitRow, LimitCol = o.LimitCol, X = o.X, Y = o.Y, Category = o.Category,
                BaseStory = o.BaseStory, Skip = o.Skip, Gravity = o.Gravity, AmplifyPDelta = o.AmplifyPDelta, S1 = o.S1, ForceShare = o.ForceShare,
                BaseFactor = o.BaseFactor, NonParallel = o.NonParallel, StaticDriftX = o.StaticDriftX, StaticDriftY = o.StaticDriftY };
            foreach (string s in originals) q.Use.Add(s);
            // the same place as in the check itself, so that the two lines can be compared
            q.Place = c.X.UseEdge || c.Y.UseEdge ? Place.Edge : Place.Center;
            CheckResult r2 = Checker.Run(e, d.Model, d.Geometry, q);
            compareX = Per(d.Model, r2.X); compareY = Per(d.Model, r2.Y);
        }

        static double[] Per(ModelInfo m, DirectionCheck d)
        {
            double[] v = Enumerable.Repeat(double.NaN, m.Stories.Count).ToArray();
            foreach (StoryLine l in d.Lines) v[l.S.Index] = l.Design;
            return d.Checked ? v : null;
        }

        /// <summary>ETABS sometimes returns at once without an analysis, for example right after a model was saved. Then it is asked again.</summary>
        static int Analyze(Etabs e)
        {
            int r = e.M.Analyze.RunAnalysis();
            if (r == 0 && !e.Locked) r = e.M.Analyze.RunAnalysis();
            return r;
        }

        /// <summary>The ticked cases, the full-stiffness cases and the modal cases are run, also when ETABS has them as "Do not run".</summary>
        static void SwitchOn(Etabs e, ModelInfo m, Options o)
        {
            int n = 0;
            string[] name = null;
            bool[] run = null;
            if (e.M.Analyze.GetRunCaseFlag(ref n, ref name, ref run) != 0) return;
            for (int i = 0; i < n; i++)
            {
                CaseInfo k = run[i] ? null : m.Case(name[i]);
                if (k != null && (k.Own || k.Kind == Kind.Modal || o.Use.Contains(k.Name))) e.M.Analyze.SetRunCaseFlag(k.Name, true, false);
            }
        }

        void StartRun()
        {
            if (data == null || worker.Busy) return;
            Collect(); Remember();
            Options o = opt;
            Begin("ETABS is running the analysis. This can take a while...");
            worker.Run(delegate
            {
                Etabs e = Connection(data.Model);
                SwitchOn(e, data.Model, o);
                int r = Analyze(e);
                if (r != 0) throw new EtabsException("ETABS did not finish the analysis (code " + r + "). See the messages in ETABS.");
                return ReadModel(e, tower);
            }, delegate(Reading r)
            {
                if (!r.Model.AnyResults) { TakeModel(r); End("ETABS has run no load case. Look at Analyze > Set Load Cases To Run.", true); return; }
                TakeModel(r);
            }, Fail);
        }

        // ---- full stiffness -------------------------------------------------------------------------------

        List<CaseInfo> ToCopy()
        {
            HashSet<string> names = new HashSet<string>(opt.Use.Select(u => u.StartsWith(ModelReader.OwnPrefix)
                ? u.Substring(ModelReader.OwnPrefix.Length) : u));
            return data.Model.Cases.Where(c => names.Contains(c.Name)).ToList();
        }

        void StartSetup()
        {
            if (data == null || worker.Busy) return;
            Collect();
            List<CaseInfo> l = ToCopy();
            Begin("Looking at the model...");
            worker.Run(() => Setup.Plan(Connection(data.Model), data.Model, l), delegate(SetupPlan p) { End("", false); Confirm(p); }, Fail);
        }

        void Confirm(SetupPlan p)
        {
            bool blocked = p.Problems.Count > 0;
            using (Ask a = new Ask(data.Setup.Exists ? "Update the full-stiffness cases" : "Add full-stiffness cases", blocked ? null
                : data.Setup.Exists ? "Update" : "Add", blocked ? "Close" : "Cancel"))
            {
                CheckBox run = Tickbox("Run the analysis afterwards");
                if (blocked)
                {
                    a.Say("The cases cannot be added automatically.", true);
                    foreach (string s in p.Problems) a.Say(s, false);
                    if (p.Problems.Any(s => s.Contains("frame section")))
                    {
                        a.Say("ETABS reads all sections again when cases are added through its tables, and gives a section default dimensions when "
                            + "it cannot find the file. Put the file back in that folder, or make the cases by hand once:", false);
                        a.Say("1.  Define > Named Assignment Sets > Frame Modifiers: add " + Setup.SetName
                            + "1 with all factors 1.\r\n2.  Define > Load Cases: add " + (p.PDelta ? Setup.StatePDelta : Setup.StatePlain)
                            + ", Nonlinear Static, Staged Construction. Stage 1: Add Structure, All; Change Modifiers, Group All, Frame, "
                            + Setup.SetName + "1." +
                              (p.PDelta ? " Stage 2: Load Objects, " + string.Join(" + ", p.PDeltaLoads.Select(q => Etabs.N(q.Value) + " " + q.Key))
                                  + ", with P-Delta." : "") +
                              "\r\n3.  Copy each drift case with the prefix " + ModelReader.OwnPrefix
                                  + " and let it use the stiffness at the end of that case. A response spectrum case needs a copy of its modal "
                                      + "case that does the same.", false);
                    }
                }
                else
                {
                    a.Say("Drift with full stiffness, strength with reduced stiffness, in the same model.", true);
                    a.Say("New load cases: " + string.Join(", ", p.Copy.Concat(p.Modal).Select(c => Setup.OwnName(c.Name)))
                        + ". They repeat your cases, but their stiffness has no reduction from the Direct Analysis Method." +
                          (p.PDelta ? " P-Delta is kept, with "
                              + string.Join(" + ", p.PDeltaLoads.Select(q => Etabs.N(q.Value) + " " + Bidi.Name(q.Key))) + "." : p.PDeltaKept
                              ? " P-Delta is kept." : ""), false);
                    if (!p.WholeModel) a.Say("Your own stiffness modifiers stay: the frames are put into " + p.Sets.Count
                        + " groups with equal modifiers.", false);
                    a.Say("Drift Box saves the model, keeps a copy of the file, unlocks the model and adds the cases. Then it compares all tables "
                        + "of the model; if anything else has changed, the saved model is opened again. The analysis results are deleted. In a "
                            + "model with hundreds of frame sections this takes a minute or two; it is needed only once.", false);
                    foreach (string s in p.Warnings) a.Say(s, false).ForeColor = Ink.Warn;
                    a.Say("The copies are in %LOCALAPPDATA%\\DriftBox\\backup.", false).ForeColor = Ink.Soft;
                    run.Checked = true; a.Body.Controls.Add(run);
                }
                if (a.Open(this) != DialogResult.OK) return;
                DoSetup(p, run.Checked);
            }
        }

        public void DoSetup(SetupPlan p, bool run)
        {
            Begin("Adding the full-stiffness cases...");
            worker.Run(delegate
            {
                Etabs e = Connection(data.Model);
                Setup.Apply(e, data.Model, p, s => worker.Say(t => state.Text = t + "...", s));
                if (run)
                {
                    worker.Say(t => state.Text = t, "ETABS is running the analysis. This can take a while...");
                    Analyze(e);
                }
                return ReadModel(e, tower);
            }, delegate(Reading r)
            {
                TakeModel(r);
                if (!r.Model.AnyResults) End("The cases are in the model. Run the analysis to use them.", false);
            }, delegate(Exception ex) { Fail(ex); StartRead(); });
        }

        void StartRemove()
        {
            if (data == null || worker.Busy) return;
            using (Ask a = new Ask("Remove the full-stiffness cases", "Remove", "Cancel"))
            {
                a.Say("All load cases, groups and modifier sets with the prefix " + ModelReader.OwnPrefix
                    + " are deleted. The model is unlocked, so the analysis results are deleted too.", false);
                if (a.Open(this) != DialogResult.OK) return;
            }
            Begin("Removing the cases...");
            List<string> left = null;
            worker.Run(delegate
            {
                Etabs e = Connection(data.Model);
                left = Setup.Remove(e, s => worker.Say(t => state.Text = t + "...", s));
                return ReadModel(e, tower);
            },
                delegate(Reading r)
                {
                    TakeModel(r);
                    if (left.Count > 0) End("Removed. Still in the model: " + string.Join(", ", left) + ".", false);
                    else End("Removed.", false);
                }, Fail);
        }

        // ---- scale factors ------------------------------------------------------------------------------------

        void StartFactors()
        {
            if (result == null || worker.Busy) return;
            List<SpectrumScale> l = result.Scales.Where(s => !s.Case.Own && !s.ForceOk).ToList();
            if (l.Count == 0) return;
            using (Ask a = new Ask("Scale factors of the response spectrum cases", "Write", "Cancel"))
            {
                a.Say("The factor of a case is multiplied so that its base shear reaches the share of the static base shear that the code asks for.",
                    false);
                List<KeyValuePair<CheckBox, SpectrumScale>> pick = new List<KeyValuePair<CheckBox, SpectrumScale>>();
                foreach (SpectrumScale s in l)
                {
                    CheckBox k = Tickbox(s.Case.Name + ":  " + Units.T(s.FactorNow, "0.####") + "  \u2192  " + Units.T(s.FactorNew, "0.####"));
                    k.Checked = true; a.Body.Controls.Add(k); pick.Add(new KeyValuePair<CheckBox, SpectrumScale>(k, s));
                }
                a.Say("The model is unlocked, so the analysis results are deleted. The drift check takes this factor out again where the code does "
                    + "not ask for it.", false);
                if (a.Open(this) != DialogResult.OK) return;
                List<SpectrumScale> go = pick.Where(q => q.Key.Checked).Select(q => q.Value).ToList();
                if (go.Count == 0) return;
                Begin("Writing the scale factors...");
                worker.Run(delegate
                {
                    Etabs e = Connection(data.Model);
                    e.M.SetModelIsLocked(false);
                    // a full-stiffness copy keeps the same factor as its original; the check takes the matching out of both
                    foreach (SpectrumScale s in go)
                        foreach (string name in new string[] { s.Case.Name, ModelReader.OwnPrefix + s.Case.Name })
                            if (data.Model.Case(name) != null) Setup.WriteFactor(e, name, s.FactorNew / s.FactorNow);
                    return ReadModel(e, tower);
                }, delegate(Reading r)
                {
                    foreach (SpectrumScale s in go) opt.BaseFactor[s.Case.Name] = opt.BaseFactor[ModelReader.OwnPrefix + s.Case.Name] = s.FactorBase;
                    Remember();
                    TakeModel(r);
                    End("The factors are written. Run the analysis again.", false);
                }, Fail);
            }
        }

        // ---- choices --------------------------------------------------------------------------------------------

        static string N(double v) { return double.IsNaN(v) ? "" : v.ToString("0.####", CultureInfo.InvariantCulture); }

        void FillAll()
        {
            filling = true;
            cbCode.SelectedItem = opt.Code;
            FillCode();
            filling = true;
            FillFactors();
            tRhoX.Text = N(opt.X.MomentFramesOnly ? opt.X.Rho : 1); tRhoY.Text = N(opt.Y.MomentFramesOnly ? opt.Y.Rho : 1);
            tWind.Text = N(opt.WindLimit);
            lUnits.Text = data == null ? "" : U.Name;
            cbSdc.SelectedItem = opt.Category; cbNu.SelectedIndex = opt.X.Nu < 0.45 ? 1 : 0; cbPlace.SelectedIndex = (int)opt.Place;
            kPd.Checked = opt.AmplifyPDelta; kPar.Checked = opt.NonParallel;
            if (data == null) { ShowRows("tower", false); ShowRows("wind", false); filling = false; ShowStiffness(); return; }
            cbTower.Items.Clear(); foreach (string s in data.Model.Towers) cbTower.Items.Add(s);
            cbTower.SelectedItem = data.Model.Tower; ShowRows("tower", data.Model.Towers.Count > 1);
            cbBase.Items.Clear(); cbBase.Items.Add(data.Model.BaseName);
            foreach (Story s in data.Model.Stories.Take(Math.Max(0, data.Model.Stories.Count - 1))) cbBase.Items.Add(s.Name);
            cbBase.SelectedIndex = Math.Max(0, data.Model.Stories.FindIndex(s => s.Name == opt.BaseStory) + 1);
            foreach (Control c in rows["wind"]) c.Visible = data.Model.Cases.Any(q => q.Kind == Kind.Wind);
            filling = false;
            FillCases();
            ShowSkip(); ShowGravity(); ShowStiffness();
        }

        void FillFactors()
        {
            bool was = filling;
            filling = true;
            tRx.Text = N(opt.X.R); tRy.Text = N(opt.Y.R); tCx.Text = N(opt.X.Cd); tCy.Text = N(opt.Y.Cd); tIx.Text = N(opt.X.Ie);
            tS1.Text = N(opt.S1);
            filling = was;
        }

        /// <summary>Another code brings its own limits. Factors that belong to another code are not taken over.</summary>
        void PickCode(SeismicCode k)
        {
            bool other = k.Family != opt.Code.Family;
            opt.Code = k; opt.LimitRow = k.Limits.DefaultRow; opt.LimitCol = Guess.Column(k, data == null ? null : data.Model, opt);
            opt.ForceShare = k.ForceShare.Length > 0 ? k.ForceShare[k.ForceShare.Length - 1] : 1;
            FillCode();
            if (other && data != null) { Guess.Start(data.Model, opt); FillFactors(); typed = false; }
            Stale();
        }

        void FillCode()
        {
            bool was = filling;
            filling = true;
            SeismicCode k = opt.Code;
            cbRow.Items.Clear(); foreach (string s in k.Limits.Rows) cbRow.Items.Add(s);
            cbRow.SelectedIndex = Math.Min(opt.LimitRow, cbRow.Items.Count - 1);
            cbCol.Items.Clear(); foreach (string s in k.Limits.Cols) cbCol.Items.Add(s);
            cbCol.SelectedIndex = Math.Min(opt.LimitCol, cbCol.Items.Count - 1);
            lbRow.Text = k.Limits.RowTitle; lbCol.Text = k.Limits.ColTitle; lbR.Text = k.RName; lbCd.Text = k.Custom ? "Factor on drift" : "Cd";
            tLimit.Text = N(100 * k.Limits.Ratio[0, 0]);
            ShowRows("row", !k.Custom && k.Limits.Rows.Length > 1); ShowRows("col", !k.Custom && k.Limits.Cols.Length > 1);
            ShowRows("limit", k.Custom);
            ShowRows("sdc", k.Id.StartsWith("ASCE")); ShowRows("nu", k.UsesNu); ShowRows("r", !k.Custom); ShowRows("cd", k.UsesCd);
            ShowRows("ie", k.UsesIe); ShowRows("rho", k.UsesRho);
            ShowRows("s1", k.Drift == DriftScaling.MinimumOnly); ShowRows("theta", k.HasTheta); ShowRows("par", k.Orthogonal30);
            filling = was;
        }

        void ShowRows(string id, bool on) { foreach (Control c in rows[id]) c.Visible = on; }

        static string TypeName(CaseInfo c)
        {
            if (c.Own) return "Full stiffness";
            switch (c.Kind)
            {
                case Kind.SeismicDrift: return "Seismic (Drift)";
                case Kind.Seismic: return "Seismic";
                case Kind.Spectrum: return "Spectrum";
                case Kind.Wind: return "Wind";
                case Kind.History: return "Time history";
                default: return "Combination";
            }
        }

        void FillCases()
        {
            filling = true;
            cases.BeginUpdate();
            cases.Items.Clear();
            foreach (CaseInfo c in data.Model.Cases.Where(q => q.IsLateral).OrderBy(q => q.Own ? 0 : 1).ThenBy(q => q.Kind))
            {
                string dir = (c.ActsX ? "X" : "") + (c.ActsY ? "Y" : "");
                ListViewItem i = new ListViewItem(new string[] { c.Name, TypeName(c), dir }) { Tag = c.Name, Checked = opt.Use.Contains(c.Name),
                    UseItemStyleForSubItems = true };
                if (!c.Done) { i.ForeColor = Ink.Axis; i.ToolTipText = c.Name + ": no results yet"; } else i.ToolTipText = c.Name;
                cases.Items.Add(i);
            }
            cases.EndUpdate();
            filling = false;
        }

        void ShowSkip()
        {
            Story b = data.Model.Stories.FirstOrDefault(s => s.Name == opt.BaseStory);
            int n = data.Model.Stories.Count(s => (b == null || s.Index > b.Index)),
                k = data.Model.Stories.Count(s => (b == null || s.Index > b.Index) && opt.Skip.Contains(s.Name));
            lSkip.Text = k == 0 ? "all " + n : (n - k) + " of " + n;
        }

        void ShowGravity()
        {
            lGravity.Text = opt.Gravity.Values.Any(v => v != 0)
                ? string.Join(" + ", opt.Gravity.Where(q => q.Value != 0).Take(3).Select(q => N(q.Value) + " " + q.Key))
                + (opt.Gravity.Count(q => q.Value != 0) > 3 ? " + ..." : "") : "choose...";
            if (lGravity.Text.Length > 30) lGravity.Text = lGravity.Text.Substring(0, 29) + "...";
        }

        void ShowStiffness()
        {
            if (data == null) { stiffness.Text = ""; bSetup.Visible = bRemove.Visible = false; return; }
            SetupState s = data.Setup;
            bool dam = data.Reduction.Active || data.Model.AnySteel && data.Model.Reduction.StartsWith("Tau", StringComparison.OrdinalIgnoreCase);
            bRemove.Visible = s.Exists;
            bSetup.Visible = true;
            stiffness.ForeColor = Ink.Text;
            if (s.Exists && !s.Ok)
            {
                stiffness.Text = "The full-stiffness cases are out of date. " + string.Join(" ", s.Outdated.Take(3));
                stiffness.ForeColor = Ink.Warn;
                bSetup.Text = "Update...";
            }
            else if (s.Exists)
            {
                bSetup.Text = "Update...";
                List<string> without = opt.Use.Where(u => { CaseInfo c = data.Model.Case(u);
                    return c != null && !c.Own && (c.Kind == Kind.Seismic || c.Kind == Kind.SeismicDrift || c.Kind == Kind.Spectrum); }).ToList();
                stiffness.Text = "The model has full-stiffness cases (" + ModelReader.OwnPrefix + "...). Every analysis gives both drifts.";
            }
            else if (data.Reduction.Active)
            {
                stiffness.Text = "The frames were analyzed with a factor down to " + N(data.Reduction.Smallest)
                    + " (Direct Analysis Method). The drifts are too large.";
                stiffness.ForeColor = Ink.Warn;
                bSetup.Text = "Add full-stiffness cases...";
            }
            else if (dam)
            {
                stiffness.Text = "The Direct Analysis Method is on (" + data.Model.Reduction
                    + "). After the first steel design ETABS reduces the stiffness of the frames.";
                bSetup.Text = "Add full-stiffness cases...";
            }
            else
            {
                stiffness.Text = data.Model.AnySteel ? "No reduction by the Direct Analysis Method. Nothing to do."
                    : "The model has no steel frames, so the Direct Analysis Method reduces nothing.";
                bSetup.Visible = false;
            }
        }

        /// <summary>Takes the values out of the controls. Returns a message when one of them is not usable.</summary>
        string Collect()
        {
            Func<TextBox, string, double> read = delegate(TextBox t, string what)
            {
                double v;
                if (!Look.Read(t.Text, out v) || v <= 0) throw new FormatException(what + " is not a positive number.");
                return v;
            };
            SeismicCode k = opt.Code;
            try
            {
                if (!k.Custom) { opt.X.R = read(tRx, k.RName + " in X"); opt.Y.R = read(tRy, k.RName + " in Y"); }
                if (k.UsesCd) { opt.X.Cd = read(tCx, "The factor in X"); opt.Y.Cd = read(tCy, "The factor in Y"); }
                if (k.UsesIe) opt.X.Ie = opt.Y.Ie = read(tIx, "Ie"); else opt.X.Ie = opt.Y.Ie = 1;
                if (k.UsesRho)
                {
                    opt.X.Rho = read(tRhoX, "\u03C1 in X");
                    opt.Y.Rho = read(tRhoY, "\u03C1 in Y");
                    opt.X.MomentFramesOnly = opt.X.Rho > 1;
                    opt.Y.MomentFramesOnly = opt.Y.Rho > 1;
                }
                if (k.Custom) k.Limits.Ratio[0, 0] = read(tLimit, "The allowable drift") / 100;
                double s1;
                opt.S1 = Look.Read(tS1.Text, out s1) ? s1 : double.NaN;
                if (typed) opt.DefaultFactors = false;
                if (rows["wind"][0].Visible) opt.WindLimit = read(tWind, "The wind limit");
            }
            catch (FormatException ex) { return ex.Message; }
            opt.X.Nu = opt.Y.Nu = cbNu.SelectedIndex == 1 ? 0.4 : 0.5;
            opt.Category = (string)cbSdc.SelectedItem ?? "D";
            opt.Place = (Place)Math.Max(0, cbPlace.SelectedIndex);
            opt.AmplifyPDelta = kPd.Checked; opt.NonParallel = kPar.Checked;
            opt.BaseStory = cbBase.SelectedIndex <= 0 ? "" : (string)cbBase.SelectedItem;
            opt.Use = new HashSet<string>(cases.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (string)i.Tag));
            ShowSkip();
            return null;
        }

        void Remember() { if (data != null && data.Model.Path.Length > 0) Settings.Save(data.Model.Path, opt); }

        void PickStories()
        {
            if (data == null) return;
            Collect();
            using (Ask a = new Ask("Stories in the check", "OK", "Cancel"))
            {
                Story b = data.Model.Stories.FirstOrDefault(s => s.Name == opt.BaseStory);
                CheckedListBox l = new CheckedListBox { CheckOnClick = true, BorderStyle = BorderStyle.None, IntegralHeight = false,
                    Font = new Font("Segoe UI", 9.5f) };
                foreach (Story s in Enumerable.Reverse(data.Model.Stories)) if (b == null || s.Index > b.Index) l.Items.Add(s,
                    !opt.Skip.Contains(s.Name));
                a.Body.Controls.Add(new Frame(l, App.Px(320), App.Px(Math.Min(420, 14 + 20 * Math.Max(4, l.Items.Count))), new Padding(App.Px(6))));
                if (a.Open(this) != DialogResult.OK) return;
                opt.Skip = new HashSet<string>(Enumerable.Range(0, l.Items.Count).Where(i => !l.GetItemChecked(i)).Select(i =>
                    ((Story)l.Items[i]).Name));
                ShowSkip(); Stale();
            }
        }

        void EditGravity()
        {
            if (data == null) return;
            using (Ask a = new Ask("Gravity loads for \u03B8", "OK", "Cancel"))
            {
                a.Say("Factor of each load pattern in the vertical load P of the stability coefficient. No factor needs to be larger than 1.0.",
                    false);
                TableLayoutPanel t = new TableLayoutPanel { ColumnCount = 2, AutoSize = true };
                List<KeyValuePair<string, TextBox>> box = new List<KeyValuePair<string, TextBox>>();
                foreach (KeyValuePair<string, ETABSv1.eLoadPatternType> p in data.Model.PatternType.Where(q => ModelReader.IsGravity(q.Value)
                    && !q.Key.StartsWith("~")))
                {
                    double v;
                    TextBox b = Look.Number(60);
                    b.Text = N(opt.Gravity.TryGetValue(p.Key, out v) ? v : 0);
                    t.Controls.Add(Look.Text(p.Key, false, Ink.Text)); t.Controls.Add(Look.Field(b));
                    box.Add(new KeyValuePair<string, TextBox>(p.Key, b));
                }
                Panel holder = new Panel { AutoScroll = true, Size = new Size(App.Px(330), App.Px(Math.Min(360, 34 * Math.Max(1, box.Count)))) };
                holder.Controls.Add(t);
                a.Body.Controls.Add(holder);
                if (a.Open(this) != DialogResult.OK) return;
                foreach (KeyValuePair<string, TextBox> q in box) { double v; if (Look.Read(q.Value.Text, out v) && v >= 0) opt.Gravity[q.Key] = v; }
                ShowGravity(); Stale();
            }
        }

        // ---- results -----------------------------------------------------------------------------------------------

        Units U { get { return Units.For(data == null ? null : data.Model, opt); } }

        bool WindShown { get
        {
            return result != null && !result.X.Checked && !result.Y.Checked && (result.WindX.Checked || result.WindY.Checked)
                || cbTable.SelectedItem != null && cbTable.SelectedItem.ToString().StartsWith("Wind");
        } }
        DirectionCheck Chosen(bool x) { return WindShown ? (x ? result.WindX : result.WindY) : result.Dir(x); }

        void ShowResult()
        {
            filling = true;
            cbTable.Items.Clear();
            if (result != null)
                foreach (DirectionCheck d in new DirectionCheck[] { result.X, result.Y, result.WindX,
                    result.WindY }.Where(q => q.Checked)) cbTable.Items.Add((d.Wind ? "Wind, direction " : "Direction ") + d.Name);
            if (cbTable.Items.Count > 0)
            {
                // the direction with the larger ratio first
                List<DirectionCheck> l = new DirectionCheck[] { result.X, result.Y, result.WindX, result.WindY }.Where(q => q.Checked).ToList();
                cbTable.SelectedIndex = l.IndexOf(l.Where(d => !d.Wind || l.All(q => q.Wind)).OrderByDescending(d => d.Worst == null ? 0
                    : d.Worst.Ratio).First());
            }
            filling = false;
            cbTable.Visible = cbTable.Items.Count > 0;
            int n = result == null ? 0 : result.Findings.Count(f => f.Level > 0);
            tabs.Set("Drift", "Base shear", "Torsion and \u03B8", "Seismic gap", n > 0 ? "Notes (" + n + ")" : "Notes");
            ShowLines();
            ShowTab();
            Enable();
        }

        void ShowLines()
        {
            if (result == null)
            {
                vx.Show(null);
                vy.Show(null);
                chartX.Profile = new Profile();
                chartY.Profile = new Profile();
                lines.Show(new Sheet());
                return;
            }
            DirectionCheck x = Chosen(true), y = Chosen(false);
            vx.Show(x); vy.Show(y);
            ShowCharts();
            string t = cbTable.SelectedItem == null ? "" : cbTable.SelectedItem.ToString();
            DirectionCheck d = t.EndsWith("Y") ? y : x;
            lines.Show(d.Checked ? Report.Drift(result, d, U) : new Sheet());
            // the table takes the height of its rows, the charts get the rest
            int want = App.Px(34) + lines.ColumnHeadersHeight + lines.Rows.GetRowsHeight(DataGridViewElementStates.Visible) + App.Px(10);
            under.Height = Math.Max(App.Px(120), Math.Min(want, Math.Max(App.Px(170), (int)(0.36 * page.Height))));
        }

        /// <summary>The line above the result: what is still open, and a button for the next step.</summary>
        bool Offer()
        {
            next = StartSetup;
            if (data.Setup.Exists && !data.Setup.Ok)
            {
                banner.Show("The full-stiffness cases are out of date. " + data.Setup.Outdated[0], "Update...");
                return true;
            }
            Finding open = result.Findings.Where(f => f.Level == 2).OrderBy(f => f.Id == "notrun" ? 0 : f.Id == "noT" ? 1 : f.Id == "default" ? 2
                : 3).FirstOrDefault();
            if (open != null)
            {
                bool run = open.Id == "notrun" || open.Id == "noT";
                if (run) next = StartRun;
                else if (open.Id == "default") next = delegate { opt.DefaultFactors = false; StartCheck(); };
                else next = delegate { tabs.Active = 4; };
                banner.Show(open.Line, run ? "Run analysis" : open.Id == "default" ? "Keep these values" : "See notes");
            }
            else if (result.Findings.Any(f => f.Id == "reduced"))
            {
                if (data.Setup.Exists) banner.Show("These drifts come from reduced stiffness. The model has full-stiffness cases: tick the DB_ "
                    + "cases instead.", "Update...");
                else banner.Show("These drifts come from the reduced stiffness of the Direct Analysis Method, factor " + N(data.Reduction.Smallest)
                    + ".", "Add full-stiffness cases...");
            }
            else if (result.Findings.Any(f => f.Id == "crack"))
            {
                next = delegate { tabs.Active = 4; };
                banner.Show(result.Findings.First(f => f.Id == "crack").Line, "See notes");
            }
            else return false;
            return true;
        }

        /// <summary>The two profiles above the table of the tab: drift, torsion or gap.</summary>
        void ShowCharts()
        {
            if (result == null) { chartX.Profile = new Profile(); chartY.Profile = new Profile(); return; }
            DirectionCheck x = result.X, y = result.Y;
            if (tabs.Active == 2) { chartX.Profile = Report.TorsionChart(result, x); chartY.Profile = Report.TorsionChart(result, y); }
            else if (tabs.Active == 3) { chartX.Profile = Report.GapChart(result, x, U); chartY.Profile = Report.GapChart(result, y, U); }
            else
            {
                bool wind = WindShown;
                chartX.Profile = Report.Chart(result, Chosen(true), wind ? null : compareX, "Reduced stiffness");
                chartY.Profile = Report.Chart(result, Chosen(false), wind ? null : compareY, "Reduced stiffness");
            }
        }

        public void ShowTab()
        {
            page.SuspendLayout();
            page.Controls.Clear();
            int t = tabs.Active;
            if (result == null)
            {
                Guide();
                page.Controls.Add(empty);
                page.ResumeLayout();
                return;
            }
            vx.Visible = vy.Visible = t == 0;
            charts.RowStyles[0].Height = t == 0 ? App.Px(70) : App.Px(6);
            if (t == 0) { ShowCharts(); page.Controls.Add(charts); page.Controls.Add(under); if (Offer()) page.Controls.Add(banner); }
            else if (t == 4) { notes.Show(result == null ? new List<Finding>() : result.Findings); page.Controls.Add(notes); }
            else
            {
                Sheet s = result == null ? new Sheet() : t == 1 ? Report.Shear(result, U) : t == 2 ? Report.Torsion(result, U)
                    : Report.Gaps(result, U);
                grid.Show(s);
                bool picture = t > 1 && result != null && (result.X.Checked || result.Y.Checked);
                grid.Dock = picture ? DockStyle.Bottom : DockStyle.Fill;
                if (picture)
                {
                    ShowCharts();
                    page.Controls.Add(charts);
                    grid.Height = Math.Max(App.Px(120),
                        Math.Min(grid.ColumnHeadersHeight + grid.Rows.GetRowsHeight(DataGridViewElementStates.Visible) + App.Px(10),
                        (int)(0.42 * page.Height)));
                }
                page.Controls.Add(grid);
                grid.CurrentCell = null; grid.ClearSelection();
                if (t == 1) page.Controls.Add(ShearBar());
                if (s.Note.Length > 0) page.Controls.Add(new Label { Text = s.Note, Dock = DockStyle.Top, Height = App.Px(30),
                    Padding = new Padding(App.Px(10), App.Px(7), 0, 0), ForeColor = Ink.Soft, UseMnemonic = false });
            }
            page.ResumeLayout();
        }

        /// <summary>Without a result the page says what is missing.</summary>
        void Guide()
        {
            if (data == null) empty.Show(worker != null && worker.Busy ? "Reading the model" : "No model", worker != null
                && worker.Busy ? "" : "Open a model in ETABS, then press Read model again.");
            else if (data.Model.Stories.Count == 0) empty.Show("The model has no stories",
                "Define them in ETABS with Edit > Edit Stories and Grid Systems.");
            else if (!data.Model.Cases.Any(c => c.IsLateral && !c.IsCombo)) empty.Show("No lateral load case",
                "Define seismic loads, a response spectrum or wind in ETABS and run the analysis. For drift a load pattern of the type Seismic "
                + "(Drift) is the best choice.");
            else if (!data.Model.AnyResults) empty.Show("The model has not been analyzed",
                "Run the analysis in ETABS or with the button above. The drift is checked right after it.");
            else if (opt.Use.Count == 0) empty.Show("No load case is ticked",
                "Tick the load cases for drift in the panel on the left, then press Check drift.");
            else empty.Show(worker.Busy ? "Checking the drift" : "Ready", worker.Busy ? "" : "Press Check drift.");
        }

        /// <summary>The choices that belong to the base shear: required share, static cases, factor before matching.</summary>
        Control ShearBar()
        {
            FlowLayoutPanel f = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, BackColor = Ink.Panel,
                Padding = new Padding(App.Px(10), App.Px(4), App.Px(10), App.Px(4)) };
            if (result == null || result.Scales.Count == 0)
            {
                f.Controls.Add(Look.Text("No response spectrum case is selected.", false, Ink.Soft));
                return f;
            }
            SeismicCode k = opt.Code;
            if (k.ForceShare.Length > 0)
            {
                f.Controls.Add(Pad(Look.Text("Required share", false, Ink.Text)));
                ComboBox share = Look.Choice(250);
                List<double> v = k.ForceShare.ToList();
                foreach (string s in k.ForceShareName) share.Items.Add(s);
                if (k.ForceShare.Length == 1) { v.Add(0.90); v.Add(0.85); share.Items.Add("90 %"); share.Items.Add("85 % (older codes)"); }
                share.SelectedIndex = Math.Max(0, v.FindIndex(q => Math.Abs(q - opt.ForceShare) < 1e-6));
                share.SelectedIndexChanged += delegate { opt.ForceShare = v[share.SelectedIndex]; StartCheck(); };
                f.Controls.Add(share);
                foreach (bool x in new bool[] { true, false })
                {
                    bool q = x;
                    f.Controls.Add(Pad(Look.Text("Static case " + (x ? "X" : "Y"), false, Ink.Text)));
                    ComboBox c = Look.Choice(130);
                    c.Items.Add("automatic");
                    foreach (CaseInfo i in data.Model.Cases.Where(z => !z.IsCombo && z.Done && !z.Own && z.Kind == Kind.Seismic
                        && (x ? z.ActsX : z.ActsY))) c.Items.Add(i.Name);
                    string now = x ? opt.StaticForceX : opt.StaticForceY;
                    c.SelectedIndex = Math.Max(0, c.Items.IndexOf(now));
                    c.SelectedIndexChanged += delegate
                    {
                        string s = c.SelectedIndex == 0 ? "" : (string)c.SelectedItem;
                        if (q) opt.StaticForceX = s;
                        else opt.StaticForceY = s;
                        StartCheck();
                    };
                    f.Controls.Add(c);
                }
            }
            LinkLabel l = Linked("Factors before matching...");
            l.LinkClicked += delegate { EditBase(); };
            f.Controls.Add(Pad(l));
            f.Controls.Add(bFactor);
            return f;
        }

        static Control Pad(Control c) { c.Margin = new Padding(App.Px(4), App.Px(6), App.Px(4), App.Px(2)); return c; }

        static string Original(CaseInfo c) { return c.Own ? c.Name.Substring(ModelReader.OwnPrefix.Length) : c.Name; }

        void EditBase()
        {
            using (Ask a = new Ask("Factors before matching", "OK", "Cancel"))
            {
                a.Say("If a spectrum case has already been scaled up to the static base shear, give the factor it had before, g Ie / R for a "
                    + "spectrum in g. The drifts are then calculated without that matching.", false);
                TableLayoutPanel t = new TableLayoutPanel { ColumnCount = 3, AutoSize = true };
                List<KeyValuePair<string, TextBox>> box = new List<KeyValuePair<string, TextBox>>();
                foreach (SpectrumScale s in result.Scales.GroupBy(q => Original(q.Case)).Select(q => q.First()))
                {
                    TextBox b = Look.Number(90);
                    b.Text = N(s.FactorBase);
                    t.Controls.Add(Look.Text(Original(s.Case), false, Ink.Text)); t.Controls.Add(Look.Field(b));
                    t.Controls.Add(Look.Text("in the model: " + N(s.FactorNow), false, Ink.Soft));
                    box.Add(new KeyValuePair<string, TextBox>(Original(s.Case), b));
                }
                a.Body.Controls.Add(t);
                if (a.Open(this) != DialogResult.OK) return;
                foreach (KeyValuePair<string, TextBox> q in box)
                {
                    double v;
                    if (Look.Read(q.Value.Text, out v) && v > 0) { opt.BaseFactor[q.Key] = v; opt.BaseFactor[ModelReader.OwnPrefix + q.Key] = v; }
                }
                StartCheck();
            }
        }

        string Hint(bool x, int i)
        {
            DirectionCheck d = result == null ? null : tabs.Active == 0 ? Chosen(x) : result.Dir(x);
            if (d == null || i < 0 || i >= d.Lines.Length) return "";
            StoryLine l = d.Lines[i];
            StringBuilder b = new StringBuilder(Bidi.Name(l.S.Name) + "\r\n");
            if (tabs.Active == 2) return b.Append("Largest / average " + Units.T(l.Tir, "0.00") + (l.TirFrom.Length > 0 ? ", " + l.TirFrom : "")
                + (double.IsNaN(l.Ax) ? "" : "\r\nAx " + Units.T(l.Ax, "0.00"))).ToString();
            if (tabs.Active == 3) return b.Append("Gap " + U.L(l.Gap) + " " + U.Small).ToString();
            b.Append("Drift " + Units.T(100 * l.Design, "0.000") + " % of " + Units.T(100 * l.Limit, "0.000") + " %, ratio "
                + Units.T(l.Ratio, "0.00") + "\r\n");
            b.Append("Elastic " + Units.T(100 * l.Elastic, "0.000") + " % \u00D7 " + Units.T(l.Amp, "0.##")
                + (l.PDelta > 1 ? " \u00D7 " + Units.T(l.PDelta, "0.000") : "") + "\r\n");
            if (l.From != null) b.Append(l.From.Title + (l.AtCenter ? ", center of mass" : l.At != null ? ", joint " + l.At.J.Label : ""));
            return b.ToString();
        }

        // ---- output ------------------------------------------------------------------------------------------------

        string OutName(string ext)
        {
            string file = data.Model.Path, folder = file.Length == 0 ? "" : Path.GetDirectoryName(file);
            return Path.Combine(string.IsNullOrEmpty(folder) ? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments) : folder,
                (file.Length == 0 ? "model" : Path.GetFileNameWithoutExtension(file)) + "_drift" + ext);
        }

        string PickFile(string ext, string filter)
        {
            using (SaveFileDialog d = new SaveFileDialog { Filter = filter, FileName = Path.GetFileName(OutName(ext)),
                InitialDirectory = Path.GetDirectoryName(OutName(ext)), Title = App.Name })
                return d.ShowDialog(this) == DialogResult.OK ? d.FileName : null;
        }

        public string Page() { return Report.Page(result, U, compareX, compareY, "Reduced stiffness", data.EtabsVersion); }

        void SaveReport()
        {
            string f = PickFile(".html", "Web page (*.html)|*.html");
            if (f == null) return;
            Write(f, Page(), true);
        }

        void SaveCsv()
        {
            string f = PickFile(".csv", "Table for Excel (*.csv)|*.csv");
            if (f != null) Write(f, Report.Csv(result, U), false);
        }

        void Write(string file, string text, bool open)
        {
            try
            {
                File.WriteAllText(file, text, new UTF8Encoding(true));
                End("Saved " + file, false);
                if (open) Process.Start(file);
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, "The file could not be written.\r\n\r\n" + ex.Message, App.Name, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }

        // for the pictures
        public CheckResult Result { get { return result; } }
        public Options Choices { get { return opt; } }
        public ModelInfo Model { get { return data.Model; } }
        public bool Busy { get { return worker.Busy; } }
        public string Says { get { return state.Text; } }
        public TabStripAccess Tabs { get { return new TabStripAccess(tabs); } }
        public class TabStripAccess
        {
            readonly TabStrip t;
            internal TabStripAccess(TabStrip s) { t = s; }
            public int Active { get { return t.Active; } set { t.Active = value; } }
        }
        public void Refill() { FillAll(); }
        public void Pick(string code) { cbCode.SelectedItem = SeismicCode.Find(code); }
        public bool ShowWind()
        {
            for (int i = 0; i < cbTable.Items.Count; i++) if (cbTable.Items[i].ToString().StartsWith("Wind"))
            {
                tabs.Active = 0;
                cbTable.SelectedIndex = i;
                return true;
            }
            return false;
        }
        public void ReadTower(string name) { tower = name; StartRead(); }
        public void Press(string button)
        {
            if (button == "setup") StartSetup();
            else if (button == "next") { if (next != null) next(); }
            else if (button == "factors") StartFactors();
            else if (button == "base") EditBase();
            else if (button == "gravity") EditGravity();
            else if (button == "stories") PickStories();
            else if (button == "remove") StartRemove();
            else if (button == "run") StartRun();
        }
    }
}
