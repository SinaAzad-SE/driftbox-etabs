// Drift Box - the building blocks of the window: flat tabs, chart, grid, notes, small dialogs.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows.Forms;

namespace DriftBox
{
    public static class App
    {
        public const string Name = "Drift Box", Version = "1.0.0", Home = "https://github.com/SinaAzad-SE/driftbox-etabs",
            Manual = Home + "/blob/main/docs/manual.md";
        public static float Scale = 1f;
        public static int Px(double v) { return (int)Math.Round(v * Scale); }

        /// <summary>Writes an unexpected error to a file and returns the sentence that says where it is.</summary>
        public static string Log(Exception ex)
        {
            string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriftBox", "error.log");
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(f));
                if (File.Exists(f) && new FileInfo(f).Length > 1000000) File.Delete(f);
                File.AppendAllText(f, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) + "  " + Name + " " + Version
                    + "\r\n" + ex + "\r\n\r\n");
            }
            catch (Exception) { return "The details could not be written to " + f + "."; }
            return "The details are in " + f + ". Please add them when you report the error.";
        }
    }

    static class Look
    {
        public static Label Text(string s, bool bold, Color c)
        {
            return new Label { Text = s, AutoSize = true, ForeColor = c, Font = new Font("Segoe UI", 9f, bold ? FontStyle.Bold : FontStyle.Regular),
                Margin = new Padding(0, App.Px(4), 0, App.Px(2)), UseMnemonic = false };
        }

        public static Button Push(string s, bool main)
        {
            return new SoftButton(main) { Text = s, AutoSize = true, Margin = new Padding(0, App.Px(4), App.Px(8), App.Px(4)) };
        }

        public static GraphicsPath Round(RectangleF r, float d)
        {
            GraphicsPath p = new GraphicsPath();
            p.AddArc(r.X, r.Y, d, d, 180, 90); p.AddArc(r.Right - d, r.Y, d, d, 270, 90); p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }

        public static ComboBox Choice(int width)
        {
            ComboBox c = new ComboBox { DropDownStyle = ComboBoxStyle.DropDownList, FlatStyle = FlatStyle.System, Width = App.Px(width),
                Margin = new Padding(0, App.Px(1), 0, App.Px(5)) };
            c.DropDown += delegate
            {
                int w = c.Width;
                foreach (object o in c.Items) w = Math.Max(w, TextRenderer.MeasureText(o.ToString(), c.Font).Width + App.Px(24));
                c.DropDownWidth = Math.Min(w, App.Px(620));
            };
            // the wheel scrolls the panel, it must not change a choice by accident
            c.MouseWheel += delegate(object s, MouseEventArgs e) { if (!c.DroppedDown) ((HandledMouseEventArgs)e).Handled = true; };
            return c;
        }

        public static TextBox Number(int width)
        {
            return new TextBox { Width = App.Px(width), TextAlign = HorizontalAlignment.Right, BorderStyle = BorderStyle.None,
                Margin = new Padding(0, App.Px(1), App.Px(8), App.Px(5)) };
        }

        /// <summary>The field that is put on a form for a number.</summary>
        public static Control Field(TextBox t) { return new Frame(t, t.Width, App.Px(24), new Padding(App.Px(4), App.Px(4), App.Px(5), App.Px(2))); }

        /// <summary>Reads a number with a point or a comma; false when it is no positive number.</summary>
        public static bool Read(string s, out double v)
        {
            s = (s ?? "").Trim().Replace(',', '.').Replace('\u066B', '.');
            char[] d = s.Select(c => c >= '\u06F0' && c <= '\u06F9' ? (char)('0' + c - '\u06F0') : c >= '\u0660'
                && c <= '\u0669' ? (char)('0' + c - '\u0660') : c).ToArray();
            return double.TryParse(new string(d), NumberStyles.Float, CultureInfo.InvariantCulture, out v) && !double.IsInfinity(v)
                && !double.IsNaN(v);
        }
    }

    /// <summary>A flat button with round corners.</summary>
    class SoftButton : Button
    {
        readonly bool main;
        bool over, down;
        public SoftButton(bool primary)
        {
            main = primary;
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw,
                true);
            FlatStyle = FlatStyle.Flat; FlatAppearance.BorderSize = 0; Cursor = Cursors.Hand; UseMnemonic = false; Font = new Font("Segoe UI", 9f);
        }
        public override Size GetPreferredSize(Size p)
        {
            Size s = TextRenderer.MeasureText(Text, Font);
            return new Size(s.Width + App.Px(24), App.Px(30));
        }
        protected override void OnMouseEnter(EventArgs e) { over = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { over = down = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { down = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { down = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(Parent == null ? Color.White : Parent.BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color fill = !Enabled ? (main ? Color.FromArgb(0xB9, 0xC9, 0xDC) : Color.FromArgb(0xF7, 0xF8, 0xF9)) : main
                ? (down ? Color.FromArgb(0x12, 0x41, 0x79) : over ? Color.FromArgb(0x17, 0x4E, 0x8F) : Ink.Accent)
                : (down ? Color.FromArgb(0xE1, 0xE9, 0xF3) : over ? Color.FromArgb(0xEF, 0xF4, 0xFA) : Color.White);
            RectangleF r = new RectangleF(0.5f, 0.5f, Width - 1.5f, Height - 1.5f);
            using (GraphicsPath p = Look.Round(r, App.Px(8))) using (SolidBrush b = new SolidBrush(fill)) using (Pen q = new Pen(main ? fill : over
                && Enabled ? Ink.Accent : Color.FromArgb(0xC3, 0xC9, 0xD0)))
            { g.FillPath(b, p); g.DrawPath(q, p); }
            TextRenderer.DrawText(g, Text, Font, ClientRectangle, !Enabled ? (main ? Color.White : Color.FromArgb(0xA7, 0xAD, 0xB4)) : main
                ? Color.White : Ink.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            if (Focused && ShowFocusCues) ControlPaint.DrawFocusRectangle(g, Rectangle.Inflate(ClientRectangle, -App.Px(3), -App.Px(3)));
        }
    }

    /// <summary>A soft frame around a control that has no frame of its own.</summary>
    class Frame : Panel
    {
        readonly Control inner;
        public Frame(Control c, int width, int height, Padding inside)
        {
            inner = c; Size = new Size(width, height); Padding = inside; BackColor = Color.White; Margin = c.Margin; DoubleBuffered = true;
            c.Dock = DockStyle.Fill; Controls.Add(c);
            c.GotFocus += delegate
            {
                Invalidate();
            }; c.LostFocus += delegate { Invalidate(); }; c.BackColorChanged += delegate { BackColor = c.BackColor; };
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            base.OnPaint(e);
            using (Pen p = new Pen(inner.Focused ? Ink.Accent : Color.FromArgb(0xC3, 0xC9, 0xD0))) e.Graphics.DrawRectangle(p, 0, 0, Width - 1,
                Height - 1);
        }
    }

    /// <summary>A row of tab titles with a line under the active one.</summary>
    class TabStrip : Control
    {
        readonly List<string> names = new List<string>();
        readonly List<Rectangle> spots = new List<Rectangle>();
        int active, hot = -1;
        public event Action Changed;

        public TabStrip()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White; Font = new Font("Segoe UI", 9.5f); Cursor = Cursors.Hand; TabStop = true;
        }
        public int Active { get
        {
            return active;
        } set { if (value == active || value < 0 || value >= names.Count) return; active = value; Invalidate(); if (Changed != null) Changed(); } }
        public void Set(params string[] titles) { names.Clear(); names.AddRange(titles); if (active >= names.Count) active = 0; Invalidate(); }

        protected override void OnPaint(PaintEventArgs e)
        {
            spots.Clear();
            int x = App.Px(4);
            using (Pen line = new Pen(Ink.Line)) e.Graphics.DrawLine(line, 0, Height - 1, Width, Height - 1);
            for (int i = 0; i < names.Count; i++)
            {
                int w = TextRenderer.MeasureText(names[i], Font).Width + App.Px(14);
                Rectangle r = new Rectangle(x, 0, w, Height);
                spots.Add(r);
                TextRenderer.DrawText(e.Graphics, names[i], Font, r, i == active ? Ink.Accent : i == hot ? Ink.Text : Ink.Soft,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
                if (i == active) using (SolidBrush b = new SolidBrush(Ink.Accent)) e.Graphics.FillRectangle(b, r.X + App.Px(6), Height - App.Px(3),
                    r.Width - App.Px(12), App.Px(3));
                x += w + App.Px(2);
            }
            if (Focused && ShowFocusCues && active < spots.Count) ControlPaint.DrawFocusRectangle(e.Graphics,
                Rectangle.Inflate(spots[active], -3, -4));
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int h = spots.FindIndex(r => r.Contains(e.Location));
            if (h != hot) { hot = h; Invalidate(); }
            base.OnMouseMove(e);
        }
        protected override void OnMouseLeave(EventArgs e) { hot = -1; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e)
        {
            Focus();
            int h = spots.FindIndex(r => r.Contains(e.Location));
            if (h >= 0) Active = h;
            base.OnMouseDown(e);
        }
        protected override bool IsInputKey(Keys k) { return k == Keys.Left || k == Keys.Right || base.IsInputKey(k); }
        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (e.KeyCode == Keys.Left) Active = active - 1;
            if (e.KeyCode == Keys.Right) Active = active + 1;
            base.OnKeyDown(e);
        }
        protected override void OnGotFocus(EventArgs e) { Invalidate(); base.OnGotFocus(e); }
        protected override void OnLostFocus(EventArgs e) { Invalidate(); base.OnLostFocus(e); }
    }

    class ChartBox : Control
    {
        Profile profile = new Profile();
        readonly ToolTip tip = new ToolTip { InitialDelay = 80, ReshowDelay = 40, AutoPopDelay = 20000 };
        int last = -1;
        public Func<int, string> Explain;
        public ChartBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw,
                true);
            BackColor = Color.White;
        }
        public Profile Profile { get { return profile; } set { profile = value; last = -1; tip.Hide(this); Invalidate(); } }
        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(Color.White);
            if (Width > 60 && Height > 60) profile.Draw(new GdiCanvas(e.Graphics, App.Scale), Width / App.Scale, Height / App.Scale);
        }
        protected override void OnMouseMove(MouseEventArgs e)
        {
            int i = profile.Hit(e.Y / App.Scale);
            if (i == last || Explain == null) return;
            last = i;
            if (i < 0) tip.Hide(this); else tip.Show(Explain(i), this, e.X + App.Px(16), e.Y + App.Px(12));
        }
        protected override void OnMouseLeave(EventArgs e) { last = -1; tip.Hide(this); base.OnMouseLeave(e); }
    }

    class GridBox : DataGridView
    {
        public GridBox()
        {
            DoubleBuffered = true;
            ReadOnly = true; AllowUserToAddRows = AllowUserToDeleteRows = AllowUserToResizeRows = false; RowHeadersVisible = false;
            BackgroundColor = Color.White; BorderStyle = BorderStyle.None; GridColor = Ink.Grid;
            CellBorderStyle = DataGridViewCellBorderStyle.SingleHorizontal;
            ColumnHeadersBorderStyle = DataGridViewHeaderBorderStyle.Single; EnableHeadersVisualStyles = false;
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.AutoSize;
            ColumnHeadersDefaultCellStyle.BackColor = Ink.Panel; ColumnHeadersDefaultCellStyle.ForeColor = Ink.Text;
            ColumnHeadersDefaultCellStyle.SelectionBackColor = Ink.Panel; ColumnHeadersDefaultCellStyle.WrapMode = DataGridViewTriState.True;
            ColumnHeadersDefaultCellStyle.Font = new Font("Segoe UI", 8.5f, FontStyle.Bold);
            ColumnHeadersDefaultCellStyle.Padding = new Padding(2, 3, 2, 3);
            DefaultCellStyle.SelectionBackColor = Color.FromArgb(0xE3, 0xEE, 0xFA); DefaultCellStyle.SelectionForeColor = Ink.Text;
            DefaultCellStyle.ForeColor = Ink.Text; DefaultCellStyle.Font = new Font("Segoe UI", 9f);
            SelectionMode = DataGridViewSelectionMode.FullRowSelect; ClipboardCopyMode = DataGridViewClipboardCopyMode.EnableAlwaysIncludeHeaderText;
            AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.AllCells; RowTemplate.Height = App.Px(23); MultiSelect = true;
        }
        int ratio = -1;                     // column drawn with a bar
        protected override void OnCellPainting(DataGridViewCellPaintingEventArgs e)
        {
            double v;
            if (e.RowIndex < 0 || e.ColumnIndex != ratio
                || !double.TryParse(Convert.ToString(e.Value), NumberStyles.Any, CultureInfo.InvariantCulture, out v))
            {
                base.OnCellPainting(e);
                return;
            }
            e.PaintBackground(e.CellBounds, (e.State & DataGridViewElementStates.Selected) != 0);
            Rectangle r = new Rectangle(e.CellBounds.X + App.Px(5), e.CellBounds.Y + App.Px(5), e.CellBounds.Width - App.Px(50),
                e.CellBounds.Height - App.Px(11));
            using (SolidBrush b = new SolidBrush(Color.FromArgb(0xEC, 0xEF, 0xF2))) e.Graphics.FillRectangle(b, r);
            using (SolidBrush b = new SolidBrush(v > 1 + 1e-9 ? Ink.Over : v > 0.95 ? Color.FromArgb(0xE0, 0x9A, 0x2B)
                : Ink.Design)) e.Graphics.FillRectangle(b, r.X, r.Y, (int)(r.Width * Math.Min(1, v)), r.Height);
            TextRenderer.DrawText(e.Graphics, Convert.ToString(e.Value), e.CellStyle.Font,
                new Rectangle(e.CellBounds.Right - App.Px(44), e.CellBounds.Y, App.Px(40), e.CellBounds.Height), e.CellStyle.ForeColor,
                TextFormatFlags.Right | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPrefix);
            e.Handled = true;
        }

        public Sheet Sheet { get; private set; }
        public void Show(Sheet s)
        {
            Sheet = s;
            ratio = Array.IndexOf(s.Head, "Ratio");
            SuspendLayout();
            Columns.Clear();
            Rows.Clear();
            foreach (string h in s.Head) Columns[Columns.Add(h, h)].SortMode = DataGridViewColumnSortMode.NotSortable;
            for (int i = 0; i < s.Rows.Count; i++)
            {
                int k = Rows.Add(s.Rows[i].Cast<object>().ToArray());
                if (s.Mark[i] > 0)
                {
                    Rows[k].DefaultCellStyle.ForeColor = Rows[k].DefaultCellStyle.SelectionForeColor = s.Mark[i] == 2 ? Ink.Over : Ink.Warn;
                    if (s.Mark[i] == 2) Rows[k].DefaultCellStyle.Font = new Font("Segoe UI", 9f, FontStyle.Bold);
                }
            }
            foreach (DataGridViewColumn c in Columns)
                if (s.Rows.Count > 0 && s.Rows.All(r => { double v; return c.Index >= r.Length || r[c.Index].Length == 0
                    || double.TryParse(r[c.Index].Replace(" %", ""), NumberStyles.Any, CultureInfo.InvariantCulture, out v); })
                    && s.Rows.Any(r => c.Index < r.Length && r[c.Index].Length > 0))
                    c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
            if (ratio >= 0) { Columns[ratio].AutoSizeMode = DataGridViewAutoSizeColumnMode.None; Columns[ratio].Width = App.Px(150); }
            // a very long load case name must not push the columns behind it out of the window; the full text is in the tip
            foreach (DataGridViewColumn c in Columns)
                if (c.Index < Columns.Count - 1 && c.Width > App.Px(200))
                {
                    c.AutoSizeMode = DataGridViewAutoSizeColumnMode.None;
                    c.Width = App.Px(200);
                }
            if (Columns.Count > 0)
            {
                DataGridViewColumn last = Columns[Columns.Count - 1];
                if (last.DefaultCellStyle.Alignment != DataGridViewContentAlignment.MiddleRight)
                {
                    last.AutoSizeMode = DataGridViewAutoSizeColumnMode.Fill;
                    last.MinimumWidth = App.Px(110);
                }
            }
            ResumeLayout();
            CurrentCell = null;
            ClearSelection();
        }
    }

    /// <summary>The list of notes: a mark for the weight of the note, title, text, clause.</summary>
    class NotesBox : ScrollableControl
    {
        List<Finding> notes = new List<Finding>();
        readonly Font bold = new Font("Segoe UI", 9.5f, FontStyle.Bold), plain = new Font("Segoe UI", 9f);
        public NotesBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = Color.White; AutoScroll = true;
        }
        public void Show(List<Finding> l)
        {
            notes = l.OrderByDescending(f => f.Level).ToList();
            AutoScrollPosition = Point.Empty;
            Measure(null);
            Invalidate();
        }
        protected override void OnResize(EventArgs e) { Measure(null); base.OnResize(e); }
        protected override void OnScroll(ScrollEventArgs e) { Invalidate(); base.OnScroll(e); }
        protected override void OnMouseDown(MouseEventArgs e) { Focus(); base.OnMouseDown(e); }

        static TextFormatFlags Flags(string s)
        {
            TextFormatFlags f = TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix;
            return f;
        }

        void Measure(Graphics g)
        {
            int x = App.Px(40), w = Math.Max(App.Px(160), ClientSize.Width - x - App.Px(24)), y = App.Px(12) + AutoScrollPosition.Y;
            foreach (Finding f in notes)
            {
                int y0 = y;
                foreach (KeyValuePair<string, Font> t in new KeyValuePair<string,
                    Font>[] { new KeyValuePair<string, Font>(f.Title, bold), new KeyValuePair<string, Font>(f.Text, plain), new KeyValuePair<string,
                    Font>(f.Clause, plain) })
                {
                    if (t.Key.Length == 0) continue;
                    Size s = TextRenderer.MeasureText(t.Key, t.Value, new Size(w, 10000), Flags(t.Key));
                    if (g != null) TextRenderer.DrawText(g, t.Key, t.Value, new Rectangle(x, y, w, s.Height), t.Key == f.Clause
                        && t.Key.Length > 0 ? Ink.Soft : Ink.Text, Flags(t.Key));
                    y += s.Height + App.Px(1);
                }
                if (g != null) Mark(g, f.Level, App.Px(14), y0 + App.Px(1));
                y += App.Px(8);
                if (g != null) using (Pen p = new Pen(Ink.Grid)) g.DrawLine(p, x, y, x + w, y);
                y += App.Px(9);
            }
            if (g == null) { int h = y - AutoScrollPosition.Y; if (AutoScrollMinSize.Height != h) AutoScrollMinSize = new Size(0, h); }
        }

        static void Mark(Graphics g, int level, int x, int y)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            int d = App.Px(15);
            Color c = level == 2 ? Ink.Over : level == 1 ? Ink.Warn : Ink.Accent;
            using (SolidBrush b = new SolidBrush(c))
                if (level == 1) g.FillPolygon(b, new PointF[] { new PointF(x + d / 2f, y), new PointF(x + d, y + d), new PointF(x, y + d) });
                else g.FillEllipse(b, x, y, d, d);
            using (Font f = new Font("Segoe UI", 8f, FontStyle.Bold)) TextRenderer.DrawText(g, level == 0 ? "i" : "!", f,
                new Rectangle(x, y + (level == 1 ? App.Px(2) : 0), d, d), Color.White,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            e.Graphics.Clear(BackColor);
            if (notes.Count == 0) TextRenderer.DrawText(e.Graphics, "Nothing to report.", plain, new Point(App.Px(16), App.Px(14)), Ink.Soft);
            else Measure(e.Graphics);
        }
    }

    /// <summary>Verdict of one direction, above the charts: the ratio as a number, and what it stands for.</summary>
    class VerdictBox : Control
    {
        string head = "", text = "", number = "";
        int state;                          // DirectionCheck.State
        public VerdictBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw,
                true);
            BackColor = Color.White;
        }
        public void Show(DirectionCheck d)
        {
            StoryLine w = d == null ? null : d.Worst;
            number = "";
            if (w == null) { state = 0; head = d == null ? "" : "Direction " + d.Name; text = d == null ? "" : "not checked"; }
            else
            {
                state = d.State;
                number = Units.T(w.Ratio, w.Ratio < 9.995 ? "0.00" : "0.0");
                head = "Direction " + d.Name + (state == 1 ? " is within the limit" : state == 2 ? " exceeds the limit" : ": not final yet");
                text = Bidi.Name(w.S.Name) + ": " + Units.T(100 * w.Design, "0.00") + " % of " + Units.T(100 * w.Limit, "0.00") + " %, "
                    + w.From.Title;
            }
            Invalidate();
        }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (head.Length == 0) return;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Color c = state == 0 ? Ink.Axis : state == 1 ? Ink.Good : state == 2 ? Ink.Over : Ink.Warn, soft = state == 0 ? Ink.Panel : state == 1
                ? Color.FromArgb(0xEE, 0xF7, 0xF0) : state == 2 ? Color.FromArgb(0xFC, 0xEF, 0xEF) : Color.FromArgb(0xFF, 0xF6, 0xE3);
            Rectangle r = new Rectangle(App.Px(12), App.Px(8), Width - App.Px(24), Height - App.Px(14));
            using (GraphicsPath p = Look.Round(new RectangleF(r.X, r.Y, r.Width, r.Height),
                App.Px(10))) using (SolidBrush b = new SolidBrush(soft)) g.FillPath(b, p);
            int x = r.X + App.Px(12);
            if (number.Length > 0)
                using (Font f = new Font("Segoe UI Semibold", 20f))
                {
                    Size s = TextRenderer.MeasureText(g, number, f, Size.Empty, TextFormatFlags.NoPadding);
                    TextRenderer.DrawText(g, number, f, new Rectangle(x, r.Y, s.Width + 4, r.Height), c,
                        TextFormatFlags.VerticalCenter | TextFormatFlags.NoPadding);
                    x += s.Width + App.Px(14);
                }
            int d = App.Px(16), y = r.Y + App.Px(9);
            using (SolidBrush b = new SolidBrush(c)) g.FillEllipse(b, x, y, d, d);
            using (Pen p = new Pen(Color.White, 1.9f * App.Scale))
            {
                p.StartCap = p.EndCap = LineCap.Round;
                float u = d / 20f;
                if (state == 1) g.DrawLines(p,
                    new PointF[] { new PointF(x + 5.5f * u, y + 10.5f * u), new PointF(x + 9 * u, y + 14 * u),
                    new PointF(x + 14.5f * u, y + 6.8f * u) });
                else if (state == 2)
                {
                    g.DrawLine(p, x + 6.5f * u, y + 6.5f * u, x + 13.5f * u, y + 13.5f * u);
                    g.DrawLine(p, x + 13.5f * u, y + 6.5f * u, x + 6.5f * u, y + 13.5f * u);
                }
                else if (state == 3)
                {
                    g.DrawLine(p, x + 10 * u, y + 5.2f * u, x + 10 * u, y + 10.8f * u);
                    g.DrawLine(p, x + 10 * u, y + 14.6f * u, x + 10 * u, y + 14.8f * u);
                }
                else g.DrawLine(p, x + 6 * u, y + 10 * u, x + 14 * u, y + 10 * u);
            }
            using (Font f = new Font("Segoe UI", 10f, FontStyle.Bold)) TextRenderer.DrawText(g, head, f,
                new Rectangle(x + d + App.Px(5), r.Y + App.Px(6), r.Right - x - d - App.Px(8), App.Px(22)), Ink.Text,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter);
            using (Font f = new Font("Segoe UI", 9f)) TextRenderer.DrawText(g, text, f,
                new Rectangle(x - App.Px(3), r.Y + App.Px(27), r.Right - x, App.Px(20)), Ink.Soft,
                TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>A line above the result that offers the next step.</summary>
    class Banner : Panel
    {
        readonly Label text = new Label { AutoSize = false, Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleLeft, UseMnemonic = false,
            AutoEllipsis = true, ForeColor = Ink.Text, Font = new Font("Segoe UI", 9f) };
        public readonly Button Go = Look.Push("", false);
        public Banner()
        {
            Dock = DockStyle.Top; Height = App.Px(46); BackColor = Color.White; Padding = new Padding(App.Px(12), App.Px(8), App.Px(12), 0);
            Panel box = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(0xFF, 0xF6, 0xE3),
                Padding = new Padding(App.Px(12), 0, App.Px(6), 0) };
            Panel right = new Panel { Dock = DockStyle.Right, BackColor = box.BackColor };
            Go.AutoSize = false; Go.Location = new Point(0, App.Px(4)); right.Controls.Add(Go);
            box.Controls.Add(text); box.Controls.Add(right);
            box.Paint += delegate(object s, PaintEventArgs e)
            {
                using (SolidBrush b = new SolidBrush(Color.FromArgb(0xE0, 0x9A, 0x2B))) e.Graphics.FillRectangle(b, 0, 0, App.Px(4), box.Height);
            };
            Controls.Add(box);
        }
        public void Show(string line, string button)
        {
            text.Text = line; Go.Text = button;
            Go.Size = Go.GetPreferredSize(Size.Empty);
            Go.Parent.Width = Go.Width + App.Px(4);
        }
    }

    /// <summary>What the page shows while there is no result: what is missing and what to do next.</summary>
    class EmptyBox : Control
    {
        string head = "", text = "";
        public EmptyBox()
        {
            SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.ResizeRedraw,
                true);
            BackColor = Color.White;
        }
        public void Show(string title, string line) { head = title; text = line; Invalidate(); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            g.SmoothingMode = SmoothingMode.AntiAlias;
            // a small frame that drifts, as on the icon of the program
            float u = App.Scale * 1.1f, cx = Width / 2f, y0 = Height / 2f - 20 * u;
            using (Pen ground = new Pen(Ink.Line, 2 * u)) g.DrawLine(ground, cx - 44 * u, y0, cx + 44 * u, y0);
            using (Pen still = new Pen(Color.FromArgb(0xD9, 0xDE, 0xE4), 2 * u)) using (Pen p = new Pen(Color.FromArgb(0x9C, 0xC2, 0xEE), 3 * u))
            {
                still.DashPattern = new float[] { 3, 2.4f }; p.LineJoin = LineJoin.Round; p.StartCap = p.EndCap = LineCap.Round;
                foreach (int s in new int[] { -1, 1 }) g.DrawLine(still, cx + s * 22 * u, y0, cx + s * 22 * u, y0 - 78 * u);
                float[] drift = new float[] { 0, 9, 17, 22 };
                foreach (int s in new int[] { -1, 1 }) g.DrawLines(p,
                    Enumerable.Range(0, 4).Select(i => new PointF(cx + s * 22 * u + drift[i] * u, y0 - i * 26 * u)).ToArray());
                for (int i = 1; i < 4; i++) g.DrawLine(p, cx - 22 * u + drift[i] * u, y0 - i * 26 * u, cx + 22 * u + drift[i] * u, y0 - i * 26 * u);
            }
            using (Font f = new Font("Segoe UI Semibold", 13f)) TextRenderer.DrawText(g, head, f,
                new Rectangle(0, (int)(y0 + 16 * u), Width, App.Px(30)), Ink.Text, TextFormatFlags.HorizontalCenter | TextFormatFlags.NoPrefix);
            int w = Math.Min(Width - App.Px(40), App.Px(460));
            using (Font f = new Font("Segoe UI", 9.5f)) TextRenderer.DrawText(g, text, f,
                new Rectangle((Width - w) / 2, (int)(y0 + 16 * u) + App.Px(32), w, App.Px(80)), Ink.Soft,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.WordBreak | TextFormatFlags.NoPrefix);
        }
    }

    /// <summary>A small dialog with a text, optional controls and two buttons.</summary>
    class Ask : Form
    {
        public readonly FlowLayoutPanel Body = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoSize = true,
            AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(App.Px(20), App.Px(16), App.Px(20), App.Px(10)) };
        readonly FlowLayoutPanel foot = new FlowLayoutPanel { FlowDirection = FlowDirection.RightToLeft, WrapContents = false,
            Dock = DockStyle.Bottom, Height = App.Px(50), BackColor = Ink.Panel,
            Padding = new Padding(App.Px(12), App.Px(6), App.Px(12), App.Px(6)) };
        public Ask(string title, string ok, string cancel)
        {
            Text = title; Font = new Font("Segoe UI", 9f); BackColor = Color.White; FormBorderStyle = FormBorderStyle.FixedDialog;
            MaximizeBox = MinimizeBox = false; ShowInTaskbar = false; StartPosition = FormStartPosition.CenterParent;
            AutoScaleMode = AutoScaleMode.None;
            Button c = Look.Push(cancel, false), k = ok == null ? null : Look.Push(ok, true);
            c.DialogResult = DialogResult.Cancel;
            foot.Controls.Add(c);
            CancelButton = c;
            if (k != null) { k.DialogResult = DialogResult.OK; foot.Controls.Add(k); AcceptButton = k; }
            Controls.Add(Body);
            Controls.Add(foot);
        }
        public static Func<Ask, DialogResult> Instead;      // used for the pictures only
        protected override bool ShowWithoutActivation { get { return Instead != null; } }
        public DialogResult Open(IWin32Window owner)
        {
            // the window takes the size of its contents
            Size s = Body.GetPreferredSize(Size.Empty);
            int height = Math.Min(s.Height, Screen.FromPoint(Cursor.Position).WorkingArea.Height - App.Px(160));
            if (height < s.Height) { Body.AutoSize = false; Body.AutoScroll = true; s.Width += App.Px(20); Body.Size = new Size(s.Width, height); }
            ClientSize = new Size(Math.Max(s.Width, App.Px(360)), height + foot.Height);
            return Instead != null ? Instead(this) : ShowDialog(owner);
        }
        public Label Say(string s, bool bold)
        {
            Label l = Look.Text(s, bold, Ink.Text);
            l.MaximumSize = new Size(App.Px(540), 0);
            Body.Controls.Add(l);
            return l;
        }
    }
}
