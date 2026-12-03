using Microsoft.Win32;
using System.Text.RegularExpressions;
namespace WinRemain;
public sealed record ContextMenuEntry(string Name, string Detail, string Key, string IconPath);
public static class ContextMenuCatalog
{
    private static readonly (string Path, string Scope)[] Bases =
    {
        (@"Software\Classes\*\shell", "文件"),
        (@"Software\Classes\AllFilesystemObjects\shell", "文件和文件夹"),
        (@"Software\Classes\Folder\shell", "文件夹"),
        (@"Software\Classes\Directory\shell", "文件夹"),
        (@"Software\Classes\Directory\Background\shell", "文件夹背景"),
        (@"Software\Classes\Drive\shell", "驱动器")
    };
    public static List<(string Scope, List<ContextMenuEntry> Items)> CollectGroups()
    {
        var scopes = Bases.Select(b => b.Scope).Distinct().ToList();
        var map = scopes.ToDictionary(s => s, _ => new List<ContextMenuEntry>());
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var (hive, hiveName) in new (RegistryKey Hive, string Name)[] { (Registry.CurrentUser, "HKEY_CURRENT_USER"), (Registry.LocalMachine, "HKEY_LOCAL_MACHINE") })
        {
            foreach (var (path, scope) in Bases)
                Add(map[scope], seen, hive, hiveName, path, scope);
        }
        return scopes.Where(s => map[s].Count > 0)
            .Select(s => (s, map[s].OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList()))
            .ToList();
    }
    private static void Add(List<ContextMenuEntry> list, HashSet<string> seen, RegistryKey hive, string hiveName, string path, string scope)
    {
        try
        {
            using var shell = hive.OpenSubKey(path);
            if (shell == null) return;
            foreach (var name in shell.GetSubKeyNames())
            {
                var friendly = "";
                var command = "";
                try
                {
                    using var item = shell.OpenSubKey(name);
                    if (item == null) continue;
                    friendly = item.GetValue(null)?.ToString() ?? "";
                    if (friendly.Length == 0) friendly = item.GetValue("MUIVerb")?.ToString() ?? "";
                    using var cmd = item.OpenSubKey("command");
                    command = cmd?.GetValue(null)?.ToString() ?? "";
                }
                catch { }
                var exe = ExtractExe(command);
                if (exe.Length == 0 || !File.Exists(exe)) continue;
                if (IsSystemPath(exe)) continue;
                var label = friendly.Length > 0 && !friendly.StartsWith('@') ? friendly : name;
                if (!seen.Add(label + "|" + scope + "|" + exe)) continue;
                list.Add(new ContextMenuEntry(label, exe, hiveName + "\\" + path + "\\" + name, exe));
            }
        }
        catch { }
    }
    private static bool IsSystemPath(string exe)
    {
        try
        {
            var win = Environment.GetFolderPath(Environment.SpecialFolder.Windows).TrimEnd('\\') + "\\";
            if (exe.StartsWith(win, StringComparison.OrdinalIgnoreCase)) return true;
            var defender = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), @"Microsoft\Windows Defender") + "\\";
            if (exe.StartsWith(defender, StringComparison.OrdinalIgnoreCase)) return true;
        }
        catch { }
        return false;
    }
    private static string ExtractExe(string command)
    {
        try
        {
            var text = Environment.ExpandEnvironmentVariables((command ?? "").Trim());
            if (text.Length == 0) return "";
            if (text[0] == '"')
            {
                int end = text.IndexOf('"', 1);
                if (end > 1) return text[1..end];
            }
            var match = Regex.Match(text, @"^(.+?\.(?:exe|com|bat|cmd|dll))($|\s)", RegexOptions.IgnoreCase);
            if (match.Success) return match.Groups[1].Value;
            int space = text.IndexOf(' ');
            return space > 0 ? text[..space] : text;
        }
        catch { return ""; }
    }
}
