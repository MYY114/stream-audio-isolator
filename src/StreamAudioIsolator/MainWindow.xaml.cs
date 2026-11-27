using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using Microsoft.Win32;
using StreamAudioIsolator.Audio;
using StreamAudioIsolator.Core;
using StreamAudioIsolator.Interop;
using StreamAudioIsolator.Tray;
using WinForms = System.Windows.Forms;

namespace StreamAudioIsolator;

public partial class MainWindow : Window
{
    private const int HotkeyId = 0x4A21;
    private const string RunRegistryKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunValueName = "StreamAudioIsolator";

    private static readonly string[] BuiltInVoiceApps =
    {
        "kook", "oopz", "qq", "discord", "yy", "wechat", "dingtalk", "feishu", "teams"
    };

    private static readonly Brush AccentBrush = new SolidColorBrush(Color.FromRgb(0x2F, 0x6B, 0xFF));
    private static readonly Brush AccentSoftBrush = new SolidColorBrush(Color.FromRgb(0xEA, 0xF0, 0xFF));
    private static readonly Brush IdleBrush = new SolidColorBrush(Color.FromRgb(0xF0, 0xF2, 0xF7));
    private static readonly Brush MutedTextBrush = new SolidColorBrush(Color.FromRgb(0x6B, 0x73, 0x85));
    private static readonly Brush DarkBrush = new SolidColorBrush(Color.FromRgb(0x1B, 0x20, 0x2B));

    private readonly SettingsStore _store;
    private readonly AppSettings _settings;
    private readonly ModeController _controller;
    private readonly AudioDeviceService _devices = new();
    private readonly ObservableCollection<VoiceAppItem> _voiceApps = new();

    private WinForms.NotifyIcon? _trayIcon;
    private HwndSource? _hwndSource;
    private bool _hotkeyRegistered;
    private bool _reallyExit;
    private bool _loading;
    private IReadOnlyList<AudioEndpointInfo> _endpoints = Array.Empty<AudioEndpointInfo>();

    public MainWindow()
    {
        InitializeComponent();

        _store = new SettingsStore();
        _settings = _store.Load();
        _controller = new ModeController(_settings);

        _controller.ModeChanged += (_, mode) => Dispatcher.BeginInvoke(new Action(() => UpdateModeUi(mode)));
        _controller.Notice += (_, text) => Dispatcher.BeginInvoke(new Action(() => SetStatus(text)));
        _controller.LevelChanged += (_, level) => Dispatcher.BeginInvoke(new Action(() => UpdateLevel(level)));
        _controller.Fault += (_, text) => Dispatcher.BeginInvoke(new Action(() => SetStatus(text)));
        _controller.LeaksChanged += (_, leaks) => Dispatcher.BeginInvoke(new Action(() => UpdateLeaks(leaks)));

        Loaded += OnLoaded;
        SourceInitialized += (_, _) => RegisterHotkey();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        _loading = true;

        RefreshEndpoints();
        BuildVoiceApps();

        AutoStartCheck.IsChecked = _settings.LaunchOnStartup;
        HotkeyCheck.IsChecked = _settings.HotkeyEnabled;
        HotkeyBox.Text = _settings.Hotkey;

        _loading = false;

        UpdateModeUi(_controller.Mode);
        RoutingStatusText.Text = _endpoints.Any(x => x.IsVirtualCable)
            ? "虚拟声卡：已就绪"
            : "虚拟声卡：未安装";

        InitTray();
        SetStatus("就绪。先选好两个端点，再开直播模式。");
    }

    // ---------- 端点 ----------

    private void RefreshEndpoints()
    {
        _endpoints = _devices.GetRenderEndpoints();

        BroadcastCombo.ItemsSource = _endpoints;
        MonitorCombo.ItemsSource = _endpoints;

        var savedBroadcast = _settings.BroadcastEndpointId;
        var savedMonitor = _settings.MonitorEndpointId;

        BroadcastCombo.SelectedValue = savedBroadcast;
        if (BroadcastCombo.SelectedIndex < 0)
        {
            var cable = _endpoints.FirstOrDefault(x => x.IsVirtualCable);
            if (cable is not null)
            {
                BroadcastCombo.SelectedValue = cable.Id;
            }
        }

        MonitorCombo.SelectedValue = savedMonitor;
        if (MonitorCombo.SelectedIndex < 0)
        {
            var headphone = _endpoints.FirstOrDefault(x => !x.IsVirtualCable);
            if (headphone is not null)
            {
                MonitorCombo.SelectedValue = headphone.Id;
            }
        }

        CableHint.Visibility = _endpoints.Any(x => x.IsVirtualCable)
            ? Visibility.Collapsed
            : Visibility.Visible;

        SaveEndpointsFromUi();
    }

    private void SaveEndpointsFromUi()
    {
        if (BroadcastCombo.SelectedItem is AudioEndpointInfo broadcast)
        {
            _settings.BroadcastEndpointId = broadcast.Id;
            _settings.BroadcastEndpointName = broadcast.FriendlyName;
        }

        if (MonitorCombo.SelectedItem is AudioEndpointInfo monitor)
        {
            _settings.MonitorEndpointId = monitor.Id;
            _settings.MonitorEndpointName = monitor.FriendlyName;
        }

        _store.Save(_settings);
    }

    private void EndpointCombo_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        SaveEndpointsFromUi();

        if (_settings.BroadcastEndpointId == _settings.MonitorEndpointId
            && !string.IsNullOrEmpty(_settings.BroadcastEndpointId))
        {
            SetStatus("采集端点和耳机不能是同一个设备。");
        }
        else
        {
            _controller.ApplySettings();
        }
    }

    private void RefreshButton_Click(object sender, RoutedEventArgs e)
    {
        _loading = true;
        RefreshEndpoints();
        _loading = false;
        SetStatus($"已重新扫描，共 {_endpoints.Count} 个播放设备。");
    }

    private void OpenSoundSettings_Click(object sender, RoutedEventArgs e)
    {
        Launch("ms-settings:sound");
    }

    private void OpenCableDownload_Click(object sender, RoutedEventArgs e)
    {
        Launch("https://vb-audio.com/Cable/");
    }

    // ---------- 语音软件 ----------

    private void BuildVoiceApps()
    {
        var names = new List<string>(BuiltInVoiceApps);
        foreach (var name in _settings.VoiceProcessNames)
        {
            if (!names.Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase)))
            {
                names.Add(name);
            }
        }

        _voiceApps.Clear();
        foreach (var name in names)
        {
            var enabled = _settings.VoiceProcessNames
                .Any(x => string.Equals(x, name, StringComparison.OrdinalIgnoreCase));

            var item = new VoiceAppItem(name, enabled);
            item.EnabledChanged += (_, _) => SyncVoiceSelection();
            _voiceApps.Add(item);
        }

        VoiceAppList.ItemsSource = _voiceApps;
    }

    private void SyncVoiceSelection()
    {
        _settings.VoiceProcessNames = _voiceApps.Where(x => x.Enabled).Select(x => x.Name).ToList();
        _store.Save(_settings);

        if (!_loading)
        {
            _controller.ApplySettings();
        }
    }

    private void AddApp_Click(object sender, RoutedEventArgs e)
    {
        var raw = NewAppBox.Text.Trim();
        if (string.IsNullOrEmpty(raw))
        {
            return;
        }

        if (raw.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            raw = raw[..^4];
        }

        if (_voiceApps.Any(x => string.Equals(x.Name, raw, StringComparison.OrdinalIgnoreCase)))
        {
            SetStatus($"「{raw}」已经在列表里了。");
            NewAppBox.Clear();
            return;
        }

        var item = new VoiceAppItem(raw, true);
        item.EnabledChanged += (_, _) => SyncVoiceSelection();
        _voiceApps.Add(item);
        SyncVoiceSelection();
        NewAppBox.Clear();
        SetStatus($"已添加「{raw}」。");
    }

    // ---------- 模式 ----------

    private void ToggleButton_Click(object sender, RoutedEventArgs e)
    {
        if (_controller.Mode == StreamMode.Streaming)
        {
            _controller.DisableStreaming();
            return;
        }

        SaveEndpointsFromUi();
        _controller.EnableStreaming();
    }

    private void UpdateModeUi(StreamMode mode)
    {
        if (mode == StreamMode.Streaming)
        {
            ModeText.Text = "直播模式";
            ModeHint.Text = "游戏声走虚拟声卡，通话声留在耳机";
            ModeBadge.Background = AccentSoftBrush;
            ModeBadgeText.Text = "隔离中";
            ModeBadgeText.Foreground = AccentBrush;
            ToggleButton.Content = "回到日常模式";
            ToggleButton.Background = DarkBrush;
        }
        else
        {
            ModeText.Text = "日常模式";
            ModeHint.Text = "所有声音都从耳机出，没有做任何隔离";
            ModeBadge.Background = IdleBrush;
            ModeBadgeText.Text = "未启用";
            ModeBadgeText.Foreground = MutedTextBrush;
            ToggleButton.Content = "开启直播模式";
            ToggleButton.Background = AccentBrush;
            UpdateLevel(0);
            LeakBanner.Visibility = Visibility.Collapsed;
        }
    }

    private void UpdateLeaks(IReadOnlyList<LeakingApp> leaks)
    {
        if (leaks is null || leaks.Count == 0)
        {
            LeakBanner.Visibility = Visibility.Collapsed;
            return;
        }

        var names = string.Join(
            "、",
            leaks.Select(x => x.ProcessName).Distinct(StringComparer.OrdinalIgnoreCase));

        LeakText.Text = $"{names} 还在向采集端点输出声音，观众会听到。"
                        + "请到该软件的音频设置里，把「输出设备」改成你的耳机。改完这行提示会自动消失。";
        LeakBanner.Visibility = Visibility.Visible;
    }

    private void UpdateLevel(float level)
    {
        var scaled = Math.Min(level * 2.2, 1.0);
        LevelBar.Value = scaled;

        LevelText.Text = level < 0.01
            ? "静音"
            : level < 0.12
                ? "很轻"
                : level < 0.45
                    ? "正常"
                    : "偏响";
    }

    private void SetStatus(string text)
    {
        StatusText.Text = text;
    }

    // ---------- 托盘 ----------

    private void InitTray()
    {
        if (_trayIcon is not null)
        {
            return;
        }

        var menu = new WinForms.ContextMenuStrip();
        menu.Items.Add("打开主界面", null, (_, _) => ShowMainWindow());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("切到直播模式", null, (_, _) => _controller.EnableStreaming());
        menu.Items.Add("切回日常模式", null, (_, _) => _controller.DisableStreaming());
        menu.Items.Add(new WinForms.ToolStripSeparator());
        menu.Items.Add("退出", null, (_, _) => ExitApp());

        _trayIcon = new WinForms.NotifyIcon
        {
            Icon = TrayIconFactory.Create(),
            Visible = true,
            Text = "直播音频隔离器",
            ContextMenuStrip = menu
        };

        _trayIcon.DoubleClick += (_, _) => ShowMainWindow();
    }

    private void ShowMainWindow()
    {
        Show();
        WindowState = WindowState.Normal;
        Activate();
    }

    private void ExitApp()
    {
        _reallyExit = true;
        Close();
        Application.Current.Shutdown();
    }

    private void Window_Closing(object sender, CancelEventArgs e)
    {
        if (_reallyExit)
        {
            _controller.Dispose();
            _hotkeyRegistered = false;
            UnregisterCurrentHotkey();

            if (_trayIcon is not null)
            {
                _trayIcon.Visible = false;
                _trayIcon.Dispose();
                _trayIcon = null;
            }

            return;
        }

        e.Cancel = true;
        Hide();
    }

    // ---------- 热键与自启 ----------

    private void RegisterHotkey()
    {
        var helper = new WindowInteropHelper(this);
        _hwndSource = HwndSource.FromHwnd(helper.Handle);
        _hwndSource?.AddHook(WndProc);

        ApplyHotkey();
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == NativeMethods.WM_HOTKEY && wParam.ToInt32() == HotkeyId)
        {
            _controller.Toggle();
            handled = true;
        }

        return IntPtr.Zero;
    }

    private void ApplyHotkey()
    {
        UnregisterCurrentHotkey();

        if (_hwndSource is null)
        {
            return;
        }

        if (!HotkeyCheck.IsChecked.GetValueOrDefault())
        {
            return;
        }

        var parsed = ParseHotkey(HotkeyBox.Text);
        if (parsed is null)
        {
            SetStatus("热键格式不对，写成 Ctrl+Alt+S 这种。");
            return;
        }

        _hotkeyRegistered = NativeMethods.RegisterHotKey(
            _hwndSource.Handle,
            HotkeyId,
            parsed.Value.Modifiers,
            parsed.Value.Key);

        if (!_hotkeyRegistered)
        {
            SetStatus("这个热键被别的程序占用了，换一个组合。");
        }
    }

    private void UnregisterCurrentHotkey()
    {
        if (_hotkeyRegistered && _hwndSource is not null)
        {
            NativeMethods.UnregisterHotKey(_hwndSource.Handle, HotkeyId);
        }

        _hotkeyRegistered = false;
    }

    private static (uint Modifiers, uint Key)? ParseHotkey(string text)
    {
        var parts = text.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        uint modifiers = 0;
        uint key = 0;

        foreach (var part in parts)
        {
            switch (part.ToLowerInvariant())
            {
                case "ctrl":
                    modifiers |= NativeMethods.MOD_CONTROL;
                    break;
                case "alt":
                    modifiers |= NativeMethods.MOD_ALT;
                    break;
                case "shift":
                    modifiers |= NativeMethods.MOD_SHIFT;
                    break;
                case "win":
                    modifiers |= NativeMethods.MOD_WIN;
                    break;
                default:
                    if (part.Length != 1)
                    {
                        return null;
                    }

                    var c = char.ToUpperInvariant(part[0]);
                    if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
                    {
                        key = c;
                    }
                    else
                    {
                        return null;
                    }

                    break;
            }
        }

        return key == 0 || modifiers == 0 ? null : (modifiers, key);
    }

    private void HotkeyBox_LostFocus(object sender, RoutedEventArgs e)
    {
        var text = HotkeyBox.Text.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return;
        }

        _settings.Hotkey = text;
        _store.Save(_settings);
        ApplyHotkey();
    }

    private void HotkeyCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.HotkeyEnabled = HotkeyCheck.IsChecked.GetValueOrDefault();
        _store.Save(_settings);
        ApplyHotkey();
    }

    private void AutoStartCheck_Changed(object sender, RoutedEventArgs e)
    {
        if (_loading)
        {
            return;
        }

        _settings.LaunchOnStartup = AutoStartCheck.IsChecked.GetValueOrDefault();
        _store.Save(_settings);
        ApplyAutoStart(_settings.LaunchOnStartup);
    }

    private void ApplyAutoStart(bool enabled)
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(RunRegistryKey, writable: true);
            if (key is null)
            {
                return;
            }

            if (enabled)
            {
                var exe = Environment.ProcessPath;
                if (!string.IsNullOrEmpty(exe))
                {
                    key.SetValue(RunValueName, $"\"{exe}\" --minimized");
                }
            }
            else
            {
                key.DeleteValue(RunValueName, throwOnMissingValue: false);
            }
        }
        catch
        {
            SetStatus("写入开机自启失败，可能被安全软件拦了。");
        }
    }

    private static void Launch(string target)
    {
        try
        {
            Process.Start(new ProcessStartInfo(target) { UseShellExecute = true });
        }
        catch
        {
        }
    }
}
