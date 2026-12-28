// The four buildings of the documentation. All of them are made up.
//
//   Office_5_stories        steel, special moment frames in X, special concentrically braced frames in Y (metric)
//   Tower_40_stories        steel, 545 ft, perimeter moment frames around a braced core, with a setback (US units)
//   Residential_12_stories  concrete, walls and frames, basement and penthouse, flexible floors, Eurocode 8 (metric)
//   Two_buildings_podium    steel, a ten-story and a seven-story building on one podium (metric)
//
// The steel members pass the AISC 360-16 strength check of ETABS. Connections, foundations and seismic
// detailing are not designed: the models are there to show and to test the drift check.

using System;
using System.Collections.Generic;
using System.Linq;
using ETABSv1;

partial class Models
{
    static readonly string[] Showcase = { "Office_5_stories", "Tower_40_stories", "Residential_12_stories", "Two_buildings_podium" };

    static void Show(string name, string file)
    {
        if (name == "Office_5_stories") Office(file);
        else if (name == "Tower_40_stories") Tower40(file);
        else if (name == "Residential_12_stories") Residential(file);
        else Podium(file);
    }

    // ---- common parts -----------------------------------------------------------------------------

    static void NewModel(eUnits stored, eUnits present)
    {
        Ok("new", S.InitializeNewModel(stored));
        Ok("blank", S.File.NewBlank());
        S.SetPresentUnits(present);
        floorBeams.Clear();
    }

    /// <summary>Grid lines A, B, C ... and 1, 2, 3 ... at the columns.</summary>
    static void Grids(double[] x, double[] y)
    {
        Table("Grid Definitions - Grid Lines", new[] { "Name", "LineType", "ID", "Ordinate", "BubbleLoc", "Visible" },
              x.Select((q, i) => new[] { "G1", "X (Cartesian)", ((char)('A' + i)).ToString(), D(q), "End", "Yes" }).Concat(
              y.Select((q, i) => new[] { "G1", "Y (Cartesian)", (i + 1).ToString(), D(q), "Start", "Yes" })).ToArray());
    }

    static string Hss()
    {
        string name = "";
        Ok("HSS steel", S.PropMaterial.AddMaterial(ref name, eMatType.Steel, "United States", "ASTM A500", "Grade B, Fy 46 (HSS Rect.)"));
        return name;
    }

    /// <summary>Column steel of tall buildings, ASTM A913 Grade 65. The model is in kip and ft.</summary>
    static string Grade65()
    {
        const string name = "A913Gr65";
        Ok("steel", S.PropMaterial.SetMaterial(name, eMatType.Steel));
        Ok("steel", S.PropMaterial.SetMPIsotropic(name, 29000 * 144, 0.3, 6.5e-6));
        Ok("steel", S.PropMaterial.SetWeightAndMass(name, 1, 0.49));
        Ok("steel", S.PropMaterial.SetOSteel_1(name, 65 * 144, 80 * 144, 71.5 * 144, 88 * 144, 1, 1, 0.015, 0.11, 0.17, -0.1));
        return name;
    }

    static string Column(double x, double y, double z1, double z2, string section, bool turned = false)
    {
        string n = Fr(x, y, z1, x, y, z2, section);
        if (turned) Ok("axes", S.FrameObj.SetLocalAxes(n, 90));
        return n;
    }

    static readonly List<string> floorBeams = new List<string>();

    /// <summary>A floor beam with simple connections. Its top flange is held by the slab.</summary>
    static string Simple(double x1, double y1, double x2, double y2, double z, string section)
    {
        string n = Fr(x1, y1, z, x2, y2, z, section);
        Pin(n, true, true, false);
        floorBeams.Add(n);
        return n;
    }

    /// <summary>Two braces that meet at the middle of the beam above (inverted V).</summary>
    static void Chevron(double x1, double y1, double x2, double y2, double z1, double z2, string section)
    {
        double x = (x1 + x2) / 2, y = (y1 + y2) / 2;
        Pin(Fr(x1, y1, z1, x, y, z2, section), true, true, true);
        Pin(Fr(x2, y2, z1, x, y, z2, section), true, true, true);
    }

    static void Combo(string name, bool strength, params object[] caseThenFactor)
    {
        S.RespCombo.Add(name, 0);
        for (int i = 0; i + 1 < caseThenFactor.Length; i += 2)
        {
            eCNameType t = eCNameType.LoadCase;
            Ok("combination " + name, S.RespCombo.SetCaseList(name, ref t, (string)caseThenFactor[i], Convert.ToDouble(caseThenFactor[i + 1])));
        }
        if (strength) Ok("design " + name, S.DesignSteel.SetComboStrength(name, true));
    }

    /// <summary>Direct Analysis Method, general second-order analysis, tau-b variable, no automatic combinations, seismic provisions not
    /// checked.</summary>
    static void SteelPreferences()
    {
        Ok("code", S.DesignSteel.SetCode("AISC 360-16"));
        // 12 direct analysis, 13 general second order, 14 tau-b variable, 25 ignore the seismic code
        foreach (int[] p in new[] { new[] { 12, 1 }, new[] { 13, 1 }, new[] { 14, 1 }, new[] { 25, 1 } })
            Ok("preference " + p[0], S.DesignSteel.AISC360_16.SetPreference(p[0], p[1]));
        // 27 and 28: unbraced length for buckling about the minor axis and for lateral-torsional buckling
        foreach (string b in floorBeams) foreach (int item in new[] { 27, 28 }) Ok("overwrite", S.DesignSteel.AISC360_16.SetOverwrite(b, item, 0.01));
    }

    static void PDeltaLoads(params object[] patternThenFactor)
    {
        List<string[]> rows = new List<string[]>();
        for (int i = 0; i + 1 < patternThenFactor.Length; i += 2)
            rows.Add(new[] { "Iterative Based on Loads", (string)patternThenFactor[i], D(Convert.ToDouble(patternThenFactor[i + 1])), "0.0001" });
        Table("P-Delta Option Definition", new[] { "AutoMethod", "LoadPattern", "ScaleFactor", "RelConTol" }, rows.ToArray());
    }

    static string[] Quake716(string name, bool x, string top, string bottom, string ct, double ss, double s1, string site, double fa, double fv,
        double r, double omega, double cd)
    {
        string a = x ? "Yes" : "No", b = x ? "No" : "Yes";
        return new[] { name, "No", a, a, a, b, b, b, "0.05", top, bottom, "Program Calculated", ct, "", D(ss), D(s1), "8", site, D(fa), D(fv), D(r),
            D(omega), D(cd), "1" };
    }

    static void Spectrum716(string name, double ss, double s1, string site, double fa, double fv)
    {
        Table("Functions - Response Spectrum - ASCE7-16", new[] { "Name", "Ss", "S1", "TL", "SiteClass", "Fa", "Fv", "DampRatio" },
              new[] { name, D(ss), D(s1), "8", site, D(fa), D(fv), "0.05" });
    }

    static void QuakePatterns(params string[] names)
    {
        const int seismicDrift = 61;            // "Seismic (Drift)"; the API help does not list it
        foreach (string n in names) Ok("pattern " + n,
            S.LoadPatterns.Add(n, n.EndsWith("drift") ? (eLoadPatternType)seismicDrift : eLoadPatternType.Quake, 0, true));
    }

    // ---- Office_5_stories --------------------------------------------------------------------------

    static void Office(string file)
    {
        NewModel(eUnits.kN_m_C, eUnits.kN_m_C);
        string[] names = { "Level 2", "Level 3", "Level 4", "Level 5", "Roof" };
        double[] h = { 4.5, 4.0, 4.0, 4.0, 4.0 };
        Stories(0, names, h);
        string steel = Steel(), hss = Hss(), concrete = Conc();
        foreach (string s in new[] { "W14X176", "W14X145", "W24X76", "W24X55", "W12X65", "W18X50", "W14X30", "W14X22" }) Sec(s, steel);
        foreach (string s in new[] { "HSS8X8X5/8", "HSS7X7X5/8", "HSS6X6X1/2" }) Sec(s, hss);
        Ok("slab", S.PropArea.SetSlab("Slab 110", eSlabType.Slab, eShellType.Membrane, concrete, 0.11));
        S.Diaphragm.SetDiaphragm("D1", false);
        S.LoadPatterns.Add("SDL", eLoadPatternType.SuperDead, 0, true);
        S.LoadPatterns.Add("Cladding", eLoadPatternType.SuperDead, 0, true);
        double[] X = { 0, 8, 16, 24, 32 }, Y = { 0, 6, 12, 18 };
        Grids(X, Y);
        double z0 = 0;
        for (int i = 0; i < 5; i++)
        {
            double z1 = z0 + h[i];
            string column = i < 3 ? "W14X176" : "W14X145", beam = i < 3 ? "W24X76" : "W24X55", brace = i < 2 ? "HSS8X8X5/8" : i < 4 ? "HSS7X7X5/8"
                : "HSS6X6X1/2";
            foreach (double x in X)
                foreach (double y in Y)
                {
                    bool frame = (y == 0 || y == 18) && x > 0 && x < 32, braced = (x == 0 || x == 32) && y > 0 && y < 18;
                    Column(x, y, z0, z1, frame || braced ? column : "W12X65");
                }
            for (int k = 0; k < 4; k++)
            {
                foreach (double y in new[] { 0.0, 18.0 })       // moment frames in the two middle bays
                    Load(k == 1 || k == 2 ? Fr(X[k], y, z1, X[k + 1], y, z1, beam) : Simple(X[k], y, X[k + 1], y, z1, "W18X50"), "Cladding", i == 4
                        ? 1.5 : 3.0);
                foreach (double y in new[] { 6.0, 12.0 }) Simple(X[k], y, X[k + 1], y, z1, "W18X50");
                for (int j = 0; j < 3; j++) foreach (double t in new[] { 1.0, 2.0 }) Simple(X[k] + 8 * t / 3, Y[j], X[k] + 8 * t / 3, Y[j + 1], z1,
                    "W14X22");
            }
            foreach (double x in X)
                for (int j = 0; j < 3; j++)
                {
                    string b = Simple(x, Y[j], x, Y[j + 1], z1, "W14X30");
                    if (x == 0 || x == 32) Load(b, "Cladding", i == 4 ? 1.5 : 3.0);
                }
            foreach (double x in new[] { 0.0, 32.0 }) Chevron(x, 6, x, 12, z0, z1, brace);
            for (int a = 0; a < 4; a++) for (int b = 0; b < 3;
                b++) Area(X[a], Y[b], X[a + 1], Y[b + 1], z1, "Slab 110", "D1", L("SDL", i == 4 ? 2.0 : 2.5), L("Live", i == 4 ? 1.0 : 2.4));
            z0 = z1;
        }
        Base(0);
        Mass(L("Dead", 1), L("SDL", 1), L("Cladding", 1));
        const double ss = 1.5, s1 = 0.58, fa = 1.2, fv = 1.42;
        QuakePatterns("EX", "EY", "EX_drift", "EY_drift");
        Asce(new[] { Quake716("EX", true, "Roof", "Base", "0.028; 0.8", ss, s1, "C", fa, fv, 8, 3, 5.5),
            Quake716("EY", false, "Roof", "Base", "0.02; 0.75", ss, s1, "C", fa, fv, 6, 2, 5),
                     Quake716("EX_drift", true, "Roof", "Base", "0.028; 0.8", ss, s1, "C", fa, fv, 8, 3, 5.5),
                         Quake716("EY_drift", false, "Roof", "Base", "0.02; 0.75", ss, s1, "C", fa, fv, 6, 2, 5) });
        Spectrum716("Spectrum", ss, s1, "C", fa, fv);
        Rs("RSX", "U1", "Spectrum", G / 8, 0.05);
        Rs("RSY", "U2", "Spectrum", G / 6, 0.05);
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 15, 1));
        PDeltaLoads("Dead", 1.2, "SDL", 1.2, "Cladding", 1.2, "Live", 0.5);
        PresetPDelta("EX", "EY", "EX_drift", "EY_drift");
        SteelPreferences();
        SeismicCombos(1.2, new[] { "Dead", "SDL", "Cladding" }, "Live", "EX", "EY", "RSX", "RSY");
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved " + file);
    }

    static void Load(string frame, string pattern, double w) { Ok("line load", S.FrameObj.SetLoadDistributed(frame, pattern, 1, 10, 0, 1, w, w)); }

    /// <summary>Strength combinations of ASCE 7-16, 2.3.1 and 2.3.6, with a redundancy factor of 1.3 and 30 % of the orthogonal earthquake.</summary>
    static void SeismicCombos(double sds, string[] dead, string live, string ex, string ey, string rx, string ry)
    {
        Func<double, double, object[]> gravity = (d, l) =>
            dead.SelectMany(q => new object[] { q, d }).Concat(l == 0 ? new object[0] : new object[] { live, l }).ToArray();
        Combo("1.4D", true, gravity(1.4, 0));
        Combo("1.2D+1.6L", true, gravity(1.2, 1.6));
        double up = 1.2 + 0.2 * sds, down = 0.9 - 0.2 * sds;
        foreach (string[] e in new[] { new[] { ex, ey, "EX" }, new[] { ey, ex, "EY" }, new[] { rx, ry, "RSX" }, new[] { ry, rx, "RSY" } })
            foreach (int sign in e[2].StartsWith("R") ? new[] { 1 } : new[] { 1, -1 })
            {
                string tail = (sign > 0 ? "+" : "-") + e[2];
                Combo(D(up) + "D+0.5L" + tail, true, gravity(up, 0.5).Concat(new object[] { e[0], 1.3 * sign, e[1], 0.39 * sign }).ToArray());
                Combo(D(down) + "D" + tail, true, gravity(down, 0).Concat(new object[] { e[0], 1.3 * sign, e[1], 0.39 * sign }).ToArray());
            }
    }

    // ---- Tower_40_stories --------------------------------------------------------------------------

    static void Tower40(string file)
    {
        const int count = 40, setback = 28;
        NewModel(eUnits.kip_in_F, eUnits.kip_ft_F);
        string[] names = Enumerable.Range(2, count).Select(i => i == count + 1 ? "Roof" : "Level " + i).ToArray();
        double[] h = Enumerable.Range(0, count).Select(i => i == 0 ? 18.0 : 13.5).ToArray();
        Stories(0, names, h);
        string steel = Steel(), concrete = Conc();
        // five zones over the height: core column, perimeter column, moment frame beam, brace
        string[][] zone =
        {
            new[] { "W14X808", "W14X500", "W30X148", "W12X190" },
            new[] { "W14X605", "W14X398", "W30X148", "W12X170" },
            new[] { "W14X455", "W14X311", "W30X132", "W12X170" },
            new[] { "W14X311", "W14X398", "W30X148", "W12X152" },
            new[] { "W14X193", "W14X257", "W27X114", "W12X120" }
        };
        string strong = Grade65();
        Func<int, string[]> at = i => zone[i < 10 ? 0 : i < 20 ? 1 : i < setback ? 2 : i < 34 ? 3 : 4];
        foreach (string s in zone.SelectMany(q => q.Take(2)).Distinct()) Sec(s, strong);
        foreach (string s in zone.SelectMany(q => q.Skip(2)).Concat(new[] { "W24X76", "W24X55", "W18X40", "W21X50" }).Distinct()) Sec(s, steel);
        Ok("slab", S.PropArea.SetSlab("Slab on deck", eSlabType.Slab, eShellType.Membrane, concrete, 4.0 / 12));
        S.Diaphragm.SetDiaphragm("D1", false);
        S.LoadPatterns.Add("SDL", eLoadPatternType.SuperDead, 0, true);
        S.LoadPatterns.Add("Cladding", eLoadPatternType.SuperDead, 0, true);
        double[] Y = { 0, 25, 65, 90 };           // the core is the middle strip, 40 ft wide
        Grids(new double[] { 0, 30, 60, 90, 120, 150 }, Y);
        double z0 = 0;
        for (int i = 0; i < count; i++)
        {
            double z1 = z0 + h[i];
            bool wide = i < setback, roof = i == count - 1;
            double[] X = wide ? new double[] { 0, 30, 60, 90, 120, 150 } : new double[] { 30, 60, 90, 120 };
            double left = X[0], right = X[X.Length - 1];
            string[] sec = at(i);
            foreach (double x in X)
                foreach (double y in Y)
                {
                    bool core = (y == 25 || y == 65) && (x > left && x < right || !wide);
                    bool alongY = (x == left || x == right) && (y == 25 || y == 65);       // columns of the moment frames in Y
                    Column(x, y, z0, z1, core && !alongY ? sec[0] : sec[1], alongY);
                }
            for (int k = 0; k + 1 < X.Length; k++)
            {
                foreach (double y in new[] { 0.0, 90.0 }) Load(Fr(X[k], y, z1, X[k + 1], y, z1, sec[2]), "Cladding", 0.2);
                foreach (double y in new[] { 25.0, 65.0 }) Simple(X[k], y, X[k + 1], y, z1, "W24X76");
                for (int j = 0; j < 3; j++) foreach (double t in new[] { 10.0, 20.0 }) Simple(X[k] + t, Y[j], X[k] + t, Y[j + 1], z1, j == 1
                    ? "W24X55" : "W18X40");
                for (int j = 0; j < 3; j++) Area(X[k], Y[j], X[k + 1], Y[j + 1], z1, "Slab on deck", "D1", L("SDL", 0.02),
                    L("Live", roof ? 0.02 : 0.05));
            }
            foreach (double x in X)
                for (int j = 0; j < 3; j++)
                    if (x == left || x == right) Load(Fr(x, Y[j], z1, x, Y[j + 1], z1, sec[2]), "Cladding", 0.2);
                    else Simple(x, Y[j], x, Y[j + 1], z1, "W21X50");
            foreach (double y in new[] { 25.0, 65.0 }) foreach (double x in new[] { 30.0, 90.0 }) Chevron(x, y, x + 30, y, z0, z1, sec[3]);
            foreach (double x in new[] { 30.0, 60, 90, 120 }) Chevron(x, 25, x, 65, z0, z1, sec[3]);
            z0 = z1;
        }
        Base(0);
        Mass(L("Dead", 1), L("SDL", 1), L("Cladding", 1));
        const double ss = 1.0, s1 = 0.4, fa = 1.2, fv = 1.5;
        QuakePatterns("EX", "EY", "EX_drift", "EY_drift");
        Asce(new[] { Quake716("EX", true, "Roof", "Base", "0.02; 0.75", ss, s1, "C", fa, fv, 7, 2.5, 5.5),
            Quake716("EY", false, "Roof", "Base", "0.02; 0.75", ss, s1, "C", fa, fv, 7, 2.5, 5.5),
                     Quake716("EX_drift", true, "Roof", "Base", "0.02; 0.75", ss, s1, "C", fa, fv, 7, 2.5, 5.5),
                         Quake716("EY_drift", false, "Roof", "Base", "0.02; 0.75", ss, s1, "C", fa, fv, 7, 2.5, 5.5) });
        Spectrum716("Spectrum", ss, s1, "C", fa, fv);
        Rs("RSX", "U1", "Spectrum", 32.174 / 7, 0.05);
        Rs("RSY", "U2", "Spectrum", 32.174 / 7, 0.05);
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 30, 1));
        Wind(setback, h);
        PDeltaLoads("Dead", 1.2, "SDL", 1.2, "Cladding", 1.2, "Live", 0.5);
        PresetPDelta("EX", "EY", "EX_drift", "EY_drift", "WX", "WY", "WX_10yr", "WY_10yr");
        SteelPreferences();
        string[] dead = { "Dead", "SDL", "Cladding" };
        SeismicCombos(0.8, dead, "Live", "EX", "EY", "RSX", "RSY");
        foreach (string w in new[] { "WX", "WY" })
            foreach (int sign in new[] { 1, -1 })
            {
                string tail = (sign > 0 ? "+" : "-") + w;
                Combo("1.2D+0.5L" + tail, true,
                    dead.SelectMany(q => new object[] { q, 1.2 }).Concat(new object[] { "Live", 0.5, w, sign }).ToArray());
                Combo("0.9D" + tail, true, dead.SelectMany(q => new object[] { q, 0.9 }).Concat(new object[] { w, sign }).ToArray());
            }
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved " + file);
    }

    /// <summary>
    /// Wind on the tower as joint loads on the windward columns: velocity pressure of ASCE 7-16, exposure B, 115 mph
    /// for strength and 76 mph (10 years) for drift, gust factor 0.95, windward and leeward walls together.
    /// </summary>
    static void Wind(int setback, double[] h)
    {
        foreach (string p in new[] { "WX", "WY", "WX_10yr", "WY_10yr" }) Ok("pattern " + p, S.LoadPatterns.Add(p, eLoadPatternType.Wind, 0, true));
        double top = h.Sum();
        Func<double, double> kz = z => 2.01 * Math.Pow(Math.Max(z, 15) / 1200, 2 / 7.0);
        Func<double, double, double> pressure = (z, v) => 0.95 * (0.8 * kz(z) + 0.5 * kz(top)) * 0.00256 * 0.85 * v * v / 1000;      // ksf
        int n = 0;
        string[] joints = null;
        S.PointObj.GetNameList(ref n, ref joints);
        double[] level = h.Select((q, i) => h.Take(i + 1).Sum()).ToArray();
        foreach (string j in joints)
        {
            double x = 0, y = 0, z = 0;
            S.PointObj.GetCoordCartesian(j, ref x, ref y, ref z);
            int i = Array.FindIndex(level, q => Math.Abs(q - z) < 0.01);
            if (i < 0) continue;
            double left = i < setback ? 0 : 30, tall = i + 1 < h.Length ? (h[i] + h[i + 1]) / 2 : h[i] / 2;
            bool column = Math.Abs(x / 30 - Math.Round(x / 30)) < 1e-6 && new[] { 0.0, 25, 65, 90 }.Any(q => Math.Abs(q - y) < 1e-6);
            if (!column) continue;
            foreach (KeyValuePair<string, double> w in new Dictionary<string, double> { { "", 115 }, { "_10yr", 76 } })
            {
                double p = pressure(z, w.Value) * tall;
                if (Math.Abs(x - left) < 1e-6)
                {
                    double[] f = { p * (Math.Abs(y - 45) > 40 ? 12.5 : 32.5), 0, 0, 0, 0, 0 };
                    Ok("wind", S.PointObj.SetLoadForce(j, "WX" + w.Key, ref f));
                }
                if (Math.Abs(y) < 1e-6)
                {
                    double[] f = { 0, p * (x == left || x == 150 - left ? 15 : 30), 0, 0, 0, 0 };
                    Ok("wind", S.PointObj.SetLoadForce(j, "WY" + w.Key, ref f));
                }
            }
        }
    }

    // ---- Residential_12_stories --------------------------------------------------------------------

    static void Residential(string file)
    {
        NewModel(eUnits.kN_m_C, eUnits.kN_m_C);
        string[] names = new[] { "Ground" }.Concat(Enumerable.Range(1, 12).Select(i => i == 12 ? "Roof"
            : "Floor " + i)).Concat(new[] { "Upper roof" }).ToArray();
        double[] h = new[] { 3.2 }.Concat(Enumerable.Range(1, 12).Select(i => i == 1 ? 4.0 : 3.2)).Concat(new[] { 2.8 }).ToArray();
        Stories(-3.2, names, h);
        string c30 = "";
        Ok("concrete", S.PropMaterial.AddMaterial(ref c30, eMatType.Concrete, "Europe", "EN 206-1", "C30/37"));
        Ok("column", S.PropFrame.SetRectangle("C 600x600", c30, 0.6, 0.6));
        Ok("column", S.PropFrame.SetRectangle("C 500x500", c30, 0.5, 0.5));
        Ok("beam", S.PropFrame.SetRectangle("B 300x550", c30, 0.55, 0.3));
        // half of the uncracked stiffness, EN 1998-1, 4.3.1 (7)
        double[] half = { 1, 0.5, 0.5, 0.1, 0.5, 0.5, 1, 1 };
        foreach (string s in new[] { "C 600x600", "C 500x500", "B 300x550" }) Ok("modifiers", S.PropFrame.SetModifiers(s, ref half));
        Ok("slab", S.PropArea.SetSlab("Slab 180", eSlabType.Slab, eShellType.ShellThin, c30, 0.18));
        Ok("wall", S.PropArea.SetWall("Wall 300", eWallPropType.Specified, eShellType.ShellThin, c30, 0.3));
        double[] wall = { 0.5, 0.5, 0.5, 0.5, 0.5, 0.5, 1, 1, 1, 1 }, slab = { 1, 1, 1, 0.25, 0.25, 0.25, 1, 1, 1, 1 };
        Ok("modifiers", S.PropArea.SetModifiers("Wall 300", ref wall));
        Ok("modifiers", S.PropArea.SetModifiers("Slab 180", ref slab));
        Ok("diaphragm", S.Diaphragm.SetDiaphragm("Semi-rigid", true));
        S.LoadPatterns.Add("SDL", eLoadPatternType.SuperDead, 0, true);
        double[] X = { 0, 6, 12, 18, 24, 30 }, Y = { 0, 6, 12, 18 };
        Grids(X, Y);
        double z0 = -3.2;
        for (int i = 0; i < h.Length; i++)
        {
            double z1 = z0 + h[i];
            bool basement = i == 0, pent = i == h.Length - 1;
            Func<double, double, bool> built = (x, y) => !pent || x >= 12 && x <= 24 && y >= 6 && y <= 12;
            foreach (double x in X) foreach (double y in Y) if (built(x, y)) Column(x, y, z0, z1, i < 6 ? "C 600x600" : "C 500x500");
            foreach (double y in Y) for (int k = 0; k < 5; k++) if (built(X[k], y) && built(X[k + 1], y)) Fr(X[k], y, z1, X[k + 1], y, z1,
                "B 300x550");
            foreach (double x in X) for (int k = 0; k < 3; k++) if (built(x, Y[k]) && built(x, Y[k + 1])) Fr(x, Y[k], z1, x, Y[k + 1], z1,
                "B 300x550");
            for (int a = 0; a < 5; a++)
                for (int b = 0; b < 3; b++)
                    if (built(X[a], Y[b]) && built(X[a + 1], Y[b + 1])) Area(X[a], Y[b], X[a + 1], Y[b + 1], z1, "Slab 180", "Semi-rigid",
                        L("SDL", 2.5), L("Live", pent || i == h.Length - 2 ? 1.0 : 2.0));
            // the core around stairs and lifts, and one wall at each end
            Wall(12, 6, 18, 6, z0, z1, "Wall 300");
            Wall(12, 6, 12, 12, z0, z1, "Wall 300");
            Wall(18, 6, 18, 12, z0, z1, "Wall 300");
            if (!pent)
            {
                Wall(0, 6, 0, 12, z0, z1, "Wall 300");
                if (!basement) Wall(30, 6, 30, 12, z0, z1, "Wall 300");
                Wall(24, 18, 30, 18, z0, z1, "Wall 300");
                Wall(6, 0, 12, 0, z0, z1, "Wall 300");
            }
            if (basement)
            {
                for (int k = 0; k < 5; k++)
                {
                    if (k != 1) Wall(X[k], 0, X[k + 1], 0, z0, z1, "Wall 300");
                    if (k != 4) Wall(X[k], 18, X[k + 1], 18, z0, z1, "Wall 300");
                }
                for (int k = 0; k < 3; k++)
                {
                    if (k != 1) Wall(0, Y[k], 0, Y[k + 1], z0, z1, "Wall 300");
                    Wall(30, Y[k], 30, Y[k + 1], z0, z1, "Wall 300");
                }
            }
            z0 = z1;
        }
        Base(-3.2);
        Mass(L("Dead", 1), L("SDL", 1), L("Live", 0.24));
        QuakePatterns("EX", "EY");
        // lateral force method: Sd = 0.30 g x 1.15 x 2.5 / 3.0 = 0.29 g on the plateau, less for the period of the building
        User(0.11, 1.3, "Roof", "Ground", "xEX", "yEY");
        // design spectrum of EN 1998-1, 3.2.2.5, type 1, ground B, ag = 0.30 g, q = 3.0
        double[] t = { 0, 0.05, 0.1, 0.15, 0.5, 0.6, 0.7, 0.8, 0.9, 1.0, 1.2, 1.4, 1.6, 1.8, 2.0, 2.25, 2.5, 3, 4 };
        const double ag = 0.30, soil = 1.2, q = 3.0, tb = 0.15, tc = 0.5, td = 2.0;
        Func<double, double> sd = p => p < tb ? ag * soil * (2.0 / 3 + p / tb * (2.5 / q - 2.0 / 3)) : p <= tc ? ag * soil * 2.5 / q : p <= td
            ? Math.Max(0.2 * ag, ag * soil * 2.5 / q * tc / p) : Math.Max(0.2 * ag, ag * soil * 2.5 / q * tc * td / (p * p));
        Table("Functions - Response Spectrum - User Defined", new[] { "Name", "Period", "Value", "DampRatio" },
            t.Select(p => new[] { "EC8 q=3", D(p), D(sd(p)), "0.05" }).ToArray());
        Rs("RSX", "U1", "EC8 q=3", G, 0.05);
        Rs("RSY", "U2", "EC8 q=3", G, 0.05);
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 36, 1));
        Combo("G+0.3Q+EX", false, "Dead", 1, "SDL", 1, "Live", 0.3, "RSX", 1, "RSY", 0.3);
        Combo("G+0.3Q+EY", false, "Dead", 1, "SDL", 1, "Live", 0.3, "RSY", 1, "RSX", 0.3);
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved " + file);
    }

    // ---- Two_buildings_podium ----------------------------------------------------------------------

    static void Podium(string file)
    {
        const int podium = 2, first = 10, second = 7;       // stories of the podium, of the left and of the right building
        NewModel(eUnits.kN_m_C, eUnits.kN_m_C);
        double[] h = Enumerable.Range(0, first).Select(i => i == 0 ? 5.0 : 4.0).ToArray();
        Stories(0, Enumerable.Range(1, first).Select(i => "Story " + i).ToArray(), h);
        string steel = Steel(), concrete = Conc();
        foreach (string s in new[] { "W14X311", "W14X257", "W14X193", "W14X145", "W14X90", "W30X148", "W27X114", "W24X94", "W21X62",
            "W16X31" }) Sec(s, steel);
        Ok("slab", S.PropArea.SetSlab("Slab 120", eSlabType.Slab, eShellType.Membrane, concrete, 0.12));
        foreach (string d in new[] { "Podium", "Left", "Right" }) S.Diaphragm.SetDiaphragm(d, false);
        S.LoadPatterns.Add("SDL", eLoadPatternType.SuperDead, 0, true);
        double[] X = Enumerable.Range(0, 10).Select(i => 8.0 * i).ToArray(), Y = { 0, 8, 16, 24 };
        Grids(X, Y);
        double z0 = 0;
        for (int i = 0; i < first; i++)
        {
            double z1 = z0 + h[i];
            // the podium is one floor of 72 m; above it stand the left (0-32 m) and the right building (48-72 m)
            foreach (double[] part in i < podium ? new[] { new[] { 0.0, 72 } } : i < second ? new[] { new[] { 0.0, 32 }, new[] { 48.0, 72 } }
                : new[] { new[] { 0.0, 32 } })
            {
                string floor = i < podium ? "Podium" : part[0] == 0 ? "Left" : "Right";
                bool light = i >= (part[0] == 0 ? 7 : 4);
                double[] xs = X.Where(x => x >= part[0] && x <= part[1]).ToArray();
                string beam = i < podium ? "W30X148" : light ? "W24X94" : "W27X114";
                // moment frames stand on the outline of the two buildings and go down through the podium
                double[] frameX = i < podium ? new double[] { 0, 8, 16, 24, 32, 48, 72 } : part[0] == 0 ? new double[] { 0, 16, 32 } : part;
                foreach (double x in xs)
                    foreach (double y in Y)
                    {
                        bool edge = y == 0 || y == 24, line = frameX.Contains(x);
                        string column = !edge && !line ? (i < 4 ? "W14X145" : "W14X90") : i < podium ? "W14X311" : light ? "W14X193" : "W14X257";
                        Column(x, y, z0, z1, column, line && !edge);
                    }
                for (int k = 0; k + 1 < xs.Length; k++)
                {
                    bool terrace = i < podium && xs[k] >= 32 && xs[k] < 48;
                    foreach (double y in Y) if ((y == 0 || y == 24) && !terrace) Fr(xs[k], y, z1, xs[k + 1], y, z1, beam);
                    else Simple(xs[k], y, xs[k + 1], y, z1, "W21X62");
                    for (int j = 0; j < 3; j++)
                    {
                        foreach (double t in new[] { 1.0, 2.0 }) Simple(xs[k] + 8 * t / 3, Y[j], xs[k] + 8 * t / 3, Y[j + 1], z1, "W16X31");
                        Area(xs[k], Y[j], xs[k + 1], Y[j + 1], z1, "Slab 120", floor, L("SDL", 2.0), L("Live", 2.4));
                    }
                }
                foreach (double x in xs) for (int j = 0; j < 3; j++) if (frameX.Contains(x)) Fr(x, Y[j], z1, x, Y[j + 1], z1, beam);
                else Simple(x, Y[j], x, Y[j + 1], z1, "W16X31");
            }
            z0 = z1;
        }
        Base(0);
        Mass(L("Dead", 1), L("SDL", 1));
        const double ss = 1.2, s1 = 0.45, fa = 1.2, fv = 1.5;
        string top = "Story " + first;
        QuakePatterns("EX", "EY", "EX_drift", "EY_drift");
        Asce(new[] { "EX", "EY", "EX_drift",
            "EY_drift" }.Select(p => Quake716(p, p[1] == 'X', top, "Base", "0.028; 0.8", ss, s1, "C", fa, fv, 8, 3, 5.5)).ToArray());
        Spectrum716("Spectrum", ss, s1, "C", fa, fv);
        Rs("RSX", "U1", "Spectrum", G / 8, 0.05);
        Rs("RSY", "U2", "Spectrum", G / 8, 0.05);
        Ok("modes", S.LoadCases.ModalEigen.SetNumberModes("Modal", 30, 1));
        PDeltaLoads("Dead", 1.2, "SDL", 1.2, "Live", 0.5);
        PresetPDelta("EX", "EY", "EX_drift", "EY_drift");
        SteelPreferences();
        SeismicCombos(0.96, new[] { "Dead", "SDL" }, "Live", "EX", "EY", "RSX", "RSY");
        Ok("save", S.File.Save(file));
        Console.WriteLine("saved " + file);
    }
}
