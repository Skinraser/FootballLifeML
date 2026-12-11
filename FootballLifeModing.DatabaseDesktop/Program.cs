using FootballLifeModing.Api;
using FootballLifeModing.Shell;
using Velopack;

namespace FootballLifeModing.DatabaseDesktop;

/// <summary>The database: the world, its leagues, clubs and players (see DesktopShell for the settings).</summary>
static class Program
{
    [STAThread]
    static void Main(string[] args)
    {
        // first of all: the installer or an update starting the app with arguments of its own is answered
        // and the process ends here, and an update downloaded earlier is put in place (Shell.AppUpdater)
        VelopackApp.Build().SetArgs(args).Run();
        DesktopShell.Run(
            new ShellOptions("FL26 Database", ApiApp.Database, "http://127.0.0.1:5170", AppPaths.DatabaseUiDir, "fl26-database", "start:database"), args);
    }
}
