using System.Diagnostics;
using System.Security.Principal;
using Microsoft.UI.Xaml;
namespace WinRemain;
public partial class App : Application
{
    private Window? _window;
    public App()
    {
        if (!IsElevated() && Environment.GetEnvironmentVariable("WINREMAIN_NO_ELEVATE") != "1")
        {
            RelaunchElevated();
            return;
        }
        InitializeComponent();
        UnhandledException += (_, e) => Log(e.Exception);
    }
    protected override void OnLaunched(LaunchActivatedEventArgs args)
    {
        try
        {
            _window = new MainWindow();
            _window.Activate();
        }
        catch (Exception ex)
        {
            Log(ex);
            throw;
        }
    }
    internal static void Log(Exception ex)
    {
        try
        {
            var dir = Path.Combine(Path.GetTempPath(), "WinRemain");
            Directory.CreateDirectory(dir);
            File.AppendAllText(Path.Combine(dir, "error.log"), $"[{DateTime.Now:yyyy-MM-dd HH:mm:ss}] {ex}{Environment.NewLine}");
        }
        catch { }
    }
    private static bool IsElevated()
    {
        try
        {
            using var identity = WindowsIdentity.GetCurrent();
            return new WindowsPrincipal(identity).IsInRole(WindowsBuiltInRole.Administrator);
        }
        catch { return false; }
    }
    private static void RelaunchElevated()
    {
        try
        {
            var exe = Environment.ProcessPath;
            if (!string.IsNullOrEmpty(exe))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = exe,
                    UseShellExecute = true,
                    Verb = "runas",
                    WorkingDirectory = AppContext.BaseDirectory
                });
            }
        }
        catch { }
        Environment.Exit(0);
    }
}
