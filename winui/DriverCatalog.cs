using Microsoft.Win32;
namespace WinRemain;
public sealed record DriverEntry(string Inf, string Desc, string Provider, string Version, string ClassName);
public static class DriverCatalog
{
    public static List<DriverEntry> List()
    {
        var list = new List<DriverEntry>();
        string[] classIds;
        try
        {
            using var classes = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class");
            if (classes == null) return list;
            classIds = classes.GetSubKeyNames();
        }
        catch { return list; }
        foreach (var classId in classIds)
        {
            try
            {
                using var classKey = Registry.LocalMachine.OpenSubKey(@"SYSTEM\CurrentControlSet\Control\Class\" + classId);
                if (classKey == null) continue;
                string className;
                string[] subs;
                try { className = classKey.GetValue("") as string ?? classId; }
                catch { className = classId; }
                try { subs = classKey.GetSubKeyNames(); }
                catch { continue; }
                foreach (var sub in subs)
                {
                    try
                    {
                        using var driver = classKey.OpenSubKey(sub);
                        if (driver == null) continue;
                        var inf = driver.GetValue("InfPath") as string ?? "";
                        if (!inf.StartsWith("oem", StringComparison.OrdinalIgnoreCase)) continue;
                        var provider = driver.GetValue("ProviderName") as string ?? "";
                        if (provider.Equals("Microsoft", StringComparison.OrdinalIgnoreCase)) continue;
                        var desc = driver.GetValue("DriverDesc") as string ?? inf;
                        var version = driver.GetValue("DriverVersion") as string ?? "";
                        list.Add(new DriverEntry(inf, desc, provider, version, className));
                    }
                    catch { }
                }
            }
            catch { }
        }
        return list.OrderBy(d => d.Desc, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
