using FootballLifeModing.Core.Pes;
using FootballLifeModing.Core.Sider;

namespace FootballLifeModing.Tests;

public class SiderTests
{
    static (TempDir Tmp, string Sider) Game(params string[] ini)
    {
        var tmp = new TempDir();
        var sider = tmp.Sub("Football Life 2026/SiderAddons");
        File.WriteAllText(Path.Combine(sider, "sider.ini"), string.Join("\r\n", ini) + "\r\n");
        return (tmp, sider);
    }

    static string[] Ini(string sider) => File.ReadAllText(Path.Combine(sider, "sider.ini")).Split("\r\n")[..^1];

    [Fact]
    public void Finds_sider_from_the_game_folder()
    {
        var (tmp, sider) = Game("lua.enabled = 1");
        using (tmp)
        {
            Assert.Equal(sider, SiderSetup.Find(Path.GetDirectoryName(sider)!).SiderDir);
            Assert.Throws<BuildException>(() => SiderSetup.Find(tmp.Path));
        }
    }

    [Fact]
    public void Installs_the_module_pack_in_order_and_retires_bundled_parts()
    {
        var (tmp, sider) = Game(
            "lua.enabled = 1",
            "cpk.root = \".\\livecpk\\Kits\"",
            "lua.module = \"fl26nullguard.lua\"",
            "lua.module = \"camera.lua\"");
        using (tmp)
        {
            var pack = tmp.Sub("pack");
            var mods = Directory.CreateDirectory(Path.Combine(pack, "modules")).FullName;
            foreach (var f in new[] { "fl26caps.lua", "fl26guards.lua", "fl26joindll.lua", "fl26join.dll" })
                File.WriteAllText(Path.Combine(mods, f), "-- " + f);
            File.WriteAllText(Path.Combine(pack, "modules.txt"), "fl26caps\nfl26guards\nfl26joindll\nfl26hdr192\n");
            File.WriteAllText(Path.Combine(pack, "retired.txt"), "fl26nullguard fl26guards\n");
            // an older copy that gets kept aside
            Directory.CreateDirectory(Path.Combine(sider, "modules"));
            File.WriteAllText(Path.Combine(sider, "modules", "fl26caps.lua"), "-- old");

            var s = SiderSetup.Find(sider);
            s.InstallModules(pack);

            Assert.Equal(
            [
                "lua.enabled = 1",
                "luajit.ext.enabled = 1",
                "cpk.root = \".\\livecpk\\Kits\"",
                "lua.module = \"fl26caps.lua\"",
                "lua.module = \"fl26guards.lua\"",
                "lua.module = \"fl26joindll.lua\"",
                ";lua.module = \"fl26nullguard.lua\"",
                "lua.module = \"camera.lua\"",
            ], Ini(sider));
            Assert.Equal("-- fl26join.dll", File.ReadAllText(Path.Combine(sider, "modules", "fl26join.dll")));
            var kept = Directory.GetDirectories(Path.Combine(sider, "modules"), "before-fl26app-*").Single();
            Assert.Equal("-- old", File.ReadAllText(Path.Combine(kept, "fl26caps.lua")));
            Assert.Single(Directory.GetFiles(sider, "sider.ini.fl26app-*"));

            // a second install changes nothing
            s.InstallModules(pack);
            Assert.Contains("already loaded", s.Log[^1]);
        }
    }
}
