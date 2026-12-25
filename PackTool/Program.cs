using System;
using System.IO;
using System.Windows.Forms;

namespace PackTool;

internal static class Program
{
    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length >= 2 && args[0] == "--selftest")
        {
            string report = args.Length >= 3 ? args[2] : Path.Combine(Path.GetTempPath(), "packtool_selftest.txt");
            return SelfTest.Run(args[1], report);
        }

        Application.SetHighDpiMode(HighDpiMode.SystemAware);
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        string startup = args.Length >= 1 && !args[0].StartsWith("--", StringComparison.Ordinal) ? args[0] : null;
        Application.Run(new MainForm(startup));
        return 0;
    }
}
