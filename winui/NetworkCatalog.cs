using System.Diagnostics;
using System.Xml.Linq;
namespace WinRemain;
public static class NetworkCatalog
{
    public static List<string> Profiles()
    {
        var list = new List<string>();
        try
        {
            var root = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData), "Microsoft", "Wlansvc", "Profiles", "Interfaces");
            if (Directory.Exists(root))
            {
                foreach (var dir in Directory.EnumerateDirectories(root))
                {
                    foreach (var file in Directory.EnumerateFiles(dir, "*.xml"))
                    {
                        try
                        {
                            var doc = XDocument.Load(file);
                            var name = doc.Root?.Element("name")?.Value?.Trim();
                            if (!string.IsNullOrEmpty(name)) list.Add(name);
                        }
                        catch { }
                    }
                }
            }
        }
        catch { }
        if (list.Count == 0) list.AddRange(NetshProfiles());
        if (list.Count == 0) list.AddRange(RegistryProfiles());
        return list.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }
    private static List<string> RegistryProfiles()
    {
        var list = new List<string>();
        try
        {
            using var root = Microsoft.Win32.Registry.LocalMachine.OpenSubKey(@"SOFTWARE\Microsoft\Windows NT\CurrentVersion\NetworkList\Profiles");
            if (root == null) return list;
            foreach (var keyName in root.GetSubKeyNames())
            {
                using var key = root.OpenSubKey(keyName);
                var name = key?.GetValue("ProfileName")?.ToString()?.Trim();
                if (!string.IsNullOrEmpty(name)) list.Add(name);
            }
        }
        catch { }
        return list;
    }
    private static List<string> NetshProfiles()
    {
        var list = new List<string>();
        try
        {
            var psi = new ProcessStartInfo("netsh", "wlan show profiles") { CreateNoWindow = true, UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
            using var p = Process.Start(psi);
            if (p == null) return list;
            var text = p.StandardOutput.ReadToEnd();
            p.StandardError.ReadToEnd();
            p.WaitForExit(8000);
            foreach (var raw in text.Replace("\r\n", "\n").Split('\n'))
            {
                if (!raw.Contains(':')) continue;
                int idx = raw.LastIndexOf(':');
                var key = raw[..idx];
                if (!key.Contains("Profile", StringComparison.OrdinalIgnoreCase) && !key.Contains("配置文件")) continue;
                var name = raw[(idx + 1)..].Trim();
                if (name.Length > 0) list.Add(name);
            }
        }
        catch { }
        return list;
    }
}
