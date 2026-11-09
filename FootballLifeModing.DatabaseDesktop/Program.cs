using FootballLifeModing.Api;
using FootballLifeModing.Shell;

namespace FootballLifeModing.DatabaseDesktop;

/// <summary>The database: the world, its leagues, clubs and players (see DesktopShell for the settings).</summary>
static class Program
{
    [STAThread]
    static void Main(string[] args) => DesktopShell.Run(
        new ShellOptions("FL26 Database", ApiApp.Database, "http://127.0.0.1:5170", AppPaths.DatabaseUiDir, "fl26-database", "start:database"), args);
}
