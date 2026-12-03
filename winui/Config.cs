using System.Text.Json;
namespace WinRemain;
public sealed class AppConfig
{
    public string Destination { get; set; } = "";
    public int Retry { get; set; } = 1;
    public bool UseBackupMode { get; set; } = true;
    public bool RootApplications { get; set; }
    public bool RootStartMenu { get; set; }
    public bool RootUserProfile { get; set; }
    public bool RootProgramFiles { get; set; }
    public bool RootProgramFilesX86 { get; set; }
    public bool RootProgramData { get; set; }
    public bool RootFonts { get; set; }
    public bool RootThemes { get; set; }
    public bool RootDrivers { get; set; }
    public bool RootStartup { get; set; }
    public bool RootOpenWith { get; set; }
    public bool RootContextMenu { get; set; }
    public bool RootEnvironment { get; set; }
    public bool RootNetwork { get; set; }
    public int Theme { get; set; }
    public string Language { get; set; } = "";
    private static string FilePath => Path.Combine(AppContext.BaseDirectory, "config.json");
    private static readonly JsonSerializerOptions ReadOptions = new() { PropertyNameCaseInsensitive = true };
    private static readonly JsonSerializerOptions WriteOptions = new() { WriteIndented = true, PropertyNamingPolicy = JsonNamingPolicy.CamelCase };
    public static AppConfig Load()
    {
        try
        {
            if (File.Exists(FilePath)) return JsonSerializer.Deserialize<AppConfig>(File.ReadAllText(FilePath), ReadOptions) ?? new AppConfig();
        }
        catch { }
        return new AppConfig();
    }
    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, WriteOptions)); } catch { }
    }
}
internal static class Fmt
{
    public static string Size(long bytes)
    {
        string[] units = { "B", "KB", "MB", "GB", "TB" };
        double v = bytes;
        int i = 0;
        while (v >= 1024 && i < units.Length - 1) { v /= 1024; i++; }
        return i == 0 ? $"{bytes} B" : $"{v:0.##} {units[i]}";
    }
    public static string SafeName(string name)
    {
        var chars = name.ToCharArray();
        var invalid = Path.GetInvalidFileNameChars();
        for (int i = 0; i < chars.Length; i++) if (Array.IndexOf(invalid, chars[i]) >= 0) chars[i] = '_';
        var s = new string(chars).Trim().TrimEnd('.');
        return s.Length == 0 ? "item" : s;
    }
}
