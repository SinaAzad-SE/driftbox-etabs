# Contributing

Reports of wrong results are the most valuable contribution. A drift check that is wrong in one building helps
nobody.

## Reporting a problem

[Open an issue](../../issues/new/choose) and say

- the versions of ETABS and Drift Box,
- the code and the load cases you ticked,
- what you expected and what you saw. If a number is wrong, show the number from ETABS that you compared it with.

A small model that shows the problem helps most. Please do not post a model of a real project; delete everything that
is not needed, or build a similar one. For an unexpected error add `%LOCALAPPDATA%\DriftBox\error.log`.

## Changing the code

- `build.bat` builds the program and the plugin with the compiler that comes with Windows (C# 5).
- `src/Codes.cs` holds the rules of the codes. Every factor and every limit there names its clause. A new code needs
  the text of the code itself as its source, not a handbook or a web page.
- `tests/run.py` builds test models in an open ETABS and checks every result a second time in Python, without any
  code of Drift Box. Run it before you send a change:

  ```
  python tests/run.py --pid <process id of ETABS>
  ```

- Calls to ETABS run on one thread only (`Worker` in `src/Session.cs`).
- Do not add `ETABSv1.dll` to the repository. It belongs to CSI.
