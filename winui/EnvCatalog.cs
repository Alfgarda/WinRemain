using Microsoft.Win32;
namespace WinRemain;
public sealed record EnvEntry(string Name, string Value, string Key);
public static class EnvCatalog
{
    public const string UserKey = @"HKEY_CURRENT_USER\Environment";
    public const string SystemKey = @"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\Session Manager\Environment";
    private static readonly HashSet<string> BuiltIn = new(StringComparer.OrdinalIgnoreCase)
    {
        "OS", "PATHEXT", "ComSpec", "windir", "SystemRoot", "SystemDrive", "NUMBER_OF_PROCESSORS",
        "PROCESSOR_ARCHITECTURE", "PROCESSOR_IDENTIFIER", "PROCESSOR_LEVEL", "PROCESSOR_REVISION",
        "ProgramFiles", "ProgramFiles(x86)", "ProgramW6432", "ProgramData",
        "CommonProgramFiles", "CommonProgramFiles(x86)", "CommonProgramW6432",
        "ALLUSERSPROFILE", "PUBLIC", "USERNAME", "USERPROFILE", "APPDATA", "LOCALAPPDATA",
        "HOMEDRIVE", "HOMEPATH", "LOGONSERVER", "USERDOMAIN", "USERDOMAIN_ROAMINGPROFILE", "USERDNSDOMAIN",
        "SESSIONNAME", "COMPUTERNAME", "TEMP", "TMP", "DriverData", "PSModulePath",
        "FPS_BROWSER_APP_PROFILE_STRING", "FPS_BROWSER_USER_PROFILE_STRING"
    };
    public static List<EnvEntry> User() => Read(Registry.CurrentUser, "Environment", UserKey);
    public static List<EnvEntry> System() => Read(Registry.LocalMachine, @"SYSTEM\CurrentControlSet\Control\Session Manager\Environment", SystemKey);
    private static List<EnvEntry> Read(RegistryKey hive, string subKey, string fullKey)
    {
        var list = new List<EnvEntry>();
        try
        {
            using var key = hive.OpenSubKey(subKey);
            if (key == null) return list;
            foreach (var name in key.GetValueNames())
            {
                if (name.Length == 0 || name.StartsWith('=')) continue;
                if (BuiltIn.Contains(name) || name.StartsWith("PROCESSOR_", StringComparison.OrdinalIgnoreCase)) continue;
                try
                {
                    var kind = key.GetValueKind(name);
                    if (kind != RegistryValueKind.String && kind != RegistryValueKind.ExpandString) continue;
                    var data = key.GetValue(name)?.ToString() ?? "";
                    list.Add(new EnvEntry(name, data, fullKey));
                }
                catch { }
            }
        }
        catch { }
        return list.OrderBy(e => e.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }
}
