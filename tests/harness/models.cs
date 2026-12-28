// models.exe PID OUTDIR MODEL [MODEL ...]
// Builds the test models from nothing in the running ETABS with this process id:
// S3D steel, 5 stories; S3T the same with torsion; S3E and S3I the same with the automatic loads of Eurocode 8 and IS 1893; S3M steel and
// concrete members with own modifiers; C3D concrete with basement, penthouse and names in Persian; Y2D a frame in the YZ plane.
// The others are in models_odd.cs and models_showcase.cs.
using System;
using System.Linq;
using System.Collections.Generic;
using ETABSv1;
partial class Models
{
    static cSapModel S;
    const double G = 9.80665;
    static string S1 = "0.6";
    static void Ok(string w, int r)
    {
        if (r != 0) Console.WriteLine("  !! "+w+" -> "+r);
    }
    static void Table(string key, string[] f, params string[][] rows)
    {
        int v = 0;
        string[] fk = f;
        string[] d = rows.SelectMany(q => q).ToArray();
        Ok("set "+key, S.DatabaseTables.SetTableForEditingArray(key, ref v, ref fk, rows.Length, ref d));
        int a = 0, b = 0, c = 0, i = 0;
        string log = "";
        int r = S.DatabaseTables.ApplyEditedTables(true, ref a, ref b, ref c, ref i, ref log);
        if (r != 0 || a+b+c>0)
        {
            Console.WriteLine("  table "+key+": code "+r+" fatal "+a+" err "+b+" warn "+c+" "+log);
            S.DatabaseTables.CancelTableEditing();
        }
    }
    static void Sec(string s, string mat)
    {
        int n = 0;
        string[] nm = null;
        S.PropFrame.GetNameList(ref n, ref nm);
        if (nm == null || !nm.Contains(s)) Ok("sec "+s, S.PropFrame.ImportProp(s, mat, "AISC15.xml", s));
    }
    static string Fr(double x1, double y1, double z1, double x2, double y2, double z2, string s)
    {
        string n = "";
        Ok("frame", S.FrameObj.AddByCoord(x1, y1, z1, x2, y2, z2, ref n, s, "", "Global"));
        return n;
    }
    static void Pin(string n, bool i, bool j, bool minor)
    {
        bool[] ii = { false, false, false, false, minor && i, i }, jj = { false, false, false, false, minor && j, j };
        double[] a = new double[6], b = new double[6];
        Ok("release", S.FrameObj.SetReleases(n, ref ii, ref jj, ref a, ref b));
    }
    static void Area(double x1, double y1, double x2, double y2, double z, string prop, string dia, params KeyValuePair<string, double>[] q)
    {
        double[] x = { x1, x2, x2, x1 }, y = { y1, y1, y2, y2 }, zz = { z, z, z, z };
        string n = "";
        Ok("area", S.AreaObj.AddByCoord(4, ref x, ref y, ref zz, ref n, prop));
        if (dia != null) Ok("dia", S.AreaObj.SetDiaphragm(n, dia));
        foreach (var p in q) Ok("load", S.AreaObj.SetLoadUniform(n, p.Key, p.Value, 10));
    }
    static void Wall(double x1, double y1, double x2, double y2, double z1, double z2, string prop)
    {
        double[] x = { x1, x2, x2, x1 }, y = { y1, y2, y2, y1 }, z = { z1, z1, z2, z2 };
        string n = "";
        Ok("wall", S.AreaObj.AddByCoord(4, ref x, ref y, ref z, ref n, prop));
    }
    static KeyValuePair<string, double> L(string p, double v)
    {
        return new KeyValuePair<string, double>(p, v);
    }
    static void Stories(double zb, string[] n, double[] h)
    {
        int k = n.Length;
        bool[] m = Enumerable.Repeat(true, k).ToArray(), sp = new bool[k];
        string[] sim = Enumerable.Repeat("", k).ToArray();
        double[] sh = new double[k];
        int[] c = Enumerable.Range(1, k).Select(q => q*30000).ToArray();
        Ok("stories", S.Story.SetStories_2(zb, k, ref n, ref h, ref m, ref sim, ref sp, ref sh, ref c));
    }
    static void Base(double zb)
    {
        int n = 0;
        string[] p = null;
        S.PointObj.GetNameList(ref n, ref p);
        foreach (var q in p)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(q, ref x, ref y, ref z);
            if (Math.Abs(z-zb)<1e-6)
            {
                bool[] r = { true, true, true, true, true, true };
                S.PointObj.SetRestraint(q, ref r);
            }
        }
    }
    static void Rs(string n, string dir, string fn, double sf, double ecc)
    {
        var c = S.LoadCases.ResponseSpectrum;
        Ok("rs "+n, c.SetCase(n));
        string[] ln = { dir }, f = { fn }, cs = { "Global" };
        double[] s = { sf }, an = { 0 };
        Ok("rs loads", c.SetLoads(n, 1, ref ln, ref f, ref s, ref cs, ref an));
        if (ecc>0) Ok("rs ecc", c.SetEccentricity(n, ecc));
    }
    static void Mass(params KeyValuePair<string, double>[] q)
    {
        bool a = false, b = false, c = true;
        string[] p = q.Select(z => z.Key).ToArray();
        double[] f = q.Select(z => z.Value).ToArray();
        Ok("mass", S.PropMaterial.SetMassSource_1(ref a, ref b, ref c, p.Length, ref p, ref f));
    }
    // the default of the ETABS window for new linear cases: "use preset P-Delta settings"
    static void PresetPDelta(params string[] cases)
    {
        int v = 0, n = 0;
        string[] f = null, d = null;
        string k = "Load Case Definitions - Linear Static";
        S.DatabaseTables.GetTableForEditingArray(k, "", ref v, ref f, ref n, ref d);
        int w = f.Length, cn = Array.IndexOf(f, "Name"), cs = Array.IndexOf(f, "StiffType"), cz = Array.IndexOf(f, "NonlinCase");
        var rows = Enumerable.Range(0, n).Select(i => d.Skip(i*w).Take(w).Select(q => q??"").ToArray()).ToArray();
        foreach (var r in rows) if (cases.Contains(r[cn]) && r[cs] != "")
        {
            r[cs] = "P-Delta";
            r[cz] = "";
        }
        Table(k, f, rows);
    }
    static void Asce(string[][] rows)
    {
        Table("Load Pattern Definitions - Auto Seismic - ASCE 7-16",
            new[] { "Name", "IsAuto", "XDir", "XDirPlusE", "XDirMinusE", "YDir", "YDirPlusE", "YDirMinusE", "EccRatio", "TopStory", "BotStory",
            "PeriodType", "CtAndX", "UserT", "Ss", "S1", "TL", "SiteClass", "Fa", "Fv", "R", "Omega", "Cd", "I" }, rows);
    }
    // both have a period from the program; in X it lies on another branch of the spectrum than in Y
    static void OtherCode(bool eurocode)
    {
        string[] f = { "Name", "IsAuto", "XDir", "XDirPlusE", "XDirMinusE", "YDir", "YDirPlusE", "YDirMinusE", "EccRatio", "TopStory", "BotStory",
            "PeriodType", "Ct" };
        Func<string, bool, string[], string[]> r = (n, x, z) => new[] { n, "No", x?"Yes":"No", x?"Yes":"No", x?"Yes":"No", x?"No":"Yes",
            x?"No":"Yes", x?"No":"Yes", "0.05", "Roof", "Base", "Program Calculated", "0.085" }.Concat(z).ToArray();
        string[] ec = { "Other", "0.35", "1.15", "0.2", "0.6", "1.5", "0.1", "4", "0.85" };
        if (eurocode) Table("Load Pattern Definitions - Auto Seismic - Eurocode8 2004",
            f.Concat(new[] { "Country", "Ag", "S", "Tb", "Tc", "Td", "Beta", "q", "Lambda" }).ToArray(),
            r("EQX", true, ec), r("EQY", false, ec), r("EQX-D", true, ec), r("EQY-D", false, ec));
        else Table("Load Pattern Definitions - Auto Seismic - IS 1893 2016", f.Concat(new[] { "Z", "SiteType", "I", "R" }).ToArray(),
            r("EQX", true, new[] { "0.36", "II", "1.2", "5" }), r("EQY", false, new[] { "0.36", "II", "1.2", "4" }),
            r("EQX-D", true, new[] { "0.36", "II", "1.2", "5" }), r("EQY-D", false, new[] { "0.36", "II", "1.2", "4" }));
    }
    static void Steel3D(string file, bool torsion, bool mixed = false, string code = "")
    {
        Ok("new", S.InitializeNewModel(eUnits.kN_m_C));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(eUnits.kN_m_C);
        string[] sn = { "L1", "L2", "L3", "L4", "Roof" };
        double[] h = { 4.5, 3.6, 3.6, 3.6, 3.6 };
        Stories(0, sn, h);
        string st = "";
        Ok("mat", S.PropMaterial.AddMaterial(ref st, eMatType.Steel, "United States", "ASTM A992", "Grade 50"));
        string co = "";
        S.PropMaterial.AddMaterial(ref co, eMatType.Concrete, "United States", "Customary", "f'c 4000 psi");
        foreach (var s in new[] { "W14X176", "W14X132", "W24X76", "W21X57", "W18X40", "HSS8X8X1/2" }) Sec(s, st);
        Ok("slab", S.PropArea.SetSlab("SLAB12", eSlabType.Slab, eShellType.Membrane, co, 0.12));
        S.Diaphragm.SetDiaphragm("D1", false);
        S.LoadPatterns.Add("SDL", eLoadPatternType.SuperDead, 0, true);
        double[] X = { 0, 8, 16, 24 }, Y = { 0, 6, 12, 18 };
        double z0 = 0;
        for (int i = 0; i<5; i++)
        {
            double z1 = z0+h[i];
            string col = i<3?"W14X176":"W14X132", bx = i<3?"W24X76":"W21X57";
            foreach (var x in X) foreach (var y in Y) Fr(x, y, z0, x, y, z1, col);
            foreach (var y in Y) for (int k = 0; k<3; k++) Fr(X[k], y, z1, X[k+1], y, z1, bx);
            foreach (var x in X) for (int k = 0; k<3; k++) Pin(Fr(x, Y[k], z1, x, Y[k+1], z1, "W18X40"), true, true, false);
            foreach (var x in new[] { 0.0, 24.0 })
            {
                Pin(Fr(x, 6, z0, x, 12, z1, "HSS8X8X1/2"), true, true, true);
            }
            if (torsion) Pin(Fr(8, 0, z0, 16, 0, z1, "HSS8X8X1/2"), true, true, true);
            for (int a = 0; a<3; a++) for (int b = 0; b<3; b++) Area(X[a], Y[b], X[a+1], Y[b+1], z1, "SLAB12", "D1", L("SDL", 3.5), L("Live", 2.0));
            z0 = z1;
        }
        Base(0);
        Mass(L("Dead", 1), L("SDL", 1), L("Live", 0.2));
        foreach (var p in new[] { "EQX", "EQY" }) Ok("pat", S.LoadPatterns.Add(p, eLoadPatternType.Quake, 0, true));
        foreach (var p in new[] { "EQX-D", "EQY-D" }) Ok("pat", S.LoadPatterns.Add(p, (eLoadPatternType)61, 0, true));
        Func<string, bool, string, string, string, string[]> q = (n, x, R, Om, Cd) =>
            new[] { n, "No", x?"Yes":"No", x?"Yes":"No", x?"Yes":"No", x?"No":"Yes", x?"No":"Yes", x?"No":"Yes", "0.05", "Roof", "Base",
            "Program Calculated", "0.028; 0.8", "", "1.5", S1, "8", "D", "1", "1.7", R, Om, Cd, "1" };
        if (mixed) Coefficients();
        else if (code != "") OtherCode(code == "EC8");
        else Asce(new[] { q("EQX", true, "8", "3", "5.5"), q("EQY", false, "6", "2", "5"), q("EQX-D", true, "8", "3", "5.5"),
            q("EQY-D", false, "6", "2", "5") });
        Table("Functions - Response Spectrum - ASCE7-16", new[] { "Name", "Ss", "S1", "TL", "SiteClass", "Fa", "Fv", "DampRatio" },
            new[] { "ASCE716", "1.5", S1, "8", "D", "1", "1.7", "0.05" });
        Rs("RSX", "U1", "ASCE716", G/8, 0.05);
        Rs("RSY", "U2", "ASCE716", G/6, 0.05);
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 15, 1));
        Table("P-Delta Option Definition", new[] { "AutoMethod", "LoadPattern", "ScaleFactor", "RelConTol" },
            new[] { "Iterative Based on Loads", "Dead", "1.2", "0.0001" }, new[] { "Iterative Based on Loads", "SDL", "1.2", "0.0001" },
            new[] { "Iterative Based on Loads", "Live", "0.5", "0.0001" });
        PresetPDelta("EQX-D", "EQY-D");
        foreach (var c in new[] { "U1", "U2", "U3" }) S.RespCombo.Add(c, 0);
        Action<string, string, double> cb = (c, n, f) =>
        {
            var t = eCNameType.LoadCase;
            Ok("combo", S.RespCombo.SetCaseList(c, ref t, n, f));
        };
        foreach (var c in new[] { "U1", "U2", "U3" })
        {
            cb(c, "Dead", 1.2);
            cb(c, "SDL", 1.2);
        }
        cb("U1", "Live", 1.6);
        cb("U2", "Live", 0.5);
        cb("U2", "EQX", 1);
        cb("U3", "Live", 0.5);
        cb("U3", "EQY", 1);
        foreach (var c in new[] { "U4", "U5" })
        {
            S.RespCombo.Add(c, 0);
            cb(c, "Dead", 1.2);
            cb(c, "SDL", 1.2);
            cb(c, "Live", 0.5);
        }
        cb("U4", "RSX", 1);
        cb("U5", "RSY", 1);
        Ok("code", S.DesignSteel.SetCode("AISC 360-16"));
        foreach (var c in new[] { "U1", "U2", "U3" }) Ok("strength", S.DesignSteel.SetComboStrength(c, true));
        foreach (var p in new[] { new[] { 2, 1 }, new[] { 3, 4 }, new[] { 12, 1 }, new[] { 13, 1 }, new[] { 14, 1 } }) Ok("pref "+p[0],
            S.DesignSteel.AISC360_16.SetPreference(p[0], p[1]));
        if (mixed) Mixed();
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved "+file);
    }
    // own modifiers of the user on some steel members, and concrete columns in the same model; loads that do not depend on the period
    static void Coefficients()
    {
        Func<string, bool, string[]> r = (n, x) => new[] { n, "No", x?"Yes":"No", x?"Yes":"No", x?"Yes":"No", x?"No":"Yes", x?"No":"Yes",
            x?"No":"Yes", "0.05", "Roof", "Base", "0.11", "1.2" };
        Table("Load Pattern Definitions - Auto Seismic - User Coefficient",
            new[] { "Name", "IsAuto", "XDir", "XDirPlusE", "XDirMinusE", "YDir", "YDirPlusE", "YDirMinusE", "EccRatio", "TopStory", "BotStory", "C",
            "K" }, r("EQX", true), r("EQY", false), r("EQX-D", true), r("EQY-D", false));
    }
    static void Mixed()
    {
        int n = 0;
        string[] nm = null;
        S.FrameObj.GetNameList(ref n, ref nm);
        int b = 0, c = 0;
        string co = "C4000Psi";
        int nn = 0;
        string[] mm = null;
        S.PropMaterial.GetNameList(ref nn, ref mm);
        co = mm.First(q => q.ToLower().Contains("4000"));
        Ok("conc", S.PropFrame.SetRectangle("CONC60", co, 0.6, 0.6));
        double[] sec = { 1, 1, 1, 1, 0.7, 0.7, 1, 1 };
        S.PropFrame.SetModifiers("CONC60", ref sec);
        foreach (var f in nm)
        {
            string s = "", a = "";
            S.FrameObj.GetSection(f, ref s, ref a);
            string p1 = "", p2 = "";
            S.FrameObj.GetPoints(f, ref p1, ref p2);
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(p1, ref x, ref y, ref z);
            if (s.StartsWith("W24") && b++<14)
            {
                double[] v = { 1, 1, 1, 1, 1, 0.6, 1, 1 };
                Ok("mod", S.FrameObj.SetModifiers(f, ref v));
            }
            else if (s.StartsWith("W14") && x == 8 && c++<6)
            {
                double[] v = { 0.9, 1, 1, 1, 0.8, 0.85, 1, 1 };
                Ok("mod", S.FrameObj.SetModifiers(f, ref v));
            }
            else if (s.StartsWith("W14") && x == 16)
            {
                Ok("concrete", S.FrameObj.SetSection(f, "CONC60"));
                if (y<7)
                {
                    double[] v = { 1, 1, 1, 1, 0.5, 0.5, 1, 1 };
                    Ok("mod", S.FrameObj.SetModifiers(f, ref v));
                }
            }
        }
        Console.WriteLine("mixed: "+Math.Min(b, 14)+" beams, "+c+" columns with own modifiers");
    }
    static void Concrete3D(string file)
    {
        Ok("new", S.InitializeNewModel(eUnits.N_mm_C));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(eUnits.kN_m_C);
        string[] sn = { "زیرزمین", "همکف", "طبقه ۱", "طبقه ۲", "طبقه ۳", "بام", "خرپشته" };
        double[] h = { 3.2, 4.0, 3.4, 3.4, 3.4, 3.4, 2.6 };
        Stories(-3.2, sn, h);
        string co = "";
        Ok("mat", S.PropMaterial.AddMaterial(ref co, eMatType.Concrete, "United States", "Customary", "f'c 4000 psi"));
        Ok("col", S.PropFrame.SetRectangle("ستون 50", co, 0.5, 0.5));
        Ok("beam", S.PropFrame.SetRectangle("B40x50", co, 0.5, 0.4));
        double[] mc = { 1, 1, 1, 1, 0.7, 0.7, 1, 1 }, mb = { 1, 1, 1, 0.15, 0.35, 0.35, 1, 1 };
        S.PropFrame.SetModifiers("ستون 50", ref mc);
        S.PropFrame.SetModifiers("B40x50", ref mb);
        Ok("slab", S.PropArea.SetSlab("S15", eSlabType.Slab, eShellType.ShellThin, co, 0.15));
        Ok("wall", S.PropArea.SetWall("W25", eWallPropType.Specified, eShellType.ShellThin, co, 0.25));
        double[] mw = { 0.35, 0.35, 0.35, 1, 1, 1, 1, 1, 1, 1 };
        S.PropArea.SetModifiers("W25", ref mw);
        double[] ms = { 1, 1, 1, 0.25, 0.25, 0.25, 1, 1, 1, 1 };
        S.PropArea.SetModifiers("S15", ref ms);
        Ok("dia", S.Diaphragm.SetDiaphragm("SD", true));
        S.LoadPatterns.Add("بار مرده اضافی", eLoadPatternType.SuperDead, 0, true);
        double[] X = { 0, 6, 12, 18, 24 }, Y = { 0, 5.5, 11 };
        double z0 = -3.2;
        for (int i = 0; i<7; i++)
        {
            double z1 = z0+h[i];
            bool pent = i == 6;
            foreach (var x in X) foreach (var y in Y)
            {
                if (pent && !(x <= 6 && y <= 5.5)) continue;
                Fr(x, y, z0, x, y, z1, "ستون 50");
            }
            foreach (var y in Y) for (int k = 0; k<4; k++)
            {
                if (pent && !(k == 0 && y <= 5.5)) continue;
                Fr(X[k], y, z1, X[k+1], y, z1, "B40x50");
            }
            foreach (var x in X) for (int k = 0; k<2; k++)
            {
                if (pent && !(k == 0 && x <= 6)) continue;
                Fr(x, Y[k], z1, x, Y[k+1], z1, "B40x50");
            }
            if (i == 0)
            {
                for (int k = 0; k<4; k++)
                {
                    Wall(X[k], 0, X[k+1], 0, z0, z1, "W25");
                    Wall(X[k], 11, X[k+1], 11, z0, z1, "W25");
                }
                for (int k = 0; k<2; k++)
                {
                    Wall(0, Y[k], 0, Y[k+1], z0, z1, "W25");
                    Wall(24, Y[k], 24, Y[k+1], z0, z1, "W25");
                }
            }
            else if (!pent)
            {
                Wall(0, 0, 6, 0, z0, z1, "W25");
                Wall(0, 0, 0, 5.5, z0, z1, "W25");
            }
            for (int a = 0; a<4; a++) for (int b = 0; b<2; b++)
            {
                if (pent && !(a == 0 && b == 0)) continue;
                Area(X[a], Y[b], X[a+1], Y[b+1], z1, "S15", "SD", L("بار مرده اضافی", 3.0), L("Live", 2.0));
            }
            z0 = z1;
        }
        Base(-3.2);
        Mass(L("Dead", 1), L("بار مرده اضافی", 1), L("Live", 0.2));
        string[] pn = { "زلزله X", "زلزله Y" };
        foreach (var p in pn) Ok("pat", S.LoadPatterns.Add(p, eLoadPatternType.Quake, 0, true));
        Table("Load Pattern Definitions - Auto Seismic - User Coefficient",
            new[] { "Name", "IsAuto", "XDir", "XDirPlusE", "XDirMinusE", "YDir", "YDirPlusE", "YDirMinusE", "EccRatio", "TopStory", "BotStory", "C",
            "K" }, new[] { pn[0], "No", "Yes", "Yes", "Yes", "No", "No", "No", "0.05", "بام", "زیرزمین", "0.12", "1.1" },
            new[] { pn[1], "No", "No", "No", "No", "Yes", "Yes", "Yes", "0.05", "بام", "زیرزمین", "0.12", "1.1" });
        Table("Functions - Response Spectrum - User Defined", new[] { "Name", "Period", "Value", "DampRatio" },
            new[] { "طیف نوع ۳", "0", "1.1", "0.05" }, new[] { "طیف نوع ۳", "0.15", "2.75", "0.05" }, new[] { "طیف نوع ۳", "0.7", "2.75", "0.05" },
            new[] { "طیف نوع ۳", "1", "1.95", "0.05" }, new[] { "طیف نوع ۳", "2", "1.05", "0.05" }, new[] { "طیف نوع ۳", "4", "0.6", "0.05" });
        Rs("طیف X", "U1", "طیف نوع ۳", 0.35*G/5.0, 0.05);
        Rs("طیف Y", "U2", "طیف نوع ۳", 0.35*G/5.0, 0.05);
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 24, 1));
        S.LoadPatterns.Add("WX", eLoadPatternType.Wind, 0, true);
        int n = 0;
        string[] nm = null;
        S.PointObj.GetNameList(ref n, ref nm);
        foreach (var p in nm)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(p, ref x, ref y, ref z);
            if (Math.Abs(x)<1e-6 && z>1)
            {
                double[] f = { 12, 0, 0, 0, 0, 0 };
                S.PointObj.SetLoadForce(p, "WX", ref f);
            }
        }
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved "+file);
    }
    static void Plane2D(string file)
    {
        Ok("new", S.InitializeNewModel(eUnits.kip_in_F));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(eUnits.kip_ft_F);
        string[] sn = { "2", "3", "4", "R" };
        double[] h = { 15, 13, 13, 13 };
        Stories(0, sn, h);
        string st = "";
        S.PropMaterial.AddMaterial(ref st, eMatType.Steel, "United States", "ASTM A992", "Grade 50");
        foreach (var s in new[] { "W14X132", "W24X76" }) Sec(s, st);
        double z0 = 0;
        for (int i = 0; i<4; i++)
        {
            double z1 = z0+h[i];
            foreach (var y in new[] { 0.0, 25, 50 })
            {
                string c = Fr(10, y, z0, 10, y, z1, "W14X132");
                S.FrameObj.SetLocalAxes(c, 90);
            }
            for (int k = 0; k<2; k++)
            {
                string b = Fr(10, 25*k, z1, 10, 25*(k+1), z1, "W24X76");
                Ok("w", S.FrameObj.SetLoadDistributed(b, "Dead", 1, 10, 0, 1, 2.0, 2.0));
                Ok("w", S.FrameObj.SetLoadDistributed(b, "Live", 1, 10, 0, 1, 0.8, 0.8));
            }
            z0 = z1;
        }
        Base(0);
        Mass(L("Dead", 1));
        Ok("pat", S.LoadPatterns.Add("lateral", eLoadPatternType.Quake, 0, true));
        int n = 0;
        string[] nm = null;
        S.PointObj.GetNameList(ref n, ref nm);
        foreach (var p in nm)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(p, ref x, ref y, ref z);
            if (Math.Abs(y)<1e-6 && z>1)
            {
                double[] f = { 0, z/54.0*40, 0, 0, 0, 0 };
                S.PointObj.SetLoadForce(p, "lateral", ref f);
            }
        }
        bool[] dof = { false, true, true, true, false, false };
        Ok("dof", S.Analyze.SetActiveDOF(ref dof));
        Ok("code", S.DesignSteel.SetCode("AISC 360-16"));
        foreach (var p in new[] { new[] { 12, 1 }, new[] { 13, 1 }, new[] { 14, 2 } }) S.DesignSteel.AISC360_16.SetPreference(p[0], p[1]);
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved "+file);
    }
    static void Main(string[] a)
    {
        Console.OutputEncoding = System.Text.Encoding.UTF8;
        cHelper hp = new Helper();
        S = hp.GetObjectProcess("CSI.ETABS.API.ETABSObject", int.Parse(a[0])).SapModel;
        foreach (var m in a.Skip(2))
        {
            var w = System.Diagnostics.Stopwatch.StartNew();
            string f = a[1]+"\\"+m+".EDB";
            if (m == "S3D") Steel3D(f, false);
            else if (m == "S3T") Steel3D(f, true);
            else if (m == "S3E") Steel3D(f, true, false, "EC8");
            else if (m == "S3I") Steel3D(f, true, false, "IS1893");
            else if (m == "S3M") Steel3D(f, true, true);
            else if (m == "C3D") Concrete3D(f);
            else if (m == "Y2D") Plane2D(f);
            else Extra(m, f);
            Console.WriteLine("  "+w.Elapsed.TotalSeconds.ToString("0.0")+" s");
        }
    }
}
