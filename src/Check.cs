// Drift Box - the check itself: base shears, torsional irregularity, stability coefficient,
// design story drift against the allowable drift, gaps, and the notes that go with them.
//
// This file only calculates. It never changes the model.

using System;
using System.Collections.Generic;
using System.Linq;

namespace DriftBox
{
    public enum Place { ByCode, Edge, Center }

    public class Options
    {
        public SeismicCode Code = SeismicCode.All[0];
        public int LimitRow, LimitCol;
        public DirInput X = new DirInput(), Y = new DirInput();
        public string Category = "D";               // seismic design category (ASCE 7)
        public Place Place = Place.ByCode;
        public string BaseStory = "";              // the check starts above this level; "" = base of the model
        public HashSet<string> Skip = new HashSet<string>();
        public HashSet<string> Use = new HashSet<string>();        // ticked load cases and combinations
        public Dictionary<string, double> Gravity = new Dictionary<string, double>();   // factor of each gravity pattern for theta
        public bool AmplifyPDelta = true;           // 1/(1 - theta) when the analysis has no P-Delta
        public double S1 = double.NaN;              // g, for the minimum base shear of ASCE 7
        public double ForceShare = 1.0;             // share of the static base shear a spectrum case must reach
        public Dictionary<string, double> BaseFactor = new Dictionary<string, double>();   // scale factor of a spectrum case before any matching
        public string StaticForceX = "", StaticForceY = "", StaticDriftX = "", StaticDriftY = "";   // "" = automatic
        public double WindLimit = 400, WindFactor = 1.0;
        public bool NonParallel;                    // lateral system not parallel to X and Y
        public bool DefaultFactors;                 // R, Cd and Ie were neither read from the model nor typed
        public string Force = "";                   // unit of force shown, "" = that of the model
        public string Source = "";                  // the factors the model had when these were taken from it
        public DirInput Dir(bool x) { return x ? X : Y; }
    }

    public class Finding
    {
        public int Level;                           // 0 note, 1 warning, 2 must be looked at
        public string Id, Title, Text, Clause = "", Line = "";      // Line: the short form above the result
    }

    /// <summary>One story in one direction.</summary>
    public class StoryLine
    {
        public Story S;
        public double Elastic = double.NaN, Edge = double.NaN, Center = double.NaN;     // ratios, after matching of spectrum cases
        public double Amp = 1, PDelta = 1, Other;   // Other: share of the orthogonal earthquake (2800, 5th ed.), already amplified
        public double Design = double.NaN, Limit;
        public double Ratio { get { return Design / Limit; } }
        public StepResult From;
        public JointDrift At;
        public bool AtCenter;
        public double Theta = double.NaN, ThetaMax = double.NaN, Tir = double.NaN, Ax = double.NaN;
        public string TirFrom = "";
        public double Above = double.NaN;           // drift ratio over that of the story above
        public double Stiffness = double.NaN;       // kN/m
        public double Gap = double.NaN;             // m
    }

    public class DirectionCheck
    {
        public bool X, Wind;
        public string WhyNot = "";
        public StoryLine[] Lines = new StoryLine[0];      // from the bottom up, only the stories in the check
        public bool Torsional, Extreme, UseEdge, PDeltaInAnalysis = true;
        public double TirMax = double.NaN;
        public string TirStory = "";
        public StepResult Plain;                    // static case used for theta and stiffness
        public List<StepResult> Used = new List<StepResult>();
        public string Open = "";                    // why the drifts are not final yet
        public bool OpenBoth;                       // the final drift can also be smaller, not only larger
        /// <summary>0 not checked, 1 within the limit, 2 over the limit, 3 not final yet.</summary>
        public int State { get
        {
            bool over = Worst != null && Worst.Ratio > 1 + 1e-9;
            return Worst == null ? 0 : Open.Length > 0 && (OpenBoth || !over) ? 3 : over ? 2 : 1;
        } }
        public void NotFinal(string why, bool both) { if (Open.Length == 0) Open = why; OpenBoth |= both; }
        public bool Checked { get { return Lines.Length > 0; } }
        public StoryLine Worst { get { return Lines.Where(l => !double.IsNaN(l.Design)).OrderByDescending(l => l.Ratio).FirstOrDefault(); } }
        public string Name { get { return X ? "X" : "Y"; } }
    }

    /// <summary>Base shear of one spectrum case in one direction against the static base shear.</summary>
    public class SpectrumScale
    {
        public CaseInfo Case;
        public bool X;
        public double V;                            // base shear of the case as it is now, kN
        public double FactorNow, FactorBase;        // scale factor in the model, and before any matching
        public double VBase { get { return V * FactorBase / FactorNow; } }
        public double StaticForce = double.NaN, StaticDrift = double.NaN;
        public string StaticForceFrom = "", StaticDriftFrom = "";
        public double Share = 1;
        public double ForceMultiplier = 1;          // to be applied to FactorBase
        public double FactorNew { get { return FactorBase * ForceMultiplier; } }
        public double DriftMultiplier = 1;          // what the code asks for drifts, relative to FactorBase
        public double DriftOnResults { get { return DriftMultiplier * FactorBase / FactorNow; } }
        public string DriftWhy = "";
        public bool DriftOnly;                      // in no load combination: not used for strength
        public string PartOf = "";                  // a fraction of another case, for 100 % + 30 % combinations
        public bool ForceOk { get { if (DriftOnly) return true; return double.IsNaN(StaticForce) || Math.Abs(FactorNew / FactorNow - 1) < 0.005; } }
    }

    public class ModalShare
    {
        public string Case;
        public int Modes;
        public double X, Y, T1, T1x, T1y;
    }

    public class CheckResult
    {
        public ModelInfo Model;
        public Options Options;
        public DirectionCheck X, Y, WindX, WindY;
        public List<SpectrumScale> Scales = new List<SpectrumScale>();
        public List<ModalShare> Modal = new List<ModalShare>();
        public List<PeriodEffect> Periods = new List<PeriodEffect>();
        public bool PeriodsRead;                    // both periods are known, with and without the reduction
        public List<Finding> Findings = new List<Finding>();
        public List<StepResult> Steps = new List<StepResult>();
        public double Weight;                       // kN, above the level the check starts from
        public ReductionState Reduction = new ReductionState();
        public DirectionCheck Dir(bool x) { return x ? X : Y; }
        public Finding Note(int level, string id, string title, string text, string clause)
        {
            Finding f = new Finding { Level = level, Id = id, Title = title, Text = text, Clause = clause ?? "", Line = title + "." };
            Findings.Add(f);
            return f;
        }
    }

    public class Checker
    {
        readonly Etabs e;
        readonly ModelInfo m;
        readonly Geometry g;
        readonly Options o;
        readonly CheckResult c;
        int first;                                  // index of the lowest story in the check
        List<StepResult> shears = new List<StepResult>();
        ResultReader reader;

        Checker(Etabs etabs, ModelInfo model, Geometry geometry, Options options)
        {
            e = etabs; m = model; g = geometry; o = options;
            c = new CheckResult { Model = model, Options = options };
        }

        public static CheckResult Run(Etabs e, ModelInfo m, Geometry g, Options o)
        {
            Checker k = new Checker(e, m, g, o);
            k.Go();
            return k.c;
        }

        IEnumerable<Story> InCheck { get { return m.Stories.Where(s => s.Index >= first && !o.Skip.Contains(s.Name)); } }

        void Go()
        {
            Story b = m.Stories.FirstOrDefault(s => s.Name == o.BaseStory);
            first = b == null ? 0 : b.Index + 1;
            c.Weight = m.Stories.Where(s => s.Index >= first).Sum(s => s.Mass) * Etabs.G;

            List<CaseInfo> ticked = m.Cases.Where(q => q.IsLateral && q.Done && o.Use.Contains(q.Name)).ToList();
            List<string> notRun = m.Cases.Where(q => q.IsLateral && !q.Done && o.Use.Contains(q.Name)).Select(q => q.Name).ToList();
            if (notRun.Count > 0)
                c.Note(2, "notrun", notRun.Count == 1 ? "A selected load case has no results" : "Some selected load cases have no results",
                       "Run the analysis first: " + string.Join(", ", notRun.Take(12)) + (notRun.Count > 12 ? ", ..." : ""), "").Line =
                       (notRun.Count > 3 ? notRun.Count + " selected load cases have" : string.Join(", ", notRun.Select(Bidi.Name))
                           + (notRun.Count == 1 ? " has" : " have")) + " no results yet.";
            // static seismic cases are also read when they are not ticked: torsion, theta and base shears need them
            List<CaseInfo> help = m.Cases.Where(q => q.Done && !q.IsCombo && !ticked.Contains(q)
                && (q.Kind == Kind.Seismic || q.Kind == Kind.SeismicDrift)).ToList();
            reader = new ResultReader(e, m, g);
            c.Steps = reader.Read(ticked.Concat(help).ToList());
            // of the other spectrum cases only the base shear is needed, for the member forces
            List<CaseInfo> strength = m.Cases.Where(q => q.Done && !q.Own && q.Kind == Kind.Spectrum && !ticked.Contains(q)
                && (q.InCombination || !m.Cases.Any(z => z.IsCombo))).ToList();
            shears = reader.Shears(strength);
            foreach (string s in reader.Notes) c.Note(0, "center", "Center of mass", s, "");
            c.Reduction = ReductionState.Read(e, m);

            HashSet<string> use = new HashSet<string>(ticked.Select(q => q.Name));
            Periods();
            c.X = Direction(true, false, use); c.Y = Direction(false, false, use);
            Scale(true); Scale(false);
            Torsion(c.X); Torsion(c.Y);
            bool irregular = c.X.Torsional || c.Y.Torsional;
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y }) { ChoosePlace(d, irregular); Theta(d); }
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y }) { Drift(d, irregular); Shape(d); Gap(d); }
            c.WindX = Direction(true, true, use); c.WindY = Direction(false, true, use);
            foreach (DirectionCheck d in new DirectionCheck[] { c.WindX, c.WindY }) Wind(d);
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y, c.WindX, c.WindY })
                if (m.Cases.Any(q => notRun.Contains(q.Name) && (q.Kind == Kind.Wind) == d.Wind
                    && ((d.X ? q.ActsX : q.ActsY) || !q.ActsX && !q.ActsY)))
                    d.NotFinal(c.Findings.First(q => q.Id == "notrun").Line, false);
            ModalMass(ticked);
            Advice.Write(e, m, g, o, c);
        }

        // ---- which results belong to a direction -------------------------------------------

        DirectionCheck Direction(bool x, bool wind, HashSet<string> use)
        {
            DirectionCheck d = new DirectionCheck { X = x, Wind = wind };
            d.Used = c.Steps.Where(r => use.Contains(r.Case.Name) && r.Acts(x) && (r.Case.Kind == Kind.Wind) == wind).ToList();
            if (d.Used.Count == 0)
            {
                d.WhyNot = m.AnyResults ? "No selected load case pushes the building in " + d.Name + "." : "The model has no analysis results yet.";
                return d;
            }
            d.Lines = InCheck.Where(s => d.Used.Any(r => r.Ext(x)[s.Index] != null)).Select(s => new StoryLine { S = s }).ToArray();
            if (d.Lines.Length == 0) d.WhyNot = "No column line was found that passes through a story in " + d.Name + ".";
            return d;
        }

        /// <summary>
        /// Base shear of a result at the level the check starts from. At the base of the model it is the reaction:
        /// the story shear also holds the P-Delta part when ETABS takes P-Delta from the mass, and it misses the
        /// columns that start higher up on a slope.
        /// </summary>
        double BaseShear(StepResult r, bool x)
        {
            if (first == 0 && m.Towers.Count < 2 && !double.IsNaN(r.Reaction(x))) return r.Reaction(x);
            for (int s = first; s < m.Stories.Count; s++)
                if (!double.IsNaN(r.V(x)[s])) return Math.Abs(r.V(x)[s]);
            return double.NaN;
        }

        /// <summary>
        /// The static seismic case of a direction. The largest base shear wins, so parts of a load
        /// such as 0.3 EX are not taken by mistake; among its steps the one without eccentricity is used.
        /// </summary>
        StepResult Static(bool x, bool drift, string wanted)
        {
            List<StepResult> l = c.Steps.Where(r => r.Acts(x) && r.Signed && (r.Case.Kind == Kind.Seismic || r.Case.Kind == Kind.SeismicDrift)
                && !double.IsNaN(BaseShear(r, x))).ToList();
            if (wanted.Length > 0) l = l.Where(r => r.Case.Name == wanted).ToList();
            else
            {
                List<StepResult> kind = l.Where(r => r.Case.Kind == (drift ? Kind.SeismicDrift : Kind.Seismic)).ToList();
                if (kind.Count > 0) l = kind;
                else if (!drift) return null;                    // a drift load is no base for member forces
            }
            if (l.Count == 0) return null;
            double top = l.Max(r => BaseShear(r, x));
            l = l.Where(r => BaseShear(r, x) > 0.995 * top).ToList();
            return l.OrderByDescending(r => IsPlain(r, x)).ThenBy(r => r.Case.Name.Length).ThenBy(r => r.Step).First();
        }

        bool IsPlain(StepResult r, bool x)
        {
            foreach (KeyValuePair<string, double> p in r.Case.Patterns)
            {
                SeismicPattern s;
                if (!m.Seismic.TryGetValue(p.Key, out s)) continue;
                int plain = s.PlainStep(x);
                if (s.Steps > 1) return r.Step == plain;
                return plain > 0;
            }
            return true;
        }

        // ---- base shear of the spectrum cases ------------------------------------------------

        void Scale(bool x)
        {
            DirInput d = o.Dir(x);
            StepResult f = Static(x, false, x ? o.StaticForceX : o.StaticForceY), q = Static(x, true, x ? o.StaticDriftX : o.StaticDriftY);
            foreach (StepResult r in c.Steps.Concat(shears).Where(k => k.Case.Kind == Kind.Spectrum && k.Acts(x)))
            {
                // a skewed spectrum acts in both directions; its base shear is compared in its main one
                double here = BaseShear(r, x), there = BaseShear(r, !x);
                if (double.IsNaN(here) || (r.Acts(!x) && there > 1.0001 * here)) continue;
                SpectrumScale s = new SpectrumScale { Case = r.Case, X = x, V = here, Share = o.ForceShare };
                s.FactorNow = r.Case.Spectra.Where(l => l.Dir != "U3").Select(l => Math.Abs(l.Factor)).DefaultIfEmpty(1).Max();
                double baseFactor;
                s.FactorBase = o.BaseFactor.TryGetValue(r.Case.Name, out baseFactor) && baseFactor > 0 ? baseFactor : s.FactorNow;
                if (s.FactorNow <= 0 || here <= 0) continue;
                s.DriftOnly = !r.Case.InCombination && m.Cases.Any(z => z.IsCombo);

                if (f != null && o.Code.ForceShare.Length > 0 && !s.DriftOnly)
                {
                    s.StaticForce = BaseShear(f, x);
                    s.StaticForceFrom = f.Title;
                    s.ForceMultiplier = Math.Max(1, o.ForceShare * s.StaticForce / s.VBase);
                }
                if (o.Code.Drift == DriftScaling.ToStatic)
                {
                    if (q != null)
                    {
                        s.StaticDrift = BaseShear(q, x);
                        s.StaticDriftFrom = q.Title;
                        s.DriftMultiplier = Math.Max(1, o.ForceShare * s.StaticDrift / s.VBase);
                        s.DriftWhy = s.DriftMultiplier > 1 ? "raised to " + q.Title : "V is above " + q.Title;
                    }
                    else s.DriftWhy = "no static seismic case to match";
                }
                else if (o.Code.Drift == DriftScaling.MinimumOnly)
                {
                    if (o.S1 >= 0.6)
                    {
                        s.StaticDrift = 0.5 * o.S1 / (d.R / d.Ie) * c.Weight;
                        s.StaticDriftFrom = "0.5 S1 W / (R/Ie)";
                        s.DriftMultiplier = Math.Max(1, s.StaticDrift / s.VBase);
                        s.DriftWhy = s.DriftMultiplier > 1 ? "raised to the minimum base shear" : "V is above the minimum";
                    }
                    else s.DriftWhy = double.IsNaN(o.S1) ? "none if S1 is below 0.6 g" : "S1 is below 0.6 g";
                }
                else s.DriftWhy = o.Code.Custom ? "" : "this code does not scale drifts";
                c.Scales.Add(s);
            }
            // a case with a small part of the factor of another one, 0.3 SX beside SX, keeps that proportion
            List<SpectrumScale> strength = c.Scales.Where(s => s.X == x && !s.Case.Own && !double.IsNaN(s.StaticForce)).ToList();
            foreach (SpectrumScale s in strength)
            {
                string function = Function(s.Case);
                SpectrumScale main = strength.Where(z => Function(z.Case) == function
                    && s.FactorNow <= 0.5 * z.FactorNow).OrderByDescending(z => z.FactorNow).FirstOrDefault();
                if (main == null) continue;
                s.PartOf = main.Case.Name;
                s.ForceMultiplier = main.FactorNew / main.FactorNow * s.FactorNow / s.FactorBase;
            }
        }

        static string Function(CaseInfo k) { SpectrumLoad l = k.Spectra.FirstOrDefault(q => q.Dir != "U3"); return l == null ? "" : l.Function; }

        /// <summary>
        /// Factor on the drift of one story, so that it corresponds to the load the code wants for drift:
        /// the base shear of a spectrum case, the period of an automatic static load.
        /// </summary>
        double Eta(StepResult r, int s)
        {
            SpectrumScale q = c.Scales.FirstOrDefault(z => z.Case == r.Case);
            if (q != null) return q.DriftOnResults;
            PeriodEffect p;
            return period.TryGetValue(r, out p) && p != null && p.Known ? p.Story[s] : 1;
        }

        /// <summary>The same for the displacement of a floor: the stories below it count by their share.</summary>
        double EtaTop(StepResult r, int s, bool x)
        {
            PeriodEffect p;
            if (!period.TryGetValue(r, out p) || p == null || !p.Known) return Eta(r, s);
            double a = 0, b = 0;
            for (int i = 0; i <= s; i++)
            {
                double d = Center(r, i, x) * m.Stories[i].H;
                if (!(d > 0)) continue;
                a += p.Story[i] * d; b += d;
            }
            return b > 0 ? a / b : 1;
        }

        readonly Dictionary<StepResult, PeriodEffect> period = new Dictionary<StepResult, PeriodEffect>();

        /// <summary>Automatic seismic loads that were calculated with the period of the softened model.</summary>
        void Periods()
        {
            CaseInfo real = m.Cases.FirstOrDefault(q => q.Own && q.Kind == Kind.Modal && q.Done);
            if (real == null || !c.Reduction.Active) return;
            CaseInfo soft = m.Case(real.Name.Substring(ModelReader.OwnPrefix.Length));
            ModalShare a = soft != null && soft.Done ? Modes(soft.Name) : null, b = Modes(real.Name);
            if (a == null || b == null) return;
            c.PeriodsRead = true;
            foreach (StepResult r in c.Steps.Where(q => q.Signed && q.Case.Patterns.Count == 1
                && (q.Case.Kind == Kind.Seismic || q.Case.Kind == Kind.SeismicDrift)))
            {
                bool x = r.ActsX && !(r.ActsY && BaseShear(r, false) > BaseShear(r, true));
                PeriodEffect p = PeriodEffect.Of(m, r.Case.Patterns[0].Key, r.Step, x, x ? a.T1x : a.T1y, x ? b.T1x : b.T1y, r.V(x));
                if (p == null) continue;
                // the drift of the softened model itself is shown as it is; without usable modes the shear of the stories decides
                if (r.Case.Own && p.Known) { p.ByModes = reader.Reload(r, real, p.Force); if (!p.ByModes) period[r] = p; }
                // one line for a load in a direction; that of the full-stiffness case tells how it was corrected
                PeriodEffect listed = c.Periods.FirstOrDefault(q => q.Pattern == p.Pattern && q.X == p.X);
                if (listed == null) c.Periods.Add(p); else if (r.Case.Own && !listed.ByModes) c.Periods[c.Periods.IndexOf(listed)] = p;
            }
        }

        // ---- torsion ---------------------------------------------------------------------------

        void Torsion(DirectionCheck d)
        {
            if (!d.Checked || !g.AnyDiaphragm) return;
            bool x = d.X;
            // the static cases with accidental torsion; spectrum cases only when there is no static one
            List<StepResult> l = c.Steps.Where(r => r.Acts(x) && r.Signed && (r.Case.Kind == Kind.Seismic || r.Case.Kind == Kind.SeismicDrift)
                && BaseShear(r, x) > 0.5 * BaseShear(r, !x)).ToList();
            bool exact = l.Count > 0;
            if (!exact) l = d.Used.Where(r => r.Case.Kind == Kind.Spectrum).ToList();
            foreach (StoryLine n in d.Lines)
            {
                int s = n.S.Index;
                foreach (StepResult r in l)
                {
                    Extreme q = r.Ext(x)[s];
                    if (q == null || q.At == null || q.At.J.Diaphragm.Length == 0 || r.Joints[s].Count(j => j.J.Diaphragm.Length > 0) < 2) continue;
                    // a story that hardly moves gives a ratio without meaning (a basement, for example)
                    double most = r.Ext(x).Where((v, i) => v != null && i >= first).Max(v => v.Max);
                    if (q.Max < 0.02 * most) continue;
                    double t = q.Tir;
                    if (double.IsNaN(t) || double.IsInfinity(t)) continue;
                    if (double.IsNaN(n.Tir) || t > n.Tir) { n.Tir = t; n.TirFrom = r.Title; }
                    double ax = Displacement(r, s, x);
                    if (!double.IsNaN(ax) && (double.IsNaN(n.Ax) || ax > n.Ax)) n.Ax = ax;
                }
                if (!double.IsNaN(n.Tir) && (double.IsNaN(d.TirMax) || n.Tir > d.TirMax)) { d.TirMax = n.Tir; d.TirStory = n.S.Name; }
            }
            d.Torsional = d.TirMax > o.Code.TirLimit;
            d.Extreme = d.TirMax > o.Code.TirExtreme;
        }

        /// <summary>Amplification of the accidental torsion, (dmax / 1.2 davg)^2 between 1 and 3; the largest one of several diaphragms.</summary>
        static double Displacement(StepResult r, int s, bool x)
        {
            double worst = double.NaN;
            if (!r.Signed) return worst;
            foreach (IGrouping<string, JointDrift> l in r.Joints[s].Where(j => j.J.Diaphragm.Length > 0).GroupBy(j => j.J.Diaphragm))
            {
                double hi = l.Max(j => x ? j.Ux : j.Uy), lo = l.Min(j => x ? j.Ux : j.Uy), avg = Math.Abs(hi + lo) / 2;
                if (l.Count() < 2 || avg <= 0) continue;
                double a = Math.Max(Math.Abs(hi), Math.Abs(lo)) / (1.2 * avg);
                a = Math.Max(1, Math.Min(3, a * a));
                if (double.IsNaN(worst) || a > worst) worst = a;
            }
            return worst;
        }

        void ChoosePlace(DirectionCheck d, bool irregular)
        {
            bool low = o.Code.Id.StartsWith("ASCE") && (o.Category == "A" || o.Category == "B");
            if (o.Place == Place.Edge) d.UseEdge = true;
            else if (o.Place == Place.Center) d.UseEdge = false;
            else d.UseEdge = o.Code.EdgeAlways || (o.Code.EdgeWhenTorsional && irregular && !low) || !g.AnyDiaphragm;
        }

        // ---- drift ------------------------------------------------------------------------------

        double Center(StepResult r, int s, bool x)
        {
            double v = r.Cm(x)[s];
            if (!double.IsNaN(v)) return v;
            Extreme q = r.Ext(x)[s];
            return q == null ? double.NaN : Math.Abs(q.Avg);
        }

        double At(StepResult r, int s, bool x, bool edge)
        {
            Extreme q = r.Ext(x)[s];
            return edge ? (q == null ? double.NaN : q.Max) : Center(r, s, x);
        }

        void Theta(DirectionCheck d)
        {
            if (!d.Checked) return;
            bool x = d.X;
            d.PDeltaInAnalysis = d.Used.All(r => r.Case.IsCombo || m.SeesPDelta(r.Case));
            StepResult r0 = Static(x, true, "") ?? Static(x, false, "") ?? d.Used.Where(r => r.Case.Kind == Kind.Spectrum).OrderByDescending(r =>
                BaseShear(r, x)).FirstOrDefault();
            // the stiffness has to be that of the checked cases: a set-up case of its own goes first
            StepResult own = d.Used.Where(r => r.Case.Own && r.Signed && IsPlain(r, x)
                && (r.Case.Kind == Kind.Seismic || r.Case.Kind == Kind.SeismicDrift)).OrderByDescending(r => BaseShear(r, x)).FirstOrDefault();
            d.Plain = own ?? r0;
            if (d.Plain == null) return;
            double[] p = Weights();
            foreach (StoryLine n in d.Lines)
            {
                int s = n.S.Index;
                double v = Math.Abs(d.Plain.V(x)[s]), dr = At(d.Plain, s, x, d.UseEdge), center = Center(d.Plain, s, x);
                if (v > 0 && center > 0) n.Stiffness = v / (center * n.S.H);
                if (o.Code.HasTheta && v > 0 && !double.IsNaN(dr) && !double.IsNaN(p[s])) n.Theta = p[s] * dr / v * o.Code.ThetaDrift(o.Dir(x));
                if (o.Code.ThetaMax != null) n.ThetaMax = o.Code.ThetaMax(o.Dir(x));
            }
        }

        /// <summary>Vertical load on each story, kN, with the factors chosen for the gravity patterns.</summary>
        double[] Weights()
        {
            double[] p = new double[m.Stories.Count];
            Dictionary<string, KeyValuePair<CaseInfo, double>> by = new Dictionary<string, KeyValuePair<CaseInfo, double>>();
            foreach (KeyValuePair<string, double> q in o.Gravity.Where(q => q.Value != 0))
            {
                CaseInfo k = m.Cases.Where(z => z.Done && !z.IsCombo && z.Patterns.Count == 1 && z.Patterns[0].Key == q.Key
                    && z.Patterns[0].Value != 0 && z.Kind == Kind.Gravity).OrderBy(z => z.Name == q.Key ? 0 : 1).FirstOrDefault();
                if (k == null)
                {
                    c.Note(1, "gravity", "Load pattern " + q.Key + " is left out of \u03B8",
                        "No linear static load case with only this pattern has results.", "");
                    continue;
                }
                by[q.Key] = new KeyValuePair<CaseInfo, double>(k, q.Value / k.Patterns[0].Value);
            }
            if (by.Count == 0) return p.Select(z => double.NaN).ToArray();
            Table t = null;
            e.InMeters(delegate { t = e.Show("Story Forces", by.Values.Select(z => z.Key.Name).Distinct(), null); });
            foreach (string[] r in t.Rows)
            {
                Story s = m.Stories.FirstOrDefault(z => z.Key == t.Str(r, "Story"));
                if (s == null || !t.Str(r, "Location").StartsWith("Bottom")) continue;
                foreach (KeyValuePair<CaseInfo, double> z in by.Values)
                    if (z.Key.Name == t.Str(r, "OutputCase")) p[s.Index] += Math.Abs(t.Num(r, "P")) * z.Value;
            }
            return p;
        }

        void Drift(DirectionCheck d, bool irregular)
        {
            bool x = d.X;
            DirInput inp = o.Dir(x), other = o.Dir(!x);
            bool cross = o.Code.Orthogonal30 && (irregular || o.NonParallel);
            List<StepResult> across = cross ? c.Dir(!x).Used.Where(r => r.Case.Kind == Kind.Spectrum || IsPlain(r, !x)).ToList()
                : new List<StepResult>();
            foreach (StoryLine n in d.Lines)
            {
                int s = n.S.Index;
                double code = o.Code.Amplify(inp);
                n.Amp = code;
                n.Limit = o.Code.Limit(o.LimitRow, o.LimitCol, inp);
                foreach (StepResult r in d.Used)
                {
                    Extreme q = r.Ext(x)[s];
                    if (q == null) continue;
                    double amp = r.Case.Nonlinear ? 1 : code;       // a nonlinear history gives the inelastic drift itself
                    double eta = Eta(r, s), edge = eta * q.Max, center = eta * Center(r, s, x);
                    if (double.IsNaN(n.Edge) || edge > n.Edge) n.Edge = edge;
                    if (double.IsNaN(n.Center) || center > n.Center) n.Center = center;
                    double pd = 1;
                    if (o.AmplifyPDelta && o.Code.HasTheta && !r.Case.IsCombo && !m.SeesPDelta(r.Case)
                        && n.Theta > (o.Code.PDeltaAlways ? 0 : o.Code.ThetaFree) && n.Theta < 0.9)
                        pd = 1 / (1 - n.Theta);
                    double el = d.UseEdge ? edge : center, add = 0;
                    JointDrift at = q.At;
                    if (across.Count > 0) add = Across(r, across, s, x, d.UseEdge, eta, amp, 0.3 * o.Code.Amplify(other), ref el, ref at);
                    double design = (amp * el + add) * pd;
                    if (!double.IsNaN(n.Design) && design <= n.Design) continue;
                    n.Design = design; n.Elastic = el; n.Amp = amp; n.PDelta = pd; n.Other = add; n.From = r; n.At = at; n.AtCenter = !d.UseEdge;
                }
            }
        }

        /// <summary>
        /// Standard 2800 (5th ed.), note to 3-12-2: 100 % of one earthquake with 30 % of the other.
        /// The two are added at the same column line, and the worst line counts.
        /// </summary>
        double Across(StepResult r, List<StepResult> across, int s, bool x, bool edge, double eta, double amp, double amp30, ref double el,
            ref JointDrift at)
        {
            double best = 0;
            if (!edge)
            {
                foreach (StepResult q in across) { double v = amp30 * Eta(q, s) * Center(q, s, x); if (v > best) best = v; }
                return best;
            }
            List<Dictionary<string, JointDrift>> maps = across.Select(q =>
                q.Joints[s].GroupBy(j => j.J.Name).ToDictionary(k => k.Key, k => k.First())).ToList();
            bool any = r.Joints[s].Any(j => j.J.Diaphragm.Length > 0);
            double total = -1;
            foreach (JointDrift j in r.Joints[s].Where(q => !any || q.J.Diaphragm.Length > 0))
                for (int i = 0; i < maps.Count; i++)
                {
                    JointDrift k;
                    double own = eta * Math.Abs(x ? j.Dx : j.Dy), add = maps[i].TryGetValue(j.J.Name, out k)
                        ? amp30 * Eta(across[i], s) * Math.Abs(x ? k.Dx : k.Dy) : 0;
                    if (amp * own + add <= total) continue;
                    total = amp * own + add; el = own; best = add; at = j;
                }
            return best;
        }

        /// <summary>Drift ratio against the story above, without torsion (soft-story exemption).</summary>
        void Shape(DirectionCheck d)
        {
            if (d.Plain == null) return;
            for (int i = 0; i + 1 < d.Lines.Length; i++)
            {
                double a = Center(d.Plain, d.Lines[i].S.Index, d.X), b = Center(d.Plain, d.Lines[i + 1].S.Index, d.X);
                if (a > 0 && b > 0) d.Lines[i].Above = a / b;
            }
        }

        void Gap(DirectionCheck d)
        {
            if (o.Code.GapAmplify == null) return;
            double z0 = first == 0 ? m.BaseElev : m.Stories[first - 1].Elev;
            foreach (StoryLine n in d.Lines)
            {
                double u = d.Used.Where(r => !r.Case.IsCombo).Select(r => EtaTop(r, n.S.Index, d.X) * r.Top(d.X)[n.S.Index]).DefaultIfEmpty(0).Max();
                if (u <= 0) continue;
                double v = u * o.Code.GapAmplify(o.Dir(d.X)) * (n.PDelta > 1 ? n.PDelta : 1);
                n.Gap = o.Code.GapShare * Math.Max(v, o.Code.GapMinimum * (n.S.Elev - z0));
            }
        }

        void Wind(DirectionCheck d)
        {
            foreach (StoryLine n in d.Lines)
            {
                n.Amp = o.WindFactor; n.Limit = 1 / o.WindLimit;
                foreach (StepResult r in d.Used)
                {
                    Extreme q = r.Ext(d.X)[n.S.Index];
                    if (q == null || (!double.IsNaN(n.Elastic) && q.Max <= n.Elastic)) continue;
                    n.Elastic = n.Edge = q.Max; n.Center = Center(r, n.S.Index, d.X); n.Design = n.Amp * q.Max; n.From = r; n.At = q.At;
                }
            }
            d.UseEdge = true;
        }

        // ---- modes ---------------------------------------------------------------------------------

        void ModalMass(List<CaseInfo> ticked)
        {
            foreach (string name in ticked.Where(q => q.Kind == Kind.Spectrum).Select(q => q.ModalCase).Distinct())
            {
                CaseInfo k = m.Case(name);
                ModalShare s = k == null || !k.Done ? null : Modes(name);
                if (s != null) c.Modal.Add(s);
            }
        }

        ModalShare Modes(string name)
        {
            e.M.Results.Setup.DeselectAllCasesAndCombosForOutput();
            e.M.Results.Setup.SetCaseSelectedForOutput(name, true);
            e.M.Results.Setup.SetOptionModeShape(1, 1, true);
            int n = 0;
            string[] lc = null, ty = null;
            double[] sn = null, t = null, ux = null, uy = null, uz = null, sx = null, sy = null, sz = null, rx = null, ry = null, rz = null,
                srx = null, sry = null, srz = null;
            if (e.M.Results.ModalParticipatingMassRatios(ref n, ref lc, ref ty, ref sn, ref t, ref ux, ref uy, ref uz, ref sx, ref sy, ref sz, ref rx,
                ref ry, ref rz, ref srx, ref sry, ref srz) != 0) return null;
            List<int> i = Enumerable.Range(0, n).Where(q => lc[q] == name).ToList();
            if (i.Count == 0) return null;
            return new ModalShare
            {
                Case = name, Modes = i.Count, X = i.Sum(q => ux[q]), Y = i.Sum(q => uy[q]), T1 = t[i[0]],
                T1x = t[i.OrderByDescending(q => ux[q]).First()], T1y = t[i.OrderByDescending(q => uy[q]).First()]
            };
        }
    }
}
