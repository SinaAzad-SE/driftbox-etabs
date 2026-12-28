// Drift Box - forces and lengths as they are shown: SI, metric with tonf, or US customary.

using System;
using System.Globalization;
using ETABSv1;

namespace DriftBox
{
    /// <summary>How numbers are written. The units follow the model; the user can choose others at the foot of the window.</summary>
    public class Units
    {
        public string Force = "kN";
        public Units() { }
        public Units(string force) { if (force == "kip" || force == "tonf") Force = force; }

        public static readonly string[] Choices = { "kN", "tonf", "kip" };

        public static Units For(ModelInfo m, Options o) { return new Units(o.Force.Length > 0 || m == null ? o.Force : m.Force); }

        /// <summary>The force unit that belongs to the units a model was made in.</summary>
        public static string Of(eUnits u)
        {
            string s = u.ToString();
            return s.StartsWith("lb") || s.StartsWith("kip") ? "kip" : s.StartsWith("kgf") || s.StartsWith("Ton") ? "tonf" : "kN";
        }

        public bool Us { get { return Force == "kip"; } }
        double KnPerForce { get { return Force == "kip" ? 4.4482216152605 : Force == "tonf" ? 9.80665 : 1; } }
        public string Small { get { return Us ? "in" : "mm"; } }
        public string Height { get { return Us ? "ft" : "m"; } }
        public string F(double kn) { return T(kn / KnPerForce, "#,0"); }
        public string L(double m) { return T(Us ? m / 0.0254 : 1000 * m, Us ? "0.00" : "0.0"); }
        public string H(double m) { return T(Us ? m / 0.3048 : m, "0.00"); }
        public string K(double knPerM) { return T(knPerM / KnPerForce * (Us ? 0.0254 : Force == "tonf" ? 0.01 : 0.001), "#,0.0"); }
        public string KName { get { return Us ? "kip/in" : Force == "tonf" ? "tonf/cm" : "kN/mm"; } }
        public string Name { get { return Force + ", " + Height; } }
        public static string T(double v, string f)
        {
            return double.IsNaN(v) || double.IsInfinity(v) ? "" : v.ToString(f, CultureInfo.InvariantCulture);
        }
    }
}
