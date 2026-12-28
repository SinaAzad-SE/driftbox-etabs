// Drift Box - the rules of each seismic code, with the clause each rule comes from.
//
// The rules were read in the codes themselves. Nothing here is hidden from the user:
// the window and the report show the factor, the limit and the clause.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace DriftBox
{
    /// <summary>What the user gives for one direction of the building.</summary>
    public class DirInput
    {
        public double R = 8, Cd = 5.5, Ie = 1, Rho = 1, Omega = 3, Nu = 0.5;
        public bool MomentFramesOnly;
        public DirInput Copy() { return (DirInput)MemberwiseClone(); }
    }

    /// <summary>Allowable story drift ratios: one row per type of structure, one column per class.</summary>
    public class LimitTable
    {
        public string RowTitle, ColTitle, Clause;
        public string[] Rows, Cols;
        public double[,] Ratio;
        public int DefaultRow, DefaultCol;
    }

    public enum DriftScaling
    {
        None,            // drifts of a spectrum case are not scaled up
        MinimumOnly,     // only up to the minimum base shear for near-fault sites (ASCE 7)
        ToStatic         // up to the static base shear, computed with the analytical period
    }

    public class SeismicCode
    {
        public string Id, Name, RName = "R";
        public bool UsesCd = true, UsesIe = true, UsesRho, UsesNu;
        public bool FactorsInDrift = true;          // false: the factors only count for the gap between buildings
        public Func<DirInput, double> Amplify;
        public string AmplifyText, AmplifyClause;
        public LimitTable Limits;
        public string RhoClause;

        public double[] ForceShare = new double[] { 1.0 };      // share of the static base shear that a spectrum case must reach
        public string[] ForceShareName = new string[] { "100 %" };
        public string ForceClause = "";
        public DriftScaling Drift = DriftScaling.None;
        public string DriftClause = "";
        public string PeriodClause = "";

        public bool EdgeAlways, EdgeWhenTorsional;
        public double TirLimit = 1.2, TirExtreme = 1.4;
        public string PlaceClause = "", TirClause = "";
        public string AlsoIrregular = "";           // another criterion for torsional irregularity, which needs more than displacements

        public bool HasTheta = true, PDeltaAlways;
        // no P-Delta needed up to the first, 1/(1 - theta) is enough up to the second
        public double ThetaFree = 0.10, ThetaFactor = double.PositiveInfinity;
        public Func<DirInput, double> ThetaMax;
        public Func<DirInput, double> ThetaDrift = delegate(DirInput d) { return 1.0; };   // factor on the elastic drift inside theta
        public bool ThetaDivided;                   // theta / (1 + theta) may be compared with the limit when the analysis has P-Delta
        public string ThetaClause = "";

        public double GapShare = 1.0, GapMinimum = 0.0;
        public Func<DirInput, double> GapAmplify;
        public string GapClause = "";

        public double MassShare = 0.90;
        public string MassClause = "";
        public bool Orthogonal30;
        public string OrthogonalClause = "";
        public string SoftClause = "";
        public bool Custom;
        public double StartR = 8, StartCd = 5.5;    // shown until the factors are known

        /// <summary>Codes with the same factors. It is also how ETABS begins the names of their load tables.</summary>
        public string Family { get
        {
            return Id.StartsWith("ASCE") ? "ASCE 7-" : Id == "EC8" ? "Eurocode8" : Id == "IS1893" ? "IS 1893" : Id.StartsWith("S2800")
                ? "Standard 2800" : "none";
        } }

        public override string ToString() { return Name; }

        /// <summary>Allowable drift ratio, already divided by rho where the code asks for it.</summary>
        public double Limit(int row, int col, DirInput d)
        {
            double r = Limits.Ratio[row, col];
            if (UsesRho && d.MomentFramesOnly && d.Rho > 1) r /= d.Rho;
            return r;
        }

        static double Min(double a, double b) { return a < b ? a : b; }

        static LimitTable Asce(string clause)
        {
            return new LimitTable
            {
                RowTitle = "Structure", ColTitle = "Risk Category", Clause = clause,
                Rows = new string[]
                {
                    "All other structures",
                    "Four stories or less, partitions and cladding detailed for the drift",
                    "Masonry cantilever shear walls",
                    "Other masonry shear walls"
                },
                Cols = new string[] { "I or II", "III", "IV" },
                Ratio = new double[,] { { 0.020, 0.015, 0.010 }, { 0.025, 0.020, 0.015 }, { 0.010, 0.010, 0.010 }, { 0.007, 0.007, 0.007 } }
            };
        }

        public static readonly List<SeismicCode> All = Build();

        public static SeismicCode Find(string id) { return All.FirstOrDefault(c => c.Id == id) ?? All[0]; }

        static List<SeismicCode> Build()
        {
            List<SeismicCode> list = new List<SeismicCode>();

            SeismicCode a16 = new SeismicCode
            {
                Id = "ASCE716", Name = "ASCE 7-16", UsesRho = true,
                Amplify = d => d.Cd / d.Ie, AmplifyText = "Cd / Ie", AmplifyClause = "Eq. 12.8-15",
                Limits = Asce("Table 12.12-1"), RhoClause = "12.12.1.1",
                ForceClause = "12.9.1.4.1", Drift = DriftScaling.MinimumOnly, DriftClause = "12.9.1.4.2",
                PeriodClause = "12.8.6.2",
                EdgeWhenTorsional = true, PlaceClause = "12.8.6", TirClause = "Table 12.3-1, Type 1a and 1b",
                ThetaMax = d => Min(0.5 / d.Cd, 0.25), ThetaDivided = true, ThetaClause = "12.8.7",
                GapAmplify = d => d.Cd / d.Ie, GapClause = "12.12.3", MassClause = "12.9.1.1", SoftClause = "12.3.2.2, exception 1"
            };
            list.Add(a16);

            SeismicCode a22 = new SeismicCode
            {
                Id = "ASCE722", Name = "ASCE 7-22", UsesRho = true,
                Amplify = d => d.Cd / d.Ie, AmplifyText = "Cd / Ie", AmplifyClause = "Eq. 12.8-16",
                Limits = Asce("Table 12.12-1"), RhoClause = "12.12.1.1",
                ForceClause = "12.9.1.4.1", Drift = DriftScaling.MinimumOnly, DriftClause = "12.9.1.4.2",
                PeriodClause = "12.8.6.2",
                EdgeWhenTorsional = true, PlaceClause = "12.8.6.5", TirClause = "Table 12.3-1, Type 1, and Eq. 12.3-2",
                AlsoIrregular = "The code also calls a building torsionally irregular when more than 75 % of the lateral strength of a story is on "
                    + "one side of the center of mass. Drift Box does not know the strength of your stories.",
                ThetaMax = d => Math.Max(0.1, Min(0.5 / d.Cd, 0.25)), ThetaDivided = true, ThetaClause = "12.8.7",
                GapAmplify = d => d.Cd / d.Ie, GapClause = "12.12.2", MassClause = "12.9.1.1", SoftClause = "12.3.2.2"
            };
            list.Add(a22);

            SeismicCode s5 = new SeismicCode
            {
                Id = "S2800V5", Name = "Standard 2800, 5th edition (Iran)", RName = "Ru", UsesRho = true, StartR = 7.5,
                Amplify = d => d.Cd / d.Ie, AmplifyText = "Cd / Ie", AmplifyClause = "Eq. 3-19",
                Limits = new LimitTable
                {
                    RowTitle = "Lateral system", ColTitle = "Importance group", Clause = "Table 3-5", DefaultCol = 2,
                    Rows = new string[] { "General", "With intermediate or ordinary moment frames (note 3)" },
                    Cols = new string[] { "1", "2", "3", "4" },
                    Ratio = new double[,] { { 0.010, 0.015, 0.020, 0.025 }, { 0.010, 0.0125, 0.015, 0.015 } }
                },
                RhoClause = "3-12-3, note 1",
                ForceClause = "3-10-1-4-1", Drift = DriftScaling.ToStatic, DriftClause = "3-10-1-4-2",
                PeriodClause = "3-12-5",
                EdgeWhenTorsional = true, PlaceClause = "3-12-1", TirClause = "3-3-1 (b)",
                PDeltaAlways = true, ThetaMax = d => Min(0.5 / d.Cd, 0.25), ThetaClause = "3-16-1",
                GapShare = 0.7, GapMinimum = 0.005, GapAmplify = d => d.Cd / d.Ie, GapClause = "3-12-7", MassClause = "3-10-1-2",
                Orthogonal30 = true, OrthogonalClause = "3-12-2, note", SoftClause = "3-3-2, note"
            };
            list.Add(s5);

            SeismicCode s4 = new SeismicCode
            {
                Id = "S2800V4", Name = "Standard 2800, 4th edition (Iran)", RName = "Ru", UsesIe = false, StartR = 7.5,
                Amplify = d => d.Cd, AmplifyText = "Cd", AmplifyClause = "Eq. 3-11",
                Limits = new LimitTable
                {
                    RowTitle = "Structure", ColTitle = "Height", Clause = "3-5-2", DefaultCol = 1,
                    Rows = new string[] { "All structures" },
                    Cols = new string[] { "Up to 5 stories", "More than 5 stories" },
                    Ratio = new double[,] { { 0.025, 0.020 } }
                },
                ForceShare = new double[] { 0.85, 0.90, 1.0 },
                ForceShareName = new string[] { "85 % (regular)", "90 % (irregular)", "100 % (very soft or very weak story, extreme torsion)" },
                ForceClause = "3-4-1-4", Drift = DriftScaling.ToStatic, DriftClause = "3-4-1-4 and 3-5-3",
                PeriodClause = "3-5-3",
                EdgeWhenTorsional = true, PlaceClause = "3-5-1 and 3-5-4", TirClause = "1-7-1 (b)",
                ThetaMax = d => Min(0.65 / d.Cd, 0.25), ThetaClause = "3-6",
                GapShare = 0.7, GapAmplify = d => d.Cd, GapClause = "3-5-6", MassClause = "3-4-1-2"
            };
            list.Add(s4);

            SeismicCode ec = new SeismicCode
            {
                Id = "EC8", Name = "Eurocode 8 (EN 1998-1:2004)", RName = "q", UsesCd = false, UsesIe = false, UsesNu = true, StartR = 4,
                Amplify = d => d.R * d.Nu, AmplifyText = "q \u03BD", AmplifyClause = "4.3.4 and 4.4.3.2",
                Limits = new LimitTable
                {
                    RowTitle = "Non-structural elements", ColTitle = "", Clause = "4.4.3.2",
                    Rows = new string[] { "Brittle, attached to the structure", "Ductile", "Not affected by the drift, or none" },
                    Cols = new string[] { "All classes" },
                    Ratio = new double[,] { { 0.005 }, { 0.0075 }, { 0.010 } }
                },
                ForceShare = new double[0], ForceShareName = new string[0],
                Drift = DriftScaling.None, DriftClause = "no scaling of the base shear in 4.3.3.3",
                PlaceClause = "4.4.2.2 (2), average displacements", TirLimit = double.PositiveInfinity, TirExtreme = double.PositiveInfinity,
                ThetaMax = d => 0.30, ThetaFactor = 0.20, ThetaDrift = d => d.R, ThetaClause = "4.4.2.2 (2) to (4)",
                GapAmplify = d => d.R, GapClause = "4.4.2.7", MassClause = "4.3.3.3.1 (3)"
            };
            list.Add(ec);

            SeismicCode ind = new SeismicCode
            {
                Id = "IS1893", Name = "IS 1893 (Part 1): 2016 (India)", UsesCd = false, UsesIe = false, FactorsInDrift = false, StartR = 5,
                Amplify = d => 1.0, AmplifyText = "1.0", AmplifyClause = "7.11.1.1, load factor 1.0",
                Limits = new LimitTable
                {
                    RowTitle = "Structure", ColTitle = "", Clause = "7.11.1.1",
                    Rows = new string[] { "All buildings" }, Cols = new string[] { "All" }, Ratio = new double[,] { { 0.004 } }
                },
                ForceClause = "7.7.3", Drift = DriftScaling.None, DriftClause = "7.11.1.2, displacements are not scaled",
                EdgeAlways = true, PlaceClause = "7.11.1.1, any story", TirClause = "Table 5 (i), Amendment 2",
                HasTheta = false, GapAmplify = d => d.R, GapClause = "7.11.3", MassClause = "7.7.5.2"
            };
            list.Add(ind);

            SeismicCode own = new SeismicCode
            {
                Id = "CUSTOM", Name = "Other code: my own factor and limit", UsesIe = false, Custom = true, StartCd = 1,
                Amplify = d => d.Cd, AmplifyText = "factor", AmplifyClause = "given by the user",
                Limits = new LimitTable
                {
                    RowTitle = "", ColTitle = "", Clause = "given by the user",
                    Rows = new string[] { "User" }, Cols = new string[] { "User" }, Ratio = new double[,] { { 0.020 } }
                },
                ForceClause = "given by the user", Drift = DriftScaling.None, DriftClause = "given by the user",
                EdgeWhenTorsional = true, PlaceClause = "", TirClause = "",
                HasTheta = false, GapAmplify = d => d.Cd, GapClause = ""
            };
            list.Add(own);
            return list;
        }

        public static string Percent(double v) { return (100 * v).ToString("0.###", CultureInfo.InvariantCulture) + " %"; }
    }
}
