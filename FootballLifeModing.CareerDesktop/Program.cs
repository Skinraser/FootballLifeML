using FootballLifeModing.Api;
using FootballLifeModing.Shell;
using Velopack;

namespace FootballLifeModing.CareerDesktop;

/// <summary>The career: your club, its season and the world around it, on the same world the database app edits (see DesktopShell for the settings).</summary>
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // first of all: the installer or an update starting the app with arguments of its own is answered
        // and the process ends here, and an update downloaded earlier is put in place (Shell.AppUpdater)
        VelopackApp.Build().SetArgs(args).Run();
        DesktopShell.Run(
            new ShellOptions("FL26 Career", ApiApp.Career, "http://127.0.0.1:5180", AppPaths.CareerUiDir, "fl26-career", "start:career"), args);
    }
}
