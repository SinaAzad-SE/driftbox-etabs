"""Builds the test programs and the test models and compares Drift Box with the second calculation.

    python tests/run.py --pid 1234                  everything
    python tests/run.py --pid 1234 --models S3T     tables of ETABS and all code rules
    python tests/run.py --pid 1234 --full T40       full-stiffness cases against the same model without any reduction
    python tests/run.py --pid 1234 --copy Office_5_stories    full-stiffness cases against a second model with "No Modification"

--pid is the process id of an open ETABS (Task Manager, Details). Use one that has nothing open that you need: the
tests make, open and run their own models there. All files go to tests/work. Python needs numpy and scipy.
"""

import argparse
import os
import shutil
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent
ROOT = HERE.parent
WORK = HERE / "work"
BIN = WORK / "bin"
LONG = "Earthquake in the {} direction for the drift check of the building, all eccentricities"

# load cases to be checked, gravity loads for theta, and what else a model needs
MODELS = {
    "S3D": dict(use="EQX-D;EQY-D;RSX;RSY", grav="Dead:1;SDL:1;Live:0.5", driftcases="EQX-D;EQY-D"),
    "S3T": dict(use="EQX-D;EQY-D;RSX;RSY", grav="Dead:1;SDL:1;Live:0.5", driftcases="EQX-D;EQY-D"),
    "S3M": dict(use="EQX-D;EQY-D;RSX;RSY", grav="Dead:1;SDL:1;Live:0.5", driftcases="EQX-D;EQY-D"),
    "S3E": dict(use="EQX-D;EQY-D;RSX;RSY", grav="Dead:1;SDL:1;Live:0.5", driftcases="EQX-D;EQY-D"),
    "S3I": dict(use="EQX-D;EQY-D;RSX;RSY", grav="Dead:1;SDL:1;Live:0.5", driftcases="EQX-D;EQY-D"),
    "C3D": dict(use="زلزله X;زلزله Y;طیف X;طیف Y", grav="Dead:1;بار مرده اضافی:1;Live:0.2", base="زیرزمین", skip="خرپشته", semi=True),
    "Y2D": dict(use="lateral", grav="Dead:1;Live:0.5", static="lateral"),
    "T40": dict(use="*", grav="Dead:1;Super:1;Live:0.5", driftcases=LONG.format("X") + ";" + LONG.format("Y")),
    "W8": dict(use="SX;SY;RSX;RSY", grav="Dead:1;Live:0.5", history="TH X"),
    "SPLIT": dict(use="EQX;EQY;RSX;RSY", grav="Dead:1;Live:0.5"),
    "ONE": dict(use="*", grav="Dead:1"),
    # the buildings of the documentation
    "Office_5_stories": dict(use="EX_drift;EY_drift;RSX;RSY", grav="Dead:1;SDL:1;Cladding:1;Live:0.5", driftcases="EX_drift;EY_drift"),
    "Tower_40_stories": dict(use="EX_drift;EY_drift;RSX;RSY", grav="Dead:1;SDL:1;Cladding:1;Live:0.5", driftcases="EX_drift;EY_drift"),
    "Residential_12_stories": dict(use="EX;EY;RSX;RSY", grav="Dead:1;SDL:1;Live:0.3", base="Ground", semi=True),
    "Two_buildings_podium": dict(use="EX_drift;EY_drift;RSX;RSY", grav="Dead:1;SDL:1;Live:0.5", driftcases="EX_drift;EY_drift"),
}
AUTOMATIC = ("S3D", "S3E", "S3I", "Office_5_stories", "Tower_40_stories", "Two_buildings_podium")
CODES = [
    "code=ASCE716 Rx=8 Ry=6 Cdx=5.5 Cdy=5 Ie=1.25 col=1 S1=0.75 rhox=1.3",
    "code=ASCE722 R=3.5 Cd=3 Ie=1.5 col=2 row=1 S1=0.3 sdc=B",
    "code=S2800V5 Rx=7.5 Ry=5 Cdx=5.5 Cdy=4 Ie=1.2 col=1 rhox=1.2",
    "code=S2800V4 R=7.5 Cd=5.5 col=1 share=0.85",
    "code=EC8 R=3.9 nu=0.5 row=1",
    "code=EC8 R=5.4 nu=0.4 row=0",
    "code=IS1893 R=5",
]


def build(etabs):
    """Compiles the programs in tests/harness with the C# compiler of Windows."""
    BIN.mkdir(parents=True, exist_ok=True)
    shutil.copy2(etabs / "ETABSv1.dll", BIN)
    windows = Path(os.environ["WINDIR"])
    csc = windows / "Microsoft.NET/Framework64/v4.0.30319/csc.exe"
    netstandard = windows / "Microsoft.NET/assembly/GAC_MSIL/netstandard/v4.0_2.0.0.0__cc7b13ffcd2ddd51/netstandard.dll"
    engine = [ROOT / "src" / f"{n}.cs" for n in ("Etabs", "Codes", "Model", "Results", "Check", "Setup", "Advice", "Period", "Units")]
    harness = HERE / "harness"
    for name, sources in {
        "models": [harness / "models.cs", harness / "models_odd.cs", harness / "models_showcase.cs"],
        "dump": [harness / "dump.cs"],
        "cli": [harness / "cli.cs", *engine],
    }.items():
        refs = [f"-r:{BIN / 'ETABSv1.dll'}", f"-r:{netstandard}"]
        subprocess.run(
            [str(csc), "-nologo", "-platform:x64", "-codepage:65001", f"-out:{BIN / name}.exe", *refs, *map(str, sources)], check=True
        )


def tool(name, pid, *args, seconds=300):
    r = subprocess.run([str(BIN / f"{name}.exe"), str(pid), *args], capture_output=True, encoding="utf-8", errors="replace", timeout=seconds)
    if r.returncode:
        raise RuntimeError(f"{name} {' '.join(args)[:80]}: {(r.stdout + r.stderr)[-600:]}")
    return r.stdout


def compare(script, *args):
    r = subprocess.run([sys.executable, "-X", "utf8", "-B", str(HERE / script), *args], capture_output=True, encoding="utf-8")
    return r.returncode == 0, (r.stdout + r.stderr).rstrip()


def check(pid, folder, options):
    """The check of Drift Box without its window, written to check.txt."""
    text = tool("cli", pid, "check", *[f"{k}={v}" for k, v in options.items()], "steps=1")
    (folder / "check.txt").write_text(text, encoding="utf-8")
    return str(folder), str(folder / "check.txt")


def one(pid, name, verbose):
    m = dict(MODELS[name])
    semi, history = m.pop("semi", False), m.pop("history", None)
    folder = WORK / name
    tool("models", pid, str(WORK), name)
    tool("dump", pid, str(folder), "run", "run")
    results = [("raw results", *compare("check_drift.py", *check(pid, folder, m), "semi" if semi else "no"))]
    for line in CODES:
        options = {**m, **dict(q.split("=", 1) for q in line.split())}
        results.append((line, *compare("check_codes.py", *check(pid, folder, options), *[f"{k}={v}" for k, v in options.items()])))
    if history:
        results.append((history, *compare("check_history.py", *check(pid, folder, {**m, "use": history}))))
    return report(name, results, verbose)


def full(pid, name, verbose):
    """never reduced -> steel design -> reduced -> with the cases of Drift Box"""
    file = str(WORK / f"{name}_full.EDB")
    ref, red, own = (str(WORK / f"{name}_{s}") for s in ("ref", "red", "db"))
    tool("models", pid, str(WORK), name)
    tool("dump", pid, ref, f"save={file}", "run", "run")
    drift = MODELS[name]["driftcases"]
    never = check(pid, Path(ref), {"use": drift})[1]
    tool("dump", pid, red, "design", "unlock", "run", "run")
    tool("cli", pid, "setup", f"use={full_use(name)}")
    tool("dump", pid, own, "run", "run")
    now = check(pid, Path(own), {"use": ";".join("DB_" + c for c in drift.split(";"))})[1]
    results = [("load for the period of the real stiffness", *compare("check_period.py", never, now))]
    # automatic loads differ between the two models, there the raw results can only be compared for the spectrum cases
    results.append(("full stiffness", *compare("check_full.py", ref, own, red, *(["spectra"] if name in AUTOMATIC else []))))
    return report(name, results, verbose)


def copy(pid, name, verbose):
    """the usual practice: a second model with "No Modification", designed and analyzed again, beside Drift Box in the first one"""
    folder = WORK / f"{name}_copy"
    folder.mkdir(parents=True, exist_ok=True)
    first, second = (f"file={WORK / f'{name}_{s}.EDB'}" for s in ("first", "second"))
    drift = MODELS[name]["driftcases"]

    def steps(*commands):
        for c in commands:
            tool("cli", pid, *c.split("|"))

    def lines(what, use):
        (folder / what).write_text(tool("cli", pid, "check", f"use={use}", "code=ASCE716", "Rx=8", "Ry=6", "Cdx=5.5", "Cdy=5"), encoding="utf-8")
        return str(folder / what)

    tool("models", pid, str(WORK), name)
    steps(f"save|{first}", "run", "run", "design", "unlock", "run", "run")
    reduced = lines("reduced.txt", drift)
    steps(f"save|{second}", "method|value=3", "run", "run", "design", "unlock", "run", "run")
    other = lines("second.txt", drift)
    steps(f"open|{first}", "run", "run", f"setup|use={drift}", "run", "run")
    full = ";".join("DB_" + c for c in drift.split(";"))
    results = [("second model with No Modification, design model with tau-b variable", *compare("check_copy.py", reduced, other, lines("box.txt", full)))]
    # the other option for the design model: another reduction, the same full stiffness
    steps("method|value=2", "run", "run", "design", "unlock", "run", "run")
    results.append(("the same, design model with tau-b fixed", *compare("check_copy.py", lines("reduced_fixed.txt", drift), other, lines("box_fixed.txt", full))))
    return report(name, results, verbose)


def full_use(name):
    return f"{LONG.format('X')};{LONG.format('Y')};SPECX;SPECY;WindX" if name == "T40" else MODELS[name]["use"]


def report(name, results, verbose):
    good = all(ok for _, ok, _ in results)
    print(f"{name:22s} {'PASS' if good else 'DIFFERENT'}   {sum(ok for _, ok, _ in results)} of {len(results)} comparisons", flush=True)
    for what, ok, text in results:
        if verbose or not ok:
            print(f"  -- {what}\n{text}", flush=True)
    return good


def main():
    p = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    p.add_argument("--pid", type=int, required=True)
    p.add_argument("--etabs", type=Path, default=Path(r"C:\Program Files\Computers and Structures\ETABS 22"))
    p.add_argument("--models", nargs="*")
    p.add_argument("--full", nargs="*")
    p.add_argument("--copy", nargs="*")
    p.add_argument("-v", "--verbose", action="store_true")
    a = p.parse_args()
    build(a.etabs)
    start = time.time()
    everything = a.models is None and a.full is None and a.copy is None
    good = [one(a.pid, n, a.verbose) for n in (list(MODELS) if everything else a.models or [])]
    good += [full(a.pid, n, a.verbose) for n in (["S3D", "S3E", "S3I", "S3M", "T40", "Office_5_stories", "Tower_40_stories", "Two_buildings_podium"] if everything else a.full or [])]
    good += [copy(a.pid, n, a.verbose) for n in (["Office_5_stories", "Tower_40_stories", "Two_buildings_podium"] if everything else a.copy or [])]
    print(f"{sum(good)} of {len(good)} pass, {time.time() - start:.0f} s")
    return 0 if all(good) else 1


if __name__ == "__main__":
    sys.exit(main())
