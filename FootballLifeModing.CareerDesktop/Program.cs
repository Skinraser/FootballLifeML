using FootballLifeModing.Api;
using FootballLifeModing.Shell;

namespace FootballLifeModing.CareerDesktop;

/// <summary>The career: your club, its season and the world around it, on the same world the database app edits (see DesktopShell for the settings).</summary>
static class Program
{
    [STAThread]
    static void Main(string[] args) => DesktopShell.Run(
        new ShellOptions("FL26 Career", ApiApp.Career, "http://127.0.0.1:5180", AppPaths.CareerUiDir, "fl26-career", "start:career"), args);
}
