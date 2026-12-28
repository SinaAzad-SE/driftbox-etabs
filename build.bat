@echo off
rem Builds dist\DriftBox.exe and dist\DriftBoxPlugin.dll with the C# compiler
rem that ships with Windows (.NET Framework 4.x). No Visual Studio needed.
rem
rem   build.bat                       uses the newest ETABS found
rem   build.bat "D:\ETABS 22"         uses that ETABS folder
setlocal
cd /d "%~dp0"

set "CSC=%WINDIR%\Microsoft.NET\Framework64\v4.0.30319\csc.exe"
set "NETSTD=%WINDIR%\Microsoft.NET\assembly\GAC_MSIL\netstandard\v4.0_2.0.0.0__cc7b13ffcd2ddd51\netstandard.dll"
if not exist "%CSC%" (
    echo The .NET Framework 4.x compiler was not found: %CSC%
    exit /b 1
)

set "ETABS_DIR=%~1"
if "%ETABS_DIR%"=="" (
    for /d %%D in ("%ProgramFiles%\Computers and Structures\ETABS *") do if exist "%%~fD\ETABSv1.dll" set "ETABS_DIR=%%~fD"
)
if not exist "%ETABS_DIR%\ETABSv1.dll" (
    echo ETABSv1.dll was not found. Give the ETABS folder:  build.bat "C:\Program Files\Computers and Structures\ETABS 22"
    exit /b 1
)

set "REFS=/r:"%ETABS_DIR%\ETABSv1.dll" /r:System.Windows.Forms.dll /r:System.Drawing.dll"
if exist "%NETSTD%" set "REFS=%REFS% /r:"%NETSTD%""
if not exist dist mkdir dist

echo Building with %ETABS_DIR%\ETABSv1.dll
"%CSC%" /nologo /target:winexe /platform:anycpu /optimize+ /codepage:65001 /win32icon:docs\driftbox.ico /out:dist\DriftBox.exe %REFS% src\*.cs || exit /b 1
"%CSC%" /nologo /target:library /platform:anycpu /optimize+ /codepage:65001 /out:dist\DriftBoxPlugin.dll %REFS% plugin\DriftBoxPlugin.cs || exit /b 1
echo Built dist\DriftBox.exe and dist\DriftBoxPlugin.dll
echo Do not copy ETABSv1.dll next to them: Drift Box uses the one of your ETABS.
