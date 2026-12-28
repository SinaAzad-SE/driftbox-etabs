"""Independent reading of the raw ETABS results (written by dump.exe) and an own modal combination.
Shares no code with Drift Box: numpy, the raw TSV files, and the formulas of the codes."""

import csv, math, numpy as np
from pathlib import Path


def tsv(p):
    with open(p, encoding="utf-8", newline="") as f:
        return list(csv.DictReader(f, delimiter="\t", quoting=csv.QUOTE_NONE))


class Model:
    def __init__(s, d):
        d = Path(d)
        s.d = d
        s.pt = {r["name"]: (float(r["x"]), float(r["y"]), float(r["z"]), r["story"]) for r in tsv(d / "pt.tsv")}
        s.stories = [(r["Story"], float(r["Height"])) for r in tsv(d / "t_st.tsv") if r.get("Height")]  # from the top down
        s.H = dict(s.stories)
        s.order = [n for n, _ in reversed(s.stories)]
        s.u = {}
        for r in tsv(d / "u.tsv"):
            k = "Max" if r["type"].startswith("Max") else int(round(float(r["step"])))
            s.u.setdefault((r["case"], k), {})[r["obj"]] = np.array([float(r[q]) for q in ("ux", "uy", "uz", "rz")])
        s.jd = {}
        for r in tsv(d / "jd.tsv"):
            k = "Max" if r["type"].startswith("Max") else int(round(float(r["step"])))
            s.jd.setdefault((r["case"], k), {})[(r["story"], r["name"])] = (float(r["rx"]), float(r["ry"]), r["label"])
        s.at = {(round(v[0], 3), round(v[1], 3), round(v[2], 3)): n for n, v in s.pt.items()}
        s.modes = {}
        per = (
            {(r["case"], int(float(r["mode"]))): float(r["period"]) for r in tsv(d / "per.tsv")}
            if (d / "per.tsv").exists()
            else {}
        )  # in full precision, the table has three decimals
        for r in tsv(d / "t_rsi.tsv") if (d / "t_rsi.tsv").exists() else []:
            s.modes.setdefault(r["SpecCase"], []).append(
                (
                    int(r["Mode"]),
                    per.get((r["ModalCase"], int(r["Mode"])), float(r["Period"])),
                    float(r["DampRatio"]),
                    float(r["U1Amp"]),
                    float(r["U2Amp"]),
                    r["ModalCase"],
                    float(r["U1Acc"]),
                    float(r["U2Acc"]),
                )
            )

    def pairs(s):
        """(story, upper joint, lower joint) of every column line"""
        tops = {}
        for n, (x, y, zz, sto) in s.pt.items():
            if sto in s.H:
                tops[sto] = max(tops.get(sto, -1e9), zz)
        s.elev = tops
        out = []
        for name in s.order:
            zt = tops[name]
            zb = zt - s.H[name]
            for n, (x, y, zz, sto) in s.pt.items():
                if abs(zz - zt) > 1e-3:
                    continue
                b = s.at.get((round(x, 3), round(y, 3), round(zb, 3)))
                if b is not None:
                    out.append((name, n, b))
        return out


def cqc(T, Z, V):
    w = 2 * np.pi / np.asarray(T)
    z = np.asarray(Z)
    r = w[None, :] / w[:, None]
    za, zb = z[:, None], z[None, :]
    rho = (
        8
        * np.sqrt(za * zb)
        * (za + r * zb)
        * r**1.5
        / ((1 - r * r) ** 2 + 4 * za * zb * r * (1 + r * r) + 4 * (za**2 + zb**2) * r * r)
    )
    return math.sqrt(max(0, V @ rho @ V))
