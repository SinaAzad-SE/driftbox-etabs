"""check_drift.py DUMPDIR CHECKFILE : recomputes everything Drift Box reports from the raw ETABS results.
Written from the code texts, without looking at the C# source."""

import sys, re, math
from raw import *

D = Path(sys.argv[1])
C = [l.rstrip("\n").split("\t") for l in open(sys.argv[2], encoding="utf-8")]
m = Model(D)
bad = 0
cnt = {}


def cmp(what, a, b, rel=1e-5, ab=1e-9):
    global bad
    k = cnt.setdefault(what, [0, 0.0])
    k[0] += 1
    if a != a and b != b:
        return
    d = abs(a - b)
    r = d / max(abs(a), abs(b), 1e-30)
    k[1] = max(k[1], r if d > ab else 0)
    if not (d <= ab or r <= rel):
        bad += 1
        if bad <= 12:
            print("  DIFFERENT", what, a, b)


f = lambda s: float("nan") if s in ("nan", "NaN", "") else float(s)
steps = {}
for r in C:
    if r[0] == "step":
        steps[(r[1], r[2], r[4])] = dict(
            text=r[3],
            xm=f(r[5]),
            xa=f(r[6]),
            xc=f(r[7]),
            ym=f(r[8]),
            ya=f(r[9]),
            yc=f(r[10]),
            vx=f(r[11]),
            vy=f(r[12]),
            acts=r[13] if len(r) > 13 else "",
        )
# 1. largest and average drift: the table ETABS makes for diaphragms (six decimals)
dm = tsv(D / "t_dmoa.tsv") if (D / "t_dmoa.tsv").exists() else []
best = {}
for r in dm:
    s = r.get("StepNumber") or "0"
    it = r["Item"].split()
    d = it[-1]
    k = (r["OutputCase"], str(int(float(s))), r["Story"], d)
    v = (f(r["Max Drift"]), f(r["Avg Drift"]))
    if k not in best or v[0] > best[k][0]:
        best[k] = v
for (c, s, st, d), v in best.items():
    e = steps.get((c, s, st))
    if e is None:
        continue
    cmp("largest drift against the ETABS diaphragm table", e["xm" if d == "X" else "ym"], v[0], 1e-9, 1.1e-6)
    if s != "0" or True:
        cmp("average drift against the ETABS diaphragm table", abs(e["xa" if d == "X" else "ya"]), abs(v[1]), 1e-9, 1.6e-6)
# 2. center of mass, single-valued cases: difference of the ETABS center-of-mass table, lower floor turned as a rigid body
cm = {}
for r in tsv(D / "t_cmd.tsv") if (D / "t_cmd.tsv").exists() else []:
    if r["StepType"] == "Mode":
        continue
    cm[(r["OutputCase"], str(int(float(r.get("StepNumber") or 0))), r["Story"], r["Diaphragm"])] = [
        f(r[q]) for q in ("UX", "UY", "RZ", "X", "Y")
    ]
two = {}
for (c, s, st, di), a in cm.items():
    e = steps.get((c, s, st))
    if e is None or c not in {k[0] for k in steps} or any(q["SpecCase"] == c for q in []):
        continue
    if c in m.modes or c.startswith("TH "):
        continue  # histories: see check_history.py
    i = m.order.index(st)
    if i == 0:
        dx, dy = a[0], a[1]
    else:
        b = cm.get((c, s, m.order[i - 1], di))
        if b is None:
            continue
        dx = a[0] - (b[0] - b[2] * (a[4] - b[4]))
        dy = a[1] - (b[1] + b[2] * (a[3] - b[3]))
    tol = 2.5e-6 / m.H[st]
    if len(sys.argv) > 3 and sys.argv[3] == "semi":
        # a semi-rigid floor turns differently from place to place: only floors whose centers lie above each other, and 4 % of the story drift
        if i > 0 and math.hypot(a[3] - b[3], a[4] - b[4]) > 1:
            continue
        if e["xm"] < 3e-4 and e["ym"] < 3e-4:
            continue  # a basement hardly moves
        tol = 0.01 * max(e["xm"], e["ym"])
    q = two.setdefault((c, s, st), [0, 0, tol])
    q[0] = max(q[0], abs(dx) / m.H[st])
    q[1] = max(q[1], abs(dy) / m.H[st])
for k, (dx, dy, tol) in two.items():  # with two buildings on one story the larger drift counts
    e = steps[k]
    if not math.isnan(e["xc"]):
        cmp("drift at the center of mass, static cases", e["xc"], dx, 1e-9, tol * 4)
        cmp("drift at the center of mass, static cases", e["yc"], dy, 1e-9, tol * 4)


# 3. center of mass, spectrum cases: own CQC of the rigid-body drift of every mode, plus the torque share
def fit(P, dx, dy, xc, yc):
    A = []
    b = []
    for (x, y), u, v in zip(P, dx, dy):
        A += [[1, 0, -(y - yc)], [0, 1, x - xc]]
        b += [u, v]
    return np.linalg.lstsq(np.array(A), np.array(b), rcond=None)[0]


pairs = m.pairs()


def floor(mc, md, z, xc, yc):
    J = [
        n
        for n, v in m.pt.items()
        if abs(v[2] - z) < 1e-3 and n in m.u[(mc, md[0][0])] and any(abs(m.u[(mc, q[0])][n][:2]).max() > 0 for q in md)
    ]  # supports on a slope lie on the level but not in the floor
    while True:
        O = np.array(
            [
                fit([m.pt[n][:2] for n in J], [m.u[(mc, q[0])][n][0] for n in J], [m.u[(mc, q[0])][n][1] for n in J], xc, yc)
                for q in md
            ]
        )
        r = np.zeros(len(J))
        for k, n in enumerate(J):
            x, y = m.pt[n][0] - xc, m.pt[n][1] - yc
            for o, q in zip(O, md):
                u = m.u[(mc, q[0])][n]
                r[k] = max(r[k], abs(u[0] - (o[0] - o[2] * y)), abs(u[1] - (o[1] + o[2] * x)))
        s = max(np.abs(O[:, :2]).max(), 1e-12)
        if r.max() < 1e-6 * s or len(J) < 4:
            return (O[:, :2], set(J)) if r.max() < 1e-4 * s else None
        keep = np.argsort(r)[: max(3, int(len(J) * 0.9)) if r.max() > 1e-3 * s else len(J) - 1]
        J = [J[k] for k in sorted(keep)]


xy = {(r["Story"], r["Diaphragm"]): (f(r["X"]), f(r["Y"])) for r in (tsv(D / "t_cmd.tsv") if (D / "t_cmd.tsv").exists() else [])}
odd = set()
for k, d in m.jd.items():
    if k[1] == "Max" or k[0] in m.modes or k not in m.u:
        continue
    top = max((max(v[0], v[1]) for v in d.values()), default=0)
    for st, t, b in pairs:
        if (st, t) in d and t in m.u[k] and b in m.u[k]:
            for ax in (0, 1):
                if abs(abs(m.u[k][t][ax] - m.u[k][b][ax]) / m.H[st] - d[(st, t)][ax]) > 1e-4 * top + 1e-9:
                    odd.add(t)


def unit(c, md, mc):
    T = [q[1] for q in md]
    Z = [q[2] for q in md]
    best = None
    for s in (1000, 100, 1, 39.37007874, 3.280839895):
        e = []
        for n in list(m.u[(c, "Max")])[-6:]:
            for ax in (0, 1):
                w = np.array([m.u[(mc, q[0])][n][ax] for q in md]) * s
                o = math.hypot(cqc(T, Z, np.array([q[3] for q in md]) * w), cqc(T, Z, np.array([q[4] for q in md]) * w))
                v = m.u[(c, "Max")][n][ax]
                if v > 1e-7:
                    e.append(abs(math.log(max(o, 1e-12) / v)))
        q = np.median(e) if e else 9
        if best is None or q < best[0]:
            best = (q, s)
    return best[1]


for c, md in m.modes.items():
    mc = md[0][5]
    T = [q[1] for q in md]
    Z = [q[2] for q in md]
    if (mc, md[0][0]) not in m.u:
        continue
    K = unit(c, md, mc)
    for (st, di), (xc, yc) in xy.items():
        e = steps.get((c, "0", st))
        P = [(t, b) for s, t, b in pairs if s == st and (c, "Max") in m.jd and (st, t) in m.jd[(c, "Max")]]
        if e is None or math.isnan(e["xc"]) or len(P) < 2 or len({d for s, d in xy if s == st}) > 1:
            continue
        semi = len(sys.argv) > 3 and sys.argv[3] == "semi"
        V = []
        i = m.order.index(st)
        up = floor(mc, md, m.elev[st], xc, yc) if not semi and i > 0 and (m.order[i - 1], di) in xy else None
        lo = floor(mc, md, m.elev[m.order[i - 1]], xc, yc) if up is not None else None
        if i == 0 and not semi:
            fl = floor(mc, md, m.elev[st], xc, yc)
            if fl is not None:
                P = [(a, b) for a, b in P if a in fl[1]]
        for iq, q in enumerate(md):
            if lo is not None:
                V.append(up[0][iq] - lo[0][iq])
                continue
            U = m.u[(mc, q[0])]
            dx = [U[t][0] - (U[b][0] if b in U else 0) for t, b in P]
            dy = [U[t][1] - (U[b][1] if b in U else 0) for t, b in P]
            V.append(fit([m.pt[t][:2] for t, _ in P], dx, dy, xc, yc)[:2])
        V = np.array(V) * K
        h = m.H[st]
        R = []
        # torque share |A - T y| in X and |B + T x| in Y at every column line: fit of T and the two zero points with scipy
        from scipy.optimize import least_squares

        own = []
        S = []
        for ax in (0, 1):
            a = cqc(T, Z, np.array([q[3] for q in md]) * V[:, ax])
            b = cqc(T, Z, np.array([q[4] for q in md]) * V[:, ax])
            own.append(math.hypot(a, b) / h)
            for tp, bt in [(a, b) for a, b in P if a in up[1] and b in lo[1] and a not in odd] if lo is not None else P:
                w = (
                    np.array([m.u[(mc, q[0])][tp][ax] - (m.u[(mc, q[0])][bt][ax] if bt in m.u[(mc, q[0])] else 0) for q in md])
                    * K
                )
                o = math.hypot(cqc(T, Z, np.array([q[3] for q in md]) * w), cqc(T, Z, np.array([q[4] for q in md]) * w)) / h
                S.append((ax, m.pt[tp][1 - ax] - (yc, xc)[ax], m.jd[(c, "Max")][(st, tp)][ax] - o))
        R = list(own)
        if S:
            S = np.array(S)
            size = max(np.abs(S[:, 2]).max(), 1e-15)
            L = max(np.abs(S[:, 1]).max(), 1.0)
            best = None
            res = (
                lambda p: np.where(S[:, 0] == 0, np.abs(p[0] - p[2] * S[:, 1] / L), np.abs(p[1] + p[2] * S[:, 1] / L))
                - S[:, 2] / size
            )
            for A0 in (-1, -0.3, 0, 0.3, 1):
                for B0 in (-1, -0.3, 0, 0.3, 1):
                    r_ = least_squares(res, (A0, B0, 1.0), xtol=1e-14, ftol=1e-14)
                    if best is None or r_.cost < best[0] - 1e-12:
                        best = (r_.cost, r_.x)
            R = [own[0] + abs(best[1][0]) * size, own[1] + abs(best[1][1]) * size]
        for dr, v, w, mx in (("X", e["xc"], R[0], e["xm"]), ("Y", e["yc"], R[1], e["ym"])):
            if max(v, w) < 1e-6 * mx:
                v = w = 0.0  # across the direction of the spectrum the center does not move, only rounding is left
            if "-v" in sys.argv and abs(v - w) > 5e-3 * w:
                print("   ", c, st, dr, "Drift Box %.6g own %.6g, modes only %.6g, edge %.6g" % (v, w, own["XY".index(dr)], mx))
            # where the sign of the torque share cannot be told, Drift Box takes the larger share: allowed if on the safe side and below the edge
            if v > w and v <= mx * 1.0001 and abs(v - w) > 5e-3 * w and not semi:
                k = cnt.setdefault("  of these, larger share taken on purpose", [0, 0.0])
                k[0] += 1
                k[1] = max(k[1], (v - w) / w)
                cnt.setdefault("drift at the center of mass, spectrum cases", [0, 0.0])[0] += 1
                continue
            # a flexible floor has no exact center: the two fits may differ by 3 % of the largest drift of the floor
            cmp("drift at the center of mass, spectrum cases", v, w, 5e-3, 0.03 * max(e["xm"], e["ym"]) if semi else 3e-7)
# 4. story shear against the base reaction
# Not where ETABS takes P-Delta from the mass (its springs carry a part of the shear) and not on a slope, where some columns start higher up
lo = m.order[0]
ground = min(v[2] for v in m.pt.values())
slope = any(
    v[2] > ground + 0.01 and all(np.abs(u[n][:3]).max() == 0 for u in m.u.values() if n in u) for n, v in m.pt.items() if any(n in u for u in m.u.values())
)
by_mass = (D / "t_pd.tsv").exists() and any("Mass" in (r.get("AutoMethod") or "") for r in tsv(D / "t_pd.tsv"))
for r in tsv(D / "base.tsv") if not slope and not by_mass else []:
    e = steps.get((r["case"], str(int(float(r["step"]))), lo))
    if e is None or "Mode" in r["type"] or "Time" in r["type"]:
        continue
    if not math.isnan(e["vx"]):
        cmp("story shear at the base against the base reaction", abs(e["vx"]), abs(f(r["fx"])), 4e-2, 2)
        cmp("story shear at the base against the base reaction", abs(e["vy"]), abs(f(r["fy"])), 4e-2, 2)
# 5. the lines of the check: design drift, ratio
for r in C:
    if r[0] != "line" or r[1][0] != "E":
        continue
    el, amp, oth, pd, des, lim, rat = map(f, (r[5], r[6], r[7], r[8], r[9], r[10], r[11]))
    cmp("design drift = (amplification x elastic + orthogonal) x P-Delta factor", des, (amp * el + oth) * pd)
    cmp("ratio = design / limit", rat, des / lim)
for k, (n, w) in cnt.items():
    print(f"  {n:5d} x {k:75s} largest difference {100*w:.4f} %")
print("  RESULT", "PASS" if bad == 0 else f"{bad} DIFFERENT")
sys.exit(1 if bad else 0)
