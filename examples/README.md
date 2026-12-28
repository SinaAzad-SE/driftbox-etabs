# Example models

Four buildings to try Drift Box with. **All of them are made up.** They come from no real project, and nothing should be
built from them. The steel members pass the AISC 360-16 strength check of ETABS; connections, foundations and seismic
detailing are not designed.

Each model is there as an ETABS file (`.EDB`, version 22.7.0) and as a text file (`.e2k`, File > Import > ETABS .e2k Text
File). Run the analysis, the steel design and the analysis again, then open **Tools > Drift Box**. The program that builds
the models is [`tests/harness/models_showcase.cs`](../tests/harness/models_showcase.cs).

[Office](#office_5_stories) · [Tower](#tower_40_stories) · [Residential building](#residential_12_stories) ·
[Two buildings on a podium](#two_buildings_podium)

## Office_5_stories

<img src="../docs/images/gallery_office.png" width="560" alt="Five-story office building">

Steel, 32 x 18 m, kN and m, ASCE 7-16. Special moment frames in X, special concentrically braced frames in Y. With reduced
stiffness the drift in X and the stability coefficient exceed their limits; with full stiffness both are within them.

![Drift of the office with full and with reduced stiffness](../docs/images/result_office.png)

## Tower_40_stories

<img src="../docs/images/gallery_tower.png" width="560" alt="Forty-story tower">

Steel, 545 ft high with a setback, kip and ft, ASCE 7-16. Perimeter moment frames around a braced core. The wind cases with
10 years return period are checked against h/400.

![Drift of the tower](../docs/images/result_tower.png)

![Wind drift of the tower](../docs/images/result_tower_wind.png)

## Residential_12_stories

<img src="../docs/images/gallery_residential.png" width="560" alt="Twelve-story residential building">

Concrete walls and frames with a basement and a small upper roof, kN and m, Eurocode 8 with q = 3. The floors are semi-rigid
diaphragms, and the stiffness of the members is halved for cracking. Choose *Eurocode 8*, q = 3 and the seismic base
*Ground*.

![Drift of the residential building](../docs/images/result_residential.png)

## Two_buildings_podium

<img src="../docs/images/gallery_podium.png" width="560" alt="Two buildings on one podium">

Steel moment frames, kN and m, ASCE 7-16. A ten-story and a seven-story building share a podium of two stories. Above it
every floor has two diaphragms, and Drift Box takes the less favorable one. The podium is torsionally irregular.

![Torsion of the two buildings and their podium](../docs/images/result_podium.png)
