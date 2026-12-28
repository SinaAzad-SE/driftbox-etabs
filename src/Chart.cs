// Drift Box - the drift profile, drawn once and used twice: on the screen and in the report (SVG).

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Text;
using System.Globalization;
using System.Linq;
using System.Text;

namespace DriftBox
{
    public static class Ink
    {
        public static readonly Color Text = Color.FromArgb(0x1F, 0x23, 0x28), Soft = Color.FromArgb(0x5F, 0x66, 0x6E),
            Grid = Color.FromArgb(0xE6, 0xE8, 0xEB),
            Axis = Color.FromArgb(0x8A, 0x90, 0x97), Design = Color.FromArgb(0x25, 0x7D, 0xE0), Other = Color.FromArgb(0xF4, 0x72, 0x30),
                Limit = Color.FromArgb(0x1F, 0x23, 0x28),
            Over = Color.FromArgb(0xC6, 0x28, 0x28), OverFill = Color.FromArgb(0xFC, 0xF4, 0xF4), Fill = Color.FromArgb(0xE9, 0xF2, 0xFD),
                FillOver = Color.FromArgb(0xF6, 0xD5, 0xD5), Good = Color.FromArgb(0x1B, 0x7F, 0x3B), Warn = Color.FromArgb(0xB2, 0x6A, 0x00),
            Accent = Color.FromArgb(0x1C, 0x5D, 0xA8), Panel = Color.FromArgb(0xF5, 0xF6, 0xF8), Line = Color.FromArgb(0xD5, 0xD9, 0xDE);
    }

    public enum Anchor { Left, Middle, Right }

    public interface ICanvas
    {
        void Line(double x1, double y1, double x2, double y2, Color c, double w, bool dash);
        void Poly(IList<PointF> p, Color c, double w, bool dash);
        void Dot(double x, double y, double r, Color fill);
        void Box(double x, double y, double w, double h, Color fill);
        void Area(IList<PointF> p, Color fill);
        void Text(string s, double x, double y, double size, Color c, Anchor a, bool bold);
        double Width(string s, double size, bool bold);
    }

    public class GdiCanvas : ICanvas
    {
        readonly Graphics g;
        readonly float k;
        public GdiCanvas(Graphics graphics, float scale)
        {
            g = graphics; k = scale;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = TextRenderingHint.ClearTypeGridFit;
        }
        public void Line(double x1, double y1, double x2, double y2, Color c, double w, bool dash)
        {
            using (Pen p = new Pen(c, (float)w * k))
            {
                if (dash) p.DashPattern = new float[] { 5, 4 };
                g.DrawLine(p, (float)x1 * k, (float)y1 * k, (float)x2 * k, (float)y2 * k);
            }
        }
        public void Poly(IList<PointF> pt, Color c, double w, bool dash)
        {
            if (pt.Count < 2) return;
            using (Pen p = new Pen(c, (float)w * k))
            {
                p.LineJoin = LineJoin.Round;
                if (dash) p.DashPattern = new float[] { 5, 3 };
                g.DrawLines(p, pt.Select(q => new PointF(q.X * k, q.Y * k)).ToArray());
            }
        }
        public void Dot(double x, double y, double r, Color fill)
        {
            using (SolidBrush b = new SolidBrush(fill)) using (Pen p = new Pen(Color.White, 1.5f * k))
            {
                g.FillEllipse(b, (float)(x - r) * k, (float)(y - r) * k, (float)(2 * r) * k, (float)(2 * r) * k);
                g.DrawEllipse(p, (float)(x - r) * k, (float)(y - r) * k, (float)(2 * r) * k, (float)(2 * r) * k);
            }
        }
        public void Box(double x, double y, double w, double h, Color fill)
        {
            using (SolidBrush b = new SolidBrush(fill)) g.FillRectangle(b, (float)x * k, (float)y * k, (float)w * k, (float)h * k);
        }
        public void Area(IList<PointF> pt, Color fill)
        {
            if (pt.Count < 3) return;
            using (SolidBrush b = new SolidBrush(fill)) g.FillPolygon(b, pt.Select(q => new PointF(q.X * k, q.Y * k)).ToArray());
        }
        static Font Make(double size, bool bold, float k)
        {
            return new Font("Segoe UI", (float)size * k, bold ? FontStyle.Bold : FontStyle.Regular, GraphicsUnit.Pixel);
        }
        public void Text(string s, double x, double y, double size, Color c, Anchor a, bool bold)
        {
            using (Font f = Make(size, bold,
                k)) using (SolidBrush b = new SolidBrush(c)) using (StringFormat sf = new StringFormat(StringFormat.GenericTypographic))
            {
                sf.Alignment = a == Anchor.Left ? StringAlignment.Near : a == Anchor.Middle ? StringAlignment.Center : StringAlignment.Far;
                sf.LineAlignment = StringAlignment.Center;
                g.DrawString(s, f, b, (float)x * k, (float)y * k, sf);
            }
        }
        public double Width(string s, double size, bool bold)
        {
            using (Font f = Make(size, bold, k)) return g.MeasureString(s, f, 4000, StringFormat.GenericTypographic).Width / k;
        }
    }

    public class SvgCanvas : ICanvas
    {
        readonly StringBuilder b = new StringBuilder();
        readonly double w, h;
        public SvgCanvas(double width, double height) { w = width; h = height; }
        static string N(double v) { return v.ToString("0.##", CultureInfo.InvariantCulture); }
        static string C(Color c) { return "#" + c.R.ToString("x2") + c.G.ToString("x2") + c.B.ToString("x2"); }
        static string E(string s) { return s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"); }
        public void Line(double x1, double y1, double x2, double y2, Color c, double lw, bool dash)
        {
            b.Append("<line x1=\"" + N(x1) + "\" y1=\"" + N(y1) + "\" x2=\"" + N(x2) + "\" y2=\"" + N(y2) + "\" stroke=\"" + C(c)
                + "\" stroke-width=\"" + N(lw) + "\"" + (dash ? " stroke-dasharray=\"6 4\"" : "") + "/>");
        }
        public void Poly(IList<PointF> p, Color c, double lw, bool dash)
        {
            b.Append("<polyline fill=\"none\" stroke-linejoin=\"round\" stroke=\"" + C(c) + "\" stroke-width=\"" + N(lw) + "\""
                + (dash ? " stroke-dasharray=\"6 4\"" : "") + " points=\"" + string.Join(" ", p.Select(q => N(q.X) + "," + N(q.Y))) + "\"/>");
        }
        public void Dot(double x, double y, double r, Color fill)
        {
            b.Append("<circle cx=\"" + N(x) + "\" cy=\"" + N(y) + "\" r=\"" + N(r) + "\" fill=\"" + C(fill)
                + "\" stroke=\"#fff\" stroke-width=\"1.5\"/>");
        }
        public void Box(double x, double y, double bw, double bh, Color fill)
        {
            b.Append("<rect x=\"" + N(x) + "\" y=\"" + N(y) + "\" width=\"" + N(bw) + "\" height=\"" + N(bh) + "\" fill=\"" + C(fill) + "\"/>");
        }
        public void Area(IList<PointF> p, Color fill)
        {
            if (p.Count > 2) b.Append("<polygon fill=\"" + C(fill) + "\" points=\"" + string.Join(" ", p.Select(q => N(q.X) + "," + N(q.Y)))
                + "\"/>");
        }
        public void Text(string s, double x, double y, double size, Color c, Anchor a, bool bold)
        {
            b.Append("<text x=\"" + N(x) + "\" y=\"" + N(y + size * 0.35) + "\" font-size=\"" + N(size) + "\" fill=\"" + C(c) + "\""
                + (a == Anchor.Middle ? " text-anchor=\"middle\"" : a == Anchor.Right ? " text-anchor=\"end\"" : "")
                + (bold ? " font-weight=\"600\"" : "") + ">" + E(s) + "</text>");
        }
        public double Width(string s, double size, bool bold) { return s.Length * size * (bold ? 0.58 : 0.54); }
        public override string ToString()
        {
            return "<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 " + N(w) + " " + N(h) + "\" width=\"" + N(w) + "\" height=\"" + N(h)
                + "\" font-family=\"Segoe UI, Arial, sans-serif\">" + b + "</svg>";
        }
    }

    public class Series
    {
        public string Name;
        public Color Ink;
        public bool Dashed;
        public double[] Value;              // one per story line, NaN = no value
    }

    /// <summary>A value over the height of the building, for one direction: drift, torsion or displacement.</summary>
    public class Profile
    {
        public string Title = "", Empty = "", BaseName = "", LimitName = "Allowable", Axis = "Story drift ratio, %", Suffix = " %", Format = "0.00";
        public double Shown = 100;                  // factor from the value to the number that is written
        public double From;                         // where the axis starts
        public bool Zero = true;                    // the line starts at the zero point on the ground
        public string[] Names = new string[0];
        public double[] Level = new double[0];      // top of each story, m
        public double Bottom, HeightUnit = 1;       // 0.3048 for feet
        public double[] Limit = new double[0];      // empty: no limit
        public List<Series> Lines = new List<Series>();

        // geometry of the last drawing, for the hover text
        double left, right, top, low, max;

        static double Nice(double v)
        {
            double p = Math.Pow(10, Math.Floor(Math.Log10(v))), f = v / p;
            return (f <= 1 ? 1 : f <= 2 ? 2 : f <= 2.5 ? 2.5 : f <= 5 ? 5 : 10) * p;
        }

        double X(double v) { return left + (right - left) * (v - From) / (max - From); }
        double Y(double z) { double h = Level[Level.Length - 1] - Bottom; return low - (low - top) * (z - Bottom) / (h > 0 ? h : 1); }

        public void Draw(ICanvas c, double w, double h)
        {
            c.Text(Title, 14, 16, 14, Ink_.Text, Anchor.Left, true);
            if (Names.Length == 0)
            {
                c.Text(Empty, w / 2, h / 2, 12, Ink_.Soft, Anchor.Middle, false);
                return;
            }
            int n = Names.Length;
            double name = Math.Min(110, Names.Concat(new string[] { BaseName }).Max(q => c.Width(q, 11, false)));
            left = 22 + name; right = w - 62; top = 74; low = h - 42;
            double most = Lines.SelectMany(l => l.Value).Concat(Limit).Where(v => !double.IsNaN(v)).DefaultIfEmpty(0.01).Max();
            double span = Math.Max(1e-9, (most - From) * 1.12), step = Nice(span / 4);
            max = From + step * Math.Ceiling(span / step);
            bool limited = Limit.Length == n;

            // the part beyond the allowable drift, and the drift itself as an area from the zero line
            for (int i = 0; limited && i < n; i++) c.Box(X(Limit[i]), Y(Level[i]), right - X(Limit[i]), Y(Under(i)) - Y(Level[i]), Ink_.OverFill);
            Series main = Lines[0];
            for (int i = 0; i < n; i++)
            {
                double v2 = main.Value[i], v1 = i > 0 ? main.Value[i - 1] : Zero ? From : double.NaN;
                if (double.IsNaN(v1) || double.IsNaN(v2)) continue;
                double y1 = Y(Under(i)), y2 = Y(Level[i]), lim = limited ? Limit[i] : double.PositiveInfinity;
                c.Area(new PointF[] { P(X(From), y1), P(X(v1), y1), P(X(v2), y2), P(X(From), y2) }, Ink_.Fill);
                if (v1 <= lim && v2 <= lim) continue;
                List<PointF> o = new List<PointF>();
                double cross = v1 == v2 ? 0 : (lim - v1) / (v2 - v1), yc = y1 + cross * (y2 - y1);
                if (v1 > lim) { o.Add(P(X(lim), y1)); o.Add(P(X(v1), y1)); } else o.Add(P(X(lim), yc));
                if (v2 > lim) { o.Add(P(X(v2), y2)); o.Add(P(X(lim), y2)); } else o.Add(P(X(lim), yc));
                c.Area(o, Ink_.FillOver);
            }

            for (double v = From; v <= max + 1e-6 * step; v += step)
            {
                if (v > From) c.Line(X(v), top, X(v), low, Ink_.Grid, 1, false);
                c.Line(X(v), low, X(v), low + 4, Ink_.Axis, 1, false);
                c.Text(Tick(Shown * v, Shown * step), X(v), low + 14, 11, Ink_.Soft, Anchor.Middle, false);
            }
            c.Text(Axis, (left + right) / 2, low + 31, 11, Ink_.Soft, Anchor.Middle, false);
            // every name if there is room, else every second, third, fifth ... story, counted from the roof
            int every = new int[] { 1, 2, 3, 5, 10, 20, 50 }.FirstOrDefault(q => (low - top) / n * q >= 13);
            if (every == 0) every = 100;
            for (int i = n - 1; i >= 0; i--)
            {
                double y = Y(Level[i]);
                if ((n - 1 - i) % every != 0 || low - y < 12) continue;
                c.Line(left, y, right, y, Ink_.Grid, 1, false);
                c.Text(Short(c, Names[i], 110), left - 8, y, 11, Ink_.Text, Anchor.Right, false);
                c.Text(Height(Level[i]), right + 8, y, 10.5, Ink_.Soft, Anchor.Left, false);
            }
            c.Text(Short(c, BaseName, 110), left - 8, low, 11, Ink_.Text, Anchor.Right, false);
            c.Text(Height(Bottom), right + 8, low, 10.5, Ink_.Soft, Anchor.Left, false);
            c.Line(left, top, left, low, Ink_.Axis, 1, false);
            c.Line(left, low, right, low, Ink_.Axis, 1, false);

            // allowable drift
            List<PointF> edge = new List<PointF>();
            for (int i = 0; limited && i < n; i++)
            {
                if (i == 0 || Math.Abs(Limit[i] - Limit[i - 1]) > 1e-9) edge.Add(P(X(Limit[i]), Y(Under(i))));
                if (i == n - 1 || Math.Abs(Limit[i] - Limit[i + 1]) > 1e-9) edge.Add(P(X(Limit[i]), Y(Level[i])));
            }
            c.Poly(edge, Ink_.Limit, 1.6, true);
            if (limited) c.Text((Shown * Limit[n - 1]).ToString("0.##", CultureInfo.InvariantCulture) + Suffix, X(Limit[n - 1]), top - 9, 11,
                Ink_.Text, Anchor.Middle, true);

            // the ground does not drift: every line starts at the zero point
            int k = -1;                                     // the governing story
            Func<int, double> part = i => limited ? main.Value[i] / Limit[i] : main.Value[i];
            Func<double, int, bool> over = (v, i) => limited && v > Limit[i] * 1.0000001;
            for (int i = 0; i < n; i++) if (!double.IsNaN(main.Value[i]) && (k < 0 || part(i) > part(k))) k = i;
            double gap = (low - top) / n;                   // dots only where they do not run into each other
            foreach (Series s in Enumerable.Reverse(Lines))
            {
                List<PointF> p = new List<PointF>();
                if (Zero) p.Add(P(X(From), low));
                for (int i = 0; i < n; i++) if (!double.IsNaN(s.Value[i])) p.Add(P(X(s.Value[i]), Y(Level[i])));
                c.Poly(p, s.Ink, s.Dashed ? 1.7 : 2.4, s.Dashed);
                if (s.Dashed) continue;
                if (Zero) c.Dot(X(From), low, 3.6, s.Ink);
                for (int i = 0; i < n; i++)
                    if (!double.IsNaN(s.Value[i]) && (gap >= 12 || i == k)) c.Dot(X(s.Value[i]), Y(Level[i]), 4.4, over(s.Value[i], i) ? Ink_.Over
                        : s.Ink);
            }
            // its value, written beside its point
            if (k >= 0)
            {
                string t = (Shown * main.Value[k]).ToString(Shown == 100 && main.Value[k] < 0.001 ? "0.000" : Format, CultureInfo.InvariantCulture)
                    + Suffix;
                double tw = c.Width(t, 11.5, true), x = X(main.Value[k]) + 11, y = Y(Level[k]);
                // not on the other line
                foreach (Series s in Lines.Skip(1)) if (!double.IsNaN(s.Value[k])
                    && Math.Abs(X(s.Value[k]) - x - tw / 2) < tw / 2 + 6) x = X(main.Value[k]) - 11 - tw;
                if (x + tw > right - 2 || limited && Math.Abs(X(Limit[k]) - x - tw / 2) < tw / 2 + 5) x = X(main.Value[k]) - 11 - tw;
                c.Box(x - 3, y - 8, tw + 6, 16, Color.White);
                c.Text(t, x, y, 11.5, over(main.Value[k], k) ? Ink_.Over : Ink_.Text, Anchor.Left, true);
            }

            // legend
            double lx = 14, ly = 40;
            foreach (Series s in Lines)
            {
                c.Line(lx, ly, lx + 22, ly, s.Ink, s.Dashed ? 1.7 : 2.4, s.Dashed);
                if (!s.Dashed) c.Dot(lx + 11, ly, 4.4, s.Ink);
                c.Text(s.Name, lx + 28, ly, 11, Ink_.Text, Anchor.Left, false);
                lx += 28 + c.Width(s.Name, 11, false) + 18;
            }
            if (!limited) return;
            c.Line(lx, ly, lx + 22, ly, Ink_.Limit, 1.6, true);
            c.Text(LimitName, lx + 28, ly, 11, Ink_.Text, Anchor.Left, false);
        }

        static PointF P(double x, double y) { return new PointF((float)x, (float)y); }
        double Under(int i) { return i == 0 ? Bottom : Level[i - 1]; }

        /// <summary>Elevation as it is written on drawings: +18.90.</summary>
        string Height(double z)
        {
            double v = z / HeightUnit;
            return (Math.Abs(v) < 0.005 ? "\u00B1" : v > 0 ? "+" : "\u2212") + Math.Abs(v).ToString("0.00", CultureInfo.InvariantCulture);
        }

        static string Short(ICanvas c, string s, double w)
        {
            if (c.Width(s, 11, false) <= w) return s;
            while (s.Length > 3 && c.Width(s + "...", 11, false) > w) s = s.Substring(0, s.Length - 1);
            return s + "...";
        }

        static string Tick(double p, double q)
        {
            return p.ToString(q >= 1 ? "0" : q >= 0.1 ? (Math.Abs(q * 10 - Math.Round(q * 10)) < 1e-6 ? "0.0" : "0.00") : "0.000",
                CultureInfo.InvariantCulture);
        }

        /// <summary>Index of the story at a height of the drawing, or -1.</summary>
        public int Hit(double y)
        {
            if (Names.Length == 0 || y < top - 8 || y > low + 4) return -1;
            int best = -1;
            double d = 1e9;
            for (int i = 0; i < Names.Length; i++) { double q = Math.Abs(Y(Level[i]) - y); if (q < d) { d = q; best = i; } }
            return best;
        }
    }

    // the class Ink cannot be used inside Series and Profile by its own name, a member has the same one
    static class Ink_
    {
        public static readonly Color Text = Ink.Text, Soft = Ink.Soft, Grid = Ink.Grid, Axis = Ink.Axis, Limit = Ink.Limit, Over = Ink.Over,
            OverFill = Ink.OverFill, Fill = Ink.Fill, FillOver = Ink.FillOver;
    }
}
