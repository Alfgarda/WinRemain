using System.Text;
using Microsoft.Win32;
namespace WinRemain;
public sealed record FontEntry(string Name, string Path, long Size, bool IsUser);
public static class FontCatalog
{
    public static string UserFontDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), @"Microsoft\Windows\Fonts");
    public static string SystemFontDir => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "Fonts");
    public static List<FontEntry> List()
    {
        var list = new List<FontEntry>();
        Scan(SystemFontDir, false, Baseline(), list);
        Scan(UserFontDir, true, DateTime.MinValue, list);
        return list.OrderBy(f => f.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
    private static void Scan(string dir, bool isUser, DateTime baseline, List<FontEntry> list)
    {
        try
        {
            if (!Directory.Exists(dir)) return;
            foreach (var file in Directory.EnumerateFiles(dir))
            {
                var ext = Path.GetExtension(file).ToLowerInvariant();
                if (ext != ".ttf" && ext != ".otf" && ext != ".ttc") continue;
                DateTime created;
                long size;
                try
                {
                    var info = new FileInfo(file);
                    created = info.CreationTime;
                    size = info.Length;
                }
                catch { continue; }
                if (created <= baseline) continue;
                var name = ReadFamilyName(file);
                if (name.Length == 0) name = Path.GetFileNameWithoutExtension(file);
                list.Add(new FontEntry(name, file, size, isUser));
            }
        }
        catch { }
    }
    private static DateTime Baseline()
    {
        try
        {
            using var key = Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion");
            var value = key?.GetValue("InstallDate");
            if (value is int seconds && seconds > 0) return DateTimeOffset.FromUnixTimeSeconds(seconds).LocalDateTime.AddDays(1);
            if (value is string text && int.TryParse(text, out int parsed) && parsed > 0) return DateTimeOffset.FromUnixTimeSeconds(parsed).LocalDateTime.AddDays(1);
            if (key?.GetValue("InstallTime") is long ft && ft > 0) return DateTime.FromFileTime(ft).AddDays(1);
        }
        catch { }
        try
        {
            var kernel = Path.Combine(Environment.SystemDirectory, "ntoskrnl.exe");
            return File.GetCreationTime(kernel).AddDays(1);
        }
        catch { }
        return DateTime.MinValue;
    }
    private static string ReadFamilyName(string path)
    {
        try
        {
            using var fs = File.OpenRead(path);
            using var br = new BinaryReader(fs);
            var tag = br.ReadUInt32();
            if (tag == 0x66637474)
            {
                br.ReadUInt32();
                var count = br.ReadUInt32();
                if (count == 0) return "";
                var first = br.ReadUInt32();
                if (first == 0 || first >= fs.Length) return "";
                fs.Position = first;
                br.ReadUInt32();
            }
            br.ReadUInt16();
            var numTables = br.ReadUInt16();
            br.ReadUInt16();
            br.ReadUInt16();
            long nameOffset = -1;
            long nameLength = 0;
            for (int i = 0; i < numTables; i++)
            {
                var table = br.ReadUInt32();
                br.ReadUInt32();
                var offset = br.ReadUInt32();
                var length = br.ReadUInt32();
                if (table == 0x656D616E)
                {
                    nameOffset = offset;
                    nameLength = length;
                }
            }
            if (nameOffset < 0 || nameLength <= 0 || nameOffset + nameLength > fs.Length) return "";
            fs.Position = nameOffset;
            var data = br.ReadBytes((int)nameLength);
            if (data.Length < 6) return "";
            int records = ReadU16(data, 2);
            int strings = ReadU16(data, 4);
            string fallback = "";
            for (int i = 0; i < records; i++)
            {
                int rec = 6 + i * 12;
                if (rec + 12 > data.Length) break;
                int platform = ReadU16(data, rec);
                int nameId = ReadU16(data, rec + 6);
                int len = ReadU16(data, rec + 8);
                int off = ReadU16(data, rec + 10);
                int abs = strings + off;
                if (len <= 0 || abs + len > data.Length) continue;
                string text = platform == 3 || platform == 0 ? Encoding.BigEndianUnicode.GetString(data, abs, len & ~1) : Encoding.ASCII.GetString(data, abs, len);
                text = text.Trim('\0', ' ');
                if (nameId == 4 && text.Length > 0) return text;
                if (nameId == 1 && fallback.Length == 0) fallback = text;
            }
            return fallback;
        }
        catch { return ""; }
    }
    private static int ReadU16(byte[] data, int index) => index + 1 < data.Length ? (data[index] << 8) | data[index + 1] : 0;
}
