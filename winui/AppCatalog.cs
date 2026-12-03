using Microsoft.Win32;
namespace WinRemain;
public sealed record AppInfo(string Name, string RegistryKey, string IconPath);
public static class AppCatalog
{
    public static List<AppInfo> Collect()
    {
        var result = new List<AppInfo>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var hive in new[] { RegistryHive.LocalMachine, RegistryHive.CurrentUser })
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                try
                {
                    string root = hive == RegistryHive.LocalMachine
                        ? (view == RegistryView.Registry32 ? @"HKLM\SOFTWARE\WOW6432Node" : @"HKLM\SOFTWARE")
                        : (view == RegistryView.Registry32 ? @"HKCU\Software\WOW6432Node" : @"HKCU\Software");
                    using var baseKey = RegistryKey.OpenBaseKey(hive, view);
                    using var uninstall = baseKey.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
                    if (uninstall == null) continue;
                    foreach (var sub in uninstall.GetSubKeyNames())
                    {
                        using var key = uninstall.OpenSubKey(sub);
                        if (key == null) continue;
                        if (key.GetValue("DisplayName") is not string display || string.IsNullOrWhiteSpace(display)) continue;
                        if (key.GetValue("SystemComponent") is int sc && sc == 1) continue;
                        if (key.GetValue("ParentKeyName") is string parent && !string.IsNullOrWhiteSpace(parent)) continue;
                        if (!names.Add(display.Trim())) continue;
                        result.Add(new AppInfo(display.Trim(), root + @"\Microsoft\Windows\CurrentVersion\Uninstall\" + sub, NormalizeIcon(key.GetValue("DisplayIcon") as string)));
                    }
                }
                catch { }
            }
        }
        result.Sort((a, b) => string.Compare(a.Name, b.Name, StringComparison.CurrentCultureIgnoreCase));
        return result;
    }
    private static string NormalizeIcon(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var path = Environment.ExpandEnvironmentVariables(raw.Trim());
        if (path.StartsWith('"'))
        {
            int end = path.IndexOf('"', 1);
            if (end > 0) path = path.Substring(1, end - 1);
        }
        else
        {
            int comma = path.LastIndexOf(',');
            if (comma > 0 && int.TryParse(path[(comma + 1)..].Trim(), out _)) path = path[..comma];
        }
        path = path.Trim().Trim('"');
        return File.Exists(path) ? path : "";
    }
}
