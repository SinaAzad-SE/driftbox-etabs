// Drift Box - reads the analysis results and turns them into story values:
// drift at every column line, at the edges, on average and at the center of mass,
// story shears, story weights.

using System;
using System.Collections.Generic;
using System.Linq;
using ETABSv1;

namespace DriftBox
{
    public class Joint
    {
        public string Name, Label;
        public double X, Y, Z;
        public string Diaphragm = "";       // "" when the joint is on no diaphragm
    }

    public class JointDrift
    {
        public Joint J;
        public double Ux, Uy;               // m
        public double Dx, Dy;               // drift ratios; with their sign for single-valued cases
    }

    /// <summary>Extreme and average drift of one story in one direction.</summary>
    public class Extreme
    {
        public double Max;                  // largest absolute ratio
        public double Avg;                  // mean of the two extreme edges, as ETABS reports it
        public JointDrift At;
        public double Tir = double.NaN;     // largest over average; with several diaphragms, the largest of them
    }

    public class StepResult
    {
        public CaseInfo Case;
        public int Step;                    // 0 for cases with one result
        public string StepText = "";
        public bool Signed;
        public List<JointDrift>[] Joints;   // per story
        public double[] Vx, Vy, P;          // at the bottom of each story, kN
        public double[] T;                  // about the global Z axis, kNm
        public double BaseX = double.NaN, BaseY = double.NaN;      // base reaction, kN
        public double[] CmX, CmY;           // drift ratio at the center of mass, NaN when it cannot be had
        public bool ActsX, ActsY;
        public Extreme[] X, Y;              // null when the story has no column line
        public JointDrift[] OffX, OffY;     // a joint off the diaphragm that moves more than the diaphragm
        public double[] TopX, TopY;         // largest displacement of the story level, m
        public string Title { get { return Bidi.Name(Case.Name) + (StepText.Length > 0 ? " (" + StepText + ")" : ""); } }

        public Extreme[] Ext(bool x) { return x ? X : Y; }
        public double[] V(bool x) { return x ? Vx : Vy; }
        public double Reaction(bool x) { return x ? BaseX : BaseY; }
        public double[] Cm(bool x) { return x ? CmX : CmY; }
        public double[] Top(bool x) { return x ? TopX : TopY; }
        public bool Acts(bool x) { return x ? ActsX : ActsY; }
    }

    /// <summary>Joints of the model and the diaphragm each one belongs to.</summary>
    public class Geometry
    {
        public Dictionary<string, Joint> Joints = new Dictionary<string, Joint>();
        public bool AnyDiaphragm;
        public HashSet<string> SemiRigid = new HashSet<string>();
        public HashSet<string> OnColumn = new HashSet<string>();    // joints that have a column below

        public static Geometry Read(Etabs e, ModelInfo m)
        {
            Geometry g = new Geometry();
            int n = 0;
            string[] names = null;
            double[] x = null, y = null, z = null;
            e.M.PointObj.GetAllPoints(ref n, ref names, ref x, ref y, ref z, "Global");
            for (int i = 0; i < n; i++) g.Joints[names[i]] = new Joint { Name = names[i], X = x[i], Y = y[i], Z = z[i] };

            int nf = 0;
            string[] fn = null, fp = null, fs = null, p1 = null, p2 = null;
            double[] x1 = null, y1 = null, z1 = null, x2 = null, y2 = null, z2 = null, an0 = null, o1 = null, o2 = null, o3 = null, o4 = null,
                o5 = null, o6 = null;
            int[] card = null;
            e.M.FrameObj.GetAllFrames(ref nf, ref fn, ref fp, ref fs, ref p1, ref p2, ref x1, ref y1, ref z1, ref x2, ref y2, ref z2, ref an0, ref o1,
                ref o2, ref o3, ref o4, ref o5, ref o6, ref card, "Global");
            for (int i = 0; i < nf; i++)
                if (Math.Abs(x1[i] - x2[i]) < 0.01 && Math.Abs(y1[i] - y2[i]) < 0.01 && Math.Abs(z1[i] - z2[i]) > 0.1) g.OnColumn.Add(z1[i] > z2[i]
                    ? p1[i] : p2[i]);

            int nd = 0;
            string[] dn = null;
            e.M.Diaphragm.GetNameList(ref nd, ref dn);
            for (int i = 0; i < nd; i++)
            {
                bool semi = false;
                e.M.Diaphragm.GetDiaphragm(dn[i], ref semi);
                if (semi) g.SemiRigid.Add(dn[i]);
            }
            if (nd == 0) return g;

            // joints with a diaphragm of their own
            Table jt = e.Show("Joint Assignments - Diaphragms");
            HashSet<string> disconnected = new HashSet<string>();
            foreach (string[] r in jt.Rows)
            {
                string name = jt.Str(r, "UniqueName"), d = jt.Str(r, "Diaphragm");
                Joint j;
                if (!g.Joints.TryGetValue(name, out j)) continue;
                if (d.StartsWith("Disconnected", StringComparison.OrdinalIgnoreCase)) disconnected.Add(name);
                else if (Array.IndexOf(dn, d) >= 0) j.Diaphragm = d;
            }

            // joints that take the diaphragm of the floor object they lie on
            Table at = e.Show("Area Assignments - Diaphragms");
            Dictionary<string, string> floor = new Dictionary<string, string>();
            foreach (string[] r in at.Rows)
                if (Array.IndexOf(dn, at.Str(r, "Diaphragm")) >= 0) floor[at.Str(r, "UniqueName")] = at.Str(r, "Diaphragm");
            if (floor.Count > 0)
            {
                int na = 0, np = 0;
                string[] an = null, pn = null;
                int[] end = null;
                eAreaDesignOrientation[] o = null;
                double[] px = null, py = null, pz = null;
                e.M.AreaObj.GetAllAreas(ref na, ref an, ref o, ref np, ref end, ref pn, ref px, ref py, ref pz);
                // joints by level, so that only the joints of the same level are tested
                Dictionary<long, List<Joint>> level = new Dictionary<long, List<Joint>>();
                foreach (Joint j in g.Joints.Values)
                {
                    long k = Level(j.Z);
                    List<Joint> l;
                    if (!level.TryGetValue(k, out l)) level[k] = l = new List<Joint>();
                    l.Add(j);
                }
                int start = 0;
                for (int i = 0; i < na; i++)
                {
                    int last = end[i];
                    string d;
                    if (floor.TryGetValue(an[i], out d))
                    {
                        int c = last - start + 1;
                        double[] ax = new double[c], ay = new double[c];
                        for (int q = 0; q < c; q++) { ax[q] = px[start + q]; ay[q] = py[start + q]; }
                        List<Joint> l;
                        if (level.TryGetValue(Level(pz[start]), out l))
                            foreach (Joint j in l)
                                if (j.Diaphragm.Length == 0 && !disconnected.Contains(j.Name) && Inside(ax, ay, j.X, j.Y)) j.Diaphragm = d;
                    }
                    start = last + 1;
                }
            }
            g.AnyDiaphragm = g.Joints.Values.Any(j => j.Diaphragm.Length > 0);
            return g;
        }

        static long Level(double z) { return (long)Math.Round(z * 100); }

        /// <summary>Point in polygon, points on the edge included (1 cm).</summary>
        static bool Inside(double[] ax, double[] ay, double x, double y)
        {
            int n = ax.Length;
            bool inside = false;
            for (int i = 0, j = n - 1; i < n; j = i++)
            {
                double dx = ax[i] - ax[j], dy = ay[i] - ay[j], l2 = dx * dx + dy * dy;
                double t = l2 > 0 ? ((x - ax[j]) * dx + (y - ay[j]) * dy) / l2 : 0;
                t = Math.Max(0, Math.Min(1, t));
                double ex = x - (ax[j] + t * dx), ey = y - (ay[j] + t * dy);
                if (ex * ex + ey * ey < 1e-4) return true;
                if ((ay[i] > y) != (ay[j] > y) && x < (ax[j] - ax[i]) * (y - ay[i]) / (ay[j] - ay[i]) + ax[i]) inside = !inside;
            }
            return inside;
        }
    }

    public class ResultReader
    {
        readonly Etabs e;
        readonly ModelInfo m;
        readonly Geometry g;
        readonly Dictionary<string, int> storyIndex = new Dictionary<string, int>();
        public List<string> Notes = new List<string>();
        Dictionary<string, double[]> cm = new Dictionary<string, double[]>();       // centers of mass, once they have been read

        public ResultReader(Etabs etabs, ModelInfo model, Geometry geometry)
        {
            e = etabs; m = model; g = geometry;
            foreach (Story s in m.Stories) storyIndex[s.Key] = s.Index;
        }

        void Select(IEnumerable<CaseInfo> cases)
        {
            cAnalysisResultsSetup su = e.M.Results.Setup;
            su.DeselectAllCasesAndCombosForOutput();
            foreach (CaseInfo c in cases)
                if (c.IsCombo) su.SetComboSelectedForOutput(c.Name, true); else su.SetCaseSelectedForOutput(c.Name, true);
            su.SetOptionModeShape(1, 1, true);  // all modes
            su.SetOptionNLStatic(3);            // last step
            su.SetOptionModalHist(1);           // envelopes
            su.SetOptionDirectHist(1);
            su.SetOptionMultiValuedCombo(1);
            su.SetOptionMultiStepStatic(2);     // every step by itself; set last, other options change it
        }

        /// <summary>Drifts, shears and center-of-mass drifts of the given cases (all of them must have results).</summary>
        public List<StepResult> Read(List<CaseInfo> cases)
        {
            Dictionary<string, StepResult> all = new Dictionary<string, StepResult>();
            List<StepResult> order = new List<StepResult>();
            if (cases.Count == 0) return order;
            e.InMeters(delegate
            {
                List<CaseInfo> plain = cases.Where(c => c.Kind != Kind.History).ToList(),
                    histories = cases.Where(c => c.Kind == Kind.History).ToList();
                Select(plain);
                Dictionary<string, CaseInfo> byName = plain.ToDictionary(c => c.Name);
                int n = 0;
                string[] st = null, lab = null, nm = null, lc = null, ty = null;
                double[] sn = null, ux = null, uy = null, dx = null, dy = null;
                int ret = e.M.Results.JointDrifts(ref n, ref st, ref lab, ref nm, ref lc, ref ty, ref sn, ref ux, ref uy, ref dx, ref dy);
                CaseInfo real = cases.FirstOrDefault(c => !c.IsCombo) ?? m.Cases.FirstOrDefault(c => c.Done && !c.IsCombo);
                if (plain.Count > 0 && (ret != 0 || n == 0) && real != null)
                {
                    e.WakeResults(real.Name);
                    Select(plain);
                    ret = e.M.Results.JointDrifts(ref n, ref st, ref lab, ref nm, ref lc, ref ty, ref sn, ref ux, ref uy, ref dx, ref dy);
                }
                for (int i = 0; plain.Count > 0 && ret == 0 && i < n; i++)
                {
                    CaseInfo c;
                    int s;
                    Joint j;
                    if (!byName.TryGetValue(lc[i], out c) || !storyIndex.TryGetValue(st[i], out s) || !g.Joints.TryGetValue(nm[i], out j)) continue;
                    StepResult r = Get(all, order, c, ty[i], sn[i]);
                    j.Label = lab[i];
                    r.Joints[s].Add(new JointDrift { J = j, Ux = ux[i], Uy = uy[i], Dx = Math.Abs(dx[i]), Dy = Math.Abs(dy[i]) });
                }
                foreach (StepResult r in order) if (r.Signed) GiveSigns(r);
                ReadStoryForces(cases, all, order);
                ReadBase(plain, all, order);
                cm = CentersOfMass(plain);
                foreach (CaseInfo c in histories) ReadHistory(c, all, order, cm);
                foreach (StepResult r in order) Extremes(r);
                ReadCenters(order, cm);
            });
            return order;
        }

        /// <summary>Story shears only, for cases whose drift is not needed.</summary>
        public List<StepResult> Shears(List<CaseInfo> cases)
        {
            Dictionary<string, StepResult> all = new Dictionary<string, StepResult>();
            List<StepResult> order = new List<StepResult>();
            // spectrum cases only
            if (cases.Count > 0) e.InMeters(delegate { ReadStoryForces(cases, all, order); ReadBase(cases, all, order); });
            return order;
        }

        static string Key(string name, string type, double num)
        {
            string t = type ?? "";
            if (t.StartsWith("Step", StringComparison.OrdinalIgnoreCase)) return name + "|" + (int)Math.Round(num);
            if (t.StartsWith("Max", StringComparison.OrdinalIgnoreCase)) return name + "|Max";
            if (t.StartsWith("Min", StringComparison.OrdinalIgnoreCase)) return name + "|Min";
            return name + "|0";
        }

        StepResult Get(Dictionary<string, StepResult> all, List<StepResult> order, CaseInfo c, string type, double num)
        {
            string k = Key(c.Name, type, num);
            StepResult r;
            if (all.TryGetValue(k, out r)) return r;
            int ns = m.Stories.Count;
            r = new StepResult { Case = c, Joints = new List<JointDrift>[ns], Vx = Nan(ns), Vy = Nan(ns), P = Nan(ns), T = Nan(ns), CmX = Nan(ns),
                CmY = Nan(ns), X = new Extreme[ns], Y = new Extreme[ns], OffX = new JointDrift[ns], OffY = new JointDrift[ns], TopX = new double[ns],
                TopY = new double[ns] };
            for (int i = 0; i < ns; i++) r.Joints[i] = new List<JointDrift>();
            string tail = k.Substring(k.LastIndexOf('|') + 1);
            int step;
            if (int.TryParse(tail, out step)) { r.Step = step; r.Signed = c.Kind != Kind.Spectrum && c.Kind != Kind.History; }
            r.StepText = StepName(c, r.Step);
            if (r.StepText.Length == 0 && (tail == "Max" || tail == "Min") && c.Kind != Kind.Spectrum) r.StepText = tail == "Max" ? "max" : "min";
            all[k] = r;
            order.Add(r);
            return r;
        }

        /// <summary>Says what a step of an automatic seismic load is: plain, or with eccentricity to one side.</summary>
        string StepName(CaseInfo c, int step)
        {
            if (step <= 0) return "";
            foreach (KeyValuePair<string, double> p in c.Patterns)
            {
                SeismicPattern s;
                if (!m.Seismic.TryGetValue(p.Key, out s) || s.Steps < 2) continue;
                bool[] on = new bool[] { s.X, s.Xp, s.Xm, s.Y, s.Yp, s.Ym };
                string[] text = new string[] { "X", "X + ecc", "X - ecc", "Y", "Y + ecc", "Y - ecc" };
                int k = 0;
                for (int i = 0; i < 6; i++) if (on[i] && ++k == step) return text[i];
            }
            return step == 1 && c.Patterns.All(p => !m.Seismic.ContainsKey(p.Key) || m.Seismic[p.Key].Steps < 2) ? "" : "step " + step;
        }

        static double[] Nan(int n) { return Enumerable.Repeat(double.NaN, n).ToArray(); }

        static string Spot(double x, double y) { return Math.Round(x, 2).ToString("0.00") + "," + Math.Round(y, 2).ToString("0.00"); }

        /// <summary>ETABS gives drifts without their sign. The sign follows from the displacements above and below.</summary>
        void GiveSigns(StepResult r)
        {
            Dictionary<string, JointDrift> below = new Dictionary<string, JointDrift>();
            for (int s = 0; s < r.Joints.Length; s++)
            {
                Dictionary<string, JointDrift> here = new Dictionary<string, JointDrift>();
                foreach (JointDrift j in r.Joints[s])
                {
                    string k = Spot(j.J.X, j.J.Y);
                    here[k] = j;
                    JointDrift b;
                    double bx = 0, by = 0;
                    if (below.TryGetValue(k, out b)) { bx = b.Ux; by = b.Uy; }
                    if (j.Ux - bx < 0) j.Dx = -j.Dx;
                    if (j.Uy - by < 0) j.Dy = -j.Dy;
                }
                below = here;
            }
        }

        void Extremes(StepResult r)
        {
            for (int s = 0; s < r.Joints.Length; s++)
            {
                List<JointDrift> l = r.Joints[s];
                if (l.Count == 0) continue;
                r.TopX[s] = l.Max(j => Math.Abs(j.Ux));
                r.TopY[s] = l.Max(j => Math.Abs(j.Uy));
                List<JointDrift> on = l.Where(j => j.J.Diaphragm.Length > 0).ToList();
                bool any = on.Count > 0;
                r.X[s] = Worst(any ? on : l, true);
                r.Y[s] = Worst(any ? on : l, false);
                if (!any) continue;
                JointDrift fx = l.OrderByDescending(j => Math.Abs(j.Dx)).First(), fy = l.OrderByDescending(j => Math.Abs(j.Dy)).First();
                if (Math.Abs(fx.Dx) > 1.02 * r.X[s].Max) r.OffX[s] = fx;
                if (Math.Abs(fy.Dy) > 1.02 * r.Y[s].Max) r.OffY[s] = fy;
            }
        }

        /// <summary>Largest drift and mean of the two extremes; with several diaphragms on one story, the worst of them.</summary>
        static Extreme Worst(List<JointDrift> l, bool x)
        {
            Extreme best = null;
            List<Extreme> all = new List<Extreme>();
            foreach (IGrouping<string, JointDrift> d in l.GroupBy(j => j.J.Diaphragm))
            {
                double hi = double.MinValue, lo = double.MaxValue, abs = -1;
                JointDrift at = null;
                foreach (JointDrift j in d)
                {
                    double v = x ? j.Dx : j.Dy;
                    if (v > hi) hi = v;
                    if (v < lo) lo = v;
                    if (Math.Abs(v) > abs) { abs = Math.Abs(v); at = j; }
                }
                Extreme q = new Extreme { Max = abs, Avg = (hi + lo) / 2, At = at };
                if (q.Avg != 0) q.Tir = q.Max / Math.Abs(q.Avg);
                all.Add(q);
                if (best == null || q.Max > best.Max) best = q;
            }
            // a part of the floor that hardly moves gives a ratio without meaning
            if (best != null && all.Count > 1) best.Tir = all.Where(q => q.Max > 0.05 * best.Max
                && !double.IsNaN(q.Tir)).Select(q => q.Tir).DefaultIfEmpty(double.NaN).Max();
            return best;
        }

        void ReadStoryForces(List<CaseInfo> cases, Dictionary<string, StepResult> all, List<StepResult> order)
        {
            Table t = e.Show("Story Forces", cases.Where(c => !c.IsCombo).Select(c => c.Name), cases.Where(c => c.IsCombo).Select(c => c.Name));
            Dictionary<string, CaseInfo> byName = cases.ToDictionary(c => c.Name);
            foreach (string[] r in t.Rows)
            {
                int s;
                CaseInfo c;
                if (!t.Str(r, "Location").StartsWith("Bottom") || !storyIndex.TryGetValue(t.Str(r, "Story"), out s)
                    || !byName.TryGetValue(t.Str(r, "OutputCase"), out c)) continue;
                double num = t.Num(r, "StepNumber");
                if (c.Kind == Kind.History)
                {
                    // the envelope over the time has a largest and a smallest value
                    StepResult h = Get(all, order, c, "", 0);
                    h.Vx[s] = Larger(h.Vx[s], t.Num(r, "VX")); h.Vy[s] = Larger(h.Vy[s], t.Num(r, "VY")); h.P[s] = Larger(h.P[s], t.Num(r, "P"));
                    continue;
                }
                StepResult q = Get(all, order, c, t.Str(r, "StepType"), double.IsNaN(num) ? 0 : num);
                q.Vx[s] = t.Num(r, "VX"); q.Vy[s] = t.Num(r, "VY"); q.P[s] = t.Num(r, "P"); q.T[s] = t.Num(r, "T");
            }
        }

        static double Larger(double a, double b) { return double.IsNaN(a) ? Math.Abs(b) : Math.Max(a, Math.Abs(b)); }

        /// <summary>The direction a case acts in, from its base reactions.</summary>
        void ReadBase(List<CaseInfo> cases, Dictionary<string, StepResult> all, List<StepResult> order)
        {
            Select(cases);
            int n = 0;
            string[] lc = null, ty = null;
            double[] sn = null, fx = null, fy = null, fz = null, mx = null, my = null, mz = null;
            double x = 0, y = 0, z = 0;
            if (e.M.Results.BaseReact(ref n, ref lc, ref ty, ref sn, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref x, ref y,
                ref z) != 0) return;
            for (int i = 0; i < n; i++)
            {
                StepResult r;
                if (all.TryGetValue(Key(lc[i], ty[i], sn[i]), out r)) SetBase(r, Math.Abs(fx[i]), Math.Abs(fy[i]));
            }
        }

        void SetBase(StepResult r, double ax, double ay)
        {
            double w = m.Stories.Sum(s => s.Mass) * Etabs.G, top = Math.Max(ax, ay);
            r.BaseX = ax; r.BaseY = ay;
            if (top < 1e-6 || (w > 0 && top < 2e-4 * w)) return;            // no lateral load in it
            r.ActsX = ax >= 0.3 * top;
            r.ActsY = ay >= 0.3 * top;
        }

        // ---- time histories --------------------------------------------------------------------

        /// <summary>Movement of a floor in every time step, as sums for the least squares fit of a rigid body.</summary>
        class Floor
        {
            int n;
            double sx, sy, sq;
            readonly double[] u, v, w;
            public Floor(int steps) { u = new double[steps]; v = new double[steps]; w = new double[steps]; }
            public void Joint(Joint j) { n++; sx += j.X; sy += j.Y; sq += j.X * j.X + j.Y * j.Y; }
            public void Move(Joint j, int t, double dx, double dy) { u[t] += dx; v[t] += dy; w[t] += j.X * dy - j.Y * dx; }
            public void At(int t, double x, double y, out double a, out double b)
            {
                double px = sx - n * x, py = sy - n * y, k = sq - 2 * (x * sx + y * sy) + n * (x * x + y * y) - (px * px + py * py) / n, turn = 0;
                if (k > 1e-6) turn = (w[t] - x * v[t] + y * u[t] - (px * v[t] - py * u[t]) / n) / k;
                a = (u[t] + turn * py) / n; b = (v[t] - turn * px) / n;
            }
        }

        const long MostRows = 4000000;

        /// <summary>
        /// ETABS gives the joint results of a time history step by step. Kept are the largest drift of every column
        /// line and the largest drift at the center of mass, found step by step from the movement of the floors.
        /// </summary>
        void ReadHistory(CaseInfo c, Dictionary<string, StepResult> all, List<StepResult> order, Dictionary<string, double[]> cm)
        {
            Select(new CaseInfo[] { c });
            int n = 0;
            string[] st = null, lab = null, nm = null, lc = null, ty = null;
            double[] sn = null, fx = null, fy = null, fz = null, mx = null, my = null, mz = null, ux = null, uy = null, dx = null, dy = null;
            double x = 0, y = 0, z = 0;
            StepResult r = Get(all, order, c, "", 0);
            if (e.M.Results.BaseReact(ref n, ref lc, ref ty, ref sn, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref x, ref y, ref z) != 0
                || n == 0) return;
            SetBase(r, fx.Take(n).Max(q => Math.Abs(q)), fy.Take(n).Max(q => Math.Abs(q)));
            int steps = n;
            Dictionary<string, JointDrift> mine = new Dictionary<string, JointDrift>();
            Func<int, Joint, JointDrift> line = delegate(int s, Joint j)
            {
                JointDrift d;
                string k = s + "|" + j.Name;
                if (!mine.TryGetValue(k, out d)) { mine[k] = d = new JointDrift { J = j }; r.Joints[s].Add(d); }
                return d;
            };
            if ((long)steps * g.OnColumn.Count > MostRows)
            {
                Table t = e.Show("Joint Drifts", new string[] { c.Name }, null);
                foreach (string[] q in t.Rows)
                {
                    int s;
                    Joint j;
                    if (!storyIndex.TryGetValue(t.Str(q, "Story"), out s) || !g.Joints.TryGetValue(t.Str(q, "UniqueName"), out j)) continue;
                    JointDrift d = line(s, j);
                    j.Label = t.Str(q, "Label");
                    d.Ux = Larger(d.Ux, t.Num(q, "DispX")); d.Uy = Larger(d.Uy, t.Num(q, "DispY")); d.Dx = Larger(d.Dx, t.Num(q, "DriftX"));
                    d.Dy = Larger(d.Dy, t.Num(q, "DriftY"));
                }
                Notes.Add(c.Name + ": with so many time steps the envelope is read, and the drift at the center of mass is taken as the mean of the two edges.");
                return;
            }
            if (e.M.Results.JointDrifts(ref n, ref st, ref lab, ref nm, ref lc, ref ty, ref sn, ref ux, ref uy, ref dx, ref dy) != 0) return;
            Dictionary<string, Floor> floor = new Dictionary<string, Floor>();
            Dictionary<double, int> time = new Dictionary<double, int>();
            for (int i = 0; i < n; i++)
            {
                int s, t;
                Joint j;
                if (!storyIndex.TryGetValue(st[i], out s) || !g.Joints.TryGetValue(nm[i], out j)) continue;
                if (!time.TryGetValue(sn[i], out t)) { t = time.Count; if (t >= steps) continue; time[sn[i]] = t; }
                int before = mine.Count;
                JointDrift d = line(s, j);
                j.Label = lab[i];
                d.Ux = Math.Max(d.Ux, Math.Abs(ux[i])); d.Uy = Math.Max(d.Uy, Math.Abs(uy[i])); d.Dx = Math.Max(d.Dx, Math.Abs(dx[i]));
                d.Dy = Math.Max(d.Dy, Math.Abs(dy[i]));
                if (j.Diaphragm.Length == 0) continue;
                Floor f;
                string k = s + "|" + j.Diaphragm;
                if (!floor.TryGetValue(k, out f)) floor[k] = f = new Floor(steps);
                if (mine.Count > before) f.Joint(j);
                f.Move(j, t, ux[i], uy[i]);
            }
            foreach (KeyValuePair<string, Floor> q in floor)
            {
                int bar = q.Key.IndexOf('|'), s = int.Parse(q.Key.Substring(0, bar));
                double[] at;
                Floor low;
                if (!cm.TryGetValue(q.Key, out at)) continue;
                floor.TryGetValue((s - 1) + q.Key.Substring(bar), out low);
                for (int t = 0; t < time.Count; t++)
                {
                    double a, b, a0 = 0, b0 = 0;
                    q.Value.At(t, at[0], at[1], out a, out b);
                    if (low != null) low.At(t, at[0], at[1], out a0, out b0);
                    Keep(r.CmX, s, Math.Abs(a - a0) / m.Stories[s].H);
                    Keep(r.CmY, s, Math.Abs(b - b0) / m.Stories[s].H);
                }
            }
        }

        // ---- the same case with other floor forces ------------------------------------------

        /// <summary>
        /// Changes a single-valued result to floor forces that are share[s] times the present ones. The part that is
        /// proportional to the present load is scaled. The small rest is added from the modes of the same stiffness,
        /// u = sum of phi (phi' F) / w2. The modes are used only after they have given back the displacements of ETABS
        /// for the present load. False when that is not possible; the result is left as it is then.
        /// </summary>
        public bool Reload(StepResult r, CaseInfo modal, double[] share)
        {
            bool done = false;
            if (r.Signed && modal != null && modal.Done) e.InMeters(delegate { done = Reloaded(r, modal, share); });
            return done;
        }

        bool Reloaded(StepResult r, CaseInfo modal, double[] share)
        {
            int ns = m.Stories.Count, first = -1;
            // stories without any member at the top of the list
            while (ns > 0 && r.Joints[ns - 1].Count == 0 && double.IsNaN(r.Vx[ns - 1])) ns--;
            List<Mode> modes = ModesOf(modal);
            if (modes.Count == 0) return false;
            List<Body>[] on = new List<Body>[ns];
            for (int s = 0; s < ns; s++)
            {
                on[s] = BodiesOf(r, s);
                if (on[s].Count == 0) { if (first >= 0) return false; continue; }           // nothing below the lowest floor with columns
                if (double.IsNaN(r.Vx[s]) || double.IsNaN(r.Vy[s]) || double.IsNaN(r.T[s])) return false;
                if (first < 0) first = s;
                foreach (Body b in on[s])
                {
                    double[] ax, ay, bx, by;
                    if (!ModalMove(Outer(b.L), modes, new double[] { 0, 0 }, (j, x) => ModalAt(modal, j.Name, modes, x), out ax,
                        out ay)) return false;
                    if (!ModalMove(Outer(b.L), modes, new double[] { 1, 0 }, (j, x) => ModalAt(modal, j.Name, modes, x), out bx,
                        out by)) return false;
                    b.Shape = Enumerable.Range(0, modes.Count).Select(k => new double[] { ax[k], ay[k], by[k] - ay[k] }).ToArray();
                }
            }
            if (first < 0) return false;
            // floor forces from the story forces, which ETABS gives as reactions
            double[][] f = new double[ns][];
            for (int s = first; s < ns; s++)
            {
                bool top = s == ns - 1;
                f[s] = new double[] { -(r.Vx[s] - (top ? 0 : r.Vx[s + 1])), -(r.Vy[s] - (top ? 0 : r.Vy[s + 1])),
                    -(r.T[s] - (top ? 0 : r.T[s + 1])) };
                if (!Divide(on[s], f[s])) return false;
            }
            List<Body> bodies = on.Skip(first).SelectMany(q => q).ToList();
            // one factor for the scale of the mode shapes, from the present load; the misfit shows whether the modes are enough
            Dictionary<Body, double[]> own = Respond(bodies, modes, b => 1);
            double uu = 0, ue = 0, ee = 0;
            foreach (Body b in bodies)
                foreach (JointDrift j in b.L)
                {
                    double x = own[b][0] - own[b][2] * j.J.Y, y = own[b][1] + own[b][2] * j.J.X;
                    uu += x * x + y * y; ue += x * j.Ux + y * j.Uy; ee += j.Ux * j.Ux + j.Uy * j.Uy;
                }
            if (uu <= 0 || ee <= 0 || ue <= 0) return false;
            double scale = ue / uu, misfit = Math.Sqrt(Math.Max(0, 1 - ue * ue / (uu * ee)));
            if (misfit > 0.05) return false;

            bool alongX = r.BaseX >= r.BaseY;
            double before = 0, after = 0;
            for (int s = first; s < ns; s++) { double q = f[s][alongX ? 0 : 1]; before += q; after += share[s] * q; }
            if (before == 0) return false;
            double all = after / before;
            Dictionary<Body, double[]> add = Respond(bodies, modes, b => scale * (share[b.S] - all));
            for (int s = first; s < ns; s++)
                foreach (JointDrift j in r.Joints[s])
                {
                    double[] a = add[Under(on[s], j.J)];
                    string low = s > first ? Under(j.J, s) : null;
                    double[] c = low == null ? new double[3] : add[Under(on[s - 1], g.Joints[low])];
                    double x = a[0] - a[2] * j.J.Y, y = a[1] + a[2] * j.J.X, x0 = c[0] - c[2] * j.J.Y, y0 = c[1] + c[2] * j.J.X;
                    j.Ux = all * j.Ux + x; j.Uy = all * j.Uy + y;
                    j.Dx = all * j.Dx + (x - x0) / m.Stories[s].H; j.Dy = all * j.Dy + (y - y0) / m.Stories[s].H;
                }
            double vx = 0, vy = 0, tz = 0;
            for (int s = ns - 1; s >= first; s--)
            {
                vx -= share[s] * f[s][0]; vy -= share[s] * f[s][1]; tz -= share[s] * f[s][2];
                r.Vx[s] = vx; r.Vy[s] = vy; r.T[s] = tz;
            }
            r.BaseX *= all; r.BaseY *= all;
            for (int s = 0; s < r.CmX.Length; s++) r.CmX[s] = r.CmY[s] = double.NaN;
            Extremes(r);
            ReadCenters(new List<StepResult> { r }, cm);
            return true;
        }

        /// <summary>What moves as one rigid body: the floor of a story, or one of its diaphragms when it has several.</summary>
        class Body
        {
            public int S;
            public string Diaphragm = "";
            public List<JointDrift> L;          // the joints that stand for it
            public double[][] Shape;            // for every mode: movement along X and Y at the origin, and turn
            public double[] F;                  // force along X and Y, moment about the origin
        }

        static List<Body> BodiesOf(StepResult r, int s)
        {
            List<IGrouping<string, JointDrift>> on = r.Joints[s].Where(j => j.J.Diaphragm.Length > 0).GroupBy(j => j.J.Diaphragm).ToList();
            if (on.Count > 0) return on.Select(q => new Body { S = s, Diaphragm = q.Key, L = q.ToList() }).ToList();
            return r.Joints[s].Count == 0 ? new List<Body>() : new List<Body> { new Body { S = s, L = r.Joints[s] } };
        }

        /// <summary>The floor a joint moves with; a joint on no diaphragm goes with the nearest one.</summary>
        static Body Under(List<Body> on, Joint j)
        {
            return on.Count == 1 ? on[0] : on.FirstOrDefault(q => q.Diaphragm == j.Diaphragm) ?? on.OrderBy(q =>
                q.L.Min(k => (k.J.X - j.X) * (k.J.X - j.X) + (k.J.Y - j.Y) * (k.J.Y - j.Y))).First();
        }

        Dictionary<string, double> diaphragmMass;

        /// <summary>
        /// Gives the force of a story to its diaphragms. ETABS divides an automatic seismic load by their mass and puts it at
        /// their centers of mass; the accidental moment follows from the width of each one.
        /// </summary>
        bool Divide(List<Body> on, double[] force)
        {
            if (on.Count == 1) { on[0].F = force; return true; }
            if (diaphragmMass == null)
            {
                diaphragmMass = new Dictionary<string, double>();
                Table t = e.Show("Mass Summary by Diaphragm");
                foreach (string[] q in t.Rows)
                {
                    int s;
                    double v = Math.Max(t.Num(q, "MassX"), t.Num(q, "MassY"));
                    if (storyIndex.TryGetValue(t.Str(q, "Story"), out s) && v > 0) diaphragmMass[s + "|" + t.Str(q, "Diaphragm")] = v;
                }
            }
            double sum = 0, rest = force[2], widths = 0;
            foreach (Body b in on)
            {
                double v;
                if (!diaphragmMass.TryGetValue(b.S + "|" + b.Diaphragm, out v) || !cm.ContainsKey(b.S + "|" + b.Diaphragm)) return false;
                sum += v;
            }
            bool alongX = Math.Abs(force[0]) >= Math.Abs(force[1]);
            Func<Body, double> part = b => diaphragmMass[b.S + "|" + b.Diaphragm] / sum;
            Func<Body, double> width = b =>
                part(b) * (alongX ? b.L.Max(j => j.J.Y) - b.L.Min(j => j.J.Y) : b.L.Max(j => j.J.X) - b.L.Min(j => j.J.X));
            foreach (Body b in on)
            {
                double[] at = cm[b.S + "|" + b.Diaphragm];
                b.F = new double[] { part(b) * force[0], part(b) * force[1], 0 };
                b.F[2] = at[0] * b.F[1] - at[1] * b.F[0];
                rest -= b.F[2]; widths += width(b);
            }
            if (!(widths > 0)) return false;
            foreach (Body b in on) b.F[2] += rest * width(b) / widths;
            return true;
        }

        /// <summary>Movement of every floor under its forces, each multiplied by a factor, from the modes.</summary>
        static Dictionary<Body, double[]> Respond(List<Body> bodies, List<Mode> modes, Func<Body, double> factor)
        {
            Dictionary<Body, double[]> u = bodies.ToDictionary(b => b, b => new double[3]);
            for (int k = 0; k < modes.Count; k++)
            {
                double q = 0;
                foreach (Body b in bodies) for (int i = 0; i < 3; i++) q += factor(b) * b.F[i] * b.Shape[k][i];
                q /= modes[k].W * modes[k].W;
                foreach (Body b in bodies) for (int i = 0; i < 3; i++) u[b][i] += q * b.Shape[k][i];
            }
            return u;
        }

        /// <summary>Number and circular frequency of the modes of a modal case.</summary>
        List<Mode> ModesOf(CaseInfo modal)
        {
            cAnalysisResultsSetup su = e.M.Results.Setup;
            su.DeselectAllCasesAndCombosForOutput();
            su.SetCaseSelectedForOutput(modal.Name, true);
            int n = 0;
            string[] lc = null, ty = null;
            double[] sn = null, p = null, f = null, w = null, ev = null;
            List<Mode> l = new List<Mode>();
            if (e.M.Results.ModalPeriod(ref n, ref lc, ref ty, ref sn, ref p, ref f, ref w, ref ev) != 0) return l;
            for (int i = 0; i < n; i++) if (lc[i] == modal.Name
                && p[i] > 0) l.Add(new Mode { Number = (int)Math.Round(sn[i]), W = 2 * Math.PI / p[i] });
            return l;
        }

        // ---- center of mass ----------------------------------------------------------------

        /// <summary>Plan position of the center of mass: story|diaphragm -> x, y in m.</summary>
        Dictionary<string, double[]> CentersOfMass(List<CaseInfo> cases)
        {
            Dictionary<string, double[]> d = new Dictionary<string, double[]>();
            CaseInfo any = cases.FirstOrDefault(c => !c.IsCombo) ?? m.Cases.FirstOrDefault(c => c.Done && !c.IsCombo && c.Kind != Kind.History);
            if (!g.AnyDiaphragm || any == null) return d;
            Table t = e.Show("Diaphragm Center Of Mass Displacements", new string[] { any.Name }, null);
            foreach (string[] r in t.Rows)
            {
                int s;
                double x = t.Num(r, "X"), y = t.Num(r, "Y");
                if (storyIndex.TryGetValue(t.Str(r, "Story"), out s) && !double.IsNaN(x)
                    && !double.IsNaN(y)) d[s + "|" + t.Str(r, "Diaphragm")] = new double[] { x, y };
            }
            return d;
        }

        /// <summary>
        /// Rigid-body movement of a floor: ux = A - T (y - yc), uy = B + T (x - xc). Returns A and B, the movement
        /// at the point (xc, yc), from the movements of some of its joints (least squares, exact for a rigid floor).
        /// </summary>
        static void Rigid(IList<Joint> joints, IList<double> dx, IList<double> dy, double xc, double yc, out double a, out double b)
        {
            int n = joints.Count;
            double sx = 0, sy = 0, sq = 0, u = 0, v = 0, w = 0;
            for (int i = 0; i < n; i++)
            {
                double x = joints[i].X - xc, y = joints[i].Y - yc;
                sx += x; sy += y; sq += x * x + y * y;
                u += dx[i]; v += dy[i]; w += x * dy[i] - y * dx[i];
            }
            double k = sq - (sx * sx + sy * sy) / n, turn = 0;
            if (k > 1e-6) turn = (w - (sx * v - sy * u) / n) / k;
            a = (u + turn * sy) / n;
            b = (v - turn * sx) / n;
        }

        void ReadCenters(List<StepResult> order, Dictionary<string, double[]> cm)
        {
            if (cm.Count == 0 || order.Count == 0) return;
            string[] dias = g.Joints.Values.Select(j => j.Diaphragm).Where(d => d.Length > 0).Distinct().ToArray();
            foreach (StepResult r in order.Where(q => q.Signed))
                for (int s = 0; s < m.Stories.Count; s++)
                    foreach (string d in dias)
                    {
                        double[] c;
                        List<JointDrift> l = r.Joints[s].Where(j => j.J.Diaphragm == d).ToList();
                        if (l.Count == 0 || !cm.TryGetValue(s + "|" + d, out c)) continue;
                        double a, b;
                        List<JointDrift> low = Below(r, s, d);
                        if (low == null) Rigid(l.Select(j => j.J).ToList(), l.Select(j => j.Dx).ToList(), l.Select(j => j.Dy).ToList(), c[0], c[1],
                            out a, out b);
                        else
                        {
                            // both floors as rigid bodies, at the center of mass of the upper one
                            double a0, b0, h = m.Stories[s].H;
                            Rigid(l.Select(j => j.J).ToList(), l.Select(j => j.Ux).ToList(), l.Select(j => j.Uy).ToList(), c[0], c[1], out a, out b);
                            Rigid(low.Select(j => j.J).ToList(), low.Select(j => j.Ux).ToList(), low.Select(j => j.Uy).ToList(), c[0], c[1], out a0,
                                out b0);
                            a = (a - a0) / h; b = (b - b0) / h;
                        }
                        Keep(r.CmX, s, Math.Abs(a));
                        Keep(r.CmY, s, Math.Abs(b));
                    }
            foreach (StepResult r in order.Where(q => q.Case.Kind == Kind.Spectrum)) SpectrumCenter(r, dias, cm);
        }

        /// <summary>
        /// Joints of the same rigid diaphragm on the floor below. null when the story stands on the base, when
        /// the floor is flexible, or when the diaphragm does not go on below: the column lines are used then.
        /// </summary>
        List<JointDrift> Below(StepResult r, int s, string dia)
        {
            if (s == 0 || g.SemiRigid.Contains(dia)) return null;
            List<JointDrift> l = r.Joints[s - 1].Where(j => j.J.Diaphragm == dia).ToList();
            return l.Count < 2 ? null : l;
        }

        static void Keep(double[] a, int s, double v) { if (double.IsNaN(a[s]) || v > a[s]) a[s] = v; }

        // modal data, read once
        Table spectrumInfo;
        List<string> spectrumInfoFor = new List<string>();

        public class Mode { public int Number; public double W, Z, A1, A2; }

        /// <summary>
        /// ETABS combines the modes joint by joint and has no joint at the center of mass, so its
        /// tables hold no drift for that point. The drift there is therefore combined here from the
        /// modes, with the same rule the load case uses.
        /// </summary>
        void SpectrumCenter(StepResult r, string[] dias, Dictionary<string, double[]> cm)
        {
            CaseInfo c = r.Case;
            string why = Unsupported(c);
            if (why != null)
            {
                Notes.Add(c.Name + ": " + why + ", so the drift at the center of mass is taken as the mean of the two edges.");
                return;
            }
            List<Mode> modes = Modes(c);
            CaseInfo modal = m.Case(c.ModalCase);
            if (modes.Count == 0 || modal == null || !modal.Done) return;
            if (!Reproduces(r, c, modes, modal))
            {
                Notes.Add(c.Name + ": the modal combination could not be repeated for this case, so the drift at the center of mass is taken as "
                    + "the mean of the two edges.");
                return;
            }
            for (int s = 0; s < m.Stories.Count; s++)
                foreach (string d in dias)
                {
                    double[] at;
                    List<JointDrift> l = r.Joints[s].Where(j => j.J.Diaphragm == d).ToList();
                    if (l.Count == 0 || !cm.TryGetValue(s + "|" + d, out at)) continue;
                    double h = 1000 * m.Stories[s].H;
                    double[] ax, ay, bx, by;
                    List<JointDrift> low = Below(r, s, d);
                    if (low == null)
                    {
                        if (!ModalMove(Spread(l, 40), modes, at, (j, x) => ModalDrift(modal, j, s, modes, x), out ax, out ay)) continue;
                    }
                    else
                    {
                        if (!ModalMove(Outer(l), modes, at, (j, x) => ModalAt(modal, j.Name, modes, x), out ax, out ay)) continue;
                        if (!ModalMove(Outer(low), modes, at, (j, x) => ModalAt(modal, j.Name, modes, x), out bx, out by)) continue;
                        for (int k = 0; k < modes.Count; k++) { ax[k] -= bx[k]; ay[k] -= by[k]; }
                    }
                    double tx = 0, ty = 0;
                    if (c.Ecc > 0 || c.EccOverrides)
                    {
                        // only column lines that are held by the diaphragm at both ends
                        List<JointDrift> both = low == null ? l
                            : l.Where(j => { string u = Under(j.J, s); return u != null && g.Joints[u].Diaphragm == d; }).ToList();
                        // ETABS calculates the drift of a joint without a column in another way
                        List<JointDrift> columns = both.Where(j => g.OnColumn.Contains(j.J.Name)).ToList();
                        if (columns.Count > 1) both = columns;
                        if (both.Count < 2) both = l;
                        if (both.Count > 1) Accidental(c, modes, modal, both, s, h, at, out tx, out ty);
                    }
                    Keep(r.CmX, s, Combine(c, modes, ax) / h + tx);
                    Keep(r.CmY, s, Combine(c, modes, ay) / h + ty);
                }
        }

        /// <summary>Movement of a floor at the point "at" in every mode, from the values at some joints.</summary>
        static bool ModalMove(List<JointDrift> l, List<Mode> modes, double[] at, Func<Joint, bool, double[]> value, out double[] ax, out double[] ay)
        {
            List<Joint> joints = new List<Joint>();
            List<double[]> dx = new List<double[]>(), dy = new List<double[]>();
            foreach (JointDrift j in l)
            {
                double[] x = value(j.J, true), y = value(j.J, false);
                if (x == null || y == null) continue;
                joints.Add(j.J); dx.Add(x); dy.Add(y);
            }
            ax = new double[modes.Count]; ay = new double[modes.Count];
            if (joints.Count == 0) return false;
            for (int k = 0; k < modes.Count; k++)
                Rigid(joints, dx.Select(q => q[k]).ToList(), dy.Select(q => q[k]).ToList(), at[0], at[1], out ax[k], out ay[k]);
            return true;
        }

        /// <summary>A flexible floor has no single rigid-body movement; all column lines count, up to a number.</summary>
        static List<JointDrift> Spread(List<JointDrift> l, int most)
        {
            if (l.Count <= most) return l;
            List<JointDrift> o = l.OrderBy(j => j.J.X).ThenBy(j => j.J.Y).ToList();
            return Enumerable.Range(0, most).Select(i => o[(int)((long)i * o.Count / most)]).ToList();
        }

        /// <summary>
        /// Repeats the displacement of two joints at the top from the modes and compares it with the value of
        /// ETABS. With an accidental eccentricity ETABS adds a torque, so its value may be larger, not smaller.
        /// </summary>
        bool Reproduces(StepResult r, CaseInfo c, List<Mode> modes, CaseInfo modal)
        {
            for (int s = m.Stories.Count - 1; s >= 0; s--)
            {
                List<JointDrift> l = r.Joints[s].Where(j => j.J.Diaphragm.Length > 0).ToList();
                if (l.Count == 0) continue;
                bool x = r.ActsX || !r.ActsY;
                foreach (JointDrift j in new JointDrift[] { l.OrderBy(q => q.J.X + q.J.Y).First(), l.OrderBy(q => q.J.X + q.J.Y).Last() })
                {
                    double[] v = ModalAt(modal, j.J.Name, modes, x);
                    if (v == null) return false;
                    double own = Combine(c, modes, v) / 1000, etabs = Math.Abs(x ? j.Ux : j.Uy);
                    bool torque = c.Ecc > 0 || c.EccOverrides;
                    if (etabs <= 0 || own > 1.005 * etabs || own < (torque ? 0.4 : 0.995) * etabs) return false;
                }
                return true;
            }
            return false;
        }

        /// <summary>Up to eight column lines around the edge of the floor; enough for a rigid-body movement.</summary>
        static List<JointDrift> Outer(List<JointDrift> l)
        {
            List<JointDrift> o = new List<JointDrift>();
            foreach (double[] w in new double[][] { new double[] { 1, 1 }, new double[] { 1, -1 }, new double[] { -1, 1 }, new double[] { -1, -1 },
                new double[] { 1, 0.01 }, new double[] { -1, 0.01 }, new double[] { 0.01, 1 }, new double[] { 0.01, -1 } })
            {
                JointDrift j = l.OrderByDescending(q => w[0] * q.J.X + w[1] * q.J.Y).First();
                if (!o.Contains(j)) o.Add(j);
            }
            return o;
        }

        /// <summary>Difference of the mode shapes between a joint and the joint below it, in mm; null when there is none.</summary>
        double[] ModalDrift(CaseInfo modal, Joint j, int s, List<Mode> modes, bool x)
        {
            double[] top = ModalAt(modal, j.Name, modes, x);
            if (top == null) return null;
            double[] v = (double[])top.Clone();
            string under = Under(j, s);
            double[] low = under == null ? null : ModalAt(modal, under, modes, x);
            if (low != null) for (int i = 0; i < v.Length; i++) v[i] -= low[i];
            return v;
        }

        static string Unsupported(CaseInfo c)
        {
            if (c.Rigid.Equals("Yes", StringComparison.OrdinalIgnoreCase)) return "it uses a rigid-response correction";
            if (c.ModalCombo != "CQC" && c.ModalCombo != "SRSS"
                && !c.ModalCombo.StartsWith("Abs", StringComparison.OrdinalIgnoreCase)) return "its modal combination is " + c.ModalCombo;
            if (c.Spectra.Count > 1 && c.DirCombo != "SRSS"
                && !c.DirCombo.StartsWith("Abs", StringComparison.OrdinalIgnoreCase)) return "its directional combination is " + c.DirCombo;
            return null;
        }

        public List<Mode> Modes(CaseInfo c)
        {
            if (spectrumInfo == null || !spectrumInfoFor.Contains(c.Name))
            {
                spectrumInfoFor = m.Cases.Where(q => q.Kind == Kind.Spectrum && q.Done).Select(q => q.Name).ToList();
                eUnits before = e.M.GetPresentUnits();
                try
                {
                    e.M.SetPresentUnits(eUnits.kN_mm_C);
                    spectrumInfo = e.Show("Response Spectrum Modal Info", spectrumInfoFor, null);
                    e.WakeResults(c.Name);
                }
                finally { e.M.SetPresentUnits(before); }
            }
            Table t = spectrumInfo;
            List<Mode> l = new List<Mode>();
            // ETABS converts the amplitude and the mode shape as lengths, but their product is a length only in
            // the units the model is stored in: the product shown in mm is too large by one factor of that unit
            double unit = 1 / LengthInMm(e.M.GetDatabaseUnits());
            foreach (string[] r in t.Rows)
            {
                if (t.Str(r, "SpecCase") != c.Name) continue;
                double period = t.Num(r, "Period");
                l.Add(new Mode { Number = (int)t.Num(r, "Mode"), W = 2 * Math.PI / period, Z = t.Num(r, "DampRatio"), A1 = unit * t.Num(r, "U1Amp"),
                    A2 = unit * t.Num(r, "U2Amp") });
            }
            RefinePeriods(c, l);
            return l;
        }

        static double LengthInMm(eUnits u)
        {
            switch (u)
            {
                case eUnits.lb_in_F: case eUnits.kip_in_F: return 25.4;
                case eUnits.lb_ft_F: case eUnits.kip_ft_F: return 304.8;
                case eUnits.kN_m_C: case eUnits.kgf_m_C: case eUnits.N_m_C: case eUnits.Ton_m_C: return 1000;
                case eUnits.kN_cm_C: case eUnits.kgf_cm_C: case eUnits.N_cm_C: case eUnits.Ton_cm_C: return 10;
                default: return 1;
            }
        }

        /// <summary>The table shows periods with three decimals; the API has them in full.</summary>
        void RefinePeriods(CaseInfo c, List<Mode> l)
        {
            CaseInfo modal = m.Case(c.ModalCase);
            if (modal == null || !modal.Done) return;
            cAnalysisResultsSetup su = e.M.Results.Setup;
            su.DeselectAllCasesAndCombosForOutput();
            su.SetCaseSelectedForOutput(modal.Name, true);
            int n = 0;
            string[] lc = null, ty = null;
            double[] sn = null, p = null, f = null, w = null, ev = null;
            if (e.M.Results.ModalPeriod(ref n, ref lc, ref ty, ref sn, ref p, ref f, ref w, ref ev) != 0) return;
            for (int i = 0; i < n; i++)
            {
                if (lc[i] != modal.Name) continue;
                Mode q = l.FirstOrDefault(o => o.Number == (int)Math.Round(sn[i]));
                if (q != null && p[i] > 0) q.W = 2 * Math.PI / p[i];
            }
        }

        /// <summary>Combines modal values (per unit modal amplitude) with the rule of the load case.</summary>
        public static double Combine(CaseInfo c, List<Mode> modes, double[] shape)
        {
            double a = Modal(c.ModalCombo, modes, modes.Select((q, i) => q.A1 * shape[i]).ToArray());
            double b = Modal(c.ModalCombo, modes, modes.Select((q, i) => q.A2 * shape[i]).ToArray());
            if (c.DirCombo.StartsWith("Abs", StringComparison.OrdinalIgnoreCase))
            {
                double f = double.IsNaN(c.AbsFactor) ? 1 : c.AbsFactor;
                return Math.Max(a + f * b, b + f * a);
            }
            return Math.Sqrt(a * a + b * b);
        }

        static double Modal(string rule, List<Mode> modes, double[] v)
        {
            if (rule.StartsWith("Abs", StringComparison.OrdinalIgnoreCase)) return v.Sum(q => Math.Abs(q));
            double sum = 0;
            for (int i = 0; i < v.Length; i++)
            {
                sum += v[i] * v[i];
                if (rule != "CQC") continue;
                for (int j = 0; j < i; j++) sum += 2 * Correlation(modes[i], modes[j]) * v[i] * v[j];
            }
            return Math.Sqrt(Math.Max(0, sum));
        }

        /// <summary>CQC cross-correlation of two modes (Wilson, Der Kiureghian and Bayo).</summary>
        static double Correlation(Mode a, Mode b)
        {
            double r = b.W / a.W, za = a.Z, zb = b.Z;
            if (za <= 0 || zb <= 0) return Math.Abs(r - 1) < 1e-9 ? 1 : 0;
            double q = 1 - r * r;
            return 8 * Math.Sqrt(za * zb) * (za + r * zb) * Math.Pow(r, 1.5) / (q * q + 4 * za * zb * r * (1 + r * r)
                + 4 * (za * za + zb * zb) * r * r);
        }

        /// <summary>
        /// ETABS adds the accidental eccentricity of a spectrum case as a static torque. Its share is not
        /// reported, but it is the difference between the drift ETABS gives at a joint and the drift from
        /// the modes alone. The floor turns as a rigid body, so the share is a straight line over the plan,
        /// known at the joints without its sign: dx = A - T y, dy = B + T x. The line may change its sign
        /// inside the floor or not. The right choice is the one with the same turn T in both directions;
        /// if that does not decide it, the larger share is taken.
        /// </summary>
        void Accidental(CaseInfo c, List<Mode> modes, CaseInfo modal, List<JointDrift> l, int s, double h, double[] at, out double tx, out double ty)
        {
            List<double[]> x = Shares(c, modes, modal, l, s, h, true, at[1]), y = Shares(c, modes, modal, l, s, h, false, at[0]);
            // all column lines in one row: no line can be drawn, the largest share at a joint is taken
            Func<bool, double> most = v => l.Select(j => Torque(c, modes, modal, j, s, h, v)).Where(q => !double.IsNaN(q)).DefaultIfEmpty(0).Max();
            tx = x.Count > 0 ? x.Max(q => q[1]) : most(true);
            ty = y.Count > 0 ? y.Max(q => q[1]) : most(false);
            if (x.Count == 0 || y.Count == 0) return;
            // misfit in parts of the largest share: difference of the turns over the size of the floor, and at the joints in the middle
            double size = Math.Max(Math.Max(x[0][3], y[0][3]), 1e-12), width = Math.Max(x[0][4], y[0][4]);
            List<double[]> all = new List<double[]>();
            foreach (double[] a in x) foreach (double[] b in y) all.Add(new double[] { Math.Abs(a[0] - b[0]) * width / size + a[2] + b[2], a[1],
                b[1] });
            double best = all.Min(q => q[0]);
            double[] pick = all.Where(q => q[0] <= 1.5 * best + 0.01).OrderByDescending(q => q[1] + q[2]).First();
            tx = pick[1]; ty = pick[2];
        }

        /// <summary>
        /// The two possible lines through the shares at the outermost joints: { turn, share at the coordinate "at",
        /// misfit at a joint in the middle, largest share, distance of the outermost joints }. The line that changes its sign inside the floor comes
        /// first.
        /// </summary>
        List<double[]> Shares(CaseInfo c, List<Mode> modes, CaseInfo modal, List<JointDrift> all, int s, double h, bool x, double at)
        {
            List<double[]> o = new List<double[]>();
            Func<JointDrift, double> pos = j => x ? j.J.Y : j.J.X;
            List<JointDrift> l = all.OrderBy(pos).ToList();
            JointDrift a = l[0], b = l[l.Count - 1];
            double pa = pos(a), pb = pos(b);
            if (pb - pa < 0.01) return o;
            JointDrift mid = l.OrderBy(j => Math.Abs(pos(j) - (pa + pb) / 2)).First();
            double ta = Torque(c, modes, modal, a, s, h, x), tb = Torque(c, modes, modal, b, s, h, x);
            double tm = pos(mid) - pa > 0.01 && pb - pos(mid) > 0.01 ? Torque(c, modes, modal, mid, s, h, x) : double.NaN;
            if (double.IsNaN(ta) || double.IsNaN(tb)) return o;
            foreach (double end in new double[] { -tb, tb })
            {
                Func<double, double> line = p => Math.Abs(ta + (end - ta) * (p - pa) / (pb - pa));
                o.Add(new double[] { Math.Abs(end - ta) / (pb - pa), line(at), double.IsNaN(tm) ? 0
                    : Math.Abs(line(pos(mid)) - tm) / Math.Max(Math.Max(ta, tb), 1e-12), Math.Max(ta, tb), pb - pa });
            }
            return o;
        }

        /// <summary>Drift from the accidental torque at one joint: ETABS minus the modes.</summary>
        double Torque(CaseInfo c, List<Mode> modes, CaseInfo modal, JointDrift j, int s, double h, bool x)
        {
            double[] v = ModalDrift(modal, j.J, s, modes, x);
            if (v == null) return double.NaN;
            double own = Combine(c, modes, v) / h;
            return Math.Max(0, Math.Abs(x ? j.Dx : j.Dy) - own);
        }

        Dictionary<string, string> spots;

        string Under(Joint j, int s)
        {
            if (spots == null)
            {
                spots = new Dictionary<string, string>();
                foreach (Joint q in g.Joints.Values) spots[Spot(q.X, q.Y) + "@" + Math.Round(q.Z, 2).ToString("0.00")] = q.Name;
            }
            double z = s == 0 ? m.BaseElev : m.Stories[s - 1].Elev;
            string name;
            return spots.TryGetValue(Spot(j.X, j.Y) + "@" + Math.Round(z, 2).ToString("0.00"), out name) ? name : null;
        }

        readonly Dictionary<string, double[][]> modalAt = new Dictionary<string, double[][]>();

        /// <summary>Mode shape at a joint, in mm for the kN, mm mass scale of the amplitudes.</summary>
        double[] ModalAt(CaseInfo modal, string joint, List<Mode> modes, bool x)
        {
            string k = modal.Name + "|" + joint;
            double[][] v;
            if (!modalAt.TryGetValue(k, out v))
            {
                eUnits before = e.M.GetPresentUnits();
                try
                {
                    e.M.SetPresentUnits(eUnits.kN_mm_C);
                    cAnalysisResultsSetup su = e.M.Results.Setup;
                    su.DeselectAllCasesAndCombosForOutput();
                    su.SetCaseSelectedForOutput(modal.Name, true);
                    su.SetOptionModeShape(1, 1, true);
                    int n = 0;
                    string[] ob = null, el = null, lc = null, ty = null;
                    double[] sn = null, u1 = null, u2 = null, u3 = null, r1 = null, r2 = null, r3 = null;
                    if (e.M.Results.JointDispl(joint, eItemTypeElm.ObjectElm, ref n, ref ob, ref el, ref lc, ref ty, ref sn, ref u1, ref u2, ref u3,
                        ref r1, ref r2, ref r3) == 0 && n > 0)
                    {
                        v = new double[][] { new double[modes.Count], new double[modes.Count] };
                        for (int i = 0; i < n; i++)
                        {
                            int q = modes.FindIndex(o => o.Number == (int)Math.Round(sn[i]));
                            if (q >= 0) { v[0][q] = u1[i]; v[1][q] = u2[i]; }
                        }
                    }
                }
                finally { e.M.SetPresentUnits(before); }
                modalAt[k] = v;
            }
            return v == null ? null : x ? v[0] : v[1];
        }
    }
}
