using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;
namespace WinRemain;
public sealed class RestoreItem : INotifyPropertyChanged
{
    public string Name { get; init; } = "";
    public string Detail { get; init; } = "";
    public string BackupPath { get; init; } = "";
    public string TargetPath { get; init; } = "";
    public bool IsRegistry { get; init; }
    public bool IsDriver { get; init; }
    public bool IsNetwork { get; init; }
    private bool _selected = true;
    public bool Selected
    {
        get => _selected;
        set
        {
            if (_selected == value) return;
            _selected = value;
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(Selected)));
        }
    }
    public event PropertyChangedEventHandler? PropertyChanged;
}
public static class RestoreEngine
{
    public static List<RestoreItem> Recognize(string folder)
    {
        var list = new List<RestoreItem>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Add(RestoreItem item)
        {
            if (item.BackupPath.Length > 0 && seen.Add(item.BackupPath)) list.Add(item);
        }
        var manifest = Path.Combine(folder, "manifest.json");
        if (File.Exists(manifest))
        {
            try
            {
                using var doc = JsonDocument.Parse(File.ReadAllText(manifest));
                if (doc.RootElement.TryGetProperty("Jobs", out var jobs) && jobs.ValueKind == JsonValueKind.Array)
                {
                    foreach (var job in jobs.EnumerateArray())
                    {
                        string name = job.TryGetProperty("Name", out var n) ? n.GetString() ?? "" : "";
                        string source = job.TryGetProperty("Source", out var s) ? s.GetString() ?? "" : "";
                        string target = job.TryGetProperty("Target", out var t) ? t.GetString() ?? "" : "";
                        if (target.Length == 0) continue;
                        if (source == "驱动" && Directory.Exists(target))
                        {
                            Add(new RestoreItem { Name = "驱动备份", Detail = "安装驱动：" + target, BackupPath = target, IsDriver = true });
                        }
                        else if (source == "网络" && Directory.Exists(target))
                        {
                            Add(new RestoreItem { Name = "网络列表", Detail = "导入网络配置：" + target, BackupPath = target, IsNetwork = true });
                        }
                        else if (target.EndsWith(".reg", StringComparison.OrdinalIgnoreCase))
                        {
                            if (File.Exists(target)) Add(new RestoreItem { Name = name.Length > 0 ? name : "注册表", Detail = "导入注册表：" + target, BackupPath = target, IsRegistry = true });
                        }
                        else if (Directory.Exists(target))
                        {
                            Add(new RestoreItem { Name = name.Length > 0 ? name : Path.GetFileName(target), Detail = "恢复到 " + source, BackupPath = target, TargetPath = source });
                        }
                    }
                }
            }
            catch { }
        }
        var reg = Path.Combine(folder, "Applications.reg");
        if (File.Exists(reg)) Add(new RestoreItem { Name = "应用列表（注册表）", Detail = "导入注册表：" + reg, BackupPath = reg, IsRegistry = true });
        foreach (var rel in new[] { "OpenWith\\OpenWith.reg", "ContextMenu\\ContextMenu.reg", "Environment\\User.reg", "Environment\\System.reg", "Startup\\Startup.reg" })
        {
            var path = Path.Combine(folder, rel);
            if (File.Exists(path)) Add(new RestoreItem { Name = rel.Replace("\\", " / "), Detail = "导入注册表：" + path, BackupPath = path, IsRegistry = true });
        }
        void AddDir(string path, string name, string target, bool driver = false)
        {
            if (!Directory.Exists(path)) return;
            Add(new RestoreItem { Name = name, Detail = driver ? "安装驱动：" + path : "恢复到 " + target, BackupPath = path, TargetPath = target, IsDriver = driver });
        }
        AddDir(Path.Combine(folder, "Fonts"), "字体备份", Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts"));
        AddDir(Path.Combine(folder, "UserFonts"), "字体备份（用户）", FontCatalog.UserFontDir);
        AddDir(Path.Combine(folder, "Themes"), "主题备份", ThemeCatalog.Dir);
        AddDir(Path.Combine(folder, "Drivers"), "驱动备份", "", true);
        var net = Path.Combine(folder, "Network");
        if (Directory.Exists(net)) Add(new RestoreItem { Name = "网络列表", Detail = "导入网络配置：" + net, BackupPath = net, IsNetwork = true });
        AddDir(Path.Combine(folder, "Startup", "User"), "开机启动项（用户文件夹）", StartupCatalog.UserDir);
        AddDir(Path.Combine(folder, "Startup", "System"), "开机启动项（系统文件夹）", StartupCatalog.SystemDir);
        var maps = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["UserProfile"] = Path.Combine(Path.GetPathRoot(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile)) ?? @"C:\", "Users"),
            ["ProgramFiles"] = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
            ["ProgramFilesX86"] = Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
            ["ProgramData"] = Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData)
        };
        foreach (var pair in maps)
        {
            if (pair.Value.Length == 0) continue;
            var dir = Path.Combine(folder, pair.Key);
            var inner = Path.Combine(dir, pair.Key);
            AddDir(Directory.Exists(inner) ? inner : dir, pair.Key, pair.Value);
        }
        var startMenu = Path.Combine(folder, "StartMenu");
        if (Directory.Exists(startMenu))
        {
            var system = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows\Start Menu\Programs");
            var sysDir = Path.Combine(startMenu, "System");
            if (Directory.Exists(sysDir)) Add(new RestoreItem { Name = "开始菜单\\系统", Detail = "恢复到 " + system, BackupPath = sysDir, TargetPath = system });
            try
            {
                foreach (var dir in Directory.EnumerateDirectories(startMenu))
                {
                    var name = Path.GetFileName(dir);
                    if (string.Equals(name, "System", StringComparison.OrdinalIgnoreCase)) continue;
                    var target = Path.Combine(@"C:\Users", name, @"AppData\Roaming\Microsoft\Windows\Start Menu\Programs");
                    if (!Directory.Exists(Path.GetDirectoryName(target))) continue;
                    Add(new RestoreItem { Name = "开始菜单\\" + name, Detail = "恢复到 " + target, BackupPath = dir, TargetPath = target });
                }
            }
            catch { }
        }
        return list;
    }
    public static async Task<int> RunAsync(IReadOnlyList<RestoreItem> items, string excludeRoot, Action<double> progress, Action<string> status, CancellationToken token)
    {
        var selected = items.Where(i => i.Selected).ToList();
        int failed = 0;
        for (int i = 0; i < selected.Count; i++)
        {
            token.ThrowIfCancellationRequested();
            var item = selected[i];
            status("正在写入：" + item.Name);
            int code;
            if (item.IsRegistry) code = await RunProcessAsync("reg.exe", $"import \"{item.BackupPath}\"", token);
            else if (item.IsDriver) code = await RunProcessAsync("pnputil", $"/add-driver \"{item.BackupPath}\" /subdirs /install", token);
            else if (item.IsNetwork)
            {
                int bad = 0;
                try
                {
                    foreach (var xml in Directory.EnumerateFiles(item.BackupPath, "*.xml"))
                        if (await RunProcessAsync("netsh", $"wlan add profile filename=\"{xml}\" user=all", token) != 0) bad++;
                }
                catch { bad++; }
                code = bad == 0 ? 0 : 1;
            }
            else code = await RunProcessAsync("robocopy", $"\"{item.BackupPath}\" \"{item.TargetPath}\" /E /COPY:DAT /DCOPY:DAT /XJ /NP /NDL /NJH /R:1 /W:1 /MT:8" + (excludeRoot.Length > 0 ? $" /XD \"{excludeRoot}\"" : ""), token);
            bool ok = item.IsRegistry || item.IsDriver || item.IsNetwork ? code == 0 : code >= 0 && code < 8;
            if (!ok) failed++;
            progress((i + 1.0) / selected.Count);
        }
        return failed;
    }
    private static async Task<int> RunProcessAsync(string file, string args, CancellationToken token)
    {
        var psi = new ProcessStartInfo(file, args) { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = new Process { StartInfo = psi };
        p.Start();
        var readOut = p.StandardOutput.ReadToEndAsync();
        var readErr = p.StandardError.ReadToEndAsync();
        using var reg = token.Register(() => { try { p.Kill(true); } catch { } });
        await p.WaitForExitAsync(CancellationToken.None);
        await Task.WhenAll(readOut, readErr);
        return p.ExitCode;
    }
}
