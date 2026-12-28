// Drift Box - tables of the check as rows of text, used by the window, the clipboard, the CSV file and the report.

using System;
using System.Collections.Generic;
using System.Drawing;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;

namespace DriftBox
{
    public class Sheet
    {
        public string Title = "", Note = "";
        public string[] Head = new string[0];
        public List<string[]> Rows = new List<string[]>();
        public List<int> Mark = new List<int>();            // 0 plain, 1 warning, 2 over the limit
        public void Add(int mark, params string[] cells) { Rows.Add(cells); Mark.Add(mark); }
        public string ToText(string sep)
        {
            StringBuilder b = new StringBuilder();
            b.AppendLine(string.Join(sep, Head.Select(q => Cell(q, sep))));
            foreach (string[] r in Rows) b.AppendLine(string.Join(sep, r.Select(q => Cell(q, sep))));
            return b.ToString();
        }
        static string Cell(string s, string sep)
        {
            s = (s ?? "").Replace("\r\n", " ").Replace("\n", " ");
            return sep == "," && (s.Contains(",") || s.Contains("\"")) ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
        }
    }

    public static class Report
    {
        static string P(double ratio) { return Units.T(100 * ratio, "0.000"); }

        public static Sheet Drift(CheckResult c, DirectionCheck d, Units u)
        {
            Sheet s = new Sheet();
            bool extra = d.Lines.Any(l => l.Other > 0), pd = d.Lines.Any(l => l.PDelta > 1);
            s.Title = (d.Wind ? "Wind drift in " : "Story drift in ") + d.Name;
            List<string> h = new List<string> { "Story", "Height, " + u.Height, "Elastic, %" };
            if (d.Wind) h.Add("Factor"); else h.Add(c.Options.Code.AmplifyText);
            if (extra) h.Add("30 % of E" + (d.X ? "Y" : "X") + ", %");
            if (pd) h.Add("1/(1-\u03B8)");
            h.AddRange(new string[] { d.Wind ? "Drift, %" : "Design drift, %", "Allowable, %", "Ratio", "Load case", "At" });
            s.Head = h.ToArray();
            foreach (StoryLine l in Enumerable.Reverse(d.Lines))
            {
                List<string> r = new List<string> { l.S.Name, u.H(l.S.H), P(l.Elastic), Units.T(l.Amp, "0.00") };
                if (extra) r.Add(P(l.Other));
                if (pd) r.Add(Units.T(l.PDelta, "0.000"));
                r.AddRange(new string[] { P(l.Design), P(l.Limit), Units.T(l.Ratio, "0.00"), l.From == null ? "" : l.From.Title, l.AtCenter
                    ? "center of mass" : l.At == null ? "" : "joint " + l.At.J.Label });
                s.Add(l.Ratio > 1 + 1e-9 ? 2 : l.Ratio > 0.95 ? 1 : 0, r.ToArray());
            }
            return s;
        }

        public static Sheet Shear(CheckResult c, Units u)
        {
            Sheet s = new Sheet { Title = "Base shear of the response spectrum cases" };
            s.Head = new string[] { "Load case", "For", "Dir.", "V spectrum, " + u.Force, "V static, " + u.Force, "Static case", "V / V static",
                "Required", "Factor now", "Factor needed", "Factor on drifts", "Reason" };
            foreach (SpectrumScale q in c.Scales.OrderBy(z => z.X ? 0 : 1).ThenBy(z => z.Case.Own ? 1 : 0))
            {
                bool own = q.Case.Own, part = q.PartOf.Length > 0, none = double.IsNaN(q.StaticForce), drift = c.Options.Use.Contains(q.Case.Name);
                s.Add(!own && !none && (part ? !q.ForceOk : q.V < 0.995 * q.Share * q.StaticForce) ? 1 : 0, q.Case.Name, own
                    || q.DriftOnly ? "drift" : drift ? "strength, drift" : "strength", q.X ? "X" : "Y", u.F(q.V), own
                    || part ? "" : u.F(q.StaticForce), own ? "" : part
                    ? Units.T(100 * q.FactorNow / c.Scales.First(z => z.Case.Name == q.PartOf).FactorNow, "0") + " % of " + Bidi.Name(q.PartOf)
                    : q.StaticForceFrom,
                      own || none || part ? "" : Units.T(100 * q.V / q.StaticForce, "0.0") + " %", own || none
                          || part ? "" : SeismicCode.Percent(q.Share), Units.T(q.FactorNow, "0.####"),
                      own || none ? "" : Units.T(q.FactorNew, "0.####"), drift ? Units.T(q.DriftOnResults, "0.000") : "", drift
                          ? (q.DriftMultiplier == 1 && q.FactorNow > 1.002 * q.FactorBase ? "matching for strength taken out" : q.DriftWhy) : "");
            }
            return s;
        }

        public static Sheet Torsion(CheckResult c, Units u)
        {
            SeismicCode k = c.Options.Code;
            Sheet s = new Sheet { Title = "Torsional irregularity, stability coefficient and story stiffness" };
            s.Head = new string[] { "Dir.", "Story", "Max / average drift", "Load case", "Torsion", "Ax", "\u03B8", "\u03B8 max",
                "Stiffness, " + u.KName, "K / K above", "Drift ratio / above" };
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y }.Where(q => q.Checked))
                for (int i = d.Lines.Length - 1; i >= 0; i--)
                {
                    StoryLine l = d.Lines[i];
                    string t = double.IsNaN(l.Tir) || double.IsInfinity(k.TirLimit) ? "" : l.Tir > k.TirExtreme ? "extreme" : l.Tir > k.TirLimit
                        ? "irregular" : "regular";
                    double above = i + 1 < d.Lines.Length ? l.Stiffness / d.Lines[i + 1].Stiffness : double.NaN;
                    s.Add(l.Theta > l.ThetaMax ? 2 : l.Tir > k.TirLimit || l.Theta > k.ThetaFree ? 1 : 0, d.Name, l.S.Name, Units.T(l.Tir, "0.00"),
                        l.TirFrom, t, Units.T(l.Ax, "0.00"), Units.T(l.Theta, "0.000"), Units.T(l.ThetaMax, "0.000"), u.K(l.Stiffness),
                        Units.T(above, "0.00"), Units.T(l.Above, "0.00"));
                }
            return s;
        }

        public static Sheet Gaps(CheckResult c, Units u)
        {
            Sheet s = new Sheet { Title = "Seismic gap" };
            double share = c.Options.Code.GapShare;
            s.Note = "Largest inelastic displacement of the floor"
                + (share < 1 ? ", times " + Units.T(share, "0.##") + " for the distance to the property line" : "")
                + ". Between two buildings the codes combine the two displacements.";
            s.Head = new string[] { "Story", "Elevation, " + u.Height, "Gap in X, " + u.Small, "Gap in Y, " + u.Small };
            foreach (Story q in Enumerable.Reverse(c.Model.Stories))
            {
                StoryLine x = c.X.Lines.FirstOrDefault(l => l.S == q), y = c.Y.Lines.FirstOrDefault(l => l.S == q);
                if (x == null && y == null) continue;
                s.Add(0, q.Name, u.H(q.Elev), x == null ? "" : u.L(x.Gap), y == null ? "" : u.L(y.Gap));
            }
            return s;
        }

        public static Profile Chart(CheckResult c, DirectionCheck d, double[] compare, string compareName)
        {
            Profile p = Frame(c, d);
            if (!d.Checked) return p;
            p.Limit = d.Lines.Select(l => l.Limit).ToArray();
            p.LimitName = d.Wind ? "Limit" : "Allowable drift";
            p.Lines.Add(new Series { Name = d.Wind ? "Drift" : "Design drift", Ink = Ink.Design, Value = d.Lines.Select(l => l.Design).ToArray() });
            if (compare != null) p.Lines.Add(new Series { Name = compareName, Ink = Ink.Other, Dashed = true,
                Value = d.Lines.Select(l => compare[l.S.Index]).ToArray() });
            return p;
        }

        /// <summary>Stories and levels of a profile; the lines are added by the caller.</summary>
        static Profile Frame(CheckResult c, DirectionCheck d)
        {
            Profile p = new Profile { Title = (d.Wind ? "Wind, " : "") + "Direction " + d.Name, Empty = d.WhyNot,
                HeightUnit = Units.For(c.Model, c.Options).Us ? 0.3048 : 1 };
            if (!d.Checked) return p;
            p.Names = d.Lines.Select(l => l.S.Name).ToArray();
            p.Level = d.Lines.Select(l => l.S.Elev).ToArray();
            p.Bottom = d.Lines[0].S.Elev - d.Lines[0].S.H;
            p.BaseName = d.Lines[0].S.Index == 0 ? c.Model.BaseName : c.Model.Stories[d.Lines[0].S.Index - 1].Name;
            return p;
        }

        /// <summary>Largest over average drift, with the limit of torsional irregularity.</summary>
        public static Profile TorsionChart(CheckResult c, DirectionCheck d)
        {
            Profile p = Frame(c, d);
            if (d.Checked && d.Lines.All(l => double.IsNaN(l.Tir)))
            {
                p.Names = new string[0];
                p.Empty = "No diaphragm, or no static seismic case in " + d.Name + ".";
            }
            if (p.Names.Length == 0) return p;
            p.Axis = "Largest / average story drift"; p.Suffix = ""; p.Shown = 1; p.From = 1; p.Zero = false; p.LimitName = "Torsional irregularity";
            double limit = c.Options.Code.TirLimit;
            if (!double.IsInfinity(limit)) p.Limit = d.Lines.Select(l => limit).ToArray();
            p.Lines.Add(new Series { Name = "Static cases with eccentricity", Ink = Ink.Design, Value = d.Lines.Select(l => l.Tir).ToArray() });
            return p;
        }

        /// <summary>Displacement of the floors for the gap.</summary>
        public static Profile GapChart(CheckResult c, DirectionCheck d, Units u)
        {
            Profile p = Frame(c, d);
            if (d.Checked && d.Lines.All(l => double.IsNaN(l.Gap))) { p.Names = new string[0]; p.Empty = "No displacement for the gap."; }
            if (p.Names.Length == 0) return p;
            p.Axis = "Seismic gap, " + u.Small; p.Suffix = " " + u.Small; p.Shown = u.Us ? 1 / 0.0254 : 1000; p.Format = u.Us ? "0.00" : "0";
            p.Lines.Add(new Series { Name = "Displacement for the gap", Ink = Ink.Design, Value = d.Lines.Select(l => l.Gap).ToArray() });
            return p;
        }

        static string E(string s) { return (s ?? "").Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;"); }

        static string Html(Sheet s)
        {
            StringBuilder b = new StringBuilder("<h2>" + E(s.Title) + "</h2>");
            if (s.Note.Length > 0) b.Append("<p>" + E(s.Note) + "</p>");
            b.Append("<table><tr>" + string.Concat(s.Head.Select(q => "<th>" + E(q) + "</th>")) + "</tr>");
            for (int i = 0; i < s.Rows.Count; i++) b.Append("<tr" + (s.Mark[i] == 2 ? " class=over" : s.Mark[i] == 1 ? " class=near" : "") + ">"
                + string.Concat(s.Rows[i].Select(q => "<td dir=auto>" + E(q) + "</td>")) + "</tr>");
            return b.Append("</table>").ToString();
        }

        public static string Summary(DirectionCheck d)
        {
            StoryLine w = d.Worst;
            if (w == null) return "not checked";
            return (d.State == 3 ? "not final" : d.State == 2 ? "NOT OK" : "OK") + ", ratio " + Units.T(w.Ratio, "0.00") + " at "
                + Bidi.Name(w.S.Name);
        }

        /// <summary>One self-contained HTML page: inputs, charts, tables and notes. Prints on A4 or Letter.</summary>
        public static string Page(CheckResult c, Units u, double[] compareX, double[] compareY, string compareName, string etabs)
        {
            Options o = c.Options;
            SeismicCode k = o.Code;
            StringBuilder b = new StringBuilder();
            b.Append("<!DOCTYPE html><html lang=en><head><meta charset=utf-8><title>Story drift, " + E(Path.GetFileNameWithoutExtension(c.Model.Path))
                + "</title><style>" +
                "body{font:13px/1.45 'Segoe UI',Arial,sans-serif;color:#1f2328;max-width:1000px;margin:28px auto;padding:0 "
                + "20px}h1{font-size:21px;margin:0 0 2px}h2{font-size:15px;margin:26px 0 8px}" +
                "table{border-collapse:collapse;width:100%;font-size:12px}th,td{border-bottom:1px solid #d5d9de;padding:4px "
                + "8px;text-align:left;vertical-align:top}th{background:#f5f6f8;font-weight:600}" +
                "td:not(:first-child){font-variant-numeric:tabular-nums}tr.over td{color:#c62828;font-weight:600}tr.near "
                + "td{color:#8a5200}.s{color:#5f666e}.v{display:flex;gap:12px;flex-wrap:wrap}.n{margin:0 0 8px}.n b{display:block}" +
                ".c{color:#5f666e;font-size:12px}@media print{body{margin:0;max-width:none}h2{break-after:avoid}tr,.n,svg{break-inside:avoid}}</style></head><body>");
            b.Append("<h1>Story drift check</h1><div class=s>" + E(c.Model.Path) + "<br>"
                + DateTime.Now.ToString("d MMMM yyyy, HH:mm", CultureInfo.InvariantCulture) + ", ETABS " + E(etabs) + ", Drift Box " + App.Version
                + "</div>");
            b.Append("<h2>Result</h2><table><tr><th>Direction</th><th>Largest ratio</th><th>Design drift</th><th>Allowable</th><th>Load case</th></tr>");
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y, c.WindX, c.WindY }.Where(q => q.Checked && q.Worst != null))
            {
                StoryLine w = d.Worst;
                b.Append("<tr" + (d.State == 2 ? " class=over" : d.State == 3 ? " class=near" : "") + "><td>" + (d.Wind ? "Wind " : "Earthquake ")
                    + d.Name + "</td><td>" + E(Summary(d)) + "</td><td>" + P(w.Design) + " %</td><td>" + P(w.Limit) + " %</td><td>" + E(w.From.Title)
                    + "</td></tr>");
            }
            b.Append("</table>");
            foreach (string s in new DirectionCheck[] { c.X, c.Y, c.WindX, c.WindY }.Where(q => q.State == 3).Select(q =>
                q.Open).Distinct()) b.Append("<p><b>Not final.</b> " + E(s) + "</p>");
            b.Append("<h2>Basis</h2><table>");
            Action<string, string> row = (q, v) => b.Append("<tr><th style='width:210px'>" + E(q) + "</th><td>" + E(v) + "</td></tr>");
            if (c.Model.Tower.Length > 0) row("Tower", c.Model.Tower);
            row("Code", k.Name);
            row("Factors", string.Join("; ", new bool[] { true, false }.Select(x => (x ? "X: " : "Y: ") + Factors(k, o.Dir(x)))));
            row("Design drift", k.AmplifyText + " \u00D7 elastic drift (" + k.AmplifyClause + ")");
            row("Allowable drift", SeismicCode.Percent(k.Limits.Ratio[o.LimitRow, o.LimitCol]) + " of the story height: " + k.Limits.Rows[o.LimitRow]
                + ", " + (k.Limits.ColTitle + " " + k.Limits.Cols[o.LimitCol]).Trim() + " (" + k.Limits.Clause + ")");
            row("Drift taken", (c.X.UseEdge || c.Y.UseEdge ? "at the edges of the floor" : "at the center of mass")
                + (k.PlaceClause.Length > 0 ? " (" + k.PlaceClause + ")" : ""));
            row("Check starts above", o.BaseStory.Length == 0 ? c.Model.BaseName : o.BaseStory);
            if (o.Skip.Count > 0) row("Stories left out", string.Join(", ", o.Skip));
            row("Seismic weight", u.F(c.Weight) + " " + u.Force);
            b.Append("</table>");
            if (c.Findings.Count > 0)
            {
                b.Append("<h2>Notes</h2>");
                foreach (Finding f in c.Findings.OrderByDescending(q => q.Level)) b.Append("<div class=n><b>" + E(f.Title) + "</b><span dir=auto>"
                    + E(f.Text) + "</span>" + (f.Clause.Length > 0 ? " <span class=c>" + E(f.Clause) + "</span>" : "") + "</div>");
            }
            b.Append("<h2>Drift profile</h2><div class=v>");
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y }.Where(q => q.Checked))
            {
                SvgCanvas s = new SvgCanvas(470, 400);
                Chart(c, d, d.X ? compareX : compareY, compareName).Draw(s, 470, 400);
                b.Append(s);
            }
            b.Append("</div>");
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y, c.WindX, c.WindY }.Where(q => q.Checked)) b.Append(Html(Drift(c, d, u)));
            if (c.Scales.Count > 0) b.Append(Html(Shear(c, u)));
            if (c.X.Checked || c.Y.Checked) { b.Append(Html(Torsion(c, u))); b.Append(Html(Gaps(c, u))); }
            return b.Append("</body></html>").ToString();
        }

        static string Factors(SeismicCode k, DirInput d)
        {
            List<string> l = new List<string>();
            if (k.Custom) l.Add("factor " + Units.T(d.Cd, "0.###"));
            else
            {
                l.Add(k.RName + " = " + Units.T(d.R, "0.###"));
                if (k.UsesCd) l.Add("Cd = " + Units.T(d.Cd, "0.###"));
                if (k.UsesIe) l.Add("Ie = " + Units.T(d.Ie, "0.###"));
                if (k.UsesNu) l.Add("\u03BD = " + Units.T(d.Nu, "0.###"));
                if (k.UsesRho && d.MomentFramesOnly) l.Add("\u03C1 = " + Units.T(d.Rho, "0.###"));
            }
            return string.Join(", ", l);
        }

        public static string Csv(CheckResult c, Units u)
        {
            StringBuilder b = new StringBuilder();
            foreach (Sheet s in new DirectionCheck[] { c.X, c.Y, c.WindX, c.WindY }.Where(q => q.Checked).Select(d =>
                Drift(c, d, u)).Concat(new Sheet[] { Shear(c, u), Torsion(c, u), Gaps(c, u) }).Where(q => q.Rows.Count > 0))
                b.AppendLine(s.Title).Append(s.ToText(",")).AppendLine();
            b.AppendLine("Notes");
            foreach (Finding f in c.Findings) b.AppendLine("\""
                + (f.Title + ": " + f.Text + (f.Clause.Length > 0 ? " [" + f.Clause + "]" : "")).Replace("\"", "\"\"") + "\"");
            return b.ToString();
        }
    }
}
