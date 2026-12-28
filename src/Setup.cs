// Drift Box - full-stiffness drift cases inside the design model.
//
// A steel frame designed by the Direct Analysis Method is analyzed with reduced stiffness (0.8, tau-b).
// The reduction is meant for strength; AISC 360-22, Commentary C2.3, says that it does not apply to
// drift or to the period. ETABS can hold both states in one model:
//
//   * a named set of frame modifiers, applied in a staged construction case, also replaces the values
//     that the Direct Analysis Method has put on the elements
//     (CSI Analysis Reference Manual, "Named Property Sets");
//   * linear, modal and response spectrum cases can use the stiffness at the end of that case.
//
// This file adds those cases, checks that nothing else in the model has changed, keeps them up to date
// and removes them again. The named set and the link of a linear case can only be written through the
// database tables. ETABS replaces a table as a whole, and it reads the frame sections again from their
// property files while it does so. Three precautions follow from that:
//
//   1. every table goes back with all rows of the model;
//   2. nothing is written when a section comes from a property file that ETABS cannot find, because
//      ETABS would give such a section default dimensions;
//   3. the model is saved first and a copy of the file is kept. Every table of the model is read before
//      and after and compared row by row. If anything but the new items differs, the saved model is
//      opened again.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using ETABSv1;

namespace DriftBox
{
    /// <summary>Is the stiffness of the analyzed frames smaller than what the user assigned?</summary>
    public class ReductionState
    {
        public bool Known;                  // the analysis model could be read
        public int Elements, Reduced;
        public double Smallest = 1;
        public bool Active { get { return Reduced > 0; } }

        public static ReductionState Read(Etabs e, ModelInfo m)
        {
            ReductionState s = new ReductionState();
            int n = 0;
            string[] names = null;
            if (!m.Locked || e.M.LineElm.GetNameList(ref n, ref names) != 0 || names == null || n == 0) return s;
            s.Known = true;
            Dictionary<string, double[]> own = FrameModifiers(e);
            int every = Math.Max(1, n / 4000);          // a sample is enough for very large models
            for (int i = 0; i < n; i += every)
            {
                double[] v = null;
                if (e.M.LineElm.GetModifiers(names[i], ref v) != 0 || v == null || v.Length < 6) continue;
                s.Elements++;
                if (v[0] >= 0.9999 && v[4] >= 0.9999 && v[5] >= 0.9999) continue;
                string obj = "";
                int type = 0;
                double a = 0, b = 0;
                double[] u;
                if (e.M.LineElm.GetObj(names[i], ref obj, ref type, ref a, ref b) != 0 || !own.TryGetValue(obj, out u)) u = Ones();
                double f = 1;
                foreach (int k in new int[] { 0, 4, 5 }) if (u[k] > 0) f = Math.Min(f, v[k] / u[k]);
                if (f < 0.9995) { s.Reduced++; s.Smallest = Math.Min(s.Smallest, f); }
            }
            return s;
        }

        public static double[] Ones() { return new double[] { 1, 1, 1, 1, 1, 1, 1, 1 }; }

        /// <summary>Modifiers the user has assigned to frame objects. Frames without an assignment are not listed.</summary>
        public static Dictionary<string, double[]> FrameModifiers(Etabs e)
        {
            Dictionary<string, double[]> d = new Dictionary<string, double[]>();
            Table t = e.Show("Frame Assignments - Property Modifiers");
            string[] f = new string[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod", "I3Mod", "MMod", "WMod" };
            foreach (string[] r in t.Rows)
            {
                double[] v = f.Select(q => t.Num(r, q)).Select(q => double.IsNaN(q) ? 1 : q).ToArray();
                d[t.Str(r, "UniqueName")] = v;
            }
            return d;
        }
    }

    public class SetupState
    {
        public bool Exists;
        public List<string> Outdated = new List<string>();
        public bool Ok { get { return Exists && Outdated.Count == 0; } }
        public List<string> Cases = new List<string>();
    }

    public class SetupPlan
    {
        public List<CaseInfo> Copy = new List<CaseInfo>();
        /// <summary>Modal cases to be copied: those of the spectra, and the one that gives the period for automatic loads.</summary>
        public List<CaseInfo> Modal = new List<CaseInfo>();
        /// <summary>Frames that share the same assigned modifiers. One named set each.</summary>
        public List<KeyValuePair<double[], List<string>>> Sets = new List<KeyValuePair<double[], List<string>>>();
        public bool Plain, PDelta;                  // which states are needed
        public bool PDeltaKept;                     // P-Delta acts in the new cases, from the state or from the model itself
        public List<KeyValuePair<string, double>> PDeltaLoads = new List<KeyValuePair<string, double>>();
        public List<string> Problems = new List<string>();
        public List<string> Warnings = new List<string>();
        public bool WholeModel { get { return Sets.Count <= 1; } }
    }

    public static class Setup
    {
        public const string P = ModelReader.OwnPrefix;
        public const string StatePlain = P + "FULL", StatePDelta = P + "FULL_PD", SetName = P + "SET_", GroupName = P + "FRAMES_";
        const string TSet = "Frame Property Modifier Definitions", TStaged = "Load Case Definitions - Nonlinear Staged Construction",
                     TStatic = "Load Case Definitions - Linear Static", TSpectrum = "Load Case Definitions - Response Spectrum",
                     TEigen = "Modal Case Definitions - Eigen", TRitz = "Modal Case Definitions - Ritz",
                         TDamp = "Load Case Definitions - Damping - Modal";

        public static string OwnName(string original) { return P + original; }

        // ---- planning -------------------------------------------------------------------------

        public static SetupPlan Plan(Etabs e, ModelInfo m, List<CaseInfo> cases)
        {
            SetupPlan p = new SetupPlan();
            foreach (CaseInfo c in cases.Where(q => !q.Own && !q.IsCombo))
            {
                if (c.Kind == Kind.Spectrum) { if (m.Case(c.ModalCase) != null) p.Copy.Add(c); }
                else if (c.Type == eLoadCaseType.LinearStatic || c.Type == eLoadCaseType.LinearStaticMultiStep)
                {
                    if (c.StartsFrom.Length > 0) p.Warnings.Add(c.Name + " already starts from the nonlinear case " + c.StartsFrom
                        + " and is left as it is.");
                    else p.Copy.Add(c);
                }
                else p.Warnings.Add(c.Name + " is not a linear static or response spectrum case and is left as it is.");
            }
            if (p.Copy.Count == 0) p.Problems.Add("Select at least one linear static or response spectrum case first.");

            p.Modal = p.Copy.Where(c => c.Kind == Kind.Spectrum).Select(c => m.Case(c.ModalCase)).Distinct().ToList();
            CaseInfo main = m.Cases.Where(c => c.Kind == Kind.Modal && !c.Own).OrderBy(c => c.Name == "Modal" ? 0 : 1).FirstOrDefault();
            if (p.Modal.Count == 0 && main != null && p.Copy.Any(c => FollowsPeriod(m, c))) p.Modal.Add(main);
            foreach (CaseInfo c in p.Copy.Where(q => q.Kind != Kind.Spectrum).Concat(p.Modal))
                if (StateFor(m, c) == StatePDelta) p.PDelta = true; else p.Plain = true;
            if (p.PDelta) p.PDeltaLoads = m.PDeltaLoads.ToList();
            p.PDeltaKept = p.PDelta || m.PDeltaByMass;

            // every frame keeps the modifiers the user has given it; only the reduction by the program goes away
            int n = 0;
            string[] frames = null;
            e.M.FrameObj.GetNameList(ref n, ref frames);
            Dictionary<string, double[]> own = ReductionState.FrameModifiers(e);
            Dictionary<string, KeyValuePair<double[], List<string>>> by = new Dictionary<string, KeyValuePair<double[], List<string>>>();
            foreach (string f in frames ?? new string[0])
            {
                double[] v;
                if (!own.TryGetValue(f, out v)) v = ReductionState.Ones();
                string k = string.Join(",", v.Select(q => q.ToString("0.000000", CultureInfo.InvariantCulture)));
                KeyValuePair<double[], List<string>> g;
                if (!by.TryGetValue(k, out g)) by[k] = g = new KeyValuePair<double[], List<string>>(v, new List<string>());
                g.Value.Add(f);
            }
            p.Sets = by.Values.OrderByDescending(q => q.Value.Count).ToList();
            if (n == 0) p.Problems.Add("The model has no frame objects.");

            List<string> taken = p.Copy.Select(c => OwnName(c.Name)).Concat(p.Modal.Select(c => OwnName(c.Name))).Concat(new string[] { StatePlain,
                StatePDelta })
                                       .Distinct().Where(q => { CaseInfo k = m.Case(q); return k != null && !k.Own; }).ToList();
            if (taken.Count > 0) p.Problems.Add("The model has load cases or combinations of its own with these names: "
                + string.Join(", ", taken.Select(Bidi.Name)) + ". Rename them first.");

            if (m.Path.Length == 0 || !File.Exists(m.Path)) p.Problems.Add("Save the model in ETABS first.");
            else if ((File.GetAttributes(m.Path) & FileAttributes.ReadOnly) != 0) p.Problems.Add("The model file is read-only.");
            foreach (string s in MissingSections(e)) p.Problems.Add(s);
            string other = NonlinearParts(e);
            if (other.Length > 0) p.Warnings.Add("The model has " + other
                + ". The new cases start from a nonlinear case, so these parts have the stiffness they have at the end of it, not the linear one. "
                    + "Compare the drifts once.");
            return p;
        }

        /// <summary>An automatic seismic load for which ETABS takes the period of the analyzed model.</summary>
        public static bool FollowsPeriod(ModelInfo m, CaseInfo c)
        {
            SeismicPattern s;
            return c.Patterns.Any(q => m.Seismic.TryGetValue(q.Key, out s) && s.PeriodType != null
                && s.PeriodType.StartsWith("Program", StringComparison.OrdinalIgnoreCase));
        }

        /// <summary>Parts whose stiffness at the end of a nonlinear case can differ from that of a linear analysis.</summary>
        static string NonlinearParts(Etabs e)
        {
            List<string> l = new List<string>();
            int n = 0;
            string[] names = null;
            e.M.PropLink.GetNameList(ref n, ref names);
            bool nonlinear = false;
            foreach (string s in names ?? new string[0])
            {
                eLinkPropType t = eLinkPropType.Linear;
                if (e.M.PropLink.GetTypeOAPI(s, ref t) == 0 && t != eLinkPropType.Linear) nonlinear = true;
            }
            int links = nonlinear ? e.Show("Link Object Connectivity").Rows.Count : 0;
            int limits = e.Show("Frame Assignments - Tension and Compression Limits").Rows.Count,
                hinges = e.Show("Frame Assignments - Hinge - Summary").Rows.Count;
            if (links > 0) l.Add(links + (links == 1 ? " link" : " links"));
            if (limits > 0) l.Add(limits + " tension-only or compression-only member" + (limits == 1 ? "" : "s"));
            if (hinges > 0) l.Add(hinges + (hinges == 1 ? " hinge" : " hinges"));
            return string.Join(", ", l);
        }

        /// <summary>
        /// Sections that come from a property file which this ETABS cannot find. ETABS would replace
        /// their dimensions by default values as soon as a table is imported.
        /// </summary>
        public static List<string> MissingSections(Etabs e)
        {
            Dictionary<string, List<string>> files = new Dictionary<string, List<string>>();
            int n = 0;
            string[] names = null;
            e.M.PropFrame.GetNameList(ref n, ref names);
            foreach (string s in names ?? new string[0])
            {
                string inFile = "", file = "", mat = "";
                eFramePropType type = eFramePropType.I;
                if (e.M.PropFrame.GetNameInPropFile(s, ref inFile, ref file, ref mat, ref type) != 0 || string.IsNullOrEmpty(file)
                    || string.IsNullOrEmpty(inFile)) continue;
                List<string> l;
                if (!files.TryGetValue(file, out l)) files[file] = l = new List<string>();
                l.Add(inFile);
            }
            List<string> bad = new List<string>();
            foreach (KeyValuePair<string, List<string>> f in files)
            {
                HashSet<string> have = NamesIn(e, f.Key) ?? NamesIn(e, FileNameOf(f.Key));
                if (have == null) bad.Add(f.Value.Count + " frame section" + (f.Value.Count == 1 ? " comes" : "s come") + " from " + f.Key
                    + ", which is not on this computer.");
                else
                {
                    List<string> gone = f.Value.Where(q => !have.Contains(q)).ToList();
                    if (gone.Count > 0) bad.Add(gone.Count + " frame section" + (gone.Count == 1 ? " is" : "s are") + " not in " + FileNameOf(f.Key)
                        + " any more: " + string.Join(", ", gone.Take(5)) + (gone.Count > 5 ? ", ..." : "") + ".");
                }
            }
            return bad;
        }

        static string FileNameOf(string path)
        {
            int k = path.LastIndexOfAny(new char[] { '\\', '/' });
            return k < 0 ? path : path.Substring(k + 1);
        }

        static HashSet<string> NamesIn(Etabs e, string file)
        {
            int n = 0;
            string[] names = null;
            eFramePropType[] types = null;
            if (e.M.PropFrame.GetPropFileNameList(file, ref n, ref names, ref types) != 0 || names == null || n == 0) return null;
            return new HashSet<string>(names, StringComparer.OrdinalIgnoreCase);
        }

        // ---- state of an existing set-up ------------------------------------------------------------

        public static SetupState State(Etabs e, ModelInfo m)
        {
            SetupState s = new SetupState();
            foreach (CaseInfo c in m.Cases.Where(q => q.Own)) c.CopyOf = c.Name.Substring(P.Length);
            List<CaseInfo> own = m.Cases.Where(c => c.Own
                && (c.Kind == Kind.Seismic || c.Kind == Kind.SeismicDrift || c.Kind == Kind.Spectrum || c.Kind == Kind.Wind)).ToList();
            s.Cases = own.Select(c => c.Name).ToList();
            s.Exists = own.Count > 0 && (m.Case(StatePlain) != null || m.Case(StatePDelta) != null);
            if (!s.Exists) return s;
            foreach (CaseInfo c in own)
            {
                CaseInfo a = m.Case(c.CopyOf);
                if (a == null) { s.Outdated.Add("Load case " + c.CopyOf + " was deleted or renamed."); continue; }
                if (c.Kind == Kind.Spectrum)
                {
                    CaseInfo mode = m.Case(c.ModalCase);
                    if (!SameSpectrum(a, c)) s.Outdated.Add("The definition of " + a.Name + " has changed.");
                    if (mode == null || !mode.StartsFrom.StartsWith(P)) s.Outdated.Add(c.Name + " no longer uses the full-stiffness modes.");
                    else if (m.Case(a.ModalCase) != null
                        && mode.StartsFrom != StateFor(m, m.Case(a.ModalCase))) s.Outdated.Add("P-Delta has changed for " + a.ModalCase + ".");
                }
                else
                {
                    if (!SameLoads(a, c)) s.Outdated.Add("The loads of " + a.Name + " have changed.");
                    if (!c.StartsFrom.StartsWith(P)) s.Outdated.Add(c.Name + " no longer starts from the full-stiffness state.");
                    else if (c.StartsFrom != StateFor(m, a)) s.Outdated.Add("P-Delta has changed for " + a.Name + ".");
                }
            }
            if (own.Any(c => FollowsPeriod(m, c)) && m.Cases.Any(c => c.Kind == Kind.Modal && !c.Own)
                && !m.Cases.Any(c => c.Kind == Kind.Modal && c.Own))
                s.Outdated.Add("The modal case with full stiffness is missing. It gives the period of the automatic loads.");
            string frames = FramesChanged(e);
            if (frames != null) s.Outdated.Add(frames);
            if (m.Case(StatePDelta) != null && m.PDeltaLoads.Count > 0
                && !SameStateLoads(e, m)) s.Outdated.Add("The P-Delta loads of the model have changed.");
            return s;
        }

        static bool SameLoads(CaseInfo a, CaseInfo b)
        {
            return a.Patterns.Count == b.Patterns.Count
                && a.Patterns.All(p => b.Patterns.Any(q => q.Key == p.Key && Math.Abs(q.Value - p.Value) < 1e-9));
        }

        static bool SameSpectrum(CaseInfo a, CaseInfo b)
        {
            if (a.Spectra.Count != b.Spectra.Count || Math.Abs(a.Ecc - b.Ecc) > 1e-9 || a.ModalCombo != b.ModalCombo
                || a.DirCombo != b.DirCombo) return false;
            return a.Spectra.All(p => b.Spectra.Any(q => q.Dir == p.Dir && q.Function == p.Function && Math.Abs(q.Angle - p.Angle) < 1e-6
                && Math.Abs(q.Factor - p.Factor) <= 1e-6 * Math.Max(1, Math.Abs(p.Factor))));
        }

        static bool SameStateLoads(Etabs e, ModelInfo m)
        {
            Table t = e.Show(TStaged);
            Dictionary<string, double> have = new Dictionary<string, double>();
            foreach (string[] r in t.Rows)
                if (t.Str(r, "Name") == StatePDelta
                    && t.Str(r, "Operation").StartsWith("Load", StringComparison.OrdinalIgnoreCase)) have[t.Str(r, "ItemName")] = t.Num(r, "LoadSF");
            return have.Count == m.PDeltaLoads.Count && m.PDeltaLoads.All(q => have.ContainsKey(q.Key) && Math.Abs(have[q.Key] - q.Value) < 1e-9);
        }

        /// <summary>Members added or changed after the set-up are not in its groups. Returns a sentence, or null.</summary>
        static string FramesChanged(Etabs e)
        {
            Dictionary<string, double[]> own = ReductionState.FrameModifiers(e);
            int n = 0;
            string[] frames = null;
            e.M.FrameObj.GetNameList(ref n, ref frames);
            Table sets = e.Show(TSet);
            Dictionary<string, double[]> values = new Dictionary<string, double[]>();
            foreach (string[] r in sets.Rows)
                if (sets.Str(r, "Name").StartsWith(SetName)) values[sets.Str(r, "Name")] = new string[] { "AMod", "A2Mod", "A3Mod", "JMod", "I2Mod",
                    "I3Mod", "MMod", "WMod" }.Select(f => sets.Num(r, f)).ToArray();
            if (values.Count == 0) return "The modifier sets of Drift Box are missing.";
            Dictionary<string, string> group = new Dictionary<string, string>();
            if (values.Count > 1)
                foreach (string set in values.Keys)
                {
                    int k = 0;
                    int[] type = null;
                    string[] members = null;
                    string id = set.Substring(SetName.Length);
                    if (e.M.GroupDef.GetAssignments(GroupName + id, ref k, ref type, ref members) != 0) continue;
                    for (int i = 0; i < k; i++) if (type[i] == 2) group[members[i]] = id;       // 2 = frame object
                }
            int wrong = 0;
            foreach (string f in frames ?? new string[0])
            {
                double[] want, have;
                string id;
                if (!own.TryGetValue(f, out want)) want = ReductionState.Ones();
                if (values.Count == 1) have = values.Values.First();
                else if (!group.TryGetValue(f, out id) || !values.TryGetValue(SetName + id, out have)) { wrong++; continue; }
                for (int k = 0; k < 8; k++) if (Math.Abs(want[k] - have[k]) > 1e-6) { wrong++; break; }
            }
            return wrong == 0 ? null : wrong + " frame member" + (wrong == 1 ? " was" : "s were") + " added or got other modifiers after the set-up.";
        }

        // ---- writing ---------------------------------------------------------------------------------

        /// <summary>Adds or renews the full-stiffness cases. The model is saved before and is left unlocked, not saved, after.</summary>
        public static void Apply(Etabs e, ModelInfo m, SetupPlan p, Action<string> say)
        {
            if (p.Problems.Count > 0) throw new EtabsException(string.Join("\r\n", p.Problems));
            e.MustBe(m);
            string file = Path.GetFullPath(m.Path);     // with forward slashes in the path ETABS would open its Save As window
            say("Saving the model");
            if (e.M.File.Save(file) != 0) throw new EtabsException("ETABS could not save the model, so nothing was changed.");
            Backup(file);
            e.M.SetModelIsLocked(false);
            eUnits units = e.M.GetPresentUnits();
            try
            {
                say("Recording the model as it is");
                e.M.SetPresentUnits(eUnits.kN_m_C);
                // what ETABS brings up to date by itself before every analysis (wind widths, centers of mass) is not our doing
                e.M.Analyze.CreateAnalysisModel();
                Dictionary<string, Table> before = Snapshot(e);
                say("Adding the full-stiffness cases");
                WriteGroups(e, p);
                // ETABS reads the tables of one import in its own order, and a staged case can only refer to a
                // modifier set that is already in the model, so the sets go first. The links of the other cases
                // to the staged case hold in the same import in most versions; if not, they are sent once more.
                List<Table> all = Tables(e, m, p);
                say("ETABS is reading the modifier set");
                e.Import(all.Where(q => q.Key == TSet).ToList());
                say("ETABS is reading the new load cases");
                e.Import(all.Where(q => q.Key != TSet).ToList());
                if (Linked(e, p) != null)
                {
                    say("ETABS is linking the new load cases");
                    e.Import(all.Where(q => q.Key != TSet && q.Key != TStaged).ToList());
                }
                foreach (string c in new string[] { StatePlain,
                    StatePDelta }.Concat(p.Copy.Select(q => OwnName(q.Name))).Concat(p.Modal.Select(q => OwnName(q.Name))).Distinct())
                    e.M.Analyze.SetRunCaseFlag(c, true, false);
                say("Comparing the model with the record");
                List<string> diff = Differences(before, Snapshot(e), SectionsInUse(e));
                e.M.SetPresentUnits(units);
                if (diff.Count > 0)
                    throw new EtabsException("The model would have changed in other places too:\r\n" + string.Join("\r\n", diff.Take(8))
                        + (diff.Count > 8 ? "\r\n... and " + (diff.Count - 8) + " more" : "") +
                        (diff.All(q => q.StartsWith("Frame Section Property Definitions"))
                            ? "\r\n\r\nThe property file holds other values for these sections than the model. Import the sections again in ETABS "
                                + "(Define > Section Properties > Frame Sections), look at them, and repeat this step." : ""));
                Verify(e, p);
            }
            catch (Exception ex)
            {
                say("Restoring the saved model");
                e.M.SetPresentUnits(units);
                int r = e.M.File.OpenFile(file);
                throw new EtabsException(ex.Message + "\r\n\r\n"
                    + (r == 0 ? "The saved model was opened again, so nothing was changed."
                    : "Please close the model without saving and open it again."));
            }
        }

        /// <summary>Keeps a copy of the model file from before the change, the last twenty of them.</summary>
        static void Backup(string file)
        {
            Directory.CreateDirectory(BackupFolder);
            File.Copy(file, Path.Combine(BackupFolder, Path.GetFileNameWithoutExtension(file) + "_"
                + DateTime.Now.ToString("yyyyMMdd_HHmmss", CultureInfo.InvariantCulture) + ".EDB"), true);
            foreach (FileInfo f in new DirectoryInfo(BackupFolder).GetFiles("*.EDB").OrderByDescending(q => q.LastWriteTimeUtc).Skip(20)) f.Delete();
        }

        public static string BackupFolder
        {
            get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "DriftBox", "backup"); }
        }

        /// <summary>
        /// Every table of the model that can be edited. The text export of ETABS would do as well,
        /// but it changes the file name of the open model.
        /// </summary>
        public static Dictionary<string, Table> Snapshot(Etabs e)
        {
            Dictionary<string, Table> d = new Dictionary<string, Table>();
            int n = 0;
            string[] keys = null, names = null;
            int[] import = null;
            bool[] empty = null;
            e.M.DatabaseTables.GetAllTables(ref n, ref keys, ref names, ref import, ref empty);
            for (int i = 0; i < n; i++)
            {
                if (import[i] == 0 || empty[i]) continue;
                d[keys[i]] = e.ForEditing(keys[i]);
            }
            return d;
        }

        /// <summary>
        /// Rows that are in one snapshot only, items of Drift Box left out. ETABS reads the sections again
        /// during an import, which can change the last digits of a number, the display color and the
        /// internal id (GUID) of a section; these do not count.
        /// </summary>
        public static List<string> Differences(Dictionary<string, Table> before, Dictionary<string, Table> after, HashSet<string> sectionsInUse)
        {
            List<string> o = new List<string>();
            foreach (string key in before.Keys.Union(after.Keys))
            {
                Table a, b;
                if (!before.TryGetValue(key, out a)) a = new Table { Key = key };
                if (!after.TryGetValue(key, out b)) b = new Table { Key = key };
                List<string[]> gone = Without(a.Rows, b.Rows), added = Without(b.Rows, a.Rows);
                if (key.Contains("Overwrites"))
                {
                    // after an import ETABS also lists members without any overwrite, with the default of every item
                    HashSet<string> had = new HashSet<string>(a.Rows.Select(r => r[0] + "|" + (r.Length > 1 ? r[1] : "")));
                    gone.RemoveAll(OnlyDefaults);
                    added.RemoveAll(r => OnlyDefaults(r) || !had.Contains(r[0] + "|" + (r.Length > 1 ? r[1] : "")));
                }
                // rows that differ in the last digits only are paired; the first cell, the name, narrows the search
                Dictionary<string, List<string[]>> byName = added.GroupBy(r => r[0] ?? "").ToDictionary(g => g.Key, g => g.ToList());
                foreach (string[] r in gone)
                {
                    List<string[]> l;
                    if (!byName.TryGetValue(r[0] ?? "", out l) || l.Count == 0) { o.Add(key + ": " + Text(r) + " is gone"); continue; }
                    string[] partner = l.OrderBy(q => Changed(a.Fields, r, q).Count).First();
                    List<string> what = Changed(a.Fields, r, partner);
                    l.Remove(partner);
                    added.Remove(partner);
                    // a section that no member uses may be read differently from a newer property file
                    if (key.StartsWith("Frame Section Property Definitions") && sectionsInUse != null
                        && !sectionsInUse.Contains(r[0] ?? "")) continue;
                    if (what.Count > 0) o.Add(key + ", " + r[0] + ": " + string.Join(", ", what.Take(4)));
                }
                o.AddRange(added.Select(r => key + ": " + Text(r) + " is new"));
            }
            return o;
        }

        /// <summary>Sections of the frame members and of the auto-select lists they are chosen from.</summary>
        static HashSet<string> SectionsInUse(Etabs e)
        {
            HashSet<string> used = new HashSet<string>(), lists = new HashSet<string>();
            int n = 0;
            string[] frames = null;
            e.M.FrameObj.GetNameList(ref n, ref frames);
            foreach (string f in frames ?? new string[0])
            {
                string s = "", list = "";
                if (e.M.FrameObj.GetSection(f, ref s, ref list) != 0) continue;
                if (!string.IsNullOrEmpty(s)) used.Add(s);
                if (!string.IsNullOrEmpty(list)) lists.Add(list);
            }
            foreach (string l in lists)
            {
                int k = 0;
                string[] names = null;
                string start = "", notes = "", guid = "";
                used.Add(l);
                if (e.M.PropFrame.GetAutoSelectSteel(l, ref k, ref names, ref start, ref notes,
                    ref guid) == 0) foreach (string s in names ?? new string[0]) used.Add(s);
            }
            return used;
        }

        /// <summary>One to three cells that name the member, then nothing but "Program Determined", zero or empty cells.</summary>
        static bool OnlyDefaults(string[] r)
        {
            Func<string, bool> free = q => string.IsNullOrEmpty(q) || q.StartsWith("Program ", StringComparison.OrdinalIgnoreCase)
                || Table.ParseNumber(q) == 0;
            int i = 1;
            while (i < r.Length && i < 3 && !free(r[i])) i++;
            return r.Skip(i).All(free);
        }

        static string Text(string[] r) { return string.Join(" ", r.Where(q => !string.IsNullOrEmpty(q)).Take(6)); }

        static bool Ours(string[] r) { return r.Any(q => q != null && q.StartsWith(P, StringComparison.Ordinal)); }

        /// <summary>Rows of a that b does not have, in exact text; rows of Drift Box are not looked at.</summary>
        static List<string[]> Without(List<string[]> a, List<string[]> b)
        {
            Dictionary<string, int> n = new Dictionary<string, int>();
            foreach (string[] r in b) { int k; string s = string.Join("|", r); n.TryGetValue(s, out k); n[s] = k + 1; }
            List<string[]> o = new List<string[]>();
            foreach (string[] r in a)
            {
                int k;
                string s = string.Join("|", r);
                if (n.TryGetValue(s, out k) && k > 0) n[s] = k - 1;
                else if (!Ours(r)) o.Add(r);
            }
            return o;
        }

        static List<string> Changed(string[] fields, string[] a, string[] b)
        {
            List<string> o = new List<string>();
            for (int i = 0; i < Math.Max(a.Length, b.Length); i++)
            {
                string s = i < a.Length ? a[i] ?? "" : "", t = i < b.Length ? b[i] ?? "" : "";
                if (s == t || (i < fields.Length && (fields[i] == "GUID" || fields[i] == "Color"))) continue;
                double x = Table.ParseNumber(s), y = Table.ParseNumber(t);
                if (!double.IsNaN(x) && !double.IsNaN(y) && Math.Abs(x - y) <= 1e-6 * Math.Max(Math.Abs(x), Math.Abs(y))) continue;
                o.Add((i < fields.Length ? fields[i] : "?") + " " + (s.Length == 0 ? "(empty)" : s) + " -> " + (t.Length == 0 ? "(empty)" : t));
            }
            return o;
        }

        static void WriteGroups(Etabs e, SetupPlan p)
        {
            int n = 0;
            string[] names = null;
            e.M.GroupDef.GetNameList(ref n, ref names);
            foreach (string g in (names ?? new string[0]).Where(q => q.StartsWith(GroupName))) e.M.GroupDef.Delete(g);
            if (p.WholeModel) return;
            for (int i = 0; i < p.Sets.Count; i++)
            {
                string g = GroupName + (i + 1);
                e.M.GroupDef.SetGroup_1(g, -1, true, false, false, false, false, true, false, false, false, false, false, false);
                foreach (string f in p.Sets[i].Value) e.M.FrameObj.SetGroupAssign(f, g, false, eItemType.Objects);
            }
        }

        /// <summary>All tables that change, each with every row of the model plus the new ones.</summary>
        static List<Table> Tables(Etabs e, ModelInfo m, SetupPlan p)
        {
            List<Table> list = new List<Table>();
            Table sets = Fresh(e, TSet);
            for (int i = 0; i < p.Sets.Count; i++)
            {
                double[] v = p.Sets[i].Key;
                sets.Rows.Add(sets.NewRow("Name", SetName + (i + 1), "AMod", e.Cell(v[0]), "A2Mod", e.Cell(v[1]), "A3Mod", e.Cell(v[2]), "JMod",
                    e.Cell(v[3]), "I2Mod", e.Cell(v[4]), "I3Mod", e.Cell(v[5]), "MMod", e.Cell(v[6]), "WMod", e.Cell(v[7])));
            }
            list.Add(sets);

            Table st = Fresh(e, TStaged);
            if (p.Plain) StagedRows(e, st, p, StatePlain, false);
            if (p.PDelta) StagedRows(e, st, p, StatePDelta, true);
            list.Add(st);

            Table ls = Fresh(e, TStatic);
            foreach (CaseInfo c in p.Copy.Where(q => q.Kind != Kind.Spectrum))
                foreach (string[] r in ls.Rows.Where(q => ls.Str(q, "Name") == c.Name).ToList())
                {
                    string[] w = Copy(ls, r, OwnName(c.Name));
                    if (ls.Str(r, "StiffType").Length > 0) Link(ls, w, StateFor(m, c));
                    Design(ls, w, r);
                    ls.Rows.Add(w);
                }
            list.Add(ls);

            List<string> modal = p.Modal.Select(q => q.Name).ToList();
            if (modal.Count > 0)
            {
                foreach (string key in new string[] { TEigen, TRitz })
                {
                    Table mt = Fresh(e, key);
                    List<string[]> rows = mt.Rows.Where(q => modal.Contains(mt.Str(q, "Name"))).ToList();
                    if (rows.Count == 0) continue;
                    foreach (string[] r in rows)
                    {
                        string[] w = Copy(mt, r, OwnName(mt.Str(r, "Name")));
                        if (mt.Str(r, "StiffType").Length > 0) Link(mt, w, StateFor(m, m.Case(mt.Str(r, "Name"))));
                        mt.Rows.Add(w);
                    }
                    list.Add(mt);
                }
            }
            if (p.Copy.Any(q => q.Kind == Kind.Spectrum) || m.Cases.Any(q => q.Own && q.Kind == Kind.Spectrum))
            {
                Table rs = Fresh(e, TSpectrum), dm = Fresh(e, TDamp);
                foreach (CaseInfo c in p.Copy.Where(q => q.Kind == Kind.Spectrum))
                {
                    foreach (string[] r in rs.Rows.Where(q => rs.Str(q, "Name") == c.Name).ToList())
                    {
                        string[] w = Copy(rs, r, OwnName(c.Name));
                        if (rs.Str(r, "ModalCase").Length > 0) w[rs.Col("ModalCase")] = OwnName(c.ModalCase);
                        Design(rs, w, r);
                        rs.Rows.Add(w);
                    }
                    foreach (string[] r in dm.Rows.Where(q => dm.Str(q, "Name") == c.Name).ToList()) dm.Rows.Add(Copy(dm, r, OwnName(c.Name)));
                }
                list.Add(rs);
                if (dm.Rows.Count > 0) list.Add(dm);
            }
            return list;
        }

        static string StateFor(ModelInfo m, CaseInfo c)
        {
            // P-Delta from the mass is part of the model itself; the staged case must not add it a second time
            return c.Stiffness.StartsWith("P-Delta", StringComparison.OrdinalIgnoreCase) && m.HasPDelta && !m.PDeltaByMass ? StatePDelta : StatePlain;
        }

        /// <summary>The table without rows of an earlier set-up.</summary>
        static Table Fresh(Etabs e, string key)
        {
            Table t = e.ForEditing(key);
            t.Rows.RemoveAll(r => t.Str(r, "Name").StartsWith(P, StringComparison.Ordinal));
            return t;
        }

        static string[] Copy(Table t, string[] r, string name)
        {
            string[] w = (string[])r.Clone();
            w[t.Col("Name")] = name;
            foreach (string f in new string[] { "GUID", "Notes" }) if (t.Col(f) >= 0) w[t.Col(f)] = "";
            return w;
        }

        static void Link(Table t, string[] w, string state)
        {
            w[t.Col("StiffType")] = "Nonlinear Case";
            w[t.Col("NonlinCase")] = state;
        }

        /// <summary>Design type "Other": automatic design combinations must not pick the new cases up.</summary>
        static void Design(Table t, string[] w, string[] original)
        {
            if (t.Str(original, "DesignType").Length == 0) return;
            w[t.Col("DesignType")] = "User Defined";
            if (t.Col("UserDesType") >= 0) w[t.Col("UserDesType")] = "Other";
        }

        static void StagedRows(Etabs e, Table t, SetupPlan p, string name, bool pdelta)
        {
            Action<string[]> add = delegate(string[] v)
            {
                string[] common = new string[] { "Name", name, "MassSource", "Previous", "InitialCond", "Unstressed", "NonlinCase", "None",
                    "Duration", "0", "Output", "Yes",
                                                 "GeoNonlin", pdelta ? "P-Delta" : "None", "ResultsType", "End Final Stage", "DesignType",
                                                     "User Defined", "UserDesType", "Other" };
                t.Rows.Add(t.NewRow(common.Concat(v).ToArray()));
            };
            add(new string[] { "Stage", "1", "StageName", "Full stiffness", "Operation", "Add Structure", "ObjectType", "Group", "ObjectName", "All",
                "AgeAtAdd", "0" });
            for (int i = 0; i < p.Sets.Count; i++)
                add(new string[] { "Stage", "1", "StageName", "Full stiffness", "Operation", "Change Modifiers", "ObjectType", "Group", "ObjectName",
                    p.WholeModel ? "All" : GroupName + (i + 1), "ItemType", "Frame", "ItemName", SetName + (i + 1) });
            if (!pdelta) return;
            foreach (KeyValuePair<string, double> q in p.PDeltaLoads)
                add(new string[] { "Stage", "2", "StageName", "Gravity for P-Delta", "Operation", "Load Objects", "ObjectType", "Group", "ObjectName",
                    "All", "ItemType", "Load Pattern", "ItemName", q.Key, "LoadSF", e.Cell(q.Value) });
        }

        /// <summary>null when every new case has its loads and the full-stiffness state, else what is wrong.</summary>
        static string Linked(Etabs e, SetupPlan p)
        {
            ModelInfo m = ModelReader.Read(e);
            foreach (CaseInfo a in p.Copy)
            {
                CaseInfo b = m.Case(OwnName(a.Name));
                if (b == null) return "ETABS did not create the case " + OwnName(a.Name) + ".";
                bool linked = a.Kind == Kind.Spectrum ? b.ModalCase == OwnName(a.ModalCase) && m.Case(b.ModalCase) != null
                    && m.Case(b.ModalCase).StartsFrom.StartsWith(P) : b.StartsFrom.StartsWith(P);
                if (!linked) return b.Name + " did not get the full-stiffness state.";
                if (a.Kind == Kind.Spectrum ? !SameSpectrum(a, b) : !SameLoads(a, b)) return b.Name + " did not get the loads of " + a.Name + ".";
            }
            foreach (CaseInfo a in p.Modal)
            {
                CaseInfo b = m.Case(OwnName(a.Name));
                if (b == null || !b.StartsFrom.StartsWith(P)) return OwnName(a.Name) + " did not get the full-stiffness state.";
            }
            return null;
        }

        /// <summary>Reads the new cases back and makes sure that ETABS has understood them.</summary>
        static void Verify(Etabs e, SetupPlan p)
        {
            string wrong = Linked(e, p);
            if (wrong != null) throw new EtabsException(wrong);
            Table t = e.Show(TStaged);
            foreach (string s in new string[] { p.Plain ? StatePlain : null, p.PDelta ? StatePDelta : null })
            {
                if (s == null) continue;
                int n = t.Rows.Count(r => t.Str(r, "Name") == s && t.Str(r, "Operation").StartsWith("Change", StringComparison.OrdinalIgnoreCase));
                if (n != p.Sets.Count) throw new EtabsException("The staged case " + s + " was not written completely.");
            }
            Table v = e.Show(TSet);
            for (int i = 0; i < p.Sets.Count; i++)
            {
                string[] r = v.Rows.FirstOrDefault(q => v.Str(q, "Name") == SetName + (i + 1));
                if (r == null || Math.Abs(v.Num(r, "AMod") - p.Sets[i].Key[0]) > 1e-6
                    || Math.Abs(v.Num(r, "I3Mod") - p.Sets[i].Key[5]) > 1e-6) throw new EtabsException("A modifier set was not stored with the right values.");
            }
        }

        // ---- removing ---------------------------------------------------------------------------------

        /// <summary>Takes everything Drift Box has added out of the model again. The model is left unlocked and not saved.</summary>
        public static List<string> Remove(Etabs e, Action<string> say)
        {
            List<string> left = new List<string>();
            say("Removing the cases");
            e.M.SetModelIsLocked(false);
            ModelInfo m = ModelReader.Read(e);
            // users of a state first, the state itself last
            foreach (CaseInfo c in m.Cases.Where(q => q.Own && !q.IsCombo).OrderBy(q => q.Kind == Kind.Staged ? 2 : q.Kind == Kind.Modal ? 1 : 0))
                if (e.M.LoadCases.Delete(c.Name) != 0) left.Add("load case " + c.Name);
            int n = 0;
            string[] names = null;
            e.M.GroupDef.GetNameList(ref n, ref names);
            foreach (string g in (names ?? new string[0]).Where(q => q.StartsWith(GroupName))) if (e.M.GroupDef.Delete(g) != 0) left.Add("group "
                + g);
            Table sets = e.ForEditing(TSet);
            if (sets.Rows.Any(r => sets.Str(r, "Name").StartsWith(SetName)))
            {
                if (MissingSections(e).Count > 0)
                    left.Add("the frame modifier set " + SetName + "1 (Define > Named Assignment Sets); no load case uses it");
                else { sets.Rows.RemoveAll(r => sets.Str(r, "Name").StartsWith(SetName)); e.Import(new List<Table> { sets }); }
            }
            return left;
        }

        // ---- scale factors of spectrum cases -------------------------------------------------------------

        /// <summary>Writes a new scale factor into a spectrum case; all its horizontal loads change in the same proportion.</summary>
        public static void WriteFactor(Etabs e, string name, double ratio)
        {
            int n = 0;
            string[] dir = null, fn = null, sys = null;
            double[] sf = null, ang = null;
            cCaseResponseSpectrum c = e.M.LoadCases.ResponseSpectrum;
            if (c.GetLoads(name, ref n, ref dir, ref fn, ref sf, ref sys, ref ang) != 0
                || n == 0) throw new EtabsException("The loads of " + name + " could not be read.");
            for (int i = 0; i < n; i++) if (dir[i] != "U3") sf[i] *= ratio;
            if (c.SetLoads(name, n, ref dir, ref fn, ref sf, ref sys,
                ref ang) != 0) throw new EtabsException("ETABS did not accept the new factor of " + name + ".");
        }
    }
}
