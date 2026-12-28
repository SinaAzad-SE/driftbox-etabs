// Drift Box - one working session: a thread of its own for all ETABS calls, the choices of the user,
// and the settings file that remembers them for every model.

using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DriftBox
{
    /// <summary>
    /// ETABS answers slowly at times, so its calls run on their own thread and the window stays alive.
    /// All calls go through the same thread, one after the other.
    /// </summary>
    public class Worker : IDisposable
    {
        readonly BlockingCollection<Action> jobs = new BlockingCollection<Action>();
        readonly Control window;
        public bool Busy { get; private set; }

        public Worker(Control owner)
        {
            window = owner;
            Thread t = new Thread(delegate() { foreach (Action a in jobs.GetConsumingEnumerable()) a(); });
            t.SetApartmentState(ApartmentState.MTA);
            t.IsBackground = true;
            t.Name = "ETABS calls";
            t.Start();
        }

        void Back(Action a)
        {
            try { if (!window.IsDisposed && window.IsHandleCreated) window.BeginInvoke(a); }
            catch (InvalidOperationException) { }           // the window was closed in the meantime
        }

        public void Say(Action<string> show, string text) { Back(delegate { show(text); }); }

        /// <summary>Runs a job for ETABS, then "done" in the window, or "failed" with the message to show.</summary>
        public void Run<T>(Func<T> job, Action<T> done, Action<Exception> failed)
        {
            Busy = true;
            jobs.Add(delegate
            {
                T result = default(T);
                Exception error = null;
                try { result = job(); }
                catch (Exception ex) { error = ex; }
                Back(delegate
                {
                    Busy = false;
                    if (error != null) failed(error); else done(result);
                });
            });
        }

        public void Dispose() { jobs.CompleteAdding(); }
    }

    /// <summary>Everything read from ETABS that the window shows.</summary>
    public class Reading
    {
        public ModelInfo Model;
        public Geometry Geometry;
        public SetupState Setup;
        public ReductionState Reduction;
        public string EtabsVersion, Fingerprint;
    }

    public static class Settings
    {
        static string Folder { get
        {
            return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriftBox", "models");
        } }

        static string FileFor(string model)
        {
            using (MD5 md5 = MD5.Create())
                return Path.Combine(Folder, BitConverter.ToString(md5.ComputeHash(Encoding.UTF8.GetBytes(model.ToLowerInvariant()))).Replace("-",
                    "").Substring(0, 16) + ".txt");
        }

        static string N(double v) { return v.ToString("R", CultureInfo.InvariantCulture); }

        public static void Save(string model, Options o)
        {
            if (string.IsNullOrEmpty(model)) return;
            List<string> l = new List<string>();
            Action<string, string> add = (k, v) => l.Add(k + "\t" + v);
            add("model", model);
            add("code", o.Code.Id); add("row", o.LimitRow.ToString()); add("col", o.LimitCol.ToString());
            if (o.Code.Custom) add("limit", N(o.Code.Limits.Ratio[0, 0]));
            foreach (bool x in new bool[] { true, false })
            {
                DirInput d = o.Dir(x);
                add(x ? "X" : "Y", string.Join("\t", new double[] { d.R, d.Cd, d.Ie, d.Rho, d.Omega, d.Nu }.Select(N)) + "\t"
                    + (d.MomentFramesOnly ? "1" : "0"));
            }
            add("sdc", o.Category); add("place", o.Place.ToString()); add("base", o.BaseStory); add("pdelta", o.AmplifyPDelta ? "1" : "0");
            add("s1", N(o.S1)); add("share", N(o.ForceShare)); add("wind", N(o.WindLimit)); add("windfactor", N(o.WindFactor));
            add("nonparallel", o.NonParallel ? "1" : "0");
            add("default", o.DefaultFactors ? "1" : "0"); add("units", o.Force); add("source", o.Source);
            add("static", string.Join("\t", o.StaticForceX, o.StaticForceY, o.StaticDriftX, o.StaticDriftY));
            foreach (string s in o.Use) add("use", s);
            foreach (string s in o.Skip) add("skip", s);
            foreach (KeyValuePair<string, double> q in o.Gravity) add("gravity", q.Key + "\t" + N(q.Value));
            foreach (KeyValuePair<string, double> q in o.BaseFactor) add("factor", q.Key + "\t" + N(q.Value));
            try
            {
                Directory.CreateDirectory(Folder);
                File.WriteAllLines(FileFor(model), l, new UTF8Encoding(false));
                File.WriteAllText(LastFile, o.Code.Id);
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }

        static string LastFile { get { return Path.Combine(Path.GetDirectoryName(Folder), "last_code.txt"); } }

        /// <summary>The code used last, for a new model that does not name one itself.</summary>
        public static SeismicCode LastCode()
        {
            try { return SeismicCode.Find(File.ReadAllText(LastFile).Trim()); }
            catch (Exception) { return SeismicCode.All[0]; }
        }

        /// <summary>The choices made for this model before, or null.</summary>
        public static Options Load(ModelInfo m)
        {
            string f = m.Path.Length == 0 ? null : FileFor(m.Path);
            if (f == null || !File.Exists(f)) return null;
            Options o = new Options();
            HashSet<string> cases = new HashSet<string>(m.Cases.Select(c => c.Name));
            try
            {
                foreach (string line in File.ReadAllLines(f, Encoding.UTF8))
                {
                    string[] p = line.Split('\t');
                    if (p.Length < 2) continue;
                    switch (p[0])
                    {
                        case "code": o.Code = SeismicCode.Find(p[1]); break;
                        case "row": o.LimitRow = Math.Min(int.Parse(p[1]), o.Code.Limits.Rows.Length - 1); break;
                        case "col": o.LimitCol = Math.Min(int.Parse(p[1]), o.Code.Limits.Cols.Length - 1); break;
                        case "limit": if (o.Code.Custom) o.Code.Limits.Ratio[0, 0] = V(p[1]); break;
                        case "X": case "Y":
                            DirInput d = o.Dir(p[0] == "X");
                            d.R = V(p[1]); d.Cd = V(p[2]); d.Ie = V(p[3]); d.Rho = V(p[4]); d.Omega = V(p[5]); d.Nu = V(p[6]);
                            d.MomentFramesOnly = p[7] == "1";
                            break;
                        case "sdc": o.Category = p[1]; break;
                        case "place": o.Place = (Place)Enum.Parse(typeof(Place), p[1]); break;
                        case "base": o.BaseStory = m.Stories.Any(s => s.Name == p[1]) ? p[1] : ""; break;
                        case "pdelta": o.AmplifyPDelta = p[1] == "1"; break;
                        case "s1": o.S1 = V(p[1]); break;
                        case "share": o.ForceShare = V(p[1]); break;
                        case "wind": o.WindLimit = V(p[1]); break;
                        case "windfactor": o.WindFactor = V(p[1]); break;
                        case "nonparallel": o.NonParallel = p[1] == "1"; break;
                        case "default": o.DefaultFactors = p[1] == "1"; break;
                        case "source": o.Source = p[1]; break;
                        case "units": o.Force = Units.Choices.Contains(p[1]) ? p[1] : ""; break;
                        case "static":
                            if (p.Length < 5) break;
                            o.StaticForceX = cases.Contains(p[1]) ? p[1] : ""; o.StaticForceY = cases.Contains(p[2]) ? p[2] : "";
                            o.StaticDriftX = cases.Contains(p[3]) ? p[3] : ""; o.StaticDriftY = cases.Contains(p[4]) ? p[4] : "";
                            break;
                        case "use":
                            // full-stiffness cases that are no longer in the model: their originals take their place
                            string own = p[1].StartsWith(ModelReader.OwnPrefix) ? p[1].Substring(ModelReader.OwnPrefix.Length) : p[1];
                            if (cases.Contains(p[1])) o.Use.Add(p[1]); else if (cases.Contains(own)) o.Use.Add(own);
                            break;
                        case "skip": if (m.Stories.Any(s => s.Name == p[1])) o.Skip.Add(p[1]); break;
                        case "gravity": if (m.PatternType.ContainsKey(p[1])) o.Gravity[p[1]] = V(p[2]); break;
                        case "factor": o.BaseFactor[p[1]] = V(p[2]); break;
                    }
                }
            }
            catch (Exception) { return null; }              // a damaged file is as good as none
            return o;
        }

        static double V(string s) { return double.Parse(s, NumberStyles.Float, CultureInfo.InvariantCulture); }
    }

    /// <summary>First choices for a model that Drift Box has not seen before.</summary>
    public static class Guess
    {
        public static Options For(ModelInfo m)
        {
            Options o = new Options();
            SeismicPattern any = m.Seismic.Values.FirstOrDefault(s => s.CodeTable.StartsWith("ASCE 7-22"));
            if (any != null) o.Code = SeismicCode.Find("ASCE722");
            else if (m.Seismic.Values.Any(s => s.CodeTable.StartsWith("ASCE 7-16"))) o.Code = SeismicCode.Find("ASCE716");
            else if (m.Seismic.Values.Any(s => s.CodeTable.StartsWith("IS 1893"))) o.Code = SeismicCode.Find("IS1893");
            else if (m.Seismic.Values.Any(s => s.CodeTable.StartsWith("Eurocode8")
                || s.CodeTable.StartsWith("Eurocode 8"))) o.Code = SeismicCode.Find("EC8");
            else o.Code = Settings.LastCode();
            o.LimitRow = o.Code.Limits.DefaultRow; o.LimitCol = Column(o.Code, m, o);
            Start(m, o);
            Factors(m, o);
            Tick(m, o);
            return o;
        }

        static SeismicPattern Pattern(ModelInfo m, SeismicCode k, bool x)
        {
            return m.Seismic.Values.FirstOrDefault(s => (x ? s.ActsX : s.ActsY) && s.R > 0 && s.CodeTable.StartsWith(k.Family));
        }

        /// <summary>The values a code begins with, and those of the model where it has loads of this code.</summary>
        public static void Start(ModelInfo m, Options o)
        {
            foreach (DirInput d in new DirInput[] { o.X, o.Y }) { d.R = o.Code.StartR; d.Cd = o.Code.StartCd; d.Ie = 1; }
            o.DefaultFactors = true;
            Values(m, o);
        }

        /// <summary>R, Cd, Ie and S1 of the seismic load patterns.</summary>
        public static void Values(ModelInfo m, Options o)
        {
            o.Source = Source(m, o.Code);
            o.S1 = double.NaN;
            foreach (bool x in new bool[] { true, false })
            {
                SeismicPattern p = Pattern(m, o.Code, x);
                if (p == null) continue;
                DirInput d = o.Dir(x);
                d.R = p.R;
                if (p.Cd > 0) { d.Cd = p.Cd; o.DefaultFactors = false; }
                else if (!o.Code.UsesCd) o.DefaultFactors = false;
                if (p.I > 0) d.Ie = p.I;
                if (p.Omega > 0) d.Omega = p.Omega;
                if (p.S1 > 0 && double.IsNaN(o.S1)) o.S1 = p.S1;
            }
        }

        /// <summary>The same values as a text. When it changes, the factors are taken from the model again.</summary>
        public static string Source(ModelInfo m, SeismicCode k)
        {
            return string.Join(";", new bool[] { true, false }.Select(x => { SeismicPattern p = Pattern(m, k, x);
                return p == null ? "-" : string.Join(",",
                new double[] { p.R, p.Cd, p.I, p.Omega, p.S1 }.Select(v => v.ToString("0.######", CultureInfo.InvariantCulture))); }));
        }

        /// <summary>The 4th edition of Standard 2800 has one limit up to five stories and another above.</summary>
        public static int Column(SeismicCode c, ModelInfo m, Options o)
        {
            if (c.Id != "S2800V4" || m == null) return c.Limits.DefaultCol;
            Story b = m.Stories.FirstOrDefault(s => s.Name == o.BaseStory);
            List<Story> l = m.Stories.Where(s => (b == null || s.Index > b.Index) && !o.Skip.Contains(s.Name)).ToList();
            int built = l.Count(s => s.Mass > 0);           // a story list can hold empty stories
            return (built > 0 ? built : l.Count) <= 5 ? 0 : 1;
        }

        /// <summary>1.0 D + 0.5 L, the least gravity load the codes ask for together with the drift.</summary>
        public static void Factors(ModelInfo m, Options o)
        {
            foreach (KeyValuePair<string, ETABSv1.eLoadPatternType> p in m.PatternType)
            {
                if (o.Gravity.ContainsKey(p.Key) || p.Key.StartsWith("~")) continue;
                if (p.Value == ETABSv1.eLoadPatternType.Dead || p.Value == ETABSv1.eLoadPatternType.SuperDead) o.Gravity[p.Key] = 1.0;
                else if (p.Value == ETABSv1.eLoadPatternType.Live || p.Value == ETABSv1.eLoadPatternType.ReduceLive) o.Gravity[p.Key] = 0.5;
            }
        }

        /// <summary>
        /// Ticks the cases that are most likely meant for drift: the full-stiffness cases if they exist, else
        /// the Seismic (Drift) loads, else the Seismic loads; and the spectrum cases. Names are only used
        /// to choose between spectrum cases that are equal in kind. Wind cases only in a model without earthquake.
        /// </summary>
        public static void Tick(ModelInfo m, Options o)
        {
            o.Use.Clear();
            List<CaseInfo> l = m.Cases.Where(c => !c.IsCombo && (c.ActsX || c.ActsY || c.Kind == Kind.Wind)).ToList();
            List<CaseInfo> own = l.Where(c => c.Own).ToList();
            if (own.Count > 0) foreach (CaseInfo c in own) o.Use.Add(c.Name);
            else
            {
                foreach (bool x in new bool[] { true, false })
                {
                    List<CaseInfo> q = l.Where(c => c.Kind == Kind.SeismicDrift && (x ? c.ActsX : c.ActsY)).ToList();
                    if (q.Count == 0) q = l.Where(c => c.Kind == Kind.Seismic && (x ? c.ActsX : c.ActsY)
                        && c.Patterns.All(p => Math.Abs(p.Value - 1) < 1e-6)).ToList();
                    foreach (CaseInfo c in q) o.Use.Add(c.Name);
                }
                List<CaseInfo> rs = l.Where(c => c.Kind == Kind.Spectrum && c.Spectra.Count == 1
                    && Math.Abs(c.Spectra[0].Angle % 90) < 1e-6).ToList();
                foreach (bool x in new bool[] { true, false })
                {
                    List<CaseInfo> q = rs.Where(c => x ? c.ActsX : c.ActsY).ToList();
                    if (q.Any(c => c.Name.IndexOf("drift", StringComparison.OrdinalIgnoreCase) >= 0
                        || c.Name.IndexOf("drifft", StringComparison.OrdinalIgnoreCase) >= 0))
                        q = q.Where(c => c.Name.IndexOf("drif", StringComparison.OrdinalIgnoreCase) >= 0).ToList();
                    if (q.Any(c => c.Ecc > 0 || c.EccOverrides)) q = q.Where(c => c.Ecc > 0 || c.EccOverrides).ToList();
                    foreach (CaseInfo c in q) o.Use.Add(c.Name);
                }
            }
            // wind cases are often at the level for strength, which must not be compared with a service limit; the user ticks the right ones
            if (o.Use.Count == 0) foreach (CaseInfo c in l.Where(c => c.Kind == Kind.Wind)) o.Use.Add(c.Name);
        }
    }
}
