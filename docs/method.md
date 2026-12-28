# Method

What Drift Box reads, what it calculates and which clause each step rests on. The window and the report show
the same factors, limits and clauses, so every number can be followed by hand.

[Full stiffness](#1-full-stiffness-in-the-design-model) ·
[Period of the automatic loads](#2-period-of-the-automatic-loads) ·
[Drift](#3-drift-of-a-story) ·
[Center of mass](#4-center-of-mass) ·
[Base shear](#5-base-shear-of-the-spectrum-cases) ·
[Torsion](#6-torsion) ·
[Stability coefficient](#7-stability-coefficient) ·
[Gap](#8-seismic-gap) ·
[Protection of the model](#9-what-protects-the-model) ·
[Limits](#10-limits)

## 1. Full stiffness in the design model

### The problem

The Direct Analysis Method (AISC 360, Chapter C) reduces the stiffness of all members that contribute to the
stability of the structure: 0.8 for axial and bending stiffness, and τb on top of it for bending in members
with a high axial force. ETABS applies these factors after the first steel design, and every later analysis
uses them.

The reduction belongs to the strength check. AISC 360-22, Commentary C2.3 (p. 16.1-342), says that it does not
apply to serviceability and drift, and not to the period of the building. A drift that is read from the design
model is therefore too large. How much depends on the building; with the factor 0.8 it is roughly 10 to 25 %.

The usual answer is a second copy of the model with the preference *No Modification*. It has to be made again,
or changed by hand, after every change of the design.

Multiplying the drift of the design model by 0.8 is no answer. The building with full stiffness has a shorter period, so its
seismic load is larger, and P-Delta and τb differ from story to story. In the five-story example the drift falls to 0.88 to
0.89 of its value, not to 0.80; the factor 0.8 would make it 9 % too small.

### The solution

ETABS can keep both states in one model. Drift Box uses three features that are part of ETABS:

1. a **named set of frame modifiers** (Define > Named Assignment Sets), here `DB_SET_1` with the factors that
   you have assigned yourself, 1.0 if you have assigned none;
2. a **staged construction case** that applies this set to the frames. According to the CSI Analysis Reference
   Manual a named set that is applied in a stage replaces the modifiers of the elements, and with them the
   factors of the Direct Analysis Method;
3. linear, modal and response spectrum cases that **use the stiffness at the end of a nonlinear case**.

| Added to the model | Purpose |
|---|---|
| `DB_SET_1`, `DB_SET_2`, ... | one set for each group of frames with equal modifiers of your own |
| `DB_FRAMES_1`, ... | the groups, only when there is more than one set |
| `DB_FULL_PD` or `DB_FULL` | the staged case, with the P-Delta loads of the model or without |
| `DB_<case>` | a copy of each ticked drift case that starts from that state |
| `DB_<modal case>` | a copy of the modal case, for the spectrum cases and for the period of automatic loads |

The copies have the design type *Other*, so automatic design combinations do not pick them up. Strength design
keeps using your original cases with the reduced stiffness.

P-Delta stays as it is in the model. If the preset P-Delta option of ETABS is based on loads, the staged case
applies the same loads. If it is based on the mass, ETABS builds it into the model itself, and the staged case
does not add it a second time.

Property modifiers of sections and of shells (cracked concrete, for example) are not touched.

## 2. Period of the automatic loads

ETABS calculates automatic seismic loads with the period of the analyzed model. With reduced stiffness this
period is too long, and on the falling branch of the spectrum the base shear is too small, also for the
members.

- Drift Box calculates the loads that belong to the period of the full-stiffness model. The formula is used only if it
  first reproduces the coefficient that ETABS reports for its own period.

  | Automatic loads of | Seismic coefficient | Distribution over the height |
  |---|---|---|
  | ASCE 7 | Cs(T), 12.8.1.1 | exponent k(T), 12.8.3 |
  | Eurocode 8 | Sd(T), 3.2.2.5 | does not depend on the period, 4.3.3.2.3 |
  | IS 1893 | Ah(T), 6.4.2, and the least value of 7.2.2 | does not depend on the period, 7.6.3 |

- The drifts of the full-stiffness cases are corrected for these loads with the modes of that state,
  u = Σ φ (φᵀF) / ω². If a floor has several diaphragms, the force of the story is divided between them by their mass, as
  ETABS does. The modes are used only if they first reproduce the displacements of ETABS within 5 %; otherwise the drifts
  are scaled with the story shears, and the note says that the correction is approximate.
- A period that is cut off at Cu Ta stays cut off.
- If one of the two modal cases has no results, the loads cannot be corrected and the drifts are too small. The verdict then
  says *not final yet*, and **Run analysis** runs the missing case.
- The static load that designs the members is not changed. A note gives the period to enter in ETABS.
- For loads of other codes Drift Box shows both periods and leaves the load to you. The verdict stays *not final yet* until
  the period of these loads is entered in ETABS as *User Defined*.

## 3. Drift of a story

The elastic drift ratio of a column line is the difference of the displacements of two vertically aligned joints at the
top and the bottom of the story, divided by the story height. Drift Box takes these joint drifts from ETABS, for every
column line and every step of a case. For response spectrum cases ETABS forms the difference in every mode and combines
the differences. The difference of two combined displacements would be wrong.

    design drift = elastic drift × amplification of the code        ( × 1/(1 − θ) if P-Delta is missing )

| Code | Amplification | Allowable drift | Taken at |
|---|---|---|---|
| ASCE 7-16 | Cd / Ie, Eq. 12.8-15 | Table 12.12-1; divided by ρ for moment frames in SDC D to F, 12.12.1.1 | center of mass; edges when torsionally irregular in SDC C to F, 12.8.6 |
| ASCE 7-22 | Cd / Ie, Eq. 12.8-16 | Table 12.12-1; divided by ρ for moment frames in SDC D to F, 12.12.1.1 | center of mass; edges when torsionally irregular in SDC C to F, 12.8.6.5 |
| Eurocode 8, EN 1998-1:2004 | q ν, 4.3.4 and 4.4.3.2 | 0.005 h, 0.0075 h or 0.010 h, 4.4.3.2 | average of the floor, 4.4.2.2 (2) |
| IS 1893 (Part 1): 2016 | 1.0, 7.11.1.1 | 0.004 h, 7.11.1.1 | edges |
| Standard 2800, 5th edition | Cd / Ie, Eq. 3-19 | Table 3-5; divided by ρ for moment frames, 3-12-3 | center of mass; edges when torsionally irregular, 3-12-1 |
| Standard 2800, 4th edition | Cd, Eq. 3-11 | 0.025 h up to five stories, 0.020 h above, 3-5-2 | center of mass; edges when torsionally irregular, 3-5-1 |
| Other | your factor | your limit | your choice |

All clauses were read in the codes themselves. The place can always be set by hand.

Standard 2800, 5th edition, also asks for 100 % of one earthquake with 30 % of the other in irregular
buildings. The two are added at the same column line, and the worst line counts.

Wind cases are compared with h/400 or your own limit, without a factor.

## 4. Center of mass

ETABS reports the displacement of the center of mass for static cases, but not the drift at that point for
spectrum cases. Drift Box takes the movement of the floor from the column lines, evaluates it at the center of
mass in every mode, and combines the modes with the CQC or SRSS rule and the directional rule of the case. For
a rigid diaphragm this is exact. For a semi-rigid one it is the best rigid-body fit through the column lines.

## 5. Base shear of the spectrum cases

| Code | Base shear for the members | For the drifts |
|---|---|---|
| ASCE 7-16 and 7-22 | 100 % of the static base shear, 12.9.1.4.1 | raised only when Cs is governed by 0.5 S1 / (R/Ie), S1 ≥ 0.6 g, 12.9.1.4.2 |
| Eurocode 8 | no matching in 4.3.3.3 | no matching |
| IS 1893 | 100 %, 7.7.3 | no matching, 7.11.1.2 |
| Standard 2800, 5th edition | 100 %, 3-10-1-4-1 | matched to the static base shear with the computed period, 3-10-1-4-2 |
| Standard 2800, 4th edition | 85, 90 or 100 %, 3-4-1-4 | as for the members |

The base shear is the reaction at the base of the model, or the story shear when the seismic base is higher up.
The new scale factor is the present one times the required share of the static base shear over the present base
shear. If a case has already been matched, its factor before matching can be entered, and the drifts are taken
back to it where the code does not ask for matching.

## 6. Torsion

For every story the largest drift of the floor is divided by the average of its two ends, for all static
seismic cases with their accidental eccentricities. Above 1.2 the building is torsionally irregular, above 1.4
extremely so. Where the code asks for it, the amplification of the accidental torsion is given as well,

    Ax = ( δmax / 1.2 δavg )², between 1 and 3

Drift Box shows Ax; it does not change the eccentricity in the model.

If a floor has several diaphragms, each of them is evaluated by itself and the largest value counts. A diaphragm that
moves less than 5 % of the largest drift on its floor is left out, because its ratio has no meaning. The story shear of
ETABS belongs to the whole story, and so do θ and the story stiffness. Two buildings on one podium can be separated by
defining them as towers in ETABS; Drift Box then checks each tower by itself.

ASCE 7-22 also calls a building torsionally irregular when more than 75 % of the lateral strength of a story is
on one side of the center of mass (Table 12.3-1). Drift Box does not know the strength of your stories and does
not check this.

## 7. Stability coefficient

    θ = P Δ / ( V h )     with the elastic drift Δ

P comes from the gravity load patterns with the factors you choose (1.0 D + 0.5 L at the start), V and Δ from
the static case without eccentricity.

| Code | P-Delta may be left out | Upper limit |
|---|---|---|
| ASCE 7-16 | θ ≤ 0.10 | 0.5 / (β Cd) ≤ 0.25, with β = 1.0 on the safe side |
| ASCE 7-22 | θ ≤ 0.10 | 0.5 / (β Cd) ≤ 0.25, need not be below 0.10 |
| Eurocode 8 | θ ≤ 0.10 | 0.30 |
| Standard 2800, 5th edition | P-Delta always counts | 0.5 / Cd ≤ 0.25 |
| Standard 2800, 4th edition | θ ≤ 0.10 | 0.65 / Cd ≤ 0.25 |

With P-Delta in the analysis ASCE 7 permits θ/(1 + θ) to be compared with the limit. The table shows θ itself, on the safe
side, and a note gives the smaller value when θ is above the limit.

If the analysis has no P-Delta and θ is above the first value, the drifts are multiplied by 1/(1 − θ). Eurocode 8 allows
this factor up to θ = 0.20 only; above it Drift Box asks for P-Delta in the analysis.

## 8. Seismic gap

The gap of a floor is its largest displacement times the factor of the code (Cd / Ie, or q for Eurocode 8, or R
for IS 1893). Standard 2800 asks for 70 % of this value at the property line, and the 5th edition for at least
0.0035 of the height. The displacement of the other building has to be combined with it as the code says.

## 9. What protects the model

The set and the links of the new cases can be written only through the database tables of ETABS. While ETABS
reads tables, it also reads all frame sections again from their property files. A section whose file is missing
would get default dimensions without a message. Drift Box therefore

1. **writes nothing** if a property file or one of its sections cannot be found, and shows how to add the cases
   by hand;
2. **saves the model** and keeps a copy in `%LOCALAPPDATA%\DriftBox\backup` (the last twenty);
3. **reads every table** of the model before and after and compares them cell by cell;
4. **opens the saved model again** if anything but its own items has changed;
5. stops when another model has been opened in ETABS in the meantime.

Everything that Drift Box adds starts with `DB_` and can be taken out with one button.

Drift Box does not use the internet and sends nothing.

## 10. Limits

- Drift is taken between vertically aligned joints. A story that has only inclined columns gives no drift.
- The drift at the center of mass is exact for rigid diaphragms and a best fit for semi-rigid ones.
- The period correction covers the automatic loads of ASCE 7, Eurocode 8 and IS 1893.
- The new cases start from a nonlinear case. Nonlinear links, tension-only members and hinges have the
  stiffness they have at the end of that case. Drift Box warns when it finds them.
- Combinations can be ticked, but the full-stiffness copies are made of linear static and response spectrum
  cases only.
- Time history cases are read. For linear ones the largest drift over the time is multiplied by the factor of
  the code; nonlinear ones are taken as they are.
- Strength, detailing and the choice of R, Cd and Ie stay with you.
