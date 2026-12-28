# Drift Box manual

[Requirements](#1-requirements) ·
[Install](#2-install-drift-box-in-etabs) ·
[First check](#3-your-first-check) ·
[The window](#4-the-window) ·
[Full stiffness](#5-drift-with-full-stiffness) ·
[Design loop](#6-the-design-loop) ·
[Base shear](#7-match-the-base-shear-of-spectrum-cases) ·
[Torsion and θ](#8-torsion-and-stability) ·
[Gap](#9-seismic-gap) ·
[Wind](#10-wind) ·
[Special models](#11-towers-basements-penthouses-and-2d-frames) ·
[Notes and report](#12-notes-report-and-table) ·
[Problems](#13-when-something-does-not-work) ·
[Uninstall](#14-uninstall)

## 1. Requirements

- Windows 10 or 11.
- ETABS 22, installed and licensed. Drift Box was tested with version 22.7.0.
- Nothing else. Drift Box uses the .NET Framework that comes with Windows and the programming interface (API) of
  your own ETABS. It needs no administrator rights and no internet connection.

## 2. Install Drift Box in ETABS

### Step 1. Download and unzip

1. Download `DriftBox_ETABS_1.0.0.zip` from the [Releases](../../../releases) page.
2. Right-click the zip file and choose **Properties**. If there is a box **Unblock** at the bottom, tick it and
   click **OK**. Windows marks files from the internet, and ETABS may refuse a plugin that carries this mark.
3. Unzip it into a folder that will stay where it is, for example `C:\DriftBox`. ETABS remembers the place of the
   plugin; if the folder is moved later, the plugin has to be added again.

The folder must contain these two files side by side:

| File | What it is |
|---|---|
| `DriftBoxPlugin.dll` | the plugin that you add to ETABS |
| `DriftBox.exe` | the window that the plugin opens |

### Step 2. Add the plugin

Start ETABS and choose **Tools > Add/Show Plugins**. Then:

1. Click **Browse** and pick `DriftBoxPlugin.dll`.
2. Type `Drift Box` as the menu text.
3. Click **Add**.
4. Click **OK**.

![Tools > Add/Show Plugins with Drift Box added](images/install_add_plugin.png)

Drift Box is now in the Tools menu. ETABS remembers it, so this is done only once.

![Drift Box in the Tools menu of ETABS](images/install_tools_menu.png)

### Step 3. Start it

Open a model and choose **Tools > Drift Box**. ETABS asks whether it may run a plugin that does not come from
CSI: click **Yes**. The message "Plugin completed successfully" only says that the window has been opened. ETABS
stays usable while the window is open.

`DriftBox.exe` can also be started with a double-click. It connects to the ETABS that is open; if several are
open, choose one at the top of the panel.

## 3. Your first check

The folder [`examples`](../examples) has a five-story office building to try this with.

1. Open the model in ETABS, run the analysis and the steel design, and run the analysis once more. ETABS applies
   the reduced stiffness of the Direct Analysis Method only after a design.
2. Choose **Tools > Drift Box**. The model is read, and the drift is checked with the values found in the model.

   ![The first result, from reduced stiffness](images/manual_before.png)

3. The line above the result says that these drifts come from reduced stiffness. In this example the building
   exceeds the limit: 2.04 % of 2.00 %. Click **Add full-stiffness cases...** and then **Add**.

   <img src="images/manual_add_cases.png" width="600" alt="The question before the cases are added to the model">

4. After the analysis the window shows the drift with full stiffness: 1.81 %, within the limit. The dashed line is
   the drift with reduced stiffness.

   ![The result with full stiffness](images/manual_after.png)

The members have not changed. Only the stiffness that belongs to a drift check is used now.

## 4. The window

![The window with numbers](images/manual_window.png)

| Part | What it is for |
|---|---|
| **1** Code | The code, the row and column of its drift table, and the seismic design category. |
| **2** Factors | R, Cd and Ie in X and Y. They are read from the seismic load patterns of the chosen code. If the model has none, the verdict waits until you have entered them. *ρ, frames only* divides the allowable drift; leave it at 1 unless the lateral system consists of moment frames only and the code asks for it. |
| **3** Load cases for drift | Tick the cases to be checked. *Suggested* ticks the full-stiffness cases if there are any, otherwise the loads of type *Seismic (Drift)*, otherwise the seismic loads, and the spectrum cases. Names do not matter. Wind cases are ticked by hand. |
| **4** Stiffness for drift | Says which stiffness the analysis has used, and adds, updates or removes the full-stiffness cases. |
| **5** Range and method | Seismic base, stories in the check, place of the drift, gravity loads for θ, wind limit. |
| **6** Verdict | The largest ratio of design drift to allowable drift in each direction, with its story and load case. While something is missing that changes the drift, it is amber and says *not final yet*. The line above it names the reason, and its button takes the next step. |
| **7** Profile and table | Drift over the height against the limit. Hold the mouse over a story to see how its value was calculated. |
| **8** Tabs | Base shear, torsion and θ, seismic gap, and the notes. The number on *Notes* counts the warnings. |

- **Check drift** (F5) repeats the check after a change of the settings.
- **Read model again** takes over changes that you have made in ETABS.
- The units follow the model. Click them at the lower right to change between kN, tonf and kip.
- The code is taken from the seismic load patterns of the model. If they do not name one, Drift Box starts with the code
  you used last.
- The settings are remembered for every model. If R, Cd, Ie or S1 is changed in the seismic load patterns of ETABS, Drift
  Box takes the new values.

## 5. Drift with full stiffness

**Add full-stiffness cases** puts a copy of every ticked drift case into the model. The copies have the prefix `DB_`. They
use the stiffness without the reduction of the Direct Analysis Method, that is without 0.8 and without τb, whether the design
uses *Tau-b Variable* or *Tau-b Fixed*. Your own cases, your stiffness modifiers and the P-Delta option stay as they are.
[How it works](method.md#1-full-stiffness-in-the-design-model).

- The model is saved first, and a copy of the file is kept.
- The analysis results are deleted and the analysis runs again, if you leave the box ticked.
- In a model with hundreds of frame sections this takes a minute or two, because ETABS reads all sections again.
  It is needed only once.

**Update** renews the cases. Drift Box asks for it when members were added, or when loads, modifiers or the
P-Delta option have changed. A change of sections needs no update.

**Remove** takes everything with the prefix `DB_` out of the model.

## 6. The design loop

With the cases in the model there is no second file any more:

1. Change the members in ETABS.
2. Run the analysis and the steel design until all members pass, and finish with an analysis. Strength uses the
   reduced stiffness, as before.
3. Press **Read model again** in Drift Box. The drift comes from the same analysis, with full stiffness.

When the building changes, both checks change with it.

## 7. Match the base shear of spectrum cases

![Base shear of the spectrum cases](images/manual_base_shear.png)

The tab **Base shear** compares each response spectrum case with the static base shear of its direction and shows
the scale factor that the code asks for.

1. Choose the *required share* if the code leaves a choice.
2. Drift Box takes the static case with the largest base shear in the direction. Choose another one if needed.
3. **Write factors to the model** changes the scale factors of the cases that you tick in the question. The model is
   unlocked for this, so the analysis has to run again.

   <img src="images/manual_factors.png" width="590" alt="The question before the scale factors are written">

Most codes do not ask for this matching when drifts are calculated. Drift Box takes it out of the drifts again and
says so in the column *Factor on drifts*. If a spectrum case was already scaled before you used Drift Box, enter its
original factor under **Factors before matching**.

## 8. Torsion and stability

![Torsion and stability coefficient](images/manual_torsion.png)

For every story the tab shows the largest over the average drift, the amplification Ax, the stability coefficient θ
with its limit, and the story stiffness. When the building is torsionally irregular and the code asks for it, the
drift is taken at the edges of the floor instead of the center of mass.

The gravity loads for θ start at 1.0 D + 0.5 L. Click them in the panel to change the factors.

## 9. Seismic gap

![Seismic gap](images/manual_gap.png)

The displacement of every floor times the factor of the code: the distance to a property line. Between two buildings
the code combines the two displacements.

## 10. Wind

Tick the wind cases at **service level**, for example with a return period of 10 years. Drift Box does not tick them by
itself, because only you know which wind loads are meant for strength. They are checked against h/400, without a seismic
factor; change the number in the panel. If wind and earthquake are ticked, choose between them in the list above the table.

![Wind drift of the 40-story example](images/result_tower_wind.png)

## 11. Towers, basements, penthouses and 2D frames

- **Several towers.** If the model has more than one tower, choose the tower at the top of the panel. Each tower has
  its own check. Without towers, two buildings on one podium are checked together: drift and torsion for each diaphragm,
  θ and stiffness for the whole story.
- **Basement.** Set *Seismic base* to the level where the seismic loads start. The stories below are left out, and
  the base shear is taken at that level.
- **Penthouse, roof frames, half stories.** Click the number of stories in the panel and untick what the code treats
  separately.
- **Sloped site.** Nothing to do. Every column line is evaluated by itself, also when the columns start at different
  levels.
- **2D frames.** Models in the XZ or YZ plane are checked in their own direction.
- **Without diaphragms.** The largest drift of all column lines counts; torsion is not evaluated.

## 12. Notes, report and table

The tab **Notes** says what Drift Box has found in the model, why it matters and which clause it rests on. Red points have
to be solved, triangles are warnings, blue points are information. The report carries the same notes, and it says *not
final* as long as the window does.

![Notes](images/manual_notes.png)

**Report** saves one page with the basis of the check, the charts, all tables and the notes. It opens in the browser;
print it from there or save it as PDF. **Save as CSV** writes the tables for Excel.

![The report](images/manual_report.png)

## 13. When something does not work

| What you see | What to do |
|---|---|
| ETABS cannot load the plugin | Unblock the zip file as described in [step 1](#step-1-download-and-unzip) and unzip it again. Keep both files in one folder. |
| "Windows protected your PC" | The program is not signed with a paid certificate. Unblock the zip file first, then the message does not appear. You can also [build it yourself](../README.md#build); the SHA-256 of the zip file is on the Releases page. |
| "DriftBox.exe was not found in the folder of the plugin" | The two files are not side by side. Put them into the same folder. |
| "ETABS is not running" | Open a model first. If ETABS runs as administrator, Drift Box must run as administrator too. |
| The model has not been analyzed | Run the analysis in ETABS or with **Run analysis** in Drift Box. |
| "Not final yet" | Follow the line above the verdict. A ticked load case or the modal case has no results, the model does not give the factors of the lateral system, or it has changed since the full-stiffness cases were added. **Run analysis** also runs ticked cases that ETABS has as *Do not run*. |
| No reduction is reported although the Direct Analysis Method is on | ETABS applies the factors after a steel design. Design once and run the analysis again. |
| The reduction stays although the preference is *No Modification* | ETABS keeps the factors of the last steel design. Run the steel design *and* the analysis again. *Reset All Overwrites* takes the factors off too, but it also clears your own overwrites. |
| "The cases cannot be added automatically" | A property file with frame sections is missing on this computer. Put it back, or follow the manual steps that the message shows. |
| "The model would have changed in other places too" | Nothing was changed. The property file holds other values for a section than the model. The message names them. |
| Too few modes | Raise the number of modes of the modal case until the mass share is reached. |
| "Something went wrong" | The details are in `%LOCALAPPDATA%\DriftBox\error.log`. Please [open an issue](../../../issues) and add them. |

Drift Box keeps its files in `%LOCALAPPDATA%\DriftBox`: the settings of your models, copies of model files from before
a change, and the error file. Nothing leaves your computer.

## 14. Uninstall

1. If a model has full-stiffness cases that you do not want to keep, press **Remove** in that model.
2. In ETABS choose **Tools > Add/Show Plugins**, select Drift Box, click **Delete**, then **OK**.
3. Close ETABS and delete the folder of Drift Box and `%LOCALAPPDATA%\DriftBox`.
