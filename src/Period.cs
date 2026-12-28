// Drift Box - automatic seismic loads and the period of the softened model.
//
// ETABS calculates automatic seismic loads with the period of the analyzed model. With the
// stiffness reduction of the Direct Analysis Method that period is too long and the loads are too small,
// also for the full-stiffness drift cases, because they use the same load patterns. AISC 360-22,
// Commentary C2.3, excludes the period from the reduction. The loads that belong to the real period can
// be calculated for ASCE 7, Eurocode 8 and IS 1893: the base shear follows from the seismic coefficient,
// its distribution over the height from k(T) in ASCE 7; in the other two it does not depend on the period.
//
// The formula is only used after it has reproduced the coefficient that ETABS itself reports for
// the period ETABS has used. Otherwise nothing is corrected and the user is told so.

using System;
using System.Collections.Generic;
using System.Linq;

namespace DriftBox
{
    public class PeriodEffect
    {
        public string Pattern;
        public bool X;
        public double TUsed, TReal;         // s
        public double VRatio = 1;           // base shear with the real period over the one in the model
        public double[] Story;             // the same for the shear of every story
        public double[] Force;             // and for the force on every floor
        public bool Known = true;           // false: this code is not covered here
        public bool ByModes;                // the drifts were corrected with the modes, not story by story

        /// <summary>null when the load does not depend on the period, or when both periods give the same load.</summary>
        public static PeriodEffect Of(ModelInfo m, string pattern, int step, bool x, double tModel, double tReal, double[] shear)
        {
            SeismicPattern p;
            if (!m.Seismic.TryGetValue(pattern, out p) || !p.PeriodType.StartsWith("Program", StringComparison.OrdinalIgnoreCase)) return null;
            SeismicPattern q;                        // the values ETABS has used are listed for every step
            if (p.Steps < 2 || !m.Seismic.TryGetValue(pattern + "(" + Math.Max(1, step) + "/" + p.Steps + ")", out q)) q = p;
            if (double.IsNaN(tModel) || double.IsNaN(tReal)) return null;
            bool told = !double.IsNaN(q.TUsed) && !double.IsNaN(q.CUsed);      // not every code has these columns
            // the table shows three decimals; the period of the mode is taken when it is the same number
            double used = !told || Math.Abs(q.TUsed - tModel) < 0.0011 ? tModel : q.TUsed;
            // a period that ETABS has cut off at Cu Ta stays cut off
            double real = Math.Min(tReal, used);
            PeriodEffect e = new PeriodEffect { Pattern = pattern, X = x, TUsed = used, TReal = real };
            if (used - real < 0.002 * used) return null;
            bool asce = p.CodeTable.StartsWith("ASCE 7-");
            Func<double, double> cs = !told ? null : asce ? Asce(p, used, q.CUsed) : p.CodeTable.StartsWith("Eurocode8") ? Eurocode(p, used, q.CUsed)
                : p.CodeTable.StartsWith("IS 1893") ? Indian(p, used, q.CUsed) : null;
            if (cs == null) { e.Known = false; return e; }
            e.VRatio = cs(real) / cs(used);
            // only in ASCE 7 does the distribution over the height depend on the period
            Distribute(m, p, shear, asce ? K(real) - K(used) : 0, e);
            return e;
        }

        static bool Same(double a, double b) { return Math.Abs(a / b - 1) < 0.002; }

        /// <summary>Cs(T) of 12.8.1.1, in the variant that gives the coefficient reported by ETABS.</summary>
        static Func<double, double> Asce(SeismicPattern p, double t, double c)
        {
            double r = p.R / p.I;
            if (!(r > 0) || !(p.SDS > 0) || !(p.SD1 > 0)) return null;
            foreach (bool siteException in new bool[] { false, true })            // ASCE 7-16, 11.4.8
                foreach (bool minimum in new bool[] { true, false })              // 0.044 SDS Ie need not be used for drift
                {
                    bool se = siteException, mn = minimum;
                    Func<double, double> f = delegate(double T)
                    {
                        double ts = p.SD1 / p.SDS, v = p.SDS / r;
                        double falling = !double.IsNaN(p.TL) && T > p.TL ? p.SD1 * p.TL / (T * T * r) : p.SD1 / (T * r);
                        if (se) v = T <= 1.5 * ts ? v : Math.Min(v, 1.5 * falling); else v = Math.Min(v, falling);
                        if (mn) v = Math.Max(v, Math.Max(0.044 * p.SDS * p.I, 0.01));
                        if (p.S1 >= 0.6) v = Math.Max(v, 0.5 * p.S1 / r);
                        return v;
                    };
                    if (Same(f(t), c)) return f;
                }
            return null;
        }

        /// <summary>Sd(T)/g of EN 1998-1, 3.2.2.5 (4). ETABS lists S, TB, TC and TD for every country; the factor lambda is not in its
        /// coefficient.</summary>
        static Func<double, double> Eurocode(SeismicPattern p, double t, double c)
        {
            double a = p.Ag * p.S, top = 2.5 / p.R;
            if (!(a > 0) || !(p.R > 0) || !(p.TC > 0) || !(p.TD > 0)) return null;
            double low = p.Beta > 0 ? p.Beta * p.Ag : 0;
            Func<double, double> f = T => T < p.TB ? a * (2 / 3.0 + T / p.TB * (top - 2 / 3.0)) : T <= p.TC ? a * top
                : Math.Max(low, a * top * (T <= p.TD ? p.TC / T : p.TC * p.TD / (T * T)));
            return Same(f(t), c) ? f : null;
        }

        /// <summary>Ah of IS 1893 (Part 1), 6.4.2, with the least value of Table 7 (2016) or without it (2002).</summary>
        static Func<double, double> Indian(SeismicPattern p, double t, double c)
        {
            string site = p.Site.Replace("Type", "").Trim();
            int s = site == "I" || site == "1" ? 0 : site == "II" || site == "2" ? 1 : site == "III" || site == "3" ? 2 : -1;
            if (s < 0 || !(p.Z > 0) || !(p.I > 0) || !(p.R > 0)) return null;
            double flat = new double[] { 0.40, 0.55, 0.67 }[s], k = new double[] { 1.00, 1.36, 1.67 }[s], end = new double[] { 0.25, 0.34, 0.42 }[s];
            double table7 = p.Z < 0.13 ? 0.007 : p.Z < 0.20 ? 0.011 : p.Z < 0.30 ? 0.016 : 0.024;
            foreach (double least in new double[] { table7, 0 })
            {
                double low = least;
                Func<double, double> f = T => Math.Max(low, p.Z / 2 * p.I / p.R * (T <= flat ? 2.5 : T <= 4 ? k / T : end));
                if (Same(f(t), c)) return f;
            }
            return null;
        }

        /// <summary>Exponent of the vertical distribution, 12.8.3.</summary>
        static double K(double t) { return t <= 0.5 ? 1 : t >= 2.5 ? 2 : 1 + (t - 0.5) / 2; }

        static void Distribute(ModelInfo m, SeismicPattern p, double[] shear, double dk, PeriodEffect e)
        {
            int n = m.Stories.Count;
            double ratio = e.VRatio;
            double[] f = e.Story = Enumerable.Repeat(ratio, n).ToArray();
            e.Force = Enumerable.Repeat(ratio, n).ToArray();
            Story bottom = m.Find(p.Bottom);
            int first = bottom == null ? 0 : bottom.Index + 1;
            double z0 = bottom == null ? m.BaseElev : bottom.Elev;
            double[] now = new double[n], then = new double[n];
            while (n > first && double.IsNaN(shear[n - 1])) n--;           // stories without any member at the top of the list
            for (int i = n - 1; i >= first; i--)
            {
                if (double.IsNaN(shear[i])) return;
                double above = i + 1 < n && !double.IsNaN(shear[i + 1]) ? Math.Abs(shear[i + 1]) : 0;
                double force = Math.Abs(shear[i]) - above;
                now[i] = Math.Abs(shear[i]);
                then[i] = (i + 1 < n ? then[i + 1] : 0) + force * Math.Pow(m.Stories[i].Elev - z0, dk);
            }
            if (first >= n || now[first] <= 0 || then[first] <= 0) return;
            for (int i = first; i < n; i++)
            {
                if (now[i] > 0) f[i] = ratio * (then[i] / then[first]) / (now[i] / now[first]);
                e.Force[i] = ratio * Math.Pow(m.Stories[i].Elev - z0, dk) * now[first] / then[first];
            }
        }
    }
}
