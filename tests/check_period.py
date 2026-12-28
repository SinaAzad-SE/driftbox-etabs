"""check_period.py REFCHECK DBCHECK : automatic seismic loads follow the period, so in a design model with reduced stiffness they are too small.
Drift Box corrects the drifts of its full-stiffness cases for that. Here they are compared with the check of a model that was never reduced:
largest, average and center-of-mass drift and shear of every story, for every step of the load."""

import sys


def steps(path):
    rows = [l.rstrip("\n").split("\t") for l in open(path, encoding="utf-8")]
    return {(r[1], r[2], r[4]): [float(v) for v in r[5:13]] for r in rows if r[0] == "step" and r[5] != "nan"}


ref, own = steps(sys.argv[1]), steps(sys.argv[2])
worst, count, where = 0.0, 0, "all the same"
for (case, step, story), a in ref.items():
    b = own.get(("DB_" + case, step, story))
    if b is None:
        continue
    x = max(a[0], a[3]) == a[0]
    for name, i in (("largest", 0 if x else 3), ("average", 1 if x else 4), ("center", 2 if x else 5), ("shear", 6 if x else 7)):
        d = abs(abs(b[i]) / abs(a[i]) - 1)
        count += 1
        if d > worst:
            worst, where = d, f"{name}, {case} step {step}, {story}: never reduced {abs(a[i]):.8g}, Drift Box {abs(b[i]):.8g}"
print(f"  {count} values, largest difference {100 * worst:.4f} % ({where})" if count else "  nothing to compare")
print("  RESULT", "PASS" if count and worst < 5e-4 else "DIFFERENT")
sys.exit(0 if count and worst < 5e-4 else 1)
