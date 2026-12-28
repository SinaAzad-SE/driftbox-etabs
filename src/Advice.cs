// Drift Box - the notes and warnings that go with a check. Each one says what was found in the
// model, why it matters and what can be done, with the clause it rests on.

using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using ETABSv1;

namespace DriftBox
{
    public static class Advice
    {
        static string F(double v, string f) { return v.ToString(f, CultureInfo.InvariantCulture); }
        static string List(IEnumerable<string> l)
        {
            string[] a = l.Distinct().Select(Bidi.Name).ToArray();
            return string.Join(", ", a.Take(8)) + (a.Length > 8 ? " and " + (a.Length - 8) + " more" : "");
        }

        public static void Write(Etabs e, ModelInfo m, Geometry g, Options o, CheckResult c)
        {
            List<CaseInfo> used = c.X.Used.Concat(c.Y.Used).Select(r => r.Case).Distinct().ToList();
            DirectionCheck[] quake = new DirectionCheck[] { c.X, c.Y };
            if (o.DefaultFactors && quake.Any(d => d.Checked) && !o.Code.FactorsInDrift)
                c.Note(1, "defaultgap", o.Code.RName + " is not given in the model",
                    "The drift does not depend on it, but the seismic gap does. Enter the value of your lateral system before you use the gap.",
                    o.Code.Name + ", " + o.Code.GapClause);
            else if (o.DefaultFactors && quake.Any(d => d.Checked))
            {
                bool one = !o.Code.UsesCd && !o.Code.UsesIe;
                string what = o.Code.Custom ? "The factor on the drift is not given yet"
                    : (o.Code.UsesCd && o.Code.UsesIe ? o.Code.RName + ", Cd and Ie" : o.Code.UsesCd ? o.Code.RName + " and Cd" : o.Code.RName)
                    + (one ? " is" : " are") + " not given in the model";
                string enter = o.Code.Custom ? "Enter your factor and your limit" : "Enter the value" + (one ? "" : "s") + " of your lateral system";
                Finding f = c.Note(2, "default", what, enter + " before you use the result.", "");
                f.Line = what + ". " + enter + ".";
                foreach (DirectionCheck d in quake) d.NotFinal(f.Line, true);
            }
            if (m.Outdated.Count > 0 && used.Any(q => q.Own))
            {
                Finding f = c.Note(2, "old", "The full-stiffness cases are out of date", string.Join(" ", m.Outdated.Take(5))
                    + " Press Update and run the analysis.", "");
                foreach (DirectionCheck d in quake.Where(q => q.Used.Any(r => r.Case.Own))) d.NotFinal(f.Line, true);
            }
            Stiffness(m, c, used);
            Directions(m, o, c);
            PDelta(m, o, c);
            Eccentricity(m, c, used);
            Irregular(o, c);
            Shears(m, o, c);
            Modes(o, c);
            SoftPeriod(m, c);
            Period(m, o, c, used);
            Stories(m, g, o, c);
            Concrete(e, m, c, used);
        }

        // ---- stiffness ---------------------------------------------------------------------------

        static void Stiffness(ModelInfo m, CheckResult c, List<CaseInfo> used)
        {
            List<CaseInfo> reduced = used.Where(q => !q.Own && !q.IsCombo && !q.StartsFrom.StartsWith(ModelReader.OwnPrefix)).ToList();
            if (c.Reduction.Active && reduced.Count > 0)
            {
                c.Note(1, "reduced", "These drifts come from reduced stiffness",
                    c.Reduction.Reduced + " of " + c.Reduction.Elements + " frame elements were analyzed with a stiffness factor down to "
                        + F(c.Reduction.Smallest, "0.###") +
                    " (Direct Analysis Method). The reduction is meant for strength, not for drift, so the drifts of "
                        + List(reduced.Select(q => q.Name)) +
                    " are larger than they need to be. Add the full-stiffness cases to get both in the same model.",
                    "AISC 360-22, Commentary C2.3");
                if (m.Reduction.StartsWith("No", StringComparison.OrdinalIgnoreCase))
                    c.Note(1, "stale", "The stiffness factor is still in the model",
                        "The design preferences say \"No Modification\", but the elements still carry the factor of the last steel design. ETABS "
                        + "takes it off only after the steel design and the analysis have been run again.", "");
            }
            else if (used.Any(q => q.Own))
                c.Note(0, "full", "Drifts from full stiffness",
                    "The selected full-stiffness cases take the reduction of the Direct Analysis Method off. Strength design keeps its own cases.",
                    "AISC 360-22, Commentary C2.3");
        }

        // ---- directions --------------------------------------------------------------------------

        static void Directions(ModelInfo m, Options o, CheckResult c)
        {
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y })
            {
                if (d.Checked || c.WindX == null) continue;
                if (!c.X.Checked && !c.Y.Checked) continue;
                bool any = m.Cases.Any(q => q.IsLateral && !q.IsCombo && q.Kind != Kind.Wind && (d.X ? q.ActsX : q.ActsY));
                if (any) c.Note(1, "dir" + d.Name, "Direction " + d.Name + " is not checked", d.WhyNot + " Seismic cases for " + d.Name
                    + " exist in the model; select them to check it.", "");
                else c.Note(0, "dir" + d.Name, "Only one direction in this model", "No seismic load case acts in " + d.Name + ", so only "
                    + (d.X ? "Y" : "X") + " is checked.", "");
            }
            foreach (StepResult r in c.Steps.Where(q => q.Case.Kind != Kind.Combination && o.Use.Contains(q.Case.Name) && !q.ActsX
                && !q.ActsY).GroupBy(q => q.Case.Name).Select(q => q.First()))
                c.Note(0, "nolateral", Bidi.Name(r.Case.Name) + " has no lateral base shear",
                    "The case is selected but does not push the building sideways, so it is left out.", "");
            List<CaseInfo> history = c.X.Used.Concat(c.Y.Used).Where(r => r.Case.Kind == Kind.History).Select(r => r.Case).Distinct().ToList();
            if (history.Any(q => !q.Nonlinear))
                c.Note(1, "history", "Linear time histories are part of the check", List(history.Where(q => !q.Nonlinear).Select(q => q.Name))
                    + ": the largest drift over the time is multiplied by " + o.Code.AmplifyText
                    + ", as for the other cases. The ground motion must be scaled for the design earthquake and divided by " + o.Code.RName
                    + (o.Code.UsesIe ? "/Ie" : "") + ".", "");
            if (history.Any(q => q.Nonlinear))
                c.Note(1, "nonlinear", "Nonlinear time histories are part of the check", List(history.Where(q => q.Nonlinear).Select(q => q.Name))
                    + ": the largest drift over the time is taken as it is, without " + o.Code.AmplifyText
                    + ". Look up which limit the code sets for nonlinear analysis.", "");
            if (c.WindX != null && !c.WindX.Checked && !c.WindY.Checked && m.Cases.Any(q => q.Kind == Kind.Wind))
                c.Note(0, "wind", "Wind is not checked",
                    "Tick the wind cases at service level, for example with 10 years return period, to compare their drift with h/"
                    + F(o.WindLimit, "0.##") + ".", "");
            List<string> combos = c.X.Used.Concat(c.Y.Used).Where(r => r.Case.IsCombo).Select(r => r.Case.Name).ToList();
            if (combos.Count > 0)
                c.Note(1, "combo", "Combinations are part of the check",
                    List(combos) + ": the factors of a combination are multiplied by Cd/Ie as well. Use combinations with a factor of 1.0 on the "
                        + "earthquake.", "");
        }

        // ---- second order ------------------------------------------------------------------------

        static void PDelta(ModelInfo m, Options o, CheckResult c)
        {
            if (!o.Code.HasTheta) return;
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y }.Where(q => q.Checked))
            {
                List<StoryLine> over = d.Lines.Where(l => l.Theta > l.ThetaMax).ToList();
                bool soft = c.Reduction.Active && d.Plain != null && !d.Plain.Case.Own;
                if (over.Count > 0)
                {
                    double most = over.Max(l => l.Theta), less = most / (1 + most);
                    bool divide = o.Code.ThetaDivided && d.PDeltaInAnalysis, fine = divide && less <= over[0].ThetaMax;
                    c.Note(soft || fine ? 1 : 2, "thetamax" + d.Name, "Stability coefficient above the limit in " + d.Name,
                        "\u03B8 reaches " + F(most, "0.000") + " on " + List(over.OrderByDescending(l => l.Theta).Select(l => l.S.Name))
                            + ", the limit is " + F(over[0].ThetaMax, "0.000") + "." +
                        (divide ? " The analysis has P-Delta, so the code permits comparing \u03B8/(1 + \u03B8) = " + F(less, "0.000")
                            + " with the limit" + (fine ? ", and that is within it." : ".") : "") +
                        (soft ? " This value comes from the reduced stiffness. Look at it again with the full-stiffness cases." : fine ? ""
                            : " The structure has to be made stiffer."), o.Code.Name + ", " + o.Code.ThetaClause);
                }
                if (d.PDeltaInAnalysis) continue;
                double top = d.Lines.Select(l => l.PDelta).DefaultIfEmpty(1).Max(),
                    theta = d.Lines.Where(l => !double.IsNaN(l.Theta)).Select(l => l.Theta).DefaultIfEmpty(0).Max();
                if (theta > o.Code.ThetaFactor) d.NotFinal("P-Delta has to be in the analysis in " + d.Name + ".", true);
                if (theta > o.Code.ThetaFactor)
                    c.Note(2, "thetafactor" + d.Name, "P-Delta has to be in the analysis in " + d.Name, "\u03B8 reaches " + F(theta, "0.000")
                        + ". The factor 1/(1 \u2212 \u03B8) is allowed up to " + F(o.Code.ThetaFactor, "0.00")
                        + " only. Choose a P-Delta option in ETABS (Define > P-Delta Options).", o.Code.Name + ", " + o.Code.ThetaClause);
                if (top > 1)
                    c.Note(1, "pdelta" + d.Name, "P-Delta is not in the analysis in " + d.Name,
                        "The drifts were multiplied by 1/(1 \u2212 \u03B8), at most " + F(top, "0.000")
                            + ". A P-Delta option in ETABS (Define > P-Delta Options) does this more exactly.",
                            o.Code.Name + ", " + o.Code.ThetaClause);
                else if (!o.Code.PDeltaAlways && d.Lines.Any(l => !double.IsNaN(l.Theta)))
                    c.Note(0, "pdelta" + d.Name, "P-Delta may be left out in " + d.Name,
                        "\u03B8 is " + F(d.Lines.Where(l => !double.IsNaN(l.Theta)).Max(l => l.Theta), "0.000") + " at most, below "
                        + F(o.Code.ThetaFree, "0.00") + ".", o.Code.Name + ", " + o.Code.ThetaClause);
            }
            if (c.X.Lines.Concat(c.Y.Lines).Any() && c.X.Lines.Concat(c.Y.Lines).All(l => double.IsNaN(l.Theta)))
                c.Note(1, "notheta", "\u03B8 could not be calculated", "No linear static case with a gravity load pattern has results.",
                    o.Code.ThetaClause);
        }

        // ---- torsion -----------------------------------------------------------------------------

        static void Eccentricity(ModelInfo m, CheckResult c, List<CaseInfo> used)
        {
            List<string> none = new List<string>();
            foreach (CaseInfo q in used.Where(k => !k.IsCombo))
            {
                if (q.Kind == Kind.Spectrum) { if (q.Ecc <= 0 && !q.EccOverrides) none.Add(q.Name); continue; }
                foreach (KeyValuePair<string, double> p in q.Patterns)
                {
                    SeismicPattern s;
                    if (m.Seismic.TryGetValue(p.Key, out s) && (s.Ecc <= 0 || !(s.Xp || s.Xm || s.Yp || s.Ym))) none.Add(q.Name);
                }
            }
            if (none.Count > 0 && none.Distinct().Count() == used.Count(k => !k.IsCombo))
                c.Note(1, "noecc", "No accidental eccentricity in the selected cases",
                    List(none) + ": the 5 % eccentricity is not included, so torsion may be missed.", "");
        }

        static void Irregular(Options o, CheckResult c)
        {
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y }.Where(q => q.Torsional))
                c.Note(1, "tir" + d.Name, (d.Extreme ? "Extreme torsional irregularity in " : "Torsional irregularity in ") + d.Name,
                    "The largest story drift is " + F(d.TirMax, "0.00") + " times the average on " + Bidi.Name(d.TirStory) + " (limit "
                        + F(o.Code.TirLimit, "0.0") + (d.Extreme ? ", extreme above " + F(o.Code.TirExtreme, "0.0") : "") + ")." +
                    (c.X.UseEdge || c.Y.UseEdge ? " The drift is therefore checked at the edges of the floor, not at the center of mass." : "") +
                    (d.Lines.Any(l => l.Ax > 1.001) ? " The accidental torsion has to be amplified, by up to "
                        + F(d.Lines.Where(l => !double.IsNaN(l.Ax)).Max(l => l.Ax), "0.00") + "." : ""),
                    o.Code.Name + ", " + o.Code.TirClause);
            if (o.Code.AlsoIrregular.Length > 0 && !c.X.Torsional && !c.Y.Torsional && (c.X.Checked || c.Y.Checked))
                c.Note(0, "strength", "One criterion for torsion is not checked", o.Code.AlsoIrregular, o.Code.Name + ", " + o.Code.TirClause);
        }

        // ---- base shear --------------------------------------------------------------------------

        static void Shears(ModelInfo m, Options o, CheckResult c)
        {
            Units u = Units.For(m, o);
            foreach (SpectrumScale s in c.Scales.Where(q => !q.Case.Own))
            {
                if (double.IsNaN(s.StaticForce) || s.DriftOnly || s.PartOf.Length > 0) continue;
                double have = s.V / (s.Share * s.StaticForce);
                if (have < 0.995)
                    c.Note(1, "vs" + s.Case.Name, "Base shear of " + Bidi.Name(s.Case.Name) + " is too small",
                        u.F(s.V) + " " + u.Force + " is " + F(100 * s.V / s.StaticForce, "0.0") + " % of the static base shear " + u.F(s.StaticForce)
                            + " " + u.Force + " (" + s.StaticForceFrom + "); the code asks for " + SeismicCode.Percent(s.Share)
                            + ". New scale factor: " + F(s.FactorNew, "0.####") + ".",
                        o.Code.Name + ", " + o.Code.ForceClause);
                else if (s.FactorNow > 1.005 * s.FactorNew)
                    c.Note(0, "vs" + s.Case.Name, Bidi.Name(s.Case.Name) + " is scaled more than needed", "A factor of " + F(s.FactorNew, "0.####")
                        + " would be enough, the model has " + F(s.FactorNow, "0.####") + ".", o.Code.Name + ", " + o.Code.ForceClause);
            }
            foreach (SpectrumScale s in c.Scales.Where(q => o.Use.Contains(q.Case.Name) && Math.Abs(q.DriftOnResults - 1) > 0.002))
                c.Note(0, "vd" + s.Case.Name, "Drifts of " + Bidi.Name(s.Case.Name) + " are multiplied by " + F(s.DriftOnResults, "0.000"),
                    (s.DriftMultiplier > 1 ? "Base shear for drift: " + u.F(s.StaticDrift) + " " + u.Force + ", " + s.DriftWhy + ". " : "")
                        + (Math.Abs(s.FactorNow / s.FactorBase - 1) > 0.002 ? "The matching of the member forces, "
                        + F(s.FactorNow / s.FactorBase, "0.000") + ", is taken out of the drifts." : ""),
                    o.Code.Name + ", " + o.Code.DriftClause);
        }

        static void Modes(Options o, CheckResult c)
        {
            foreach (ModalShare s in c.Modal)
            {
                bool x = c.X.Checked && s.X < o.Code.MassShare - 1e-6, y = c.Y.Checked && s.Y < o.Code.MassShare - 1e-6;
                if (x || y)
                    c.Note(1, "modes" + s.Case, "Too few modes in " + s.Case,
                        s.Modes + " modes hold " + (x ? SeismicCode.Percent(Math.Round(s.X, 3)) + " of the mass in X" : "") + (x && y ? " and " : "")
                            + (y ? SeismicCode.Percent(Math.Round(s.Y, 3)) + " in Y" : "") + "; at least " + SeismicCode.Percent(o.Code.MassShare)
                            + " is needed. Raise the number of modes. In a building with a basement the stiff lower part can hold the missing mass.",
                        o.Code.Name + ", " + o.Code.MassClause);
            }
        }

        /// <summary>Automatic loads that ETABS has calculated with the period of the softened model.</summary>
        static void SoftPeriod(ModelInfo m, CheckResult c)
        {
            List<string> open = c.X.Used.Concat(c.Y.Used).Where(q => q.Case.Own && Setup.FollowsPeriod(m, q.Case)).Select(q => q.Case.Name).ToList();
            if (c.Reduction.Active && open.Count > 0 && !c.PeriodsRead)
            {
                List<string> need = m.Cases.Where(q => q.Kind == Kind.Modal && !q.Done
                    && m.Cases.Any(z => z.Own && z.Kind == Kind.Modal && (z == q || z.Name == ModelReader.OwnPrefix + q.Name))).Select(q =>
                    q.Name).ToList();
                bool any = m.Cases.Any(q => q.Kind == Kind.Modal && !q.Own);
                Finding f = c.Note(2, "noT", "The automatic loads are too small",
                    List(open) + ": ETABS has calculated these loads with the period of the reduced stiffness. To correct them Drift Box needs " +
                    (need.Count > 0 ? "the results of " + List(need) + ". Press Run analysis."
                        : "the results of a modal case, with and without the reduction. " + (any ? "" : "Define a modal case in ETABS. ")
                        + "Press Update and run the analysis."), "AISC 360-22, Commentary C2.3");
                f.Line = "The automatic loads are too small: "
                    + (need.Count > 0 ? List(need) + (need.Count == 1 ? " has" : " have") + " no results yet." : "a modal case is needed.");
                foreach (DirectionCheck d in new DirectionCheck[] { c.X,
                    c.Y }.Where(q => q.Used.Any(r => open.Contains(r.Case.Name)))) d.NotFinal(f.Line, false);
            }
            List<PeriodEffect> known = c.Periods.Where(p => p.Known && Math.Abs(p.VRatio - 1) > 0.002).ToList();
            Func<string, bool> drift = p => { eLoadPatternType t; return m.PatternType.TryGetValue(p, out t) && (int)t == 61; };
            foreach (PeriodEffect p in known.Where(q => !drift(q.Pattern)))
                c.Note(1, "softT" + p.Pattern, Bidi.Name(p.Pattern) + " was calculated with too long a period",
                    "ETABS has used T = " + F(p.TUsed, "0.000") + " s from the model with reduced stiffness; with the real stiffness it is "
                        + F(p.TReal, "0.000") + " s and the base shear is " + F(100 * (p.VRatio - 1), "0.0") +
                    " % larger. This load also designs the members. Set the period of " + Bidi.Name(p.Pattern) + " to " + F(p.TReal, "0.000")
                        + " s (User Defined) in Define > Load Patterns.", "AISC 360-22, Commentary C2.3");
            List<PeriodEffect> used = known.Where(q => c.Steps.Any(r => r.Case.Own && r.Case.Patterns.Any(z => z.Key == q.Pattern))).ToList();
            if (used.Count > 0)
                c.Note(0, "realT", "Drift loads are taken with the real period",
                    string.Join("; ", used.Select(p => Bidi.Name(p.Pattern) + ": T " + F(p.TUsed, "0.000") + " \u2192 " + F(p.TReal, "0.000")
                        + " s, base shear \u00D7 " + F(p.VRatio, "0.000"))) + ". The drifts of the full-stiffness cases are corrected for it"
                        + (used.All(p => p.ByModes) ? "." : "; the correction follows the story shears here and is approximate."),
                        "AISC 360-22, Commentary C2.3");
            List<PeriodEffect> other = c.Periods.Where(p => !p.Known).ToList();
            Func<DirectionCheck, bool> uses = d => d.Used.Any(r => r.Case.Own && r.Case.Patterns.Any(z => other.Any(p => p.Pattern == z.Key)));
            foreach (DirectionCheck d in new DirectionCheck[] { c.X, c.Y }.Where(uses)) d.NotFinal("Check the period of the automatic loads.", false);
            if (other.Count > 0)
                c.Note(uses(c.X) || uses(c.Y) ? 2 : 1, "unknownT", "Check the period of the automatic loads", List(other.Select(p => p.Pattern))
                    + ": ETABS has used the period of the model with reduced stiffness, " + F(other[0].TUsed, "0.000") + " s instead of "
                    + F(other[0].TReal, "0.000") +
                    " s. Drift Box does not correct the loads of this code. Give the real period as User Defined in Define > Load Patterns.",
                        "AISC 360-22, Commentary C2.3");
        }

        static void Period(ModelInfo m, Options o, CheckResult c, List<CaseInfo> used)
        {
            if (o.Code.PeriodClause.Length == 0) return;
            List<string> strength = used.Where(q => q.Kind == Kind.Seismic).Select(q => q.Name).ToList();
            if (strength.Count > 0 && !m.PatternType.Values.Any(t => (int)t == 61))
                c.Note(0, "period", "Drift may use the computed period",
                    List(strength) + ": these loads are also used for strength, where the period has an upper limit. For drift the code allows the "
                        + "computed period without that limit. A load pattern of type \"Seismic (Drift)\" gives the smaller load.", o.Code.Name + ", " + o.Code.PeriodClause);
        }

        // ---- geometry ----------------------------------------------------------------------------

        static void Stories(ModelInfo m, Geometry g, Options o, CheckResult c)
        {
            if (m.Towers.Count > 1) c.Note(0, "towers", "The model has " + m.Towers.Count + " towers",
                "This is the check of tower " + Bidi.Name(m.Tower) + ". Each tower has its own check: choose the next one in the panel on the left.",
                "");
            List<DirectionCheck> dirs = new DirectionCheck[] { c.X, c.Y }.Where(d => d.Checked).ToList();
            if (dirs.Count == 0) return;

            // the level the seismic loads start from, against the level the check starts from
            List<string> bottom = m.Seismic.Values.Where(s => s.Bottom.Length > 0 && (s.ActsX || s.ActsY)).Select(s => m.Tower.Length > 0
                && s.Bottom.StartsWith(m.Tower + "-") ? s.Bottom.Substring(m.Tower.Length + 1) : s.Bottom).Distinct().ToList();
            string from = o.BaseStory.Length == 0 ? m.BaseName : o.BaseStory;
            if (bottom.Count == 1 && bottom[0] != from)
                c.Note(1, "base", "The seismic loads start at " + Bidi.Name(bottom[0]), "The check starts at " + Bidi.Name(from) + ". Choose "
                    + Bidi.Name(bottom[0]) + " as the seismic base if the part below it is a basement.", "");

            foreach (DirectionCheck d in dirs)
            {
                List<string> off = new List<string>();
                foreach (StoryLine n in d.Lines)
                    foreach (StepResult r in d.Used)
                    {
                        JointDrift j = d.X ? r.OffX[n.S.Index] : r.OffY[n.S.Index];
                        if (j != null) off.Add(Bidi.Name(n.S.Name) + ", joint " + j.J.Label);
                    }
                if (off.Count > 0)
                    c.Note(0, "off" + d.Name, "Joints outside the diaphragm move more in " + d.Name,
                        List(off) + ". They are left out of the check (stairs, canopies, single columns). Look at them if they belong to the structure.", "");
            }
            foreach (Story s in m.Stories.Where(q => q.Index > 0 && q.Mass > 0 && !o.Skip.Contains(q.Name)))
            {
                Story below = m.Stories[s.Index - 1];
                if (s.Index == m.Stories.Count - 1 && below.Mass > 0 && s.Mass < 0.25 * below.Mass)
                    c.Note(0, "pent", Bidi.Name(s.Name) + " looks like a penthouse", "It has " + F(100 * s.Mass / below.Mass, "0")
                        + " % of the mass of the story below. Take it out of the check if the code treats it separately.", "");
            }
            StepResult one = dirs[0].Used[0];
            List<string> split = dirs[0].Lines.Where(l =>
                one.Joints[l.S.Index].Where(j => j.J.Diaphragm.Length > 0).GroupBy(j => j.J.Diaphragm).Count(q => q.Count() > 1) > 1).Select(l =>
                l.S.Name).ToList();
            if (split.Count > 0)
                c.Note(0, "split", "Several diaphragms on one floor",
                    List(split) + ": drift, torsion and Ax are taken for each diaphragm by itself, and the largest value counts. \u03B8 and the "
                        + "story stiffness belong to the whole story, because ETABS gives one story shear. To check two buildings on one podium "
                            + "separately, define them as towers in ETABS.", "");
            if (!g.AnyDiaphragm) c.Note(0, "nodia", "No diaphragm is assigned",
                "The drift is the largest one of all column lines. Torsional irregularity is not evaluated.", "");
            foreach (DirectionCheck d in dirs)
            {
                List<StoryLine> soft = d.Lines.Take(Math.Max(0, d.Lines.Length - 2)).Where(l => l.Above > 1.3).ToList();
                if (o.Code.SoftClause.Length > 0 && soft.Count > 0)
                    c.Note(0, "soft" + d.Name, "Stiffness changes over the height in " + d.Name,
                        "The drift ratio of " + List(soft.Select(l => l.S.Name))
                        + " is more than 1.3 times that of the story above, so the check for a soft story cannot be skipped.",
                        o.Code.Name + ", " + o.Code.SoftClause);
            }
        }

        // ---- concrete ----------------------------------------------------------------------------

        /// <summary>Concrete frames and walls without any reduction of the stiffness: cracking is not considered.</summary>
        static void Concrete(Etabs e, ModelInfo m, CheckResult c, List<CaseInfo> used)
        {
            if (used.Count == 0) return;
            int frames = GrossFrames(e), walls = GrossWalls(e);
            if (frames + walls == 0) return;
            string beams = frames + " concrete frame member" + (frames == 1 ? "" : "s"), panels = walls + " concrete wall panel"
                + (walls == 1 ? "" : "s");
            List<string> what = new List<string>();
            if (frames > 0) what.Add(beams + (frames == 1 ? " has" : " have") + " a bending stiffness factor of 1.0");
            if (walls > 0) what.Add(panels + (walls == 1 ? " has" : " have") + " a factor f22 of 1.0");
            Finding note = c.Note(1, "crack", "Concrete members with uncracked stiffness",
                string.Join(" and ", what) + ". Seismic drift has to be calculated with cracked sections, for example " +
                (frames > 0 ? "0.35 Ig for beams and 0.70 Ig for columns" : "") + (frames > 0 && walls > 0 ? ", " : "")
                    + (walls > 0 ? "0.35 Ig for cracked and 0.70 Ig for uncracked walls" : "") + ".",
                "ACI 318-19, Table 6.6.3.1.1(a); ASCE 7, 12.7.3; EN 1998-1, 4.3.1 (6); Standard 2800, 3-12-6");
            note.Line = (frames > 0 && walls > 0 ? beams + " and " + panels : frames > 0 ? beams : panels) + (frames + walls == 1 ? " has" : " have")
                + " uncracked stiffness. Seismic drift is calculated with cracked sections.";
        }

        static int GrossWalls(Etabs e)
        {
            int n = 0, np = 0, count = 0;
            string[] name = null, point = null;
            ETABSv1.eAreaDesignOrientation[] o = null;
            int[] end = null;
            double[] x = null, y = null, z = null;
            if (e.M.AreaObj.GetAllAreas(ref n, ref name, ref o, ref np, ref end, ref point, ref x, ref y, ref z) != 0) return 0;
            Dictionary<string, double> f22 = new Dictionary<string, double>();         // property -> its factor; 0 when it is no concrete wall
            for (int i = 0; i < n; i++)
            {
                if (o[i] != ETABSv1.eAreaDesignOrientation.Wall) continue;
                string prop = "";
                if (e.M.AreaObj.GetProperty(name[i], ref prop) != 0 || string.IsNullOrEmpty(prop)) continue;
                double f;
                double[] v = null;
                if (!f22.TryGetValue(prop, out f))
                {
                    f = 0;
                    eWallPropType kind = eWallPropType.Specified;
                    eShellType shell = eShellType.ShellThin;
                    string mat = "", notes = "", guid = "";
                    double t = 0;
                    int color = 0, sym = 0;
                    eMatType type = eMatType.Steel;
                    if (e.M.PropArea.GetWall(prop, ref kind, ref shell, ref mat, ref t, ref color, ref notes, ref guid) == 0
                        && !string.IsNullOrEmpty(mat) &&
                        e.M.PropMaterial.GetTypeOAPI(mat, ref type, ref sym) == 0 && type == eMatType.Concrete)
                        f = e.M.PropArea.GetModifiers(prop, ref v) == 0 && v != null && v.Length > 1 ? v[1] : 1;
                    f22[prop] = f;
                }
                if (f < 0.999) continue;
                v = null;
                if (e.M.AreaObj.GetModifiers(name[i], ref v) != 0 || v == null || v.Length < 2 || v[1] > 0.999) count++;
            }
            return count;
        }

        static int GrossFrames(Etabs e)
        {
            int n = 0;
            string[] name = null, prop = null, story = null, p1 = null, p2 = null;
            double[] x1 = null, y1 = null, z1 = null, x2 = null, y2 = null, z2 = null, an = null, o1 = null, o2 = null, o3 = null, o4 = null,
                o5 = null, o6 = null;
            int[] card = null;
            e.M.FrameObj.GetAllFrames(ref n, ref name, ref prop, ref story, ref p1, ref p2, ref x1, ref y1, ref z1, ref x2, ref y2, ref z2, ref an,
                ref o1, ref o2, ref o3, ref o4, ref o5, ref o6, ref card, "Global");
            if (n == 0) return 0;
            Dictionary<string, double[]> own = ReductionState.FrameModifiers(e);
            Dictionary<string, bool> gross = new Dictionary<string, bool>();       // section -> concrete and unreduced
            int whole = 0;
            for (int i = 0; i < n; i++)
            {
                bool g;
                if (!gross.TryGetValue(prop[i], out g))
                {
                    string mat = "";
                    eMatType type = eMatType.Steel;
                    int sym = 0;
                    double[] v = null;
                    g = false;
                    if (e.M.PropFrame.GetMaterial(prop[i], ref mat) == 0 && !string.IsNullOrEmpty(mat)
                        && e.M.PropMaterial.GetTypeOAPI(mat, ref type, ref sym) == 0 && type == eMatType.Concrete)
                    {
                        e.M.PropFrame.GetModifiers(prop[i], ref v);
                        g = v == null || (v[4] > 0.999 && v[5] > 0.999);
                    }
                    gross[prop[i]] = g;
                }
                double[] u;
                if (g && (!own.TryGetValue(name[i], out u) || (u[4] > 0.999 && u[5] > 0.999))) whole++;
            }
            return whole;
        }
    }
}
