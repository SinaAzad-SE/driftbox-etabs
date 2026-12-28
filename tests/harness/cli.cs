// cli.exe PID command [key=value ...] : the Drift Box engine without its window, for the tests
//
//   info                          what the model reader sees
//   check use=A;B code=ID ...     the check, as tab-separated text
//   setup use=A;B                 adds the full-stiffness cases
//   state                         state of these cases
//   remove                        takes them out
//   factor name=RSX ratio=1.1     writes a scale factor
//   run, design, unlock, method   the steps of ETABS between two checks
//   open, save, export file=...   files

using System;
using System.Linq;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using DriftBox;
using System.Diagnostics;
using ETABSv1;
static class Cli
{
    static CultureInfo C = CultureInfo.InvariantCulture;
    static string F(double v)
    {
        return double.IsNaN(v)?"nan":v.ToString("G10", C);
    }
    static Dictionary<string, string> A = new Dictionary<string, string>();
    static string S(string k, string d)
    {
        string v;
        return A.TryGetValue(k, out v)?v:d;
    }
    static double D(string k, double d)
    {
        string v;
        return A.TryGetValue(k, out v)?double.Parse(v, C):d;
    }
    static string[] L(string k)
    {
        return S(k, "").Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries);
    }
    static Options Opt(ModelInfo m)
    {
        var o = new Options();
        o.Code = SeismicCode.Find(S("code", "ASCE716"));
        o.LimitRow = (int)D("row", o.Code.Limits.DefaultRow);
        o.LimitCol = (int)D("col", o.Code.Limits.DefaultCol);
        foreach (bool x in new[] { true, false })
        {
            var d = o.Dir(x);
            string s = x?"x":"y";
            d.R = D("R"+s, D("R", 8));
            d.Cd = D("Cd"+s, D("Cd", 5.5));
            d.Ie = D("Ie", 1);
            d.Rho = D("rho"+s, 1);
            d.MomentFramesOnly = d.Rho>1;
            d.Nu = D("nu", 0.5);
        }
        foreach (var q in S("use", "") == "*"?m.Cases.Where(z => z.IsLateral && !z.IsCombo
            && z.Done).Select(z => z.Name).ToArray():L("use")) o.Use.Add(q);
        o.BaseStory = S("base", "");
        foreach (var q in L("skip")) o.Skip.Add(q);
        o.Category = S("sdc", "D");
        o.Place = S("place", "code") == "edge"?Place.Edge:S("place", "code") == "center"?Place.Center:Place.ByCode;
        o.S1 = D("S1", double.NaN);
        o.ForceShare = D("share", 1);
        foreach (var q in L("sf0"))
        {
            var z = q.Split(':');
            o.BaseFactor[z[0]] = double.Parse(z[1], C);
        }
        o.WindLimit = D("wind", 400);
        o.AmplifyPDelta = S("pd", "1") == "1";
        o.NonParallel = S("nonpar", "0") == "1";
        if (A.ContainsKey("grav")) foreach (var q in L("grav"))
        {
            int k = q.LastIndexOf(':');
            o.Gravity[q.Substring(0, k)] = double.Parse(q.Substring(k+1), C);
        }
        else foreach (var p in m.PatternType) if (p.Value == eLoadPatternType.Dead || p.Value == eLoadPatternType.SuperDead) o.Gravity[p.Key] = 1;
        else if (p.Value == eLoadPatternType.Live || p.Value == eLoadPatternType.ReduceLive) o.Gravity[p.Key] = 0.5;
        o.StaticForceX = S("sfx", "");
        o.StaticForceY = S("sfy", "");
        o.StaticDriftX = S("sdx", "");
        o.StaticDriftY = S("sdy", "");
        return o;
    }
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)] static int Go(string[] a)
    {
        Etabs e = Etabs.Attach(int.Parse(a[0]));
        string cmd = a[1];
        foreach (var q in a.Skip(2))
        {
            int k = q.IndexOf('=');
            A[q.Substring(0, k)] = q.Substring(k+1);
        }
        var w = Stopwatch.StartNew();
        var P = Console.Out;
        if (cmd == "open")
        {
            P.WriteLine("open "+e.M.File.OpenFile(Path.GetFullPath(S("file", ""))));
            return 0;
        }
        if (cmd == "save")
        {
            P.WriteLine("save "+e.M.File.Save(Path.GetFullPath(S("file", ""))));
            return 0;
        }
        if (cmd == "export")
        {
            P.WriteLine("export "+e.M.File.ExportFile(Path.GetFullPath(S("file", "")), eFileTypeIO.TextFile));
            return 0;
        }
        if (cmd == "run")
        {
            P.WriteLine("run "+e.M.Analyze.RunAnalysis()+" "+w.Elapsed.TotalSeconds.ToString("0.0", C)+" s");
            return 0;
        }
        if (cmd == "design")
        {
            P.WriteLine("design "+e.M.DesignSteel.StartDesign());
            return 0;
        }
        if (cmd == "method")
        {
            // Stiffness Reduction Method of the steel preferences: 1 tau-b variable, 2 tau-b fixed, 3 No Modification
            e.M.SetModelIsLocked(false);
            P.WriteLine("method "+e.M.DesignSteel.AISC360_16.SetPreference(14, (int)D("value", 1)));
            return 0;
        }
        if (cmd == "unlock")
        {
            P.WriteLine("unlock "+e.M.SetModelIsLocked(false));
            return 0;
        }
        ModelInfo m = ModelReader.Read(e, S("tower", ""));
        double tRead = w.Elapsed.TotalSeconds;
        if (cmd == "info")
        {
            P.WriteLine("path\t"+m.Path+"\nlocked\t"+m.Locked+"\nbase\t"+m.BaseName+"\t"+F(m.BaseElev)+"\npdelta\t"+m.PDeltaMethod+"\t"+string.Join("; ", m.PDeltaLoads.Select(q => q.Key+" "+F(q.Value)))+"\nsteel\t"+m.SteelCode+"\t"+m.AnalysisMethod+"\t"+m.Reduction+"\ntowers\t"+m.Towers.Count);
            foreach (var s in m.Stories) P.WriteLine("story\t"+s.Name+"\t"+F(s.Elev)+"\t"+F(s.H)+"\t"+F(s.Mass));
            foreach (var c in m.Cases.Where(q => q.IsLateral
                && !q.IsCombo)) P.WriteLine("case\t"+c.Name+"\t"+c.Kind+"\tX"+(c.ActsX?1:0)+"Y"+(c.ActsY?1:0)+"\tdone "+c.Done+"\tstiff "+c.Stiffness+" "+c.StartsFrom+"\tmodal "+c.ModalCase+" "+c.ModalCombo+"/"+c.DirCombo+"\tecc "+F(c.Ecc)+"\tpd "+m.SeesPDelta(c)+"\t"+string.Join("; ", c.Patterns.Select(q => F(q.Value)+" "+q.Key).Concat(c.Spectra.Select(q => q.Dir+" "+q.Function+" "+F(q.Factor)+" "+F(q.Angle)))));
            P.WriteLine("combos\t"+m.Cases.Count(q => q.IsCombo));
            P.WriteLine("time\t"+F(tRead));
            return 0;
        }
        if (cmd == "state")
        {
            var s = Setup.State(e, m);
            P.WriteLine("exists\t"+s.Exists+"\nok\t"+s.Ok+"\n"+string.Join("\n", s.Outdated.Select(q => "old\t"+q)));
            return 0;
        }
        if (cmd == "setup")
        {
            var use = L("use");
            var p = Setup.Plan(e, m, m.Cases.Where(q => use.Contains(q.Name)).ToList());
            P.WriteLine("sets\t"+p.Sets.Count+"\t"+string.Join(" | ",
                p.Sets.Select(q => q.Value.Count+" x "+string.Join(",",
                q.Key.Select(z => F(z)))))+"\nplain\t"+p.Plain+"\npdelta\t"+p.PDelta+"\t"+string.Join("; ",
                p.PDeltaLoads.Select(q => q.Key+" "+F(q.Value))));
            foreach (var q in p.Warnings) P.WriteLine("warning\t"+q);
            foreach (var q in p.Problems) P.WriteLine("problem\t"+q);
            if (p.Problems.Count>0) return 2;
            Setup.Apply(e, m, p, q => P.WriteLine("..\t"+q+"\t"+F(Math.Round(w.Elapsed.TotalSeconds, 1))));
            P.WriteLine("done\t"+F(Math.Round(w.Elapsed.TotalSeconds, 1)));
            return 0;
        }
        if (cmd == "remove")
        {
            foreach (var q in Setup.Remove(e, q => P.WriteLine("..\t"+q))) P.WriteLine("left\t"+q);
            return 0;
        }
        if (cmd == "roundtrip")
        {
            e.M.SetPresentUnits(eUnits.kN_m_C);
            e.M.SetModelIsLocked(false);
            e.M.Analyze.CreateAnalysisModel();
            var s0 = Setup.Snapshot(e);
            var use = L("use");
            var p = Setup.Plan(e, m, m.Cases.Where(q => use.Contains(q.Name)).ToList());
            foreach (var q in p.Problems) P.WriteLine("problem\t"+q);
            if (p.Problems.Count>0) return 2;
            Setup.Apply(e, m, p, q => { });
            P.WriteLine("applied, sets "+p.Sets.Count);
            foreach (var q in Setup.Remove(e, q => { })) P.WriteLine("left\t"+q);
            e.M.SetPresentUnits(eUnits.kN_m_C);
            var s1 = Setup.Snapshot(e);
            var d = Setup.Differences(s0, s1, null);
            P.WriteLine("tables "+s0.Count+" -> "+s1.Count+", rows "+s0.Values.Sum(q => q.Rows.Count)+" -> "+s1.Values.Sum(q =>
                q.Rows.Count)+", differences "+d.Count);
            foreach (var q in d.Take(10)) P.WriteLine("  "+q);
            foreach (var k in s1) foreach (var r in k.Value.Rows) if (r.Any(z => z != null
                && z.StartsWith("DB_"))) P.WriteLine("  still there: "+k.Key+": "+string.Join(" ", r.Where(z => !string.IsNullOrEmpty(z)).Take(5)));
            return 0;
        }
        if (cmd == "factor")
        {
            Setup.WriteFactor(e, S("name", ""), D("ratio", 1));
            P.WriteLine("ok");
            return 0;
        }
        if (cmd == "check")
        {
            var g = Geometry.Read(e, m);
            double t1 = w.Elapsed.TotalSeconds;
            var c = Checker.Run(e, m, g, Opt(m));
            double t2 = w.Elapsed.TotalSeconds;
            foreach (var d in new[] { c.X, c.Y, c.WindX, c.WindY })
            {
                string t = (d.Wind?"W":"E")+d.Name;
                P.WriteLine("dir\t"+t+"\t"+d.Checked+"\tedge "+d.UseEdge+"\ttir "+F(d.TirMax)+"\t"+d.TirStory+"\tplain "+(d.Plain == null?"-":d.Plain.Title)+"\tpd "+d.PDeltaInAnalysis+"\t"+d.WhyNot);
                foreach (var l in d.Lines) P.WriteLine(string.Join("\t", "line", t, l.S.Name, F(l.Edge), F(l.Center), F(l.Elastic), F(l.Amp),
                    F(l.Other), F(l.PDelta), F(l.Design), F(l.Limit), F(l.Ratio), l.From == null?"-":l.From.Title, l.At == null?"-":l.At.J.Label,
                    F(l.Theta), F(l.ThetaMax), F(l.Tir), F(l.Ax), F(l.Above), F(l.Stiffness), F(l.Gap)));
            }
            foreach (var s in c.Scales) P.WriteLine(string.Join("\t", "scale", s.Case.Name, s.X?"X":"Y", F(s.V), F(s.FactorNow), F(s.FactorBase),
                F(s.StaticForce), s.StaticForceFrom, F(s.FactorNew), F(s.StaticDrift), s.StaticDriftFrom, F(s.DriftOnResults), s.DriftWhy));
            foreach (var s in c.Modal) P.WriteLine(string.Join("\t", "modal", s.Case, s.Modes, F(s.X), F(s.Y), F(s.T1), F(s.T1x), F(s.T1y)));
            foreach (var q in c.Periods) P.WriteLine(string.Join("\t", "period", q.Pattern, q.X ? "X" : "Y", F(q.TUsed), F(q.TReal), F(q.VRatio),
                "known "+q.Known, "modes "+q.ByModes));
                P.WriteLine("weight\t"+F(c.Weight));
            P.WriteLine("reduction\t"+c.Reduction.Known+"\t"+c.Reduction.Reduced+"\t"+c.Reduction.Elements+"\t"+F(c.Reduction.Smallest));
            foreach (var f in c.Findings) P.WriteLine("note\t"+f.Level+"\t"+f.Id+"\t"+f.Title+"\t"+f.Text+"\t"+f.Clause);
            if (A.ContainsKey("steps")) foreach (var r in c.Steps) for (int i = 0; i<m.Stories.Count;
                i++) P.WriteLine(string.Join("\t", "step", r.Case.Name, r.Step, r.StepText, m.Stories[i].Name, r.X[i] == null?"nan":F(r.X[i].Max),
                r.X[i] == null?"nan":F(r.X[i].Avg), F(r.CmX[i]), r.Y[i] == null?"nan":F(r.Y[i].Max), r.Y[i] == null?"nan":F(r.Y[i].Avg), F(r.CmY[i]),
                F(r.Vx[i]), F(r.Vy[i]), (r.ActsX?"X":"")+(r.ActsY?"Y":"")));
            P.WriteLine("time\tread "+F(Math.Round(tRead, 2))+" geometry "+F(Math.Round(t1-tRead, 2))+" check "+F(Math.Round(t2-t1, 2)));
            return 0;
        }
        P.WriteLine("unknown command");
        return 1;
    }
    static int Main(string[] a)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Etabs.HookApiAssembly(int.Parse(a[0]));
        try
        {
            return Go(a);
        }
        catch (EtabsException ex)
        {
            Console.WriteLine("STOP\t"+ex.Message);
            return 3;
        }
    }
}
