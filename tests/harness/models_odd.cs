// The awkward ones: T40 (40 stories, US units, P-Delta from the mass, Ritz modes, very long names), W8 (walls only, time history),
// ONE (one story, punctuation in the names), SPLIT (a sloped site, one inclined column, a landing off the floor), BLANK (nothing in it)
using System;
using System.Linq;
using System.Collections.Generic;
using ETABSv1;
partial class Models
{
    public const string LongX = "Earthquake in the X direction for the drift check of the building, all eccentricities",
        LongY = "Earthquake in the Y direction for the drift check of the building, all eccentricities";
    static void Extra(string m, string f)
    {
        if (Showcase.Contains(m)) Show(m, f);
        else if (m == "T40") Tall(f, 40);
        else if (m == "TW") Towers(f);
        else if (m == "W8") Walls(f);
        else if (m == "ONE") One(f);
        else if (m == "SPLIT") Split(f);
        else if (m == "BLANK")
        {
            Ok("new", S.InitializeNewModel(eUnits.kN_m_C));
            Ok("blank", S.File.NewBlank());
            Ok("save", S.File.Save(f));
        }
        else Console.WriteLine("unknown model "+m);
    }
    static string Steel()
    {
        string st = "";
        Ok("mat", S.PropMaterial.AddMaterial(ref st, eMatType.Steel, "United States", "ASTM A992", "Grade 50"));
        return st;
    }
    static string Conc()
    {
        string co = "";
        Ok("mat", S.PropMaterial.AddMaterial(ref co, eMatType.Concrete, "United States", "Customary", "f'c 4000 psi"));
        return co;
    }
    static void User(double c, double k, string top, string bot, params string[] xy)
    {
        Table("Load Pattern Definitions - Auto Seismic - User Coefficient",
            new[] { "Name", "IsAuto", "XDir", "XDirPlusE", "XDirMinusE", "YDir", "YDirPlusE", "YDirMinusE", "EccRatio", "TopStory", "BotStory", "C",
            "K" }, xy.Select(q => { bool x = q[0] == 'x';
            return new[] { q.Substring(1), "No", x?"Yes":"No", x?"Yes":"No", x?"Yes":"No", x?"No":"Yes", x?"No":"Yes", x?"No":"Yes", "0.05", top, bot,
            D(c), D(k) }; }).ToArray());
    }
    static string D(double v)
    {
        return v.ToString("0.######", System.Globalization.CultureInfo.InvariantCulture);
    }
    static void Tall(string file, int ns)
    {
        Ok("new", S.InitializeNewModel(eUnits.kip_in_F));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(eUnits.kip_ft_F);
        string[] sn = Enumerable.Range(0, ns).Select(i => i == ns-1?"Roof":"Level "+(i+2)).ToArray();
        double[] h = Enumerable.Range(0, ns).Select(i => i == 0?18.0:13.0).ToArray();
        Stories(0, sn, h);
        string st = Steel(), co = Conc();
        foreach (var s in new[] { "W14X730", "W14X426", "W14X211", "W36X150", "W30X99", "HSS16X16X5/8", "W16X31" }) Sec(s, st);
        Ok("slab", S.PropArea.SetSlab("DECK", eSlabType.Slab, eShellType.Membrane, co, 0.4));
        S.Diaphragm.SetDiaphragm("D1", false);
        S.LoadPatterns.Add("Super", eLoadPatternType.SuperDead, 0, true);
        double[] X = { 0, 30, 60, 90 }, Y = { 0, 30, 60 };
        double z0 = 0;
        for (int i = 0; i<ns; i++)
        {
            double z1 = z0+h[i];
            string col = i<14?"W14X730":i<28?"W14X426":"W14X211", bx = i<25?"W36X150":"W30X99";
            foreach (var x in X) foreach (var y in Y) Fr(x, y, z0, x, y, z1, col);
            foreach (var y in Y) for (int k = 0; k<3; k++) Fr(X[k], y, z1, X[k+1], y, z1, bx);
            foreach (var x in X) for (int k = 0; k<2; k++) Fr(x, Y[k], z1, x, Y[k+1], z1, bx);
            foreach (var y in new[] { 0.0, 60 }) Pin(Fr(i%2 == 0?30:60, y, z0, i%2 == 0?60:30, y, z1, "HSS16X16X5/8"), true, true, true);
            foreach (var x in new[] { 0.0, 90 }) Pin(Fr(x, i%2 == 0?0:30, z0, x, i%2 == 0?30:0, z1, "HSS16X16X5/8"), true, true, true);
            for (int a = 0; a<3; a++) for (int b = 0; b<2; b++) Area(X[a], Y[b], X[a+1], Y[b+1], z1, "DECK", "D1", L("Super", 0.03), L("Live", 0.05));
            z0 = z1;
        }
        Base(0);
        Mass(L("Dead", 1), L("Super", 1));
        foreach (var p in new[] { LongX, LongY }) Ok("pat", S.LoadPatterns.Add(p, (eLoadPatternType)61, 0, true));
        foreach (var p in new[] { "EX", "EY" }) Ok("pat", S.LoadPatterns.Add(p, eLoadPatternType.Quake, 0, true));
        User(0.025, 2, "Roof", "Base", "x"+LongX, "y"+LongY);
        Func<string, bool, string[]> q = (n, x) => new[] { n, "No", x?"Yes":"No", x?"Yes":"No", x?"Yes":"No", x?"No":"Yes", x?"No":"Yes",
            x?"No":"Yes", "0.05", "Roof", "Base", "Program Calculated", "0.028; 0.8", "", "1.0", "0.4", "8", "D", "1.1", "1.6", "8", "3", "5.5",
            "1" };
        Asce(new[] { q("EX", true), q("EY", false) });
        Table("Functions - Response Spectrum - ASCE7-16", new[] { "Name", "Ss", "S1", "TL", "SiteClass", "Fa", "Fv", "DampRatio" },
            new[] { "Spec", "1.0", "0.4", "8", "D", "1.1", "1.6", "0.05" });
        Table("P-Delta Option Definition", new[] { "AutoMethod" }, new[] { "Non-iterative Based on Mass" });
        PresetPDelta(LongX, LongY, "EX", "EY");
        Ok("ritz", S.LoadCases.ModalRitz.SetCase("Ritz modes"));
        string[] lt = { "Accel", "Accel" }, ln = { "UX", "UY" };
        int[] rm = { 0, 0 };
        double[] tp = { 99, 99 };
        Ok("ritz loads", S.LoadCases.ModalRitz.SetLoads("Ritz modes", 2, ref lt, ref ln, ref rm, ref tp));
        Ok("ritz n", S.LoadCases.ModalRitz.SetNumberModes("Ritz modes", 30, 1));
        Rs("SPECX", "U1", "Spec", 32.174/8*1.0, 0.05);
        Rs("SPECY", "U2", "Spec", 32.174/8*1.0, 0.05);
        foreach (var c in new[] { "SPECX", "SPECY" }) Ok("rs modal", S.LoadCases.ResponseSpectrum.SetModalCase(c, "Ritz modes"));
        S.LoadPatterns.Add("WindX", eLoadPatternType.Wind, 0, true);
        int np = 0;
        string[] nm = null;
        S.PointObj.GetNameList(ref np, ref nm);
        foreach (var p in nm)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(p, ref x, ref y, ref z);
            if (Math.Abs(x)<1e-6 && z>1)
            {
                double[] f = { 8+z/60, 0, 0, 0, 0, 0 };
                S.PointObj.SetLoadForce(p, "WindX", ref f);
            }
        }
        Ok("code", S.DesignSteel.SetCode("AISC 360-16"));
        foreach (var p in new[] { new[] { 2, 1 }, new[] { 3, 4 }, new[] { 12, 1 }, new[] { 13, 1 },
            new[] { 14, 1 } }) S.DesignSteel.AISC360_16.SetPreference(p[0], p[1]);
        S.RespCombo.Add("1.2D+E", 0);
        var t = eCNameType.LoadCase;
        foreach (var p in new[] { "Dead", "Super" }) S.RespCombo.SetCaseList("1.2D+E", ref t, p, 1.2);
        S.RespCombo.SetCaseList("1.2D+E", ref t, "SPECX", 1);
        S.RespCombo.Add("1.2D+EY", 0);
        foreach (var p in new[] { "Dead", "Super" }) S.RespCombo.SetCaseList("1.2D+EY", ref t, p, 1.2);
        S.RespCombo.SetCaseList("1.2D+EY", ref t, "SPECY", 1);
        foreach (var c in new[] { "1.2D+E", "1.2D+EY" }) S.DesignSteel.SetComboStrength(c, true);
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved "+file);
    }
    static void Frame3(double x0, double y0, int nx, int ny, double b, string[] sn, double[] h, string col, string beam, string slab, string dia)
    {
        double z0 = 0;
        for (int i = 0; i<h.Length; i++)
        {
            double z1 = z0+h[i];
            for (int a = 0; a <= nx; a++) for (int c = 0; c <= ny; c++) Fr(x0+a*b, y0+c*b, z0, x0+a*b, y0+c*b, z1, col);
            for (int c = 0; c <= ny; c++) for (int a = 0; a<nx; a++) Fr(x0+a*b, y0+c*b, z1, x0+(a+1)*b, y0+c*b, z1, beam);
            for (int a = 0; a <= nx; a++) for (int c = 0; c<ny; c++) Fr(x0+a*b, y0+c*b, z1, x0+a*b, y0+(c+1)*b, z1, beam);
            for (int a = 0; a<nx; a++) for (int c = 0; c<ny; c++) Area(x0+a*b, y0+c*b, x0+(a+1)*b, y0+(c+1)*b, z1, slab, dia, L("Live", 2));
            z0 = z1;
        }
    }
    static void Towers(string file)
    {
        Ok("new", S.InitializeNewModel(eUnits.kN_m_C));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(eUnits.kN_m_C);
        string[] a = { "Story1", "Story2", "Story3", "Story4", "Story5" };
        double[] ha = { 4, 3.5, 3.5, 3.5, 3.5 };
        Stories(0, a, ha);
        string co = Conc();
        Ok("col", S.PropFrame.SetRectangle("C50", co, 0.5, 0.5));
        Ok("beam", S.PropFrame.SetRectangle("B40", co, 0.5, 0.4));
        Ok("slab", S.PropArea.SetSlab("S15", eSlabType.Slab, eShellType.Membrane, co, 0.15));
        S.Diaphragm.SetDiaphragm("D1", false);
        S.Diaphragm.SetDiaphragm("D2", false);
        int n = 0;
        string[] nm = null;
        Ok("multi", S.Tower.AllowMultipleTowers(true, "T1", false));
        Ok("names", S.Tower.GetNameList(ref n, ref nm));
        Console.WriteLine("towers "+string.Join(",", nm??new string[0]));
        string first = nm != null && nm.Length>0?nm[0]:"T1";
        Frame3(0, 0, 3, 2, 6, a, ha, "C50", "B40", "S15", "D1");
        Ok("tower 2", S.Tower.AddNewTower("Tower B", 3, 3.0, 4.5));
        S.Tower.GetNameList(ref n, ref nm);
        string second = nm.Last(q => q != first);
        Ok("active", S.Tower.SetActiveTower(second));
        int ns = 0;
        string[] got = null;
        S.Story.GetNameList(ref ns, ref got);
        Console.WriteLine("towers "+string.Join(",", nm)+"; stories of "+second+": "+string.Join(",", got));
        Frame3(40, 0, 2, 2, 5, got, new[] { 4, 3.5, 3.5, 3.5 }, "C50", "B40", "S15", "D2");
        S.Tower.SetActiveTower(first);
        int np = 0;
        string[] pn = null;
        S.PointObj.GetNameList(ref np, ref pn);
        foreach (var q in pn)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(q, ref x, ref y, ref z);
            if (Math.Abs(z)<1e-6)
            {
                bool[] r = { true, true, true, true, true, true };
                S.PointObj.SetRestraint(q, ref r);
            }
        }
        Mass(L("Dead", 1), L("Live", 0.2));
        foreach (var p in new[] { "EX", "EY" }) Ok("pat", S.LoadPatterns.Add(p, eLoadPatternType.Quake, 0, true));
        foreach (var q in pn)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(q, ref x, ref y, ref z);
            if (z<1) continue;
            double[] fx = { z, 0, 0, 0, 0, 0 }, fy = { 0, z, 0, 0, 0, 0 };
            S.PointObj.SetLoadForce(q, "EX", ref fx);
            S.PointObj.SetLoadForce(q, "EY", ref fy);
        }
        Table("Functions - Response Spectrum - ASCE7-16", new[] { "Name", "Ss", "S1", "TL", "SiteClass", "Fa", "Fv", "DampRatio" },
            new[] { "Spec", "1.0", "0.4", "8", "D", "1.1", "1.6", "0.05" });
        Rs("RX", "U1", "Spec", G/8, 0.05);
        Rs("RY", "U2", "Spec", G/8, 0.05);
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 20, 1));
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved "+file);
    }
    static void Walls(string file)
    {
        Ok("new", S.InitializeNewModel(eUnits.kN_m_C));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(eUnits.kN_m_C);
        int ns = 8;
        string[] sn = Enumerable.Range(1, ns).Select(i => "E"+i).ToArray();
        double[] h = Enumerable.Repeat(3.0, ns).ToArray();
        Stories(0, sn, h);
        string co = Conc();
        Ok("slab", S.PropArea.SetSlab("S20", eSlabType.Slab, eShellType.ShellThin, co, 0.2));
        Ok("wall", S.PropArea.SetWall("W30", eWallPropType.Specified, eShellType.ShellThin, co, 0.3));
        S.Diaphragm.SetDiaphragm("D1", false);
        double z0 = 0;
        for (int i = 0; i<ns; i++)
        {
            double z1 = z0+3;
            Wall(0, 0, 5, 0, z0, z1, "W30");
            Wall(15, 10, 20, 10, z0, z1, "W30");
            Wall(0, 5, 0, 10, z0, z1, "W30");
            Wall(20, 0, 20, 5, z0, z1, "W30");
            Wall(10, 2.5, 10, 7.5, z0, z1, "W30");
            double[] X = { 0, 5, 10, 15, 20 }, Y = { 0, 2.5, 5, 7.5, 10 };
            for (int a = 0; a<4; a++) for (int b = 0; b<4; b++) Area(X[a], Y[b], X[a+1], Y[b+1], z1, "S20", "D1", L("Live", 2));
            z0 = z1;
        }
        Base(0);
        Mass(L("Dead", 1), L("Live", 0.3));
        foreach (var p in new[] { "SX", "SY" }) Ok("pat", S.LoadPatterns.Add(p, eLoadPatternType.Quake, 0, true));
        User(0.15, 1, "E8", "Base", "xSX", "ySY");
        Table("Functions - Response Spectrum - ASCE7-16", new[] { "Name", "Ss", "S1", "TL", "SiteClass", "Fa", "Fv", "DampRatio" },
            new[] { "Spec", "1.0", "0.4", "8", "D", "1.1", "1.6", "0.05" });
        Rs("RSX", "U1", "Spec", G/5, 0.05);
        Rs("RSY", "U2", "Spec", G/5, 0.05);
        Rs("RS both", "U1", "Spec", G/5, 0.05);
        {
            string[] ln = { "U1", "U2" }, f = { "Spec", "Spec" }, cs = { "Global", "Global" };
            double[] s = { G/5, 0.3*G/5 }, an = { 0, 0 };
            Ok("both", S.LoadCases.ResponseSpectrum.SetLoads("RS both", 2, ref ln, ref f, ref s, ref cs, ref an));
        }
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 24, 1));
        // a user function and a linear modal history
        double[] t = Enumerable.Range(0, 401).Select(i => i*0.02).ToArray(), v = t.Select(q => Math.Sin(2*Math.PI*q/0.5)*Math.Exp(-0.3*q)).ToArray();
        Table("Functions - Time History - User Defined", new[] { "Name", "Time", "Value" },
            t.Select((q, i) => new[] { "Pulse", D(q), D(v[i]) }).ToArray());
        var mh = S.LoadCases.ModHistLinear;
        Ok("th", mh.SetCase("TH X"));
        {
            string[] lt = { "Accel" }, ln = { "U1" }, fn = { "Pulse" }, cs = { "Global" };
            double[] sf = { 1.5 }, tf = { 1 }, at = { 0 }, an = { 0 };
            Ok("th loads", mh.SetLoads("TH X", 1, ref lt, ref ln, ref fn, ref sf, ref tf, ref at, ref cs, ref an));
        }
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved "+file);
    }
    static void One(string file)
    {
        Ok("new", S.InitializeNewModel(eUnits.lb_ft_F));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(eUnits.kN_m_C);
        string[] sn = { "Roof" };
        double[] h = { 6 };
        Stories(0, sn, h);
        string st = Steel();
        foreach (var s in new[] { "W14X90", "W24X76" }) Sec(s, st);
        foreach (var x in new[] { 0.0, 10 }) foreach (var y in new[] { 0.0, 8 }) Fr(x, y, 0, x, y, 6, "W14X90");
        foreach (var y in new[] { 0.0, 8 }) Fr(0, y, 6, 10, y, 6, "W24X76");
        foreach (var x in new[] { 0.0, 10 }) Fr(x, 0, 6, x, 8, 6, "W24X76");
        Base(0);
        int n = 0;
        string[] nm = null;
        S.PointObj.GetNameList(ref n, ref nm);
        foreach (var p in new[] { "E;X", "E,Y \"south\"" }) Ok("pat", S.LoadPatterns.Add(p, eLoadPatternType.Quake, 0, true));
        foreach (var p in nm)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(p, ref x, ref y, ref z);
            if (z<1) continue;
            double[] a = { 20, 0, 0, 0, 0, 0 }, b = { 0, 15, 0, 0, 0, 0 }, g = { 0, 0, -200, 0, 0, 0 };
            S.PointObj.SetLoadForce(p, "E;X", ref a);
            S.PointObj.SetLoadForce(p, "E,Y \"south\"", ref b);
            S.PointObj.SetLoadForce(p, "Dead", ref g);
        }
        Mass(L("Dead", 1));
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved "+file);
    }
    static void Split(string file)
    {
        // a building on a slope: the columns of one half start one story higher; one inclined column; a stair landing off the floor
        Ok("new", S.InitializeNewModel(eUnits.kN_m_C));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(eUnits.kN_m_C);
        string[] sn = { "G", "1", "2", "3" };
        double[] h = { 3.5, 3.5, 3.2, 3.2 };
        Stories(0, sn, h);
        string st = Steel(), co = Conc();
        foreach (var s in new[] { "W14X90", "W18X40" }) Sec(s, st);
        Ok("slab", S.PropArea.SetSlab("S12", eSlabType.Slab, eShellType.Membrane, co, 0.12));
        S.Diaphragm.SetDiaphragm("D1", false);
        double[] X = { 0, 7, 14, 21 }, Y = { 0, 6, 12 };
        double z0 = 0;
        for (int i = 0; i<4; i++)
        {
            double z1 = z0+h[i];
            foreach (var x in X) foreach (var y in Y)
            {
                if (i == 0 && x>10) continue;
                if (x == 21 && y == 12 && i == 3) Fr(x, y, z0, x-1.5, y, z1, "W14X90");
                else Fr(x, y, z0, x, y, z1, "W14X90");
            }
            foreach (var y in Y) for (int k = 0; k<3; k++)
            {
                if (i == 0 && X[k+1]>10) continue;
                if (i == 3 && y == 12 && k == 2) Fr(14, y, z1, 19.5, y, z1, "W18X40");
                else Fr(X[k], y, z1, X[k+1], y, z1, "W18X40");
            }
            foreach (var x in X) for (int k = 0; k<2; k++)
            {
                if (i == 0 && x>10) continue;
                if (i == 3 && x == 21 && k == 1) Fr(21, 6, z1, 19.5, 12, z1, "W18X40");
                else Fr(x, Y[k], z1, x, Y[k+1], z1, "W18X40");
            }
            for (int a = 0; a<3; a++) for (int b = 0; b<2; b++)
            {
                if (i == 0 && X[a+1]>10) continue;
                if (i == 3 && a == 2 && b == 1) continue;
                Area(X[a], Y[b], X[a+1], Y[b+1], z1, "S12", "D1", L("Live", 2));
            }
            z0 = z1;
        }
        Fr(24, 3, 3.5, 24, 3, 7, "W18X40");
        Fr(21, 0, 7, 24, 3, 7, "W18X40");
        int n = 0;
        string[] nm = null;
        S.PointObj.GetNameList(ref n, ref nm);
        foreach (var p in nm)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(p, ref x, ref y, ref z);
            if (z<1e-6 || (Math.Abs(z-3.5)<1e-6 && x>10))
            {
                bool[] r = { true, true, true, true, true, true };
                S.PointObj.SetRestraint(p, ref r);
            }
        }
        Mass(L("Dead", 1), L("Live", 0.2));
        foreach (var p in new[] { "EQX", "EQY" }) Ok("pat", S.LoadPatterns.Add(p, eLoadPatternType.Quake, 0, true));
        User(0.1, 1, "3", "Base", "xEQX", "yEQY");
        Table("Functions - Response Spectrum - ASCE7-16", new[] { "Name", "Ss", "S1", "TL", "SiteClass", "Fa", "Fv", "DampRatio" },
            new[] { "Spec", "1.0", "0.4", "8", "D", "1.1", "1.6", "0.05" });
        Rs("RSX", "U1", "Spec", G/8, 0.05);
        Rs("RSY", "U2", "Spec", G/8, 0.05);
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 12, 1));
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved "+file);
    }
}
