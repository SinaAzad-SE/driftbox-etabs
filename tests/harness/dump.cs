// dump.exe PID OUTDIR [run] [design] [unlock] [open=FILE] [save=FILE] ... then writes every raw result ETABS has, as TSV files, for the independent
// checks in Python
using System;
using System.Linq;
using System.Collections.Generic;
using System.IO;
using System.Text;
using ETABSv1;
using System.Diagnostics;
using System.Globalization;
class D
{
    static cSapModel S;
    static string O;
    static CultureInfo C = CultureInfo.InvariantCulture;
    static string F(double v)
    {
        return v.ToString("R", C);
    }
    static void W(string f, IEnumerable<string> l)
    {
        File.WriteAllLines(Path.Combine(O, f), l, new UTF8Encoding(false));
    }
    static void Tab(string key, string file)
    {
        string[] fk = { "" };
        int v = 0, n = 0;
        string[] f = null, d = null;
        int r = S.DatabaseTables.GetTableForDisplayArray(key, ref fk, "", ref v, ref f, ref n, ref d);
        if (f == null)
        {
            File.Delete(Path.Combine(O, file));
            return;
        }
        int m = f.Length;
        var o = new List<string> { string.Join("\t", f) };
        for (int i = 0; i<n; i++) o.Add(string.Join("\t", d.Skip(i*m).Take(m).Select(q => (q??"").Replace("\t", " "))));
        W(file, o);
    }
    static void Main(string[] a)
    {
        Console.OutputEncoding = Encoding.UTF8;
        cHelper h = new Helper();
        S = h.GetObjectProcess("CSI.ETABS.API.ETABSObject", int.Parse(a[0])).SapModel;
        O = a[1];
        var w = Stopwatch.StartNew();
        foreach (var q in a.Skip(2))
        {
            int r = -1;
            w.Restart();
            if (q.StartsWith("open=")) r = S.File.OpenFile(Path.GetFullPath(q.Substring(5)));
            else if (q.StartsWith("save=")) r = S.File.Save(Path.GetFullPath(q.Substring(5)));
            else if (q == "run") r = S.Analyze.RunAnalysis();
            else if (q == "design") r = S.DesignSteel.StartDesign();
            else if (q == "unlock") r = S.SetModelIsLocked(false);
            else if (q == "nodump")
            {
                return;
            }
            Console.WriteLine("{0}: {1} ({2:0.0} s)", q, r, w.Elapsed.TotalSeconds);
        }
        w.Restart();
        S.SetPresentUnits(eUnits.kN_m_C);
        Directory.CreateDirectory(O);
        int n = 0;
        string[] cn = null;
        S.LoadCases.GetNameList(ref n, ref cn);
        int ns = 0;
        string[] sc = null;
        int[] st = null;
        S.Analyze.GetCaseStatus(ref ns, ref sc, ref st);
        var done = new HashSet<string>(Enumerable.Range(0, ns).Where(i => st[i] == 4).Select(i => sc[i]));
        var su = S.Results.Setup;
        su.DeselectAllCasesAndCombosForOutput();
        var use = cn.Where(q => !q.StartsWith("~") && done.Contains(q)).ToArray();
        foreach (var q in use) su.SetCaseSelectedForOutput(q);
        su.SetOptionModeShape(1, 1, true);
        su.SetOptionNLStatic(2);
        su.SetOptionMultiStepStatic(2);
        {
            int m = 0;
            string[] s = null, l = null, nm = null, lc = null, ty = null;
            double[] sn = null, dx = null, dy = null, rx = null, ry = null;
            S.Results.JointDrifts(ref m, ref s, ref l, ref nm, ref lc, ref ty, ref sn, ref dx, ref dy, ref rx, ref ry);
            W("jd.tsv", new[] { "story\tlabel\tname\tcase\ttype\tstep\tdx\tdy\trx\try" }.Concat(Enumerable.Range(0,
                m).Select(i => string.Join("\t", s[i], l[i], nm[i], lc[i], ty[i], F(sn[i]), F(dx[i]), F(dy[i]), F(rx[i]), F(ry[i])))));
        }
        {
            int m = 0;
            string[] s = null, lc = null, ty = null, di = null, la = null;
            double[] sn = null, dr = null, x = null, y = null, z = null;
            S.Results.StoryDrifts(ref m, ref s, ref lc, ref ty, ref sn, ref di, ref dr, ref la, ref x, ref y, ref z);
            W("sd.tsv", new[] { "story\tcase\ttype\tstep\tdir\tdrift\tlabel" }.Concat(Enumerable.Range(0,
                m).Select(i => string.Join("\t", s[i], lc[i], ty[i], F(sn[i]), di[i], F(dr[i]), la[i]))));
        }
        {
            int m = 0;
            string[] ob = null, el = null, lc = null, ty = null;
            double[] sn = null, u1 = null, u2 = null, u3 = null, r1 = null, r2 = null, r3 = null;
            S.Results.JointDispl("All", eItemTypeElm.GroupElm, ref m, ref ob, ref el, ref lc, ref ty, ref sn, ref u1, ref u2, ref u3, ref r1, ref r2,
                ref r3);
            W("u.tsv", new[] { "obj\telm\tcase\ttype\tstep\tux\tuy\tuz\trz" }.Concat(Enumerable.Range(0,
                m).Where(i => !string.IsNullOrEmpty(ob[i])).Select(i => string.Join("\t", ob[i], el[i], lc[i], ty[i], F(sn[i]), F(u1[i]), F(u2[i]),
                F(u3[i]), F(r3[i])))));
        }
        {
            int m = 0;
            string[] lc = null, ty = null;
            double[] sn = null, fx = null, fy = null, fz = null, mx = null, my = null, mz = null;
            double gx = 0, gy = 0, gz = 0;
            S.Results.BaseReact(ref m, ref lc, ref ty, ref sn, ref fx, ref fy, ref fz, ref mx, ref my, ref mz, ref gx, ref gy, ref gz);
            W("base.tsv", new[] { "case\ttype\tstep\tfx\tfy\tfz\tmz" }.Concat(Enumerable.Range(0,
                m).Select(i => string.Join("\t", lc[i], ty[i], F(sn[i]), F(fx[i]), F(fy[i]), F(fz[i]), F(mz[i])))));
        }
        {
            var o = new List<string> { "case\tmode\tperiod" };
            foreach (var q in use)
            {
                eLoadCaseType ct = eLoadCaseType.LinearStatic;
                int z1 = 0, z2 = 0, z3 = 0;
                eLoadPatternType pt = eLoadPatternType.Other;
                S.LoadCases.GetTypeOAPI_1(q, ref ct, ref z1, ref pt, ref z2, ref z3);
                if (ct != eLoadCaseType.Modal) continue;
                su.DeselectAllCasesAndCombosForOutput();
                su.SetCaseSelectedForOutput(q);
                int m = 0;
                string[] lc = null, ty = null;
                double[] sn = null, p = null, fq = null, w2 = null, ev = null;
                S.Results.ModalPeriod(ref m, ref lc, ref ty, ref sn, ref p, ref fq, ref w2, ref ev);
                for (int i = 0; i<m; i++) if (lc[i] == q) o.Add(q+"\t"+F(sn[i])+"\t"+F(p[i]));
            }
            W("per.tsv", o);
            foreach (var q in use) su.SetCaseSelectedForOutput(q);
        }
        {
            int m = 0;
            string[] nm = null;
            S.PointObj.GetNameList(ref m, ref nm);
            var o = new List<string> { "name\tlabel\tstory\tx\ty\tz" };
            if (nm != null) foreach (var q in nm)
            {
                double x = 0, y = 0, z = 0;
                string l = "", s = "";
                S.PointObj.GetCoordCartesian(q, ref x, ref y, ref z);
                S.PointObj.GetLabelFromName(q, ref l, ref s);
                o.Add(string.Join("\t", q, l, s, F(x), F(y), F(z)));
            }
            W("pt.tsv", o);
        }
        {
            // diaphragm of every joint that has one of its own, and of the corners of every floor object
            int m = 0;
            string[] nm = null;
            var o = new List<string> { "name\tdiaphragm" };
            S.PointObj.GetNameList(ref m, ref nm);
            foreach (var q in nm ?? new string[0])
            {
                eDiaphragmOption how = eDiaphragmOption.Disconnect;
                string d = "";
                if (S.PointObj.GetDiaphragm(q, ref how, ref d) == 0 && how == eDiaphragmOption.DefinedDiaphragm
                    && !string.IsNullOrEmpty(d)) o.Add(q+"\t"+d);
            }
            m = 0;
            nm = null;
            S.AreaObj.GetNameList(ref m, ref nm);
            foreach (var q in nm ?? new string[0])
            {
                string d = "";
                int k = 0;
                string[] corner = null;
                if (S.AreaObj.GetDiaphragm(q, ref d) != 0 || string.IsNullOrEmpty(d) || d == "None"
                    || S.AreaObj.GetPoints(q, ref k, ref corner) != 0) continue;
                foreach (var c in corner) o.Add(c+"\t"+d);
            }
            W("dj.tsv", o.Distinct().ToList());
        }
        string[] none = { };
        S.DatabaseTables.SetLoadCasesSelectedForDisplay(ref use);
        S.DatabaseTables.SetLoadCombinationsSelectedForDisplay(ref none);
        var T = new Dictionary<string, string> {
        {
            "Story Forces", "sf"
        }, { "Story Max Over Avg Drifts", "moa" }, { "Story Max Over Avg Displacements", "moad" },
            { "Diaphragm Center Of Mass Displacements", "cmd" }, { "Centers Of Mass And Rigidity", "cm" }, { "Mass Summary by Story", "mass" },
            { "Modal Participating Mass Ratios", "mpm" }, { "Modal Participation Factors", "mpf" }, { "Response Spectrum Modal Info", "rsi" },
            { "Load Case Definitions - Response Spectrum", "rs" }, { "Load Case Definitions - Linear Static", "ls" },
            { "Modal Case Definitions - Eigen", "eig" }, { "Story Definitions", "st" }, { "Story Stiffness", "ks" },
            { "P-Delta Option Definition", "pd" }, { "Load Pattern Definitions - Auto Seismic - ASCE 7-16", "as16" },
            { "Load Pattern Definitions - Auto Seismic - User Coefficient", "asuc" },
            { "Load Pattern Definitions - Auto Seismic - Eurocode8 2004", "asec" },
            { "Load Pattern Definitions - Auto Seismic - IS 1893 2016", "asis" },
            { "Load Pattern Definitions - Auto Seismic - Loads to Stories", "asl" }, { "Diaphragm Max Over Avg Drifts", "dmoa" },
            { "Joint Drifts", "jdt" }, { "Frame Assignments - Property Modifiers", "fam" } };
        foreach (var q in T) Tab(q.Key, "t_"+q.Value+".tsv");
        {
            int m = 0;
            string[] en = null;
            S.LineElm.GetNameList(ref m, ref en);
            var c = new Dictionary<string, int>();
            if (en != null) foreach (var x in en)
            {
                double[] v = null;
                if (S.LineElm.GetModifiers(x, ref v) != 0 || v == null) continue;
                string k = string.Join(",", v.Select(q => Math.Round(q, 4).ToString(C)));
                c[k] = c.ContainsKey(k)?c[k]+1:1;
            }
            W("elm.tsv", c.OrderByDescending(q => q.Value).Select(q => q.Value+"\t"+q.Key));
            Console.WriteLine("element modifiers: "+string.Join(" ; ", c.OrderByDescending(q => q.Value).Take(4).Select(q => q.Value+" x "+q.Key)));
        }
        Console.WriteLine("cases "+use.Length+", dump "+w.Elapsed.TotalSeconds.ToString("0.0")+" s");
    }
}
