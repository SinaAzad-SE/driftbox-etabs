# Verification

The results of Drift Box were compared with four independent sources. The comparisons with the test models can be repeated
with one command on a computer with ETABS and Python:

```
python tests/run.py --pid <process id of an open ETABS>
```

The program builds its own models, analyzes them, and compares each number. The comparison is written in Python from the
texts of the codes and does not use any code of Drift Box.

## 1. Against a second model with *No Modification*

This is the usual practice. The design model was saved under a second name, the stiffness reduction of the steel
preferences was set to *No Modification*, and the second model was designed and analyzed again. Its drifts are compared
with those of the full-stiffness cases inside the design model, once with *Tau-b Variable* and once with *Tau-b Fixed* in the
design model.

| Model | Stories and directions | Largest difference, *Tau-b Variable* | Largest difference, *Tau-b Fixed* | The design model alone gives |
|---|---:|---:|---:|---:|
| `Office_5_stories` | 10 | 0.00000 % | 0.00000 % | 12.0 to 13.9 % more drift |
| `Two_buildings_podium` | 20 | 0.00437 % | 0.00437 % | 11.4 to 15.5 % more drift |
| `Tower_40_stories` | 80 | 0.00000 % | 0.00000 % | 11.6 to 12.6 % more drift |

The five-story office, direction X, *Tau-b Variable*, design drift in % of the story height:

| Story | Design model, reduced | Second model | Drift Box |
|---|---:|---:|---:|
| Roof | 1.4664 | 1.2881 | 1.2881 |
| Level 5 | 1.8780 | 1.6536 | 1.6536 |
| Level 4 | 2.0440 | 1.8052 | 1.8052 |
| Level 3 | 2.0118 | 1.7808 | 1.7808 |
| Level 2 | 1.1704 | 1.0410 | 1.0410 |

One detail of ETABS can spoil the second model: after the preference has been set to *No Modification*, an analysis alone
does not take the reduction off. The steel design has to be run first, and then the analysis again. Until then the second
model still gives the drift with reduced stiffness. Drift Box says so when it finds a model in this state.

## 2. Against a model that never had a reduction

Here the full-stiffness cases are compared joint by joint with the same cases of a model on which no steel design was ever
run, so that ETABS has never reduced its stiffness.

| Model | Cases compared joint by joint | Largest difference | Values after the period correction | Largest difference |
|---|---:|---:|---:|---:|
| `Office_5_stories` | 2 | 0.00000 % | 120 | 0.0084 % |
| `Two_buildings_podium` | 2 | 0.00000 % | 240 | 0.0044 % |
| `Tower_40_stories` | 2 | 0.00000 % | 960 | 0.0000 % |
| `S3D` | 2 | 0.00000 % | 120 | 0.0000 % |
| `S3E` | 2 | 0.00000 % | 120 | 0.0000 % |
| `S3I` | 2 | 0.00000 % | 120 | 0.0000 % |
| `S3M` | 8 | 0.00000 % | 120 | 0.0000 % |
| `T40` | 9 | 0.00000 % | 960 | 0.0000 % |

Automatic loads depend on the period, so they differ between the two models. `S3E` has the loads of Eurocode 8, `S3I` those
of IS 1893, `S3M` loads with a fixed coefficient, and the other models those of ASCE 7. After the correction for the period of
the real stiffness ([Method](method.md#2-period-of-the-automatic-loads)) the drifts agree as well, with and without
eccentricity.

## 3. Against the tables of ETABS

The largest and the average drift of every floor were compared with *Diaphragm Max Over Avg Drifts* and *Story Drifts*, and
the base shears with *Base Reactions*.

| Scope | |
|---|---|
| Models | the 15 models of the test program, and 11 design models from practice that belong to other people and are not part of this project |
| Range | 1 to 40 stories, steel and concrete, frames, braced frames and walls, basements, a sloped site, penthouses, two diaphragms on a floor, rigid and semi-rigid floors, 2D and 3D, metric and US units, up to 65 load cases |
| Result | equal to the digits that ETABS shows |

ETABS does not report the drift at the center of mass for response spectrum cases. For these the result was compared with a
joint that was placed at the center of mass. The difference is below 0.1 %.

## 4. Against a second program for the codes

Allowable drift, amplification, place of the drift, torsion, Ax, θ, base shear matching, the 100 + 30 % rule and the gap
were calculated once more in Python, for every code and for every test model with 7 sets of input.

In total 19,418 values were compared. All of them agree within 0.01 %, most of them within 0.001 %.

## 5. The model stays as it is

- After *Add* and *Remove* the tables of the model are the same as before, apart from the last digit of some section
  properties, which ETABS itself reads again from its property file.
- Missing property files, read-only model files, load cases that already have a `DB_` name, a model that was changed or
  closed in ETABS while the window was open, and untitled models were tried on purpose. Nothing is written in these cases.
- The regional settings of Windows with a decimal comma or with other digits give the same results.

## Test models

| Model | What it is |
|---|---|
| `S3D` | five-story steel building with P-Delta |
| `S3T` | the same with torsion |
| `S3E`, `S3I` | the same as `S3T` with the automatic loads of Eurocode 8 and of IS 1893 |
| `S3M` | the same with concrete members and own stiffness modifiers |
| `C3D` | concrete walls and frames, semi-rigid floors, basement and penthouse, names in Persian |
| `Y2D` | a frame in the YZ plane |
| `T40` | 40 stories, US units, P-Delta from the mass, Ritz modes, very long load case names |
| `W8` | walls only, time history |
| `SPLIT` | a sloped site, one inclined column, a landing outside the diaphragm |
| `ONE` | one story, names with punctuation |
| the four models of [`examples`](../examples) | see the page there |

ETABS 22.7.0 on Windows 11.
