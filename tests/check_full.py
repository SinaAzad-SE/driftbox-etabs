"""check_full.py REFDIR DBDIR [REDDIR] [spectra] : every full-stiffness case (DB_...) against the same case of a model that was never reduced, joint by joint.
Static cases are compared at the same base shear, because an automatic load follows the period; "spectra" leaves them out."""

import sys
from raw import *

spectra = "spectra" in sys.argv
D = [Path(p) for p in sys.argv[1:] if p != "spectra"]
ref, db = Model(D[0]), Model(D[1])
red = Model(D[2]) if len(D) > 2 else None
bad = 0
n = 0
B = [
    {
        (r["case"], "Max" if r["type"].startswith("Max") else int(round(float(r["step"])))): (
            abs(float(r["fx"])),
            abs(float(r["fy"])),
        )
        for r in tsv(d / "base.tsv")
    }
    for d in D[:2]
]
for (c, s), b in sorted(db.jd.items(), key=lambda q: (q[0][0], str(q[0][1]))):
    if spectra and s != "Max":
        continue
    if not c.startswith("DB_") or (c[3:], s) not in ref.jd or c in {m[0][5] for m in db.modes.values()}:
        continue
    a = ref.jd[(c[3:], s)]
    va, vb = B[0].get((c[3:], s)), B[1].get((c, s))
    if not va or not vb or max(va) < 1e-6 or max(vb) < 1e-6:
        continue
    ax = 0 if va[0] > va[1] else 1
    f = va[ax] / vb[ax] if s != "Max" else 1
    top = max(v[ax] for v in a.values())
    k = max(a, key=lambda q: a[q][ax])
    e = max(abs(b[q][ax] * f - a[q][ax]) for q in a if q in b) / top
    n += 1
    bad += e > 1e-4
    print(
        f"  {c[:46]:46s} {s!s:4s} V {va[ax]:10.2f} / {vb[ax]:10.2f}   largest drift {a[k][ax]:.7f} | full {b[k][ax]:.7f}"
        + (f" | reduced {red.jd[(c[3:],s)][k][ax]:.7f}" if red and (c[3:], s) in red.jd else "")
        + f"   difference {100*e:.5f} %"
    )
print("  RESULT", "PASS" if n and not bad else f"{bad} of {n} DIFFERENT")
