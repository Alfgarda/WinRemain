using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace WinRemain;

public static class Program
{
    [STAThread]
    static int Main(string[] args)
    {
        // 以 TrustedInstaller 身份运行子进程的辅助模式：不初始化界面，执行完立即退出。
        if (args.Length > 0 && args[0] == "--ti-helper")
        {
            return TrustedInstaller.RunHelper(args);
        }
        WinRT.ComWrappersSupport.InitializeComWrappers();
        Application.Start(_ =>
        {
            var context = new DispatcherQueueSynchronizationContext(DispatcherQueue.GetForCurrentThread());
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
        return 0;
    }
}
