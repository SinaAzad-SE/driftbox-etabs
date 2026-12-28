// Drift Box - what the open model contains: stories, load patterns, load cases, stiffness settings.
//
// Nothing is guessed from names. A load case is a seismic case because its load pattern has the
// type Seismic or Seismic (Drift), or because it is a response spectrum case; its direction comes
// from the definition of the load and, once the model has been analyzed, from the base shear.

using System;
using System.Collections.Generic;
using System.Linq;
using ETABSv1;

namespace DriftBox
{
    /// <summary>
    /// Names given by the user can be written from right to left. A left-to-right mark on both sides keeps
    /// the numbers and signs around them in their place.
    /// </summary>
    public static class Bidi
    {
        public static string Name(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            foreach (char c in s) if (c >= '\u0590' && c <= '\u08FF' || c >= '\uFB1D' && c <= '\uFEFC') return "\u200E" + s + "\u200E";
            return s;
        }
    }

    public class Story
    {
        public string Name, Key;            // Key: the name in result tables, "T1-Story2" in a model with several towers
        public int Index;                   // 0 = lowest
        public double Elev, H, Mass;        // m, m, t
        public bool Use = true;             // part of the check
        public override string ToString() { return Name; }
    }

    public enum Kind { SeismicDrift, Seismic, Spectrum, Wind, History, Combination, Gravity, Modal, Staged, Other }

    public class SeismicPattern
    {
        public string Name, CodeTable, Bottom, Top, PeriodType;
        public bool X, Xp, Xm, Y, Yp, Ym;
        public double Ecc, R, Cd, I, Omega, S1, SDS, SD1, TL;
        public double Ag, S, TB, TC, TD, Beta;               // Eurocode 8, its q is R
        public double Z;                                     // IS 1893
        public string Site = "";
        public double TUsed, CUsed, W, V;   // only after an analysis
        public bool ActsX { get { return X || Xp || Xm; } }
        public bool ActsY { get { return Y || Yp || Ym; } }
        public int Steps { get { return new bool[] { X, Xp, Xm, Y, Yp, Ym }.Count(b => b); } }
        /// <summary>1-based step that has no accidental eccentricity, or 0.</summary>
        public int PlainStep(bool directionX)
        {
            bool[] all = new bool[] { X, Xp, Xm, Y, Yp, Ym };
            int want = directionX ? 0 : 3, step = 0;
            for (int i = 0; i < 6; i++)
            {
                if (all[i]) step++;
                if (i == want) return all[i] ? step : 0;
            }
            return 0;
        }
    }

    public class SpectrumLoad
    {
        public string Dir, Function;
        public double Factor, Angle;
    }

    public class CaseInfo
    {
        public string Name;
        public Kind Kind = Kind.Other;
        public eLoadCaseType Type;
        public int AutoFlag;
        public bool IsCombo;
        public List<KeyValuePair<string, double>> Patterns = new List<KeyValuePair<string, double>>();
        public string Stiffness = "";       // "", "P-Delta" or "Nonlinear Case"
        public string StartsFrom = "";      // the nonlinear case whose stiffness is used
        public List<SpectrumLoad> Spectra = new List<SpectrumLoad>();
        public string ModalCase = "", ModalCombo = "", DirCombo = "", Rigid = "";
        public double AbsFactor = 1, Ecc;
        public bool EccOverrides;
        public bool ActsX, ActsY;           // by definition, or by base shear when results exist
        public bool Done;                   // results are available
        public bool Own;                    // made by Drift Box
        public bool Nonlinear;              // a nonlinear time history
        public bool InCombination;          // part of at least one load combination
        public string CopyOf = "";
        public override string ToString() { return Name; }
        public bool IsLateral
        {
            get
            {
                return Kind == Kind.Seismic || Kind == Kind.SeismicDrift || Kind == Kind.Spectrum || Kind == Kind.Wind ||
                       Kind == Kind.History || Kind == Kind.Combination;
            }
        }
    }

    public class ModelInfo
    {
        public List<string> Outdated = new List<string>();      // what has changed since the full-stiffness cases were made
        public string Path = "";
        public bool Locked, AnyResults;
        public double BaseElev;
        public string BaseName = "Base";
        public List<Story> Stories = new List<Story>();
        public List<string> Towers = new List<string>();
        public string Tower = "";           // the tower that is read; "" in a model with one tower
        public Dictionary<string, eLoadPatternType> PatternType = new Dictionary<string, eLoadPatternType>();
        public Dictionary<string, SeismicPattern> Seismic = new Dictionary<string, SeismicPattern>();
        public List<CaseInfo> Cases = new List<CaseInfo>();
        public string PDeltaMethod = "None";
        public List<KeyValuePair<string, double>> PDeltaLoads = new List<KeyValuePair<string, double>>();
        public string SteelCode = "", Reduction = "", AnalysisMethod = "";
        public bool AnySteel;                // the Direct Analysis Method can only reduce steel frames
        public string Force = "kN";          // unit of force that belongs to the units of the model
        public bool[] Dof = new bool[] { true, true, true, true, true, true };

        public Story Find(string name) { return Stories.FirstOrDefault(s => s.Name == name) ?? Stories.FirstOrDefault(s => s.Key == name); }
        public CaseInfo Case(string name) { return Cases.FirstOrDefault(c => c.Name == name); }
        public bool HasPDelta { get { return PDeltaMethod.Length > 0 && !PDeltaMethod.StartsWith("None", StringComparison.OrdinalIgnoreCase); } }
        public double Height { get { return Stories.Count == 0 ? 0 : Stories[Stories.Count - 1].Elev - BaseElev; } }

        /// <summary>
        /// With this method ETABS puts springs of negative stiffness at the diaphragms. They belong to the model,
        /// so every load case has P-Delta, whatever its own setting is.
        /// </summary>
        public bool PDeltaByMass { get { return HasPDelta && PDeltaMethod.IndexOf("Mass", StringComparison.OrdinalIgnoreCase) >= 0; } }

        /// <summary>Does the case see P-Delta? Its own setting, or the nonlinear case it starts from.</summary>
        public bool SeesPDelta(CaseInfo c)
        {
            if (c == null) return false;
            if (PDeltaByMass) return true;
            if (StagedPDelta.Contains(c.Name)) return true;
            if (c.ModalCase.Length > 0) return SeesPDelta(Case(c.ModalCase));
            if (c.Stiffness.StartsWith("P-Delta", StringComparison.OrdinalIgnoreCase)) return HasPDelta;
            if (c.StartsFrom.Length > 0) return StagedPDelta.Contains(c.StartsFrom);
            return false;
        }
        public HashSet<string> StagedPDelta = new HashSet<string>();
    }

    public static class ModelReader
    {
        public const string OwnPrefix = "DB_";
        const int SeismicDriftType = 61;    // eLoadPatternType for "Seismic (Drift)", missing from the API help

        /// <summary>Reads the open model. In a model with several towers the stories are those of one tower, the active one unless another is
        /// named.</summary>
        public static ModelInfo Read(Etabs e, string tower = "")
        {
            ModelInfo m = new ModelInfo();
            e.InMeters(delegate
            {
                m.Path = e.ModelPath;
                m.Locked = e.Locked;
                ReadStories(e, m, tower);
                ReadPatterns(e, m);
                ReadCases(e, m);
                ReadOptions(e, m);
            });
            return m;
        }

        static void ReadStories(Etabs e, ModelInfo m, string wanted)
        {
            Table towers = e.Show("Tower and Base Story Definitions");
            foreach (string[] r in towers.Rows) m.Towers.Add(towers.Str(r, "Tower"));
            string active = "";
            bool many = m.Towers.Count > 1;
            if (many)
            {
                e.M.Tower.GetActiveTower(ref active);
                m.Tower = m.Towers.Contains(wanted) ? wanted : active;
            }
            foreach (string[] r in towers.Rows.Where(q => !many || towers.Str(q, "Tower") == m.Tower))
                if (towers.Str(r, "BSName").Length > 0) m.BaseName = towers.Str(r, "BSName");
            int n = 0;
            string[] names = null, similar = null;
            double[] elev = null, h = null, sh = null;
            bool[] master = null, splice = null;
            int[] color = null;
            // the API lists the stories of the active tower only
            if (many && m.Tower != active) e.M.Tower.SetActiveTower(m.Tower);
            e.M.Story.GetStories_2(ref m.BaseElev, ref n, ref names, ref elev, ref h, ref master, ref similar, ref splice, ref sh, ref color);
            if (many && m.Tower != active) e.M.Tower.SetActiveTower(active);
            for (int i = 0; i < n; i++) m.Stories.Add(new Story { Name = names[i], Key = many ? m.Tower + "-" + names[i] : names[i], Elev = elev[i],
                H = h[i] });
            m.Stories = m.Stories.OrderBy(s => s.Elev).ToList();
            for (int i = 0; i < m.Stories.Count; i++) m.Stories[i].Index = i;
        }

        static void ReadPatterns(Etabs e, ModelInfo m)
        {
            int n = 0;
            string[] names = null;
            e.M.LoadPatterns.GetNameList(ref n, ref names);
            HashSet<string> tables = new HashSet<string>();
            for (int i = 0; i < n; i++)
            {
                eLoadPatternType t = eLoadPatternType.Other;
                e.M.LoadPatterns.GetLoadType(names[i], ref t);
                m.PatternType[names[i]] = t;
                if (t == eLoadPatternType.Quake || (int)t == SeismicDriftType) tables.Add("");
            }
            if (tables.Count == 0) return;
            // The code name returned by the API is empty for Seismic (Drift) patterns, so every
            // automatic seismic table that holds data is read.
            int k = 0;
            string[] keys = null, titles = null;
            int[] import = null;
            e.M.DatabaseTables.GetAvailableTables(ref k, ref keys, ref titles, ref import);
            foreach (string key in (keys ?? new string[0]).Where(q => q.StartsWith("Load Pattern Definitions - Auto Seismic - ")
                && !q.Contains(" Loads to ")))
            {
                Table t = e.Show(key);
                if (t.Col("XDir") < 0) continue;
                foreach (string[] r in t.Rows)
                {
                    SeismicPattern p = new SeismicPattern();
                    p.Name = t.Str(r, "Name");
                    p.CodeTable = key.Substring("Load Pattern Definitions - Auto Seismic - ".Length);
                    p.X = Yes(t, r, "XDir"); p.Xp = Yes(t, r, "XDirPlusE"); p.Xm = Yes(t, r, "XDirMinusE");
                    p.Y = Yes(t, r, "YDir"); p.Yp = Yes(t, r, "YDirPlusE"); p.Ym = Yes(t, r, "YDirMinusE");
                    p.Ecc = Zero(t.Num(r, "EccRatio")); p.Bottom = t.Str(r, "BotStory"); p.Top = t.Str(r, "TopStory");
                    p.PeriodType = t.Str(r, "PeriodType");
                    p.R = t.Num(r, "R"); p.Cd = t.Num(r, "Cd"); p.I = t.Num(r, "I"); p.Omega = t.Num(r, "Omega");
                    if (double.IsNaN(p.R)) p.R = t.Num(r, "q");
                    p.Ag = t.Num(r, "Ag"); p.S = t.Num(r, "S"); p.TB = t.Num(r, "Tb"); p.TC = t.Num(r, "Tc"); p.TD = t.Num(r, "Td");
                    p.Beta = t.Num(r, "Beta");
                    p.Z = t.Num(r, "Z"); p.Site = t.Str(r, "SiteType");
                    p.S1 = t.Num(r, "S1"); p.SDS = t.Num(r, "SDS"); p.SD1 = t.Num(r, "SD1"); p.TL = t.Num(r, "TL");
                    p.TUsed = t.Num(r, "TUsed"); p.CUsed = t.Num(r, "CoeffUsed"); p.W = t.Num(r, "WeightUsed"); p.V = t.Num(r, "BaseShear");
                    m.Seismic[p.Name] = p;
                }
            }
        }

        static bool Yes(Table t, string[] r, string f) { return t.Str(r, f).Equals("Yes", StringComparison.OrdinalIgnoreCase); }
        /// <summary>"Nonlinear Case" with the entry "None" is how ETABS writes zero initial conditions.</summary>
        static string Start(string cell, string before)
        {
            return cell.Length == 0 ? before : cell.Equals("None", StringComparison.OrdinalIgnoreCase) ? "" : cell;
        }
        static double Zero(double v) { return double.IsNaN(v) ? 0 : v; }

        static void ReadCases(Etabs e, ModelInfo m)
        {
            int n = 0;
            string[] names = null;
            e.M.LoadCases.GetNameList(ref n, ref names);
            HashSet<string> done = new HashSet<string>();
            int ns = 0;
            string[] sc = null;
            int[] st = null;
            e.M.Analyze.GetCaseStatus(ref ns, ref sc, ref st);
            for (int i = 0; i < ns; i++) if (st[i] == 4) done.Add(sc[i]);
            m.AnyResults = done.Count > 0;

            for (int i = 0; i < n; i++)
            {
                if (names[i].StartsWith("~")) continue;      // ETABS makes these itself
                CaseInfo c = new CaseInfo { Name = names[i] };
                int sub = 0, option = 0;
                eLoadPatternType design = eLoadPatternType.Other;
                e.M.LoadCases.GetTypeOAPI_1(names[i], ref c.Type, ref sub, ref design, ref option, ref c.AutoFlag);
                c.Done = done.Contains(names[i]);
                m.Cases.Add(c);
            }

            Table ls = e.Show("Load Case Definitions - Linear Static");
            foreach (string[] r in ls.Rows)
            {
                CaseInfo c = m.Case(ls.Str(r, "Name"));
                if (c == null) continue;
                if (ls.Str(r, "StiffType").Length > 0) c.Stiffness = ls.Str(r, "StiffType");
                c.StartsFrom = Start(ls.Str(r, "NonlinCase"), c.StartsFrom);
                if (ls.Str(r, "LoadType") == "Load") c.Patterns.Add(new KeyValuePair<string,
                    double>(ls.Str(r, "LoadName"), Zero(ls.Num(r, "LoadSF"))));
            }
            foreach (string key in new string[] { "Modal Case Definitions - Eigen", "Modal Case Definitions - Ritz" })
            {
                Table mt = e.Show(key);
                foreach (string[] r in mt.Rows)
                {
                    CaseInfo c = m.Case(mt.Str(r, "Name"));
                    if (c == null) continue;
                    c.Kind = Kind.Modal;
                    if (mt.Str(r, "StiffType").Length > 0) c.Stiffness = mt.Str(r, "StiffType");
                    c.StartsFrom = Start(mt.Str(r, "NonlinCase"), c.StartsFrom);
                }
            }
            Table rs = e.Show("Load Case Definitions - Response Spectrum");
            foreach (string[] r in rs.Rows)
            {
                CaseInfo c = m.Case(rs.Str(r, "Name"));
                if (c == null) continue;
                c.Kind = Kind.Spectrum;
                if (rs.Str(r, "ModalCase").Length > 0)
                {
                    c.ModalCase = rs.Str(r, "ModalCase");
                    c.ModalCombo = rs.Str(r, "ModalCombo");
                    c.DirCombo = rs.Str(r, "DirCombo");
                    c.Rigid = rs.Str(r, "RigidResp");
                    c.AbsFactor = rs.Num(r, "AbsSF");
                    c.Ecc = Zero(rs.Num(r, "EccenRatio"));
                }
                if (rs.Str(r, "OverStory").Length > 0) c.EccOverrides = true;
                if (rs.Str(r, "LoadName").Length > 0)
                    c.Spectra.Add(new SpectrumLoad { Dir = rs.Str(r, "LoadName"), Function = rs.Str(r, "Function"),
                        Factor = Zero(rs.Num(r, "TransAccSF")), Angle = Zero(rs.Num(r, "Angle")) });
            }
            Table sg = e.Show("Load Case Definitions - Nonlinear Staged Construction");
            foreach (string[] r in sg.Rows)
            {
                CaseInfo c = m.Case(sg.Str(r, "Name"));
                if (c == null) continue;
                c.Kind = Kind.Staged;
                if (sg.Str(r, "GeoNonlin").StartsWith("P-Delta", StringComparison.OrdinalIgnoreCase)) m.StagedPDelta.Add(c.Name);
            }
            Table ns2 = e.Show("Load Case Definitions - Nonlinear Static");
            foreach (string[] r in ns2.Rows)
                if (ns2.Str(r, "GeoNonlin").StartsWith("P-Delta", StringComparison.OrdinalIgnoreCase)) m.StagedPDelta.Add(ns2.Str(r, "Name"));

            foreach (string key in new string[] { "Linear Modal", "Nonlinear Modal", "Linear Direct Integration", "Nonlin Direct Integration" })
            {
                Table th = e.Show("Load Case Definitions - Time History - " + key);
                foreach (string[] r in th.Rows)
                {
                    CaseInfo c = m.Case(th.Str(r, "Name"));
                    if (c == null) continue;
                    if (th.Str(r, "ModalCase").Length > 0) c.ModalCase = th.Str(r, "ModalCase");
                    if (th.Str(r, "StiffType").Length > 0) c.Stiffness = th.Str(r, "StiffType");
                    if (th.Str(r, "GeoNonlin").StartsWith("P-Delta", StringComparison.OrdinalIgnoreCase)) m.StagedPDelta.Add(c.Name);
                    c.Nonlinear = key.StartsWith("Nonlin");
                }
            }

            foreach (CaseInfo c in m.Cases) Classify(m, c);

            // A case belongs to Drift Box when it hangs on the full-stiffness state, not because of its name alone
            Func<string, bool> state = s => s == OwnPrefix + "FULL" || s == OwnPrefix + "FULL_PD";
            foreach (CaseInfo c in m.Cases.Where(q => q.Name.StartsWith(OwnPrefix, StringComparison.Ordinal)))
            {
                CaseInfo modal = c.ModalCase.Length > 0 ? m.Case(c.ModalCase) : null;
                c.Own = c.Kind == Kind.Staged && state(c.Name) || state(c.StartsFrom) || modal != null
                    && modal.Name.StartsWith(OwnPrefix, StringComparison.Ordinal) && state(modal.StartsFrom);
            }

            int nb = 0;
            string[] combos = null;
            e.M.RespCombo.GetNameList(ref nb, ref combos);
            for (int i = 0; i < nb; i++)
            {
                CaseInfo c = new CaseInfo { Name = combos[i], IsCombo = true, Kind = Kind.Combination };
                c.Done = ComboDone(e, m, combos[i], 0);
                m.Cases.Add(c);
            }
            Directions(e, m);
        }

        /// <summary>
        /// With results, the direction of a case is that of its base shear. User-defined loads and
        /// combinations cannot be judged in another way.
        /// </summary>
        static void Directions(Etabs e, ModelInfo m)
        {
            List<CaseInfo> l = m.Cases.Where(c => c.Done && c.IsLateral).ToList();
            if (l.Count == 0) return;
            cAnalysisResultsSetup su = e.M.Results.Setup;
            su.DeselectAllCasesAndCombosForOutput();
            foreach (CaseInfo c in l) if (c.IsCombo) su.SetComboSelectedForOutput(c.Name, true); else su.SetCaseSelectedForOutput(c.Name, true);
            int n = 0;
            string[] lc = null, ty = null;
            double[] sn = null, fx = null, fy = null, fz = null, mx = null, my = null, mz = null;
            double x = 0, y = 0, z = 0;
            if (e.M.Results.BaseReact(ref n, ref lc, ref ty, ref sn, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref x, ref y,
                ref z) != 0) return;
            Dictionary<string, double[]> top = new Dictionary<string, double[]>();
            for (int i = 0; i < n; i++)
            {
                double[] v;
                if (!top.TryGetValue(lc[i], out v)) top[lc[i]] = v = new double[3];
                v[0] = Math.Max(v[0], Math.Abs(fx[i])); v[1] = Math.Max(v[1], Math.Abs(fy[i])); v[2] = Math.Max(v[2], Math.Abs(fz[i]));
            }
            foreach (CaseInfo c in l)
            {
                double[] v;
                if (!top.TryGetValue(c.Name, out v)) continue;
                double h = Math.Max(v[0], v[1]);
                bool none = h < 1e-6 || h < 1e-3 * v[2];        // a vertical load with a little noise
                c.ActsX = !none && v[0] >= 0.3 * h;
                c.ActsY = !none && v[1] >= 0.3 * h;
            }
        }

        /// <summary>A combination can be shown when every case in it has been run.</summary>
        static bool ComboDone(Etabs e, ModelInfo m, string combo, int depth)
        {
            int n = 0;
            eCNameType[] t = null;
            string[] names = null;
            double[] sf = null;
            bool done = true;
            if (depth > 6 || e.M.RespCombo.GetCaseList(combo, ref n, ref t, ref names, ref sf) != 0 || n == 0) return false;
            for (int i = 0; i < n; i++)
            {
                if (t[i] == eCNameType.LoadCombo) { if (!ComboDone(e, m, names[i], depth + 1)) done = false; }
                else { CaseInfo c = m.Case(names[i]); if (c != null) c.InCombination = true; if (c == null || !c.Done) done = false; }
            }
            return done;
        }

        static void Classify(ModelInfo m, CaseInfo c)
        {
            if (c.Kind == Kind.Spectrum)
            {
                foreach (SpectrumLoad l in c.Spectra)
                {
                    double a = l.Angle * Math.PI / 180, cx, cy;
                    if (l.Dir == "U1") { cx = Math.Abs(Math.Cos(a)); cy = Math.Abs(Math.Sin(a)); }
                    else if (l.Dir == "U2") { cx = Math.Abs(Math.Sin(a)); cy = Math.Abs(Math.Cos(a)); }
                    else continue;
                    if (l.Factor == 0) continue;
                    if (cx > 0.3) c.ActsX = true;
                    if (cy > 0.3) c.ActsY = true;
                }
                if (!c.ActsX && !c.ActsY) c.Kind = Kind.Other;         // a vertical spectrum
                return;
            }
            if (c.Kind == Kind.Modal || c.Kind == Kind.Staged) return;
            if (c.Type == eLoadCaseType.LinearHistory || c.Type == eLoadCaseType.NonlinearHistory ||
                c.Type == eLoadCaseType.LinearDynamic || c.Type == eLoadCaseType.NonlinearDynamic) { c.Kind = Kind.History; return; }
            bool quake = false, drift = false, wind = false, gravity = c.Patterns.Count > 0;
            foreach (KeyValuePair<string, double> p in c.Patterns)
            {
                eLoadPatternType t;
                if (p.Value == 0 || !m.PatternType.TryGetValue(p.Key, out t)) continue;
                if ((int)t == SeismicDriftType) drift = true;
                else if (t == eLoadPatternType.Quake) quake = true;
                else if (t == eLoadPatternType.Wind) wind = true;
                if (!IsGravity(t)) gravity = false;
                SeismicPattern s;
                if (m.Seismic.TryGetValue(p.Key, out s)) { c.ActsX |= s.ActsX; c.ActsY |= s.ActsY; }
            }
            if (drift) c.Kind = Kind.SeismicDrift;
            else if (quake) c.Kind = Kind.Seismic;
            else if (wind) c.Kind = Kind.Wind;
            else if (gravity) c.Kind = Kind.Gravity;
        }

        public static bool IsGravity(eLoadPatternType t)
        {
            return t == eLoadPatternType.Dead || t == eLoadPatternType.SuperDead || t == eLoadPatternType.Live || t == eLoadPatternType.ReduceLive ||
                   t == eLoadPatternType.Rooflive || t == eLoadPatternType.Snow || t == eLoadPatternType.PatternLive;
        }

        static void ReadOptions(Etabs e, ModelInfo m)
        {
            Table pd = e.Show("P-Delta Option Definition");
            foreach (string[] r in pd.Rows)
            {
                if (pd.Str(r, "AutoMethod").Length > 0) m.PDeltaMethod = pd.Str(r, "AutoMethod");
                if (pd.Str(r, "LoadPattern").Length > 0) m.PDeltaLoads.Add(new KeyValuePair<string,
                    double>(pd.Str(r, "LoadPattern"), Zero(pd.Num(r, "ScaleFactor"))));
            }
            string code = "";
            e.M.DesignSteel.GetCode(ref code);
            m.SteelCode = code ?? "";
            Table pf = e.Show("Steel Frame Design Preferences - " + m.SteelCode);
            if (pf.Rows.Count > 0)
            {
                m.AnalysisMethod = pf.Str(pf.Rows[0], "AnalMethod");
                m.Reduction = pf.Str(pf.Rows[0], "SRedMethod");
            }
            Table mass = e.Show("Mass Summary by Story");
            foreach (string[] r in mass.Rows)
            {
                Story s = m.Stories.FirstOrDefault(q => q.Key == mass.Str(r, "Story"));
                if (s != null) s.Mass = Math.Max(Zero(mass.Num(r, "UX")), Zero(mass.Num(r, "UY")));
            }
            bool[] dof = null;
            e.M.Analyze.GetActiveDOF(ref dof);
            if (dof != null && dof.Length >= 6) m.Dof = dof;
            m.Force = Units.Of(e.M.GetDatabaseUnits());
            m.AnySteel = Steel(e);
        }

        static bool Steel(Etabs e)
        {
            int n = 0;
            string[] name = null, prop = null, story = null, p1 = null, p2 = null;
            double[] x1 = null, y1 = null, z1 = null, x2 = null, y2 = null, z2 = null, an = null, o1 = null, o2 = null, o3 = null, o4 = null,
                o5 = null, o6 = null;
            int[] card = null;
            e.M.FrameObj.GetAllFrames(ref n, ref name, ref prop, ref story, ref p1, ref p2, ref x1, ref y1, ref z1, ref x2, ref y2, ref z2, ref an,
                ref o1, ref o2, ref o3, ref o4, ref o5, ref o6, ref card, "Global");
            foreach (string s in (prop ?? new string[0]).Distinct())
            {
                string mat = "";
                eMatType type = eMatType.Steel;
                int sym = 0;
                if (e.M.PropFrame.GetMaterial(s, ref mat) != 0 || string.IsNullOrEmpty(mat)
                    || e.M.PropMaterial.GetTypeOAPI(mat, ref type, ref sym) != 0 || type == eMatType.Steel) return true;
            }
            return false;
        }
    }
}
