using System.Text;
using FootballLifeModing.Core.Pes;

namespace FootballLifeModing.Core.Sider;

/// <summary>
/// Puts Mod Studio's runtime modules into SiderAddons\modules and loads them from sider.ini
/// (leaguebuilder.install_modules / ensure_modules). Every file is copied aside before it is changed.
/// </summary>
public sealed class SiderSetup
{
    public string SiderDir { get; }
    public string IniPath => Path.Combine(SiderDir, "sider.ini");
    public string ModulesDir => Path.Combine(SiderDir, "modules");
    public List<string> Log { get; } = [];

    readonly string _stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");

    SiderSetup(string siderDir) => SiderDir = siderDir;

    /// <summary>The Sider folder: the folder itself, or the game folder's SiderAddons, if it has sider.ini.</summary>
    public static SiderSetup Find(string dir)
    {
        foreach (var d in new[] { dir, Path.Combine(dir, "SiderAddons") })
            if (File.Exists(Path.Combine(d, "sider.ini"))) return new SiderSetup(d);
        throw new BuildException($"no sider.ini in {dir} or its SiderAddons: is Sider installed in this game folder?");
    }

    // ---- sider.ini as lines, written back with CRLF as Sider's own file has them ----

    List<string> ReadIni() => File.ReadAllText(IniPath).Replace("\r\n", "\n").Split('\n').SkipLastIfEmpty().ToList();

    void WriteIni(List<string> lines)
    {
        Backup(IniPath);
        File.WriteAllText(IniPath, string.Join("\r\n", lines) + "\r\n", new UTF8Encoding(false));
    }

    void Backup(string path)
    {
        if (!File.Exists(path)) return;
        var copy = $"{path}.fl26app-{_stamp}";
        if (!File.Exists(copy)) File.Copy(path, copy);
    }

    /// <summary>The module a lua.module line names (lower case, no .lua), commented out or not, and whether it is live.</summary>
    public static (string? Name, bool Live) ModuleOf(string line)
    {
        var s = line.Trim();
        var live = !(s.StartsWith(';') || s.StartsWith('#'));
        s = s.TrimStart(';', '#').Trim();
        if (!s.StartsWith("lua.module")) return (null, false);
        var eq = s.IndexOf('=');
        if (eq < 0) return (null, false);
        var name = s[(eq + 1)..].Split(';')[0].Trim().Trim('"').ToLowerInvariant();
        name = name.Replace('/', '\\');
        return (name.EndsWith(".lua") ? name[..^4] : name, live);
    }

    // ---- livecpk roots ----

    /// <summary>The root as sider.ini names it: ".\livecpk\Name", relative to the Sider folder.</summary>
    public static string RootLine(string name) => $"cpk.root = \".\\livecpk\\{name}\"";

    public string RootDir(string name) => Path.Combine(SiderDir, "livecpk", name);

    /// <summary>
    /// Makes a livecpk root live in sider.ini, above every other root: Sider looks in roots in
    /// the order they're listed, so this one's files win.
    /// </summary>
    public void EnsureCpkRoot(string name)
    {
        var lines = ReadIni();
        var line = RootLine(name);
        bool IsRoot(string l) => l.Trim().TrimStart(';', '#').Trim().StartsWith("cpk.root");
        bool Same(string l) => l.Trim().TrimStart(';', '#').Trim().Replace(" ", "") == line.Replace(" ", "");
        var at = lines.FindIndex(Same);
        var first = lines.FindIndex(l => IsRoot(l) && !l.Trim().StartsWith(';') && !l.Trim().StartsWith('#'));
        if (at >= 0 && lines[at].Trim() == line && (first < 0 || first >= at)) { Log.Add($"sider.ini: {name} is already the first root"); return; }
        if (at >= 0) lines.RemoveAt(at);
        first = lines.FindIndex(IsRoot);
        lines.Insert(first >= 0 ? first : lines.Count, line);
        WriteIni(lines);
        Log.Add($"sider.ini: {name} is the first livecpk root");
    }

    /// <summary>Writes one Lua module into SiderAddons\modules (keeping a copy of an older one) and loads it last.</summary>
    public void InstallModule(string name, string source)
    {
        Directory.CreateDirectory(ModulesDir);
        var path = Path.Combine(ModulesDir, name + ".lua");
        if (File.Exists(path) && File.ReadAllText(path) == source) Log.Add($"modules: {name}.lua already there");
        else
        {
            Backup(path);
            File.WriteAllText(path, source, new UTF8Encoding(false));
            Log.Add($"modules: {name}.lua written");
        }
        var order = Directory.GetFiles(ModulesDir, "*.lua").Select(p => Path.GetFileNameWithoutExtension(p).ToLowerInvariant()).ToList();
        EnsureModules([..order.Where(m => m != name), name], [name]);
    }

    // ---- the runtime modules ----

    /// <summary>
    /// Copies a Mod Studio module pack (the folder lbpack.py writes, or the pack folder of a Mod
    /// Studio release: modules\ and modules.txt) into SiderAddons\modules and loads every module
    /// it has from sider.ini, in the pack's order.
    /// </summary>
    public void InstallModules(string packDir)
    {
        var src = Path.Combine(packDir, "modules");
        var orderFile = Path.Combine(packDir, "modules.txt");
        if (!Directory.Exists(src) || !File.Exists(orderFile))
            throw new BuildException($"{packDir} is not a module pack: it needs modules\\ and modules.txt (python tools/lbpack.py out/lbpack)");
        var order = File.ReadAllText(orderFile).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Select(s => s.ToLowerInvariant()).ToList();

        Directory.CreateDirectory(ModulesDir);
        string? keep = null;
        int copied = 0, same = 0;
        foreach (var f in Directory.GetFiles(src).Order())
        {
            var dst = Path.Combine(ModulesDir, Path.GetFileName(f));
            if (File.Exists(dst) && File.ReadAllBytes(dst).AsSpan().SequenceEqual(File.ReadAllBytes(f))) { same++; continue; }
            if (File.Exists(dst))
            {
                keep ??= Directory.CreateDirectory(Path.Combine(ModulesDir, $"before-fl26app-{_stamp}")).FullName;
                File.Copy(dst, Path.Combine(keep, Path.GetFileName(f)), true);
            }
            File.Copy(f, dst, true);
            copied++;
        }
        Log.Add($"modules: {copied} copied, {same} already there" + (keep != null ? $"; replaced ones kept in {keep}" : ""));

        // modules a bundle replaced (fl26nullguard... -> fl26guards): their own lines go off
        var retired = new Dictionary<string, string>();
        var retiredFile = Path.Combine(packDir, "retired.txt");
        if (File.Exists(retiredFile))
            foreach (var l in File.ReadAllLines(retiredFile))
                if (l.Split(' ', StringSplitOptions.RemoveEmptyEntries) is [var part, var bundle]) retired[part.ToLowerInvariant()] = bundle.ToLowerInvariant();

        var have = Directory.GetFiles(ModulesDir, "*.lua").Select(p => Path.GetFileNameWithoutExtension(p).ToLowerInvariant()).ToHashSet();
        EnsureModules(order, order.Where(have.Contains).ToList(), retired);
    }

    /// <summary>Makes every module in <paramref name="want"/> a live lua.module line, in <paramref name="order"/>'s order; nothing else moves.</summary>
    public void EnsureModules(IReadOnlyList<string> order, IReadOnlyList<string> want, IReadOnlyDictionary<string, string>? retired = null)
    {
        var lines = ReadIni();
        var changed = new List<string>();
        var wantSet = want.ToHashSet();
        if (retired != null)
            for (var i = 0; i < lines.Count; i++)
                if (ModuleOf(lines[i]) is { Name: { } m, Live: true } && retired.TryGetValue(m, out var bundle) && wantSet.Contains(bundle))
                {
                    lines[i] = ";" + lines[i].Trim();
                    changed.Add($"-{m}");
                }

        Dictionary<string, (int At, bool Live)> Where()
        {
            var w = new Dictionary<string, (int, bool)>();
            for (var i = 0; i < lines.Count; i++)
                if (ModuleOf(lines[i]) is { Name: { } m } x && (!w.ContainsKey(m) || x.Live)) w[m] = (i, x.Live);
            return w;
        }

        foreach (var m in order.Where(wantSet.Contains))
        {
            var where = Where();
            var line = $"lua.module = \"{m}.lua\"";
            if (where.TryGetValue(m, out var at) && at.Live) continue;
            if (where.ContainsKey(m)) lines[at.At] = line;
            else
            {
                var k = order.ToList().IndexOf(m);
                var before = order.Take(k).Where(x => where.TryGetValue(x, out var v) && v.Live).Select(x => where[x].At).ToList();
                var after = order.Skip(k + 1).Where(x => where.TryGetValue(x, out var v) && v.Live).Select(x => where[x].At).ToList();
                int pos;
                if (before.Count > 0) pos = before.Max() + 1;
                else if (after.Count > 0) pos = after.Min();
                else
                {
                    var mods = Enumerable.Range(0, lines.Count).Where(i => ModuleOf(lines[i]).Name != null).ToList();
                    pos = mods.Count > 0 ? mods[0] : lines.Count;
                }
                lines.Insert(pos, line);
            }
            changed.Add(m);
        }

        var ext = lines.FindIndex(l => l.Trim().TrimStart(';', '#').Trim().StartsWith("luajit.ext.enabled"));
        if (ext < 0 || lines[ext].Replace(" ", "") != "luajit.ext.enabled=1")
        {
            if (ext >= 0) lines[ext] = "luajit.ext.enabled = 1";
            else
            {
                var on = lines.FindIndex(l => l.Replace(" ", "").StartsWith("lua.enabled="));
                lines.Insert(on >= 0 ? on + 1 : lines.Count, "luajit.ext.enabled = 1");
            }
            changed.Add("luajit.ext.enabled");
        }
        if (changed.Count > 0)
        {
            WriteIni(lines);
            Log.Add("sider.ini: " + string.Join(", ", changed));
        }
        else Log.Add("sider.ini: every module already loaded");
    }
}

static class EnumerableExtensions
{
    public static IEnumerable<string> SkipLastIfEmpty(this string[] lines) =>
        lines.Length > 0 && lines[^1].Length == 0 ? lines[..^1] : lines;
}
