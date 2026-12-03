using System.Text.RegularExpressions;
using Microsoft.Win32;
namespace WinRemain;
public sealed record StartupEntry(string Name, string Detail, string Key, string ValueName, string FilePath, string IconPath);
public static class StartupCatalog
{
    private const string Run = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Run";
    private const string RunOnce = @"SOFTWARE\Microsoft\Windows\CurrentVersion\RunOnce";
    private const string Wow32 = @"SOFTWARE\WOW6432Node\Microsoft\Windows\CurrentVersion";
    private static string UserStartupDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup));
    private static string SystemStartupDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonStartup));
    public static List<StartupEntry> User()
    {
        var list = new List<StartupEntry>();
        AddRegistry(list, Registry.CurrentUser, "HKEY_CURRENT_USER", Run);
        AddRegistry(list, Registry.CurrentUser, "HKEY_CURRENT_USER", RunOnce);
        AddFiles(list, UserStartupDir);
        return list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    public static List<StartupEntry> System()
    {
        var list = new List<StartupEntry>();
        AddRegistry(list, Registry.LocalMachine, "HKEY_LOCAL_MACHINE", Run);
        AddRegistry(list, Registry.LocalMachine, "HKEY_LOCAL_MACHINE", RunOnce);
        AddRegistry(list, Registry.LocalMachine, @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node", Wow32 + @"\Run");
        AddRegistry(list, Registry.LocalMachine, @"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node", Wow32 + @"\RunOnce");
        AddFiles(list, SystemStartupDir);
        return list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    public static string UserDir => UserStartupDir;
    public static string SystemDir => SystemStartupDir;
    private static void AddRegistry(List<StartupEntry> list, RegistryKey hive, string hiveName, string subKey)
    {
        try
        {
            using var key = hive.OpenSubKey(subKey);
            if (key == null) return;
            foreach (var name in key.GetValueNames())
            {
                if (name.Length == 0) continue;
                string data = "";
                try { data = key.GetValue(name)?.ToString() ?? ""; } catch { }
                var location = hiveName.EndsWith("WOW6432Node", StringComparison.OrdinalIgnoreCase) ? @"WOW6432Node\" + Path.GetFileName(subKey) : Path.GetFileName(subKey);                list.Add(new StartupEntry(name, $"{location} · {data}", hiveName + "\\" + subKey, name, "", ExtractExe(data)));
            }
        }
        catch { }
    }
    private static void AddFiles(List<StartupEntry> list, string dir)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                var name = Path.GetFileName(file);
                if (name.Equals("desktop.ini", StringComparison.OrdinalIgnoreCase)) continue;
                list.Add(new StartupEntry(name, dir, "", "", file, file));
            }
        }
        catch { }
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
            var match = Regex.Match(text, @"^(.+?\.(?:exe|com|bat|cmd))($|\s)", RegexOptions.IgnoreCase);
            if (match.Success) return match.Groups[1].Value;
            int space = text.IndexOf(' ');
            return space > 0 ? text[..space] : text;
        }
        catch { return ""; }
    }
    public static RegValueEntry? Read(string keyPath, string name)
    {
        try
        {
            var (hive, sub) = Split(keyPath);
            if (hive == null) return null;
            using var key = hive.OpenSubKey(sub);
            if (key == null) return null;
            var kind = key.GetValueKind(name);
            var data = key.GetValue(name);
            return new RegValueEntry { Key = keyPath, Name = name, Type = kind.ToString(), Data = data };
        }
        catch { return null; }
    }
    private static (RegistryKey? Hive, string Sub) Split(string path)
    {
        foreach (var pair in new (string Prefix, RegistryKey Hive)[] { ("HKEY_CURRENT_USER", Registry.CurrentUser), ("HKEY_LOCAL_MACHINE", Registry.LocalMachine) })
        {
            if (path.StartsWith(pair.Prefix + "\\", StringComparison.OrdinalIgnoreCase))
                return (pair.Hive, path[(pair.Prefix.Length + 1)..]);
        }
        return (null, "");
    }
}
