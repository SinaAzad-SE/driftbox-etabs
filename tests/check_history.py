"""check_history.py DUMPDIR CHECKFILE : drift of time histories, step by step from the joint displacements: rigid-body fit of every floor at every time (numpy)"""

import sys
from raw import *

D = Path(sys.argv[1])
C = [l.rstrip("\n").split("\t") for l in open(sys.argv[2], encoding="utf-8")]
m = Model(D)
cm = {(r["Story"], r["Diaphragm"]): (float(r["X"]), float(r["Y"])) for r in tsv(D / "t_cmd.tsv")}
worst = 0
n = 0
U = {}
for r in tsv(D / "u.tsv"):
    if r["type"] == "Time":
        U.setdefault(r["case"], {}).setdefault(round(float(r["step"]), 6), {})[r["obj"]] = (float(r["ux"]), float(r["uy"]))
J = {}
for r in tsv(D / "jd.tsv"):
    if r["type"] == "Time":
        k = (r["case"], r["story"])
        v = J.setdefault(k, [0, 0])
        v[0] = max(v[0], abs(float(r["rx"])))
        v[1] = max(v[1], abs(float(r["ry"])))
m.pairs()
z0 = 0
for c, T in U.items():
    low = None
    for st in m.order:
        J2 = [
            k
            for k, v in m.pt.items()
            if abs(v[2] - m.elev[st]) < 1e-3 and v[3] == st and k in next(iter(T.values())) and k not in ("",)
        ]
        P = np.array([m.pt[k][:2] for k in J2])
        di = [d for s, d in cm if s == st][0]
        xc, yc = cm[(st, di)]
        A = np.vstack(
            [
                np.column_stack([np.ones(len(P)), np.zeros(len(P)), -P[:, 1]]),
                np.column_stack([np.zeros(len(P)), np.ones(len(P)), P[:, 0]]),
            ]
        )
        I = np.linalg.pinv(A)
        S = np.array(
            [I @ np.array([T[t][k][0] for k in J2] + [T[t][k][1] for k in J2]) for t in sorted(T)]
        )  # A, B, turn of the floor, all times
        at = lambda S: np.column_stack([S[:, 0] - S[:, 2] * yc, S[:, 1] + S[:, 2] * xc])
        d = (at(S) - (at(low) if low is not None else 0)) / m.H[st]
        own = np.abs(d).max(0)
        low = S
        e = [r for r in C if r[0] == "step" and r[1] == c and r[4] == st][0]
        got = (float(e[7]), float(e[10]))
        edge = (float(e[5]), float(e[8]))
        for ax in (0, 1):
            q = abs(got[ax] / own[ax] - 1)
            q2 = abs(edge[ax] / J[(c, st)][ax] - 1)
            worst = max(worst, q, q2)
            n += 2
            print(
                f'  {c} {st:5s} {"XY"[ax]}  center {got[ax]:.8f} own {own[ax]:.8f}   edge {edge[ax]:.8f} own {J[(c,st)][ax]:.8f}'
            )
print(f'  RESULT {"PASS" if n and worst<1e-5 else "DIFFERENT"}, {n} values, largest difference {100*worst:.5f} %')
