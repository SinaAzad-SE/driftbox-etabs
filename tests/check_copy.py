"""check_copy.py REDUCED COPY BOX : the usual practice against Drift Box, story by story.
REDUCED is the check of the design model as it is, COPY that of a second model with the preference "No Modification",
designed and analyzed again, BOX that of the full-stiffness cases inside the design model."""

import sys


def lines(path):
    rows = [l.rstrip("\n").split("\t") for l in open(path, encoding="utf-8")]
    return {(r[1], r[2]): float(r[9]) for r in rows if r[0] == "line" and r[9] not in ("", "nan")}


reduced, copy, box = map(lines, sys.argv[1:4])
print("  dir  story            design model   second model      Drift Box   difference")
worst = 0.0
for k, c in copy.items():
    d = abs(box[k] / c - 1)
    worst = max(worst, d)
    print(f"  {k[0][-1]}    {k[1]:14s} {100 * reduced[k]:12.5f} % {100 * c:12.5f} % {100 * box[k]:12.5f} % {100 * d:10.5f} %")
more = [reduced[k] / c - 1 for k, c in copy.items()]
good = len(copy) > 0 and len(copy) == len(box) and worst < 1e-3
print(f"  largest difference {100 * worst:.5f} %; the design model alone gives {100 * min(more):.1f} to {100 * max(more):.1f} % more drift")
print("  RESULT", "PASS" if good else "DIFFERENT")
sys.exit(0 if good else 1)
