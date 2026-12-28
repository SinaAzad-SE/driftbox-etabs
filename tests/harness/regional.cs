// regional.exe NAME PROGRAM.exe arguments ... : runs a .NET program as if Windows had another regional setting
using System;
using System.Globalization;
using System.Linq;
using System.Reflection;
using System.Threading;
class T
{
    [STAThread] static int Main(string[] a)
    {
        var c = new CultureInfo(a[0]);
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = c;
        Thread.CurrentThread.CurrentCulture = Thread.CurrentThread.CurrentUICulture = c;
        Console.WriteLine("culture "+c.Name+": 1.5 is written "+(1.5).ToString()+", today is "+DateTime.Now.ToString("yyyy-MM-dd"));
        var p = Assembly.LoadFrom(System.IO.Path.GetFullPath(a[1]));
        var r = p.EntryPoint.Invoke(null, new object[] { a.Skip(2).ToArray() });
        return r is int?(int)r:0;
    }
}
