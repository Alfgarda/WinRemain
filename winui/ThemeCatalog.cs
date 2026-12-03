using System.Text;
namespace WinRemain;
public sealed record ThemeEntry(string Name, string Path, long Size);
public static class ThemeCatalog
{
    public static string Dir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Themes");
    public static List<ThemeEntry> List()
    {
        var list = new List<ThemeEntry>();
        try
        {
            if (!Directory.Exists(Dir)) return list;
            foreach (var file in Directory.EnumerateFiles(Dir, "*.theme"))
            {
                long size = 0;
                try { size = new FileInfo(file).Length; } catch { }
                list.Add(new ThemeEntry(Path.GetFileNameWithoutExtension(file), file, size));
            }
        }
        catch { }
        return list.OrderBy(t => t.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    public static List<string> CollectFiles(string themePath)
    {
        var files = new List<string> { themePath };
        try
        {
            foreach (var raw in ReadLines(themePath))
            {
                var line = raw.Trim();
                int cut = line.IndexOf('=');
                if (cut <= 0) continue;
                var key = line[..cut].Trim();
                if (!key.Equals("Wallpaper", StringComparison.OrdinalIgnoreCase) && !key.Equals("Picture", StringComparison.OrdinalIgnoreCase)) continue;
                var value = Environment.ExpandEnvironmentVariables(line[(cut + 1)..].Trim().Trim('"'));
                if (value.Length > 0 && File.Exists(value)) files.Add(value);
            }
        }
        catch { }
        return files.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    private static IEnumerable<string> ReadLines(string path)
    {
        var bytes = File.ReadAllBytes(path);
        if (bytes.Length >= 2 && bytes[0] == 0xFF && bytes[1] == 0xFE) return Encoding.Unicode.GetString(bytes, 2, bytes.Length - 2).Split('\n');
        if (bytes.Length >= 2 && bytes[0] == 0xFE && bytes[1] == 0xFF) return Encoding.BigEndianUnicode.GetString(bytes, 2, bytes.Length - 2).Split('\n');
        if (bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF) return Encoding.UTF8.GetString(bytes, 3, bytes.Length - 3).Split('\n');
        return Encoding.UTF8.GetString(bytes).Split('\n');
    }
}
