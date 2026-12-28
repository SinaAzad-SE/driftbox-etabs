"""check_codes.py DUMPDIR CHECKFILE key=value ... : second calculation of everything the codes add to the raw results:
allowable drift, amplification, place of the drift, torsion, Ax, theta, base-shear matching, 100 + 30 %, gap.
Written from the code texts. The story values of every load case are taken from the raw ETABS files (check_drift.py has compared them)."""

import sys, math
from pathlib import Path
from raw import tsv

D = Path(sys.argv[1])
C = [l.rstrip("\n").replace("\u200e", "").split("\t") for l in open(sys.argv[2], encoding="utf-8")]
A = dict(q.split("=", 1) for q in sys.argv[3:] if "=" in q)
g = 9.80665
f = lambda s: float("nan") if s in ("nan", "NaN", "", None) else float(s)
num = lambda k, d: float(A.get(k, d))
nan = float("nan")
code = A.get("code", "ASCE716")
row = int(num("row", 0))
R = {"X": num("Rx", num("R", 8)), "Y": num("Ry", num("R", 8))}
Cd = {"X": num("Cdx", num("Cd", 5.5)), "Y": num("Cdy", num("Cd", 5.5))}
Ie = num("Ie", 1)
rho = {"X": num("rhox", 1), "Y": num("rhoy", 1)}
nu = num("nu", 0.5)
sdc = A.get("sdc", "D")
S1 = num("S1", nan)
share = num("share", 1)
skip = set(A.get("skip", "").split(";"))
bad = 0
count = {}


def cmp(what, a, b, rel=2e-6, ab=1e-9):
    global bad
    k = count.setdefault(what, [0, 0.0])
    k[0] += 1
    if a != a and b != b:
        return
    r = abs(a - b) / max(abs(a), abs(b), 1e-30) if a == a and b == b else 9
    k[1] = max(k[1], r if abs(a - b) > ab else 0)
    if not (abs(a - b) <= ab or r <= rel):
        bad += 1
        if bad <= 14:
            print("  DIFFERENT", what, "Drift Box", a, "own", b)


# ---- geometry and masses, from the base up
st = [(r["Story"], float(r["Height"])) for r in tsv(D / "t_st.tsv") if r.get("Height")][::-1]
order = [s for s, _ in st]
H = dict(st)
mass = {r["Story"]: max(f(r["UX"]), f(r["UY"])) for r in tsv(D / "t_mass.tsv")}
base = A.get("base", "")
first = order.index(base) + 1 if base in order else 0
inside = [s for s in order[first:] if s not in skip]
W = sum(mass.get(s, 0) for s in order[first:]) * g
# ---- what every load case is
pat = {}
for t in D.glob("t_as*.tsv"):
    for r in tsv(t):
        if "XDir" in r and "(" not in r["Name"][-6:]:
            pat[r["Name"]] = [r[q] == "Yes" for q in ("XDir", "XDirPlusE", "XDirMinusE", "YDir", "YDirPlusE", "YDirMinusE")]
ls = {}
pd_on = False
for r in tsv(D / "t_ls.tsv"):
    e = ls.setdefault(r["Name"], dict(p=[], s=""))
    e["s"] = r["StiffType"] or e["s"]
    if r["LoadType"] == "Load":
        e["p"].append((r["LoadName"], float(r["LoadSF"])))
P_method = "".join(r.get("AutoMethod", "") for r in (tsv(D / "t_pd.tsv") if (D / "t_pd.tsv").exists() else []))
hasPD = bool(P_method) and not P_method.startswith("None")
rs = {}
for r in tsv(D / "t_rs.tsv") if (D / "t_rs.tsv").exists() else []:
    e = rs.setdefault(r["Name"], dict(modal="", sf=0, u=[]))
    e["modal"] = r.get("ModalCase") or e["modal"]
    if r.get("LoadName") and r["LoadName"] != "U3":
        e["sf"] = max(e["sf"], abs(float(r["TransAccSF"])))
        e["u"].append(r["LoadName"])
eig = {
    r["Name"]: r["StiffType"] for t in ("t_eig.tsv", "t_ritz.tsv") if (D / t).exists() for r in tsv(D / t) if r.get("StiffType")
}
quake = {c for c, e in ls.items() if any(p in pat for p, _ in e["p"])} | set(filter(None, A.get("static", "").split(";")))
seesPD = lambda c: hasPD and (
    "Mass" in P_method or (ls[c]["s"] if c in ls else eig.get(rs.get(c, {}).get("modal", ""), "")).startswith("P-Delta")
)
reac = {}
for r in tsv(D / "base.tsv"):
    if "Mode" in r["type"] or r["type"].startswith("Min"):
        continue
    reac[(r["case"], str(int(float(r["step"]))) if r["case"] not in rs else "0")] = {"X": abs(f(r["fx"])), "Y": abs(f(r["fy"]))}
step = {}
title = {}
for r in C:
    if r[0] == "step":
        step[(r[1], r[2], r[4])] = {"X": (f(r[5]), f(r[6]), f(r[7])), "Y": (f(r[8]), f(r[9]), f(r[10]))}
        title[(r[1], r[2])] = r[1] + (" (" + r[3] + ")" if r[3] else "")
runs = sorted({k[:2] for k in step})
use = set(A["use"].split(";")) if A.get("use", "*") != "*" else {k[0] for k in runs}
sf = {}
for r in tsv(D / "t_sf.tsv"):
    if r["Location"] != "Bottom" or (r.get("StepType") or "").startswith("Min"):
        continue
    s = r.get("StepNumber") or "0"
    sf[(r["OutputCase"], "0" if r["OutputCase"] in rs else str(int(float(s))), r["Story"])] = dict(
        P=abs(f(r["P"])), X=abs(f(r["VX"])), Y=abs(f(r["VY"]))
    )


def V(k, d):  # base shear at the level the check starts from
    if first == 0:
        return reac[k][d]
    return next((sf[k + (s,)][d] for s in order[first:] if k + (s,) in sf), nan)


def acts(k, d):
    q = reac.get(k)
    return q is not None and max(q.values()) > max(1e-6, 2e-4 * sum(mass.values()) * g) and q[d] >= 0.3 * max(q.values())


def plain(k, d):  # the step without accidental eccentricity
    for p, _ in ls.get(k[0], dict(p=[]))["p"]:
        if p in pat:
            on = [i for i, b in enumerate(pat[p]) if b]
            if len(on) > 1:
                return on[int(k[1]) - 1] == (0 if d == "X" else 3)
            return on == [0 if d == "X" else 3]
    return True


# ---- the rules
low = sdc in "AB" and code.startswith("ASCE")
T = {
    "ASCE716": dict(
        amp=lambda d: Cd[d] / Ie,
        lim=[[0.02, 0.015, 0.01], [0.025, 0.02, 0.015], [0.01] * 3, [0.007] * 3],
        rho=1,
        edge="tors",
        drift="min",
        th=lambda d: min(0.5 / Cd[d], 0.25),
        free=0.1,
        gap=(1, 0, lambda d: Cd[d] / Ie),
    ),
    "S2800V5": dict(
        amp=lambda d: Cd[d] / Ie,
        lim=[[0.01, 0.015, 0.02, 0.025], [0.01, 0.0125, 0.015, 0.015]],
        rho=1,
        edge="tors",
        drift="static",
        th=lambda d: min(0.5 / Cd[d], 0.25),
        free=0,
        gap=(0.7, 0.005, lambda d: Cd[d] / Ie),
        cross=1,
    ),
    "S2800V4": dict(
        amp=lambda d: Cd[d],
        lim=[[0.025, 0.02]],
        rho=0,
        edge="tors",
        drift="static",
        th=lambda d: min(0.65 / Cd[d], 0.25),
        free=0.1,
        gap=(0.7, 0, lambda d: Cd[d]),
    ),
    "EC8": dict(
        amp=lambda d: R[d] * nu,
        lim=[[0.005], [0.0075], [0.01]],
        rho=0,
        edge="never",
        drift="no",
        th=lambda d: 0.3,
        free=0.1,
        gap=(1, 0, lambda d: R[d]),
        thx=lambda d: R[d],
    ),
    "IS1893": dict(amp=lambda d: 1.0, lim=[[0.004]], rho=0, edge="always", drift="no", th=None, gap=(1, 0, lambda d: R[d])),
}
T["ASCE722"] = dict(T["ASCE716"], th=lambda d: max(0.1, min(0.5 / Cd[d], 0.25)))
K = T[code]
col = int(num("col", {"S2800V5": 2, "S2800V4": 1}.get(code, 0)))
grav = [tuple(q.rsplit(":", 1)) for q in A["grav"].split(";")] if A.get("grav") else None
# ---- torsional irregularity, from the static earthquakes with their eccentricities
dia = any(True for _ in tsv(D / "t_dmoa.tsv")) if (D / "t_dmoa.tsv").exists() else False
floors = {}  # joints at the corners of every diaphragm
for r in tsv(D / "dj.tsv"):
    floors.setdefault(r["diaphragm"], set()).add(r["name"])
ratios = {}
for r in tsv(D / "jd.tsv"):
    if r["case"] in quake and not r["type"].startswith("Max"):
        ratios.setdefault((r["case"], str(int(round(float(r["step"])))), r["story"]), {})[r["name"]] = (float(r["rx"]), float(r["ry"]))


def parts(k, s, d):
    """largest over average drift of every diaphragm of a floor that has several of them"""
    u, o = ratios.get(k + (s,), {}), []
    for joints in floors.values():
        on = [u[n]["XY".index(d)] for n in joints if n in u]
        if len(on) > 1:
            o.append((max(map(abs, on)), abs(max(on) + min(on)) / 2))
    return [a / b for a, b in o if b and a > 0.05 * max(o)[0]] if len(o) > 1 else []


tir = {}
for d in "XY":
    q = [k for k in runs if k[0] in quake and acts(k, d) and V(k, d) > 0.5 * V(k, "Y" if d == "X" else "X")] or [
        k for k in runs if k[0] in rs and k[0] in use and acts(k, d)
    ]
    for s in inside:
        v = [
            max([step[k + (s,)][d][0] / abs(step[k + (s,)][d][1])] + parts(k, s, d))
            for k in q
            if step[k + (s,)][d][0] == step[k + (s,)][d][0]
            and step[k + (s,)][d][1]
            and step[k + (s,)][d][0]
            >= 0.02 * max(step[k + (z,)][d][0] for z in order[first:] if step[k + (z,)][d][0] == step[k + (z,)][d][0])
        ]
        if v and dia:
            tir[(d, s)] = max(v)
irregular = any(v > 1.2 for v in tir.values())
edge = {"never": False, "always": True, "tors": irregular and not low}[K["edge"]] or not dia
# ---- base shears of the spectra
lines = {(r[1][1], r[2]): r for r in C if r[0] == "line" and r[1][0] == "E"}
scales = {(r[1], r[2]): r for r in C if r[0] == "scale"}
dirs = {r[1][1]: r for r in C if r[0] == "dir" and r[1][0] == "E"}
eta = {}
drift61 = set(filter(None, A.get("driftcases", "").split(";")))
for d in "XY":
    stat = [k for k in runs if k[0] in quake and acts(k, d)]
    F = [k for k in stat if k[0] not in drift61]
    Q = [k for k in stat if k[0] in drift61] or F
    for (c, dd), r in scales.items():
        if dd != d:
            continue
        k = (c, "0")
        v = V(k, d)
        cmp("base shear of a spectrum case", f(r[3]), v, 1e-5)
        if F and f(r[6]) == f(r[6]):
            vs = max(V(q, d) for q in F)
            cmp("static base shear for the forces", f(r[6]), vs, 1e-5, 1e-3)
            r[8] == "" or c in A.get("part", "").split(";") or cmp(
                "new scale factor", f(r[8]), rs[c]["sf"] * max(1, share * vs / v), 1e-5
            )
        e = 1
        if K["drift"] == "static" and Q:
            e = max(1, share * max(V(q, d) for q in Q) / v)
        if K["drift"] == "min" and S1 >= 0.6:
            e = max(1, 0.5 * S1 / (R[d] / Ie) * W / v)
        eta[(c, "X")] = eta[(c, "Y")] = e
        cmp("factor on the drifts of a spectrum case", f(r[11]), e, 1e-5)
# ---- story by story
JD = {}
for q in tsv(D / "jd.tsv"):
    if q["type"].startswith("Min") or "Time" in q["type"]:
        continue
    JD.setdefault((q["case"], "0" if q["case"] in rs else str(int(round(float(q["step"])))), q["story"]), {})[q["name"]] = {
        "X": abs(float(q["rx"])),
        "Y": abs(float(q["ry"])),
    }
for d in "XY":
    o = "Y" if d == "X" else "X"
    U = [k for k in runs if k[0] in use and acts(k, d) and (k[0] in rs or k[0] in quake)]
    if not U or d not in dirs:
        continue
    if dirs[d][3] != "edge " + str(edge):
        cmp("place of the drift (edge or center)", 0, 1)
    pk = [k for k in runs if "plain " + title[k] == dirs[d][6]]
    amp = K["amp"](d)
    lim = K["lim"][row][col] / (rho[d] if K["rho"] and rho[d] > 1 else 1)
    if pk:
        cmp("theta case has no eccentricity", 1, 1 if plain(pk[0], d) or pk[0][0] in rs else 0)
    val = lambda k, s, dd: (
        step[k + (s,)][dd][0]
        if edge
        else (step[k + (s,)][dd][2] if step[k + (s,)][dd][2] == step[k + (s,)][dd][2] else abs(step[k + (s,)][dd][1]))
    )
    for i, s in enumerate(inside):
        r = lines.get((d, s))
        if r is None:
            continue
        cmp("allowable drift", f(r[10]), lim)
        cmp("amplification", f(r[6]), amp)
        th = nan
        if K["th"]:
            if pk and grav:
                P = sum(sf[(c, "0", s)]["P"] * float(w) for c, w in grav)
                v = sf[pk[0] + (s,)][d]
                if abs(v) > 1e-6 * V(pk[0], d):  # above the highest loaded floor there is no story shear and no theta
                    th = P * val(pk[0], s, d) / v * K.get("thx", lambda q: 1)(d)
                    cmp("theta", f(r[14]), th, 1e-4, 1e-6)
            cmp("theta max", f(r[15]), K["th"](d))
        if (d, s) in tir:
            cmp("largest over average drift", f(r[16]), tir[(d, s)])
        best = 0
        for k in U:
            if val(k, s, d) != val(k, s, d):
                continue
            v = eta.get((k[0], d), 1) * val(k, s, d) * amp
            if K.get("cross") and irregular:
                more = [
                    eta.get((q[0], o), 1) * val(q, s, d)
                    for q in runs
                    if q[0] in use and acts(q, o) and (q[0] in rs or q[0] in quake and plain(q, o))
                ]
                if more and not edge:
                    v += 0.3 * K["amp"](o) * max(more)
                elif more:  # at the edges both drifts belong to the same column line
                    v = max(
                        eta.get((k[0], d), 1) * amp * JD[k + (s,)][j][d]
                        + 0.3 * K["amp"](o) * eta.get((q[0], o), 1) * JD[q + (s,)][j][d]
                        for q in runs
                        if q[0] in use and acts(q, o) and (q[0] in rs or q[0] in quake and plain(q, o))
                        for j in JD[k + (s,)]
                        if j in JD[q + (s,)]
                    )
            if K["th"] and not seesPD(k[0]) and K["free"] < th < 0.9:
                v /= 1 - th
            best = max(best, v) if v == v and best == best else nan
        if best == best:
            cmp("design story drift", f(r[9]), best, 2e-5)
            cmp("ratio", f(r[11]), best / lim, 2e-5)
        else:
            cmp("design story drift", 1, 2)
    # displacement of the floors for the gap
    jd = {}
    for r in tsv(D / "jd.tsv"):
        k = (r["case"], "0" if r["case"] in rs else str(int(round(float(r["step"])))), r["story"])
        if r["type"].startswith("Min"):
            continue
        jd[k] = max(jd.get(k, 0), abs(float(r["dx" if d == "X" else "dy"])))
    z = 0
    for s in order[first:]:
        z += H[s]
        if (d, s) not in lines or s in skip:
            continue
        u = max(eta.get((k[0], d), 1) * jd.get(k + (s,), 0) for k in U)
        w = K["gap"][2](d) * u * max(1, f(lines[(d, s)][8]))
        own = K["gap"][0] * max(w, K["gap"][1] * z)
        cmp("seismic gap", f(lines[(d, s)][20]), own, 2e-5)
    # amplification of the accidental torsion
    if dia:
        J = {}
        for r in tsv(D / "jd.tsv"):
            k = (r["case"], str(int(round(float(r["step"])))))
            if r["case"] in quake and k in runs and acts(k, d) and V(k, d) > 0.5 * V(k, o):
                J.setdefault((k, r["story"]), {})[r["name"]] = float(r["dx" if d == "X" else "dy"])
        for s in inside:
            v = []
            for (k, q), u in J.items():
                if q != s:
                    continue
                for joints in floors.values():  # every diaphragm by itself
                    on = [u[n] for n in joints if n in u]
                    a = abs(max(on) + min(on)) / 2 if len(on) > 1 else 0
                    if a:
                        v.append(min(3, max(1, (max(map(abs, on)) / (1.2 * a)) ** 2)))
            if v and (d, s) in lines and lines[(d, s)][17] != "nan":
                cmp("Ax", f(lines[(d, s)][17]), max(v), 1e-5)
w = [r for r in C if r[0] == "weight"]
cmp("seismic weight", f(w[0][1]), W, 1e-5)
if "-q" not in sys.argv:
    for k, (n, q) in count.items():
        print(f"  {n:5d} x {k:75s} largest difference {100*q:.4f} %")
print("  " + code, "PASS" if bad == 0 else f"{bad} DIFFERENT", sum(n for n, _ in count.values()), "values")
sys.exit(1 if bad else 0)
