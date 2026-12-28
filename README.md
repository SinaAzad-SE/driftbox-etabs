<p align="center">
  <img src="docs/images/driftbox_256.png" width="88" alt="">
</p>
<h1 align="center">Drift Box for ETABS</h1>
<p align="center">
  <b>One ETABS model for strength and for drift.</b><br>
  Story drift with the right stiffness, base shear matching, torsion, stability and seismic gap.
</p>
<p align="center">
  <a href="../../releases/latest"><img src="https://img.shields.io/badge/version-1.0.0-1b5faa" alt="Version 1.0.0"></a>
  <img src="https://img.shields.io/badge/ETABS-22-1b5faa" alt="ETABS 22">
  <img src="https://img.shields.io/badge/Windows-10%20%7C%2011-1b5faa" alt="Windows 10 and 11">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-MIT-1b803c" alt="MIT license"></a>
</p>
<p align="center">
  <a href="../../releases/latest"><b>Download</b></a> ·
  <a href="docs/manual.md"><b>Manual</b></a> ·
  <a href="docs/method.md"><b>Method</b></a> ·
  <a href="docs/verification.md"><b>Verification</b></a> ·
  <a href="examples"><b>Example models</b></a>
</p>

![A 40-story steel tower and its drift in Drift Box](docs/images/hero.png)

## Why

A steel frame that is designed by the Direct Analysis Method is analyzed with reduced stiffness: 0.8, and τb on top of
it. That is right for strength. For drift it is not: AISC 360-22, Commentary C2.3, excludes drift and the period of the
building from the reduction.

The usual way out is a second copy of the model with *No Modification*, only to read the drift. Every change of the design
then has to be carried from one file to the other. It costs time in every round, and sooner or later the two models differ.

**Drift Box makes the second model unnecessary.** It adds full-stiffness copies of your drift cases to the design model.
Strength is designed with reduced stiffness, drift is read with full stiffness, and one analysis gives both.

![From reduced to full stiffness in five steps](docs/images/demo.gif)

The same five-story building with the same members:

| | Reduced stiffness | Full stiffness | Limit |
|---|---:|---:|---:|
| Largest design drift | **2.04 %**, exceeds the limit | **1.81 %** | 2.00 % |
| Largest stability coefficient θ | **0.104**, exceeds the limit | **0.083** | 0.091 |

With the reduced stiffness this frame would have been made heavier for nothing.

**Drift Box does not multiply the drift by 0.8.** It lets ETABS analyze the drift cases with full stiffness. A stiffer building
has a shorter period and takes a larger seismic load, here 12 % more. Multiplying by 0.8 would give 1.64 %, which is 9 % too
small.

## Quick start

1. Download the zip file from the [Releases](../../releases/latest) page, unblock it (right-click > Properties) and unzip
   it.
2. In ETABS choose **Tools > Add/Show Plugins**, click **Browse**, pick `DriftBoxPlugin.dll`, type `Drift Box` as the
   menu text, click **Add** and **OK**.
3. Open an analyzed model and choose **Tools > Drift Box**.

Nothing else has to be installed. The [manual](docs/manual.md) shows every step with pictures.

## What it does

| Check | What you get |
|---|---|
| **Full-stiffness drift cases** | Copies of your drift cases without the reduction of the Direct Analysis Method, for *Tau-b Variable* and *Tau-b Fixed*. P-Delta, eccentricities and your own stiffness modifiers stay. Automatic seismic loads are corrected for the period of the real stiffness. The cases can be updated and removed again. |
| **Drift check** | Design drift against the allowable drift for every story in X and Y, at the center of mass or at the edges of the floor, whichever the code asks for. |
| **Base shear matching** | Compares every response spectrum case with the static base shear, gives the new scale factor and writes it into the model. The drifts are kept free of it where the code does not ask for it. |
| **Torsion** | Largest over average drift, torsional irregularity, amplification of the accidental torsion. |
| **P-Delta** | Stability coefficient θ and its limit; 1/(1 − θ) when the analysis has no P-Delta. |
| **Seismic gap** | Displacement of every floor for the distance to the next building or to the property line. |
| **Wind** | Drift of the wind cases against h/400 or your own limit. |
| **Verdict and notes** | Within the limit, over the limit, or *not final yet* when something is missing that changes the drift. The notes say what was found in the model, why it matters, and the clause. |
| **Report** | One page with charts, tables and notes, or a CSV file for Excel. |

Load cases may have any name. Steel and concrete, 2D and 3D, static, response spectrum, time history and wind cases.
Units are kN, tonf or kip.

## Codes

| Code | Design drift | Allowable drift | Drift of spectrum cases |
|---|---|---|---|
| ASCE 7-16 | Cd δ / Ie, 12.8.6 | Table 12.12-1, divided by ρ for moment frames, 12.12.1.1 | raised only to the minimum base shear for S1 ≥ 0.6 g, 12.9.1.4.2 |
| ASCE 7-22 | Cd δ / Ie, 12.8.6 | Table 12.12-1, divided by ρ for moment frames, 12.12.1.1 | raised only to the minimum base shear for S1 ≥ 0.6 g, 12.9.1.4.2 |
| Eurocode 8 (EN 1998-1:2004) | q de ν, 4.3.4 and 4.4.3.2 | 0.005 h, 0.0075 h, 0.010 h | no matching |
| IS 1893 (Part 1): 2016 | δ, load factor 1.0, 7.11.1.1 | 0.004 h | no matching, 7.11.1.2 |
| Standard 2800, 5th edition (Iran) | Cd Δ / Ie, 3-12 | Table 3-5, divided by ρ for moment frames | matched to the static base shear with the computed period, 3-10-1-4-2 |
| Standard 2800, 4th edition (Iran) | Cd Δ, 3-5 | 0.025 h or 0.020 h | matched to 85, 90 or 100 % of the static base shear, 3-4-1-4 |
| Other | your factor | your limit | |

The window and the report show the factor, the limit and the clause, so every number can be checked by hand. The formulas
are in [Method](docs/method.md).

## Four buildings

All of them are made up and come with the project in [`examples`](examples).

<table>
<tr>
<td width="50%" align="center"><img src="docs/images/gallery_office.png" alt="Five-story steel office building"><br>
<b>Office, 5 stories.</b> Moment frames and braced frames, ASCE 7-16.</td>
<td width="50%" align="center"><img src="docs/images/gallery_podium.png" alt="Two steel buildings on one podium"><br>
<b>Two buildings on one podium.</b> Two diaphragms on a floor, ASCE 7-16.</td>
</tr>
<tr>
<td align="center"><img src="docs/images/gallery_residential.png" alt="Twelve-story concrete building"><br>
<b>Residential, 12 stories.</b> Concrete walls and frames, basement, Eurocode 8.</td>
<td align="center"><img src="docs/images/gallery_tower.png" alt="Forty-story steel tower"><br>
<b>Tower, 40 stories.</b> Moment frames around a braced core, US units, wind.</td>
</tr>
</table>

## Can I trust it?

The numbers were checked in four independent ways. [Verification](docs/verification.md) has the details.

- **Against a model without any reduction:** the full-stiffness cases give the same joint displacements.
- **Against the second model of the usual practice:** the same drifts in every story.
- **Against the tables of ETABS:** the same largest and average drifts.
- **Against a second program:** all code rules were written once more in Python, without any code of Drift Box.

`tests/run.py` builds the test models and repeats the whole comparison on your computer.

Your model is safe as well. Drift Box saves it and keeps a copy before it adds anything, compares all tables of the model
before and after, and opens the saved model again if anything but its own cases has changed. It uses no internet
connection.

## Limits

- Tested with ETABS 22.7.0. Older versions have not been tested.
- The drift at the center of mass is exact for rigid diaphragms and a best fit through the column lines for semi-rigid
  ones.
- Automatic loads of ASCE 7, Eurocode 8 and IS 1893 are corrected for the period of the real stiffness. For loads of other
  codes Drift Box shows the two periods and leaves the load to you.
- Nonlinear links, tension-only members and hinges have the stiffness they have at the end of a nonlinear case. Drift Box
  warns when it finds them.

Drift Box does not replace the judgment of the engineer. Check the results before you use them.

## Build

`build.bat` compiles the program and the plugin with the C# compiler that comes with Windows. No Visual Studio is needed.
If ETABS is not in its default folder, name the folder: `build.bat "D:\ETABS 22"`.

## Contributing

Reports of wrong results are the most valuable contribution. See [CONTRIBUTING.md](CONTRIBUTING.md).

## License

MIT, see [LICENSE](LICENSE). Made by Sina Azad.

ETABS is a trademark of Computers and Structures, Inc. This project is not connected with them.
