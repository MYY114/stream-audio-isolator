using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;

namespace StreamAudioIsolator;

public partial class App : Application
{
    // 项目同时启用了 WinForms（为了托盘图标），SDK 会剥离 manifest 里的 DPI 声明，
    // 所以这里在创建任何窗口之前手动声明 Per-Monitor V2。
    private static readonly IntPtr DpiAwarenessPerMonitorV2 = new(-4);

    private Mutex? _singleInstanceMutex;

    protected override void OnStartup(StartupEventArgs e)
    {
        SetProcessDpiAwarenessContext(DpiAwarenessPerMonitorV2);

        _singleInstanceMutex = new Mutex(true, @"Global\StreamAudioIsolator.SingleInstance", out var isFirst);
        if (!isFirst)
        {
            MessageBox.Show("直播音频隔离器已经在运行了，找一下右下角托盘图标。", "直播音频隔离器");
            Shutdown();
            return;
        }

        DispatcherUnhandledException += OnDispatcherUnhandledException;
        base.OnStartup(e);

        var window = new MainWindow();
        MainWindow = window;
        window.Show();

        if (e.Args.Any(arg => string.Equals(arg, "--minimized", StringComparison.OrdinalIgnoreCase)))
        {
            window.Hide();
        }
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        MessageBox.Show($"程序遇到一个意外错误：\n{e.Exception.Message}", "直播音频隔离器");
        e.Handled = true;
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _singleInstanceMutex?.Dispose();
        base.OnExit(e);
    }

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetProcessDpiAwarenessContext(IntPtr dpiContext);
}
