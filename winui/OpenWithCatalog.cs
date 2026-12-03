using Microsoft.Win32;
using System.Text.RegularExpressions;
namespace WinRemain;
public sealed record OpenWithEntry(string Ext, string Detail, string Key, string IconPath, string IconPng);
public static class OpenWithCatalog
{
    private const string FileExts = @"Software\Microsoft\Windows\CurrentVersion\Explorer\FileExts";
    public static List<OpenWithEntry> Collect()
    {
        var list = new List<OpenWithEntry>();
        try
        {
            using var root = Registry.CurrentUser.OpenSubKey(FileExts);
            if (root == null) return list;
            foreach (var name in root.GetSubKeyNames())
            {
                if (!name.StartsWith('.')) continue;
                var ext = name.TrimStart('.');
                if (ext.Length == 0) continue;
                var progId = "";
                try { using var uc = root.OpenSubKey(name + @"\UserChoice"); progId = uc?.GetValue("ProgId")?.ToString() ?? ""; } catch { }
                if (progId.Length == 0)
                {
                    try { using var ow = root.OpenSubKey(name + @"\OpenWithProgids"); progId = ow?.GetValueNames().FirstOrDefault() ?? ""; } catch { }
                }
                if (progId.Length == 0)
                {
                    try { using var ck = Registry.ClassesRoot.OpenSubKey(name); progId = ck?.GetValue(null)?.ToString() ?? ""; } catch { }
                }
                var detail = progId;
                var iconPath = "";
                var iconPng = "";
                if (progId.Length > 0)
                {
                    try { using var pk = Registry.ClassesRoot.OpenSubKey(progId); var friendly = pk?.GetValue(null)?.ToString(); if (!string.IsNullOrEmpty(friendly)) detail = friendly; } catch { }
                    iconPath = ResolveCommandExe(progId);
                    if (iconPath.Length == 0)
                    {
                        var (file, index) = SplitIconLocation(ResolveDefaultIcon(progId));
                        if (file.Length > 0)
                        {
                            if (index >= 0) iconPng = IconExtractor.GetIconPng(file, index) ?? "";
                            if (iconPng.Length == 0 && File.Exists(file)) iconPath = file;
                        }
                    }
                }
                if (iconPath.Length == 0 && iconPng.Length == 0) continue;
                list.Add(new OpenWithEntry(ext, detail, @"HKEY_CURRENT_USER\" + FileExts + "\\" + name, iconPath, iconPng));
            }
        }
        catch { }
        return list.OrderBy(e => e.Ext, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    private static string ResolveCommandExe(string progId)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(progId + @"\shell\open\command");
            var command = key?.GetValue(null)?.ToString() ?? "";
            var exe = ExtractExe(command);
            if (exe.Length > 0 && File.Exists(exe)) return exe;
        }
        catch { }
        return "";
    }
    private static string ResolveDefaultIcon(string progId)
    {
        try
        {
            using var key = Registry.ClassesRoot.OpenSubKey(progId + @"\DefaultIcon");
            return key?.GetValue(null)?.ToString() ?? "";
        }
        catch { return ""; }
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
    private static (string File, int Index) SplitIconLocation(string location)
    {
        try
        {
            var text = Environment.ExpandEnvironmentVariables((location ?? "").Trim());
            if (text.Length == 0) return ("", -1);
            if (text[0] == '"')
            {
                int end = text.IndexOf('"', 1);
                if (end > 1) return (text[1..end], ParseIndex(text[(end + 1)..]));
            }
            int comma = text.LastIndexOf(',');
            if (comma > 1)
            {
                var file = text[..comma].Trim();
                if (File.Exists(file)) return (file, ParseIndex(text[comma..]));
            }
            return (File.Exists(text) ? text : "", -1);
        }
        catch { return ("", -1); }
    }
    private static int ParseIndex(string text)
    {
        var value = (text ?? "").Trim().TrimStart(',').Trim();
        return int.TryParse(value, out var index) ? index : -1;
    }
}
