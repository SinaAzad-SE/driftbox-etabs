// Drift Box plugin for ETABS.
//
// Tools > Drift Box starts DriftBox.exe and hands it the process id of this ETABS. The window is a
// program of its own, so ETABS stays usable while it is open. The plugin itself returns at once.
//
// Add it once: ETABS > Tools > Add/Show Plugins > Browse > DriftBoxPlugin.dll > Add.
// Keep DriftBoxPlugin.dll and DriftBox.exe in the same folder.

using System;
using System.Diagnostics;
using System.IO;
using System.Reflection;
using System.Windows.Forms;
using ETABSv1;

[assembly: AssemblyTitle("Drift Box plugin for ETABS")]
[assembly: AssemblyDescription("Starts Drift Box from the Tools menu of ETABS")]
[assembly: AssemblyProduct("Drift Box")]
[assembly: AssemblyCopyright("Copyright (c) 2026 Sina Azad. MIT License.")]
[assembly: AssemblyVersion(DriftBoxPlugin.cPlugin.Version + ".0")]
[assembly: AssemblyFileVersion(DriftBoxPlugin.cPlugin.Version + ".0")]

namespace DriftBoxPlugin
{
    public class cPlugin : cPluginContract
    {
        internal const string Version = "1.0.0";

        public int Info(ref string Text)
        {
            Text = "Drift Box " + Version + ": story drift check for ETABS.\r\n" +
                   "Drift with full stiffness inside the design model, base shear matching, torsion, stability coefficient, seismic gap.\r\n" +
                   "ASCE 7-16, ASCE 7-22, Eurocode 8, IS 1893, Standard 2800, or your own limit. Author: Sina Azad. MIT license.";
            return 0;
        }

        public void Main(ref cSapModel SapModel, ref cPluginCallback ISapPlugin)
        {
            int flag = 1;
            try
            {
                string exe = Path.Combine(Path.GetDirectoryName(Assembly.GetExecutingAssembly().Location), "DriftBox.exe");
                if (File.Exists(exe))
                {
                    Process.Start(new ProcessStartInfo(exe, "--pid " + Process.GetCurrentProcess().Id) { UseShellExecute = false, WorkingDirectory = Path.GetDirectoryName(exe) });
                    flag = 0;
                }
                else Warn("DriftBox.exe was not found in the folder of the plugin:\r\n" + Path.GetDirectoryName(exe));
            }
            catch (Exception ex) { Warn("Drift Box could not start:\r\n\r\n" + ex.Message); }
            finally { ISapPlugin.Finish(flag); }        // ETABS waits for this call
        }

        static void Warn(string text) { MessageBox.Show(text, "Drift Box", MessageBoxButtons.OK, MessageBoxIcon.Warning); }
    }
}
