// Drift Box - connection to a running ETABS and the table reader.
//
// Everything here goes through the public API (ETABSv1.dll) of the ETABS that is
// already open. The API assembly is not shipped with Drift Box: it is loaded from
// the folder of the running ETABS, so it always has the version of that ETABS.
//
// Written for C# 5, so the compiler that comes with Windows can build it.

using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using ETABSv1;

namespace DriftBox
{
    /// <summary>One ETABS database table held in memory.</summary>
    public class Table
    {
        public string Key;
        public string[] Fields = new string[0];
        public List<string[]> Rows = new List<string[]>();
        Dictionary<string, int> index;

        public int Col(string field)
        {
            if (index == null)
            {
                index = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                // some tables of ETABS have a field without a name
                for (int i = 0; i < Fields.Length; i++) if (Fields[i] != null) index[Fields[i]] = i;
            }
            int k;
            return index.TryGetValue(field, out k) ? k : -1;
        }

        public string Str(string[] row, string field)
        {
            int k = Col(field);
            return k < 0 || row[k] == null ? "" : row[k];
        }

        public double Num(string[] row, string field) { return ParseNumber(Str(row, field)); }

        public string[] NewRow(params string[] fieldThenValue)
        {
            string[] r = new string[Fields.Length];
            for (int i = 0; i + 1 < fieldThenValue.Length; i += 2)
            {
                int k = Col(fieldThenValue[i]);
                if (k >= 0) r[k] = fieldThenValue[i + 1];
            }
            return r;
        }

        /// <summary>Reads a number written by ETABS; NaN when the cell is empty or is text.</summary>
        public static double ParseNumber(string s)
        {
            double v;
            if (string.IsNullOrEmpty(s)) return double.NaN;
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            if (s.IndexOf('.') < 0 && double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v)) return v;
            return double.NaN;
        }
    }

    public class EtabsException : Exception
    {
        public EtabsException(string message) : base(message) { }
    }

    /// <summary>The model in ETABS is no longer the one that was read.</summary>
    public class ModelChanged : EtabsException
    {
        public ModelChanged(string message) : base(message) { }
    }

    public class EtabsProcess
    {
        public int Pid;
        public string Title, Folder;
        public override string ToString() { return Title + "  (" + Pid + ")"; }
    }

    /// <summary>A running ETABS and its open model.</summary>
    public class Etabs
    {
        public const double G = 9.80665;      // m/s2, the value ETABS uses

        public cOAPI Api;
        public cSapModel M;
        public int Pid;
        public string Version = "";

        static string apiFolder;

        // ---- finding ETABS -------------------------------------------------

        public static List<EtabsProcess> Running()
        {
            List<EtabsProcess> list = new List<EtabsProcess>();
            foreach (Process p in Process.GetProcessesByName("ETABS"))
            {
                try
                {
                    list.Add(new EtabsProcess { Pid = p.Id, Title = p.MainWindowTitle.Trim().Length > 0 ? p.MainWindowTitle.Trim() : "ETABS",
                        Folder = Path.GetDirectoryName(p.MainModule.FileName) });
                }
                catch (Exception) { }          // another user's process, or one that is just closing
            }
            return list;
        }

        /// <summary>Makes ETABSv1.dll load from the folder of the running ETABS. Call before any API type is used.</summary>
        public static void HookApiAssembly(int pid)
        {
            try
            {
                Process p = pid > 0 ? Process.GetProcessById(pid) : Process.GetProcessesByName("ETABS").FirstOrDefault();
                if (p != null) apiFolder = Path.GetDirectoryName(p.MainModule.FileName);
            }
            catch (Exception) { }
            AppDomain.CurrentDomain.AssemblyResolve += delegate(object sender, ResolveEventArgs e)
            {
                if (!e.Name.StartsWith("ETABSv1", StringComparison.OrdinalIgnoreCase) || apiFolder == null) return null;
                string file = Path.Combine(apiFolder, "ETABSv1.dll");
                return File.Exists(file) ? Assembly.LoadFrom(file) : null;
            };
        }

        public static Etabs Attach(int pid)
        {
            cHelper helper = new Helper();
            cOAPI api = null;
            try { api = helper.GetObjectProcess("CSI.ETABS.API.ETABSObject", pid); }
            catch (Exception) { }
            if (api == null)
                throw new EtabsException("ETABS is open, but it does not answer. If a dialog is open in ETABS, close it and try again. " +
                                         "If ETABS was started as administrator, start Drift Box the same way.");
            Etabs e = new Etabs { Api = api, M = api.SapModel, Pid = pid };
            double n = 0;
            string v = "";
            e.M.GetVersion(ref v, ref n);
            e.Version = v;
            return e;
        }

        // ---- small helpers ---------------------------------------------------

        public string ModelPath
        {
            get
            {
                string f = M.GetModelFilename(true) ?? "";
                if (f.IndexOf('\\') < 0 && f.IndexOf('/') < 0) return "";         // "(Untitled)": never saved
                // after an import ETABS names its text backup (.$et) until the model is saved again
                string ext = Path.GetExtension(f).ToLowerInvariant();
                if (ext == ".$et" || ext == ".e2k")
                {
                    string edb = Path.ChangeExtension(f, ".EDB");
                    if (File.Exists(edb)) return edb;
                }
                return f;
            }
        }

        public bool Locked { get { return M.GetModelIsLocked(); } }

        /// <summary>Stops when another model has been opened in ETABS since this one was read. Saving would write it over the file of the first
        /// one.</summary>
        public void MustBe(ModelInfo m)
        {
            if (!string.Equals(ModelPath, m.Path, StringComparison.OrdinalIgnoreCase))
                throw new ModelChanged("Another model is open in ETABS now. Press \"Read model again\".");
        }

        /// <summary>Changes when objects, stories or load cases are added or deleted, or when the model is locked or unlocked.</summary>
        public string Fingerprint()
        {
            int ns = 0, nc = 0;
            string[] stories = null, cases = null;
            M.Story.GetNameList(ref ns, ref stories);
            M.LoadCases.GetNameList(ref nc, ref cases);
            return ModelPath + "|" + Locked + "|" + M.PointObj.Count() + "|" + M.FrameObj.Count("All") + "|" + M.AreaObj.Count() + "|"
                + string.Join("|", (stories ?? new string[0]).Concat(cases ?? new string[0]).Where(q => !q.StartsWith("~")));
        }

        public static string N(double v) { return v.ToString("0.############", CultureInfo.InvariantCulture); }

        /// <summary>ETABS writes its tables with a decimal comma, as set in Windows. Found while tables are read for editing.</summary>
        public bool Comma { get; private set; }

        /// <summary>A number for a table that goes back to ETABS, with the decimal sign ETABS uses itself.</summary>
        public string Cell(double v) { return Comma ? N(v).Replace('.', ',') : N(v); }

        /// <summary>Runs an action in kN, m and gives the user's own units back afterwards.</summary>
        public void InMeters(Action work)
        {
            eUnits before = M.GetPresentUnits();
            try { M.SetPresentUnits(eUnits.kN_m_C); work(); }
            finally { M.SetPresentUnits(before); }
        }

        // ---- tables ------------------------------------------------------------

        HashSet<string> known;

        public bool HasTable(string key)
        {
            if (known == null)
            {
                int n = 0;
                string[] k = null, names = null;
                int[] import = null;
                bool[] empty = null;
                M.DatabaseTables.GetAllTables(ref n, ref k, ref names, ref import, ref empty);
                known = new HashSet<string>(k ?? new string[0], StringComparer.OrdinalIgnoreCase);
            }
            return known.Contains(key);
        }

        /// <summary>Reads a table as ETABS shows it. Results are those of the given load cases and combinations.</summary>
        public Table Show(string key, IEnumerable<string> cases, IEnumerable<string> combos)
        {
            Table t = new Table { Key = key };
            if (!HasTable(key)) return t;
            cDatabaseTables db = M.DatabaseTables;
            int nc = 0, nb = 0;
            string[] oldCases = null, oldCombos = null;
            db.GetLoadCasesSelectedForDisplay(ref nc, ref oldCases);
            db.GetLoadCombinationsSelectedForDisplay(ref nb, ref oldCombos);
            bool user = false, allModes = true, allBuck = true;
            double bx = 0, by = 0, bz = 0;
            int m1 = 1, m2 = 1, b1 = 1, b2 = 1, ms = 1, nl = 1, mh = 1, dh = 1, cb = 1;
            db.GetOutputOptionsForDisplay(ref user, ref bx, ref by, ref bz, ref allModes, ref m1, ref m2, ref allBuck, ref b1, ref b2, ref ms, ref nl,
                ref mh, ref dh, ref cb);
            try
            {
                string[] c = (cases ?? new string[0]).ToArray(), b = (combos ?? new string[0]).ToArray();
                db.SetLoadCasesSelectedForDisplay(ref c);
                db.SetLoadCombinationsSelectedForDisplay(ref b);
                // all modes, multi-step static cases step by step, envelopes for everything else
                db.SetOutputOptionsForDisplay(user, bx, by, bz, true, m1, m2, allBuck, b1, b2, 2, 3, 1, 1, 1);
                string[] want = new string[] { "" };
                int version = 0, rows = 0;
                string[] fields = null, data = null;
                db.GetTableForDisplayArray(key, ref want, "", ref version, ref fields, ref rows, ref data);
                Fill(t, fields, rows, data);
            }
            finally
            {
                string[] c = oldCases ?? new string[0], b = oldCombos ?? new string[0];
                db.SetLoadCasesSelectedForDisplay(ref c);
                db.SetLoadCombinationsSelectedForDisplay(ref b);
                db.SetOutputOptionsForDisplay(user, bx, by, bz, allModes, m1, m2, allBuck, b1, b2, ms, nl, mh, dh, cb);
            }
            return t;
        }

        public Table Show(string key) { return Show(key, null, null); }

        /// <summary>
        /// After some tables ("Response Spectrum Modal Info" is one) ETABS returns no joint results through
        /// the API until another result table has been read. This reads a small one.
        /// </summary>
        public void WakeResults(string caseWithResults) { Show("Story Forces", new string[] { caseWithResults }, null); }

        /// <summary>Reads a table in the form ETABS accepts back.</summary>
        public Table ForEditing(string key)
        {
            Table t = new Table { Key = key };
            int version = 0, rows = 0;
            string[] fields = null, data = null;
            M.DatabaseTables.GetTableForEditingArray(key, "", ref version, ref fields, ref rows, ref data);
            Fill(t, fields, rows, data);
            if (!Comma && key.StartsWith("Story Definitions"))
                Comma = t.Rows.Any(r => t.Str(r, "Height").IndexOf(',') >= 0) && !t.Rows.Any(r => t.Str(r, "Height").IndexOf('.') >= 0);
            return t;
        }

        static void Fill(Table t, string[] fields, int rows, string[] data)
        {
            if (fields == null) return;
            t.Fields = fields;
            int w = fields.Length;
            for (int i = 0; i < rows && data != null && (i + 1) * w <= data.Length; i++)
            {
                string[] r = new string[w];
                Array.Copy(data, i * w, r, 0, w);
                t.Rows.Add(r);
            }
        }

        /// <summary>The error and warning messages of an import log, without its long header.</summary>
        static string Messages(string log)
        {
            List<string> keep = new List<string>();
            bool on = false;
            foreach (string s in log.Replace("\r", "").Split('\n'))
            {
                if (s.StartsWith("***") && s.Contains("Message")) { on = true; continue; }
                if (s.Trim().Length == 0) on = false;
                else if (on) keep.Add(s.Trim());
            }
            return keep.Count > 0 ? string.Join("\r\n", keep.Take(12)) : log.Trim();
        }

        /// <summary>
        /// Sends complete tables back to ETABS in one import. ETABS replaces the whole table, so
        /// every table must hold all rows of the model, not only the new ones.
        /// </summary>
        public void Import(List<Table> tables)
        {
            cDatabaseTables db = M.DatabaseTables;
            foreach (Table t in tables)
            {
                int version = 0;
                string[] fields = t.Fields;
                string[] data = t.Rows.SelectMany(r => r).Select(s => s ?? "").ToArray();
                int r1 = db.SetTableForEditingArray(t.Key, ref version, ref fields, t.Rows.Count, ref data);
                if (r1 != 0)
                {
                    db.CancelTableEditing();
                    throw new EtabsException("ETABS did not accept the table \"" + t.Key + "\" (code " + r1 + ").");
                }
            }
            int fatal = 0, errors = 0, warnings = 0, infos = 0;
            string log = "";
            int r2 = db.ApplyEditedTables(true, ref fatal, ref errors, ref warnings, ref infos, ref log);
            if (r2 != 0 || fatal > 0 || errors > 0)
            {
                db.CancelTableEditing();
                throw new EtabsException("ETABS reported a problem while reading the tables:\r\n"
                    + (string.IsNullOrEmpty(log) ? "code " + r2 : Messages(log)));
            }
        }
    }
}
