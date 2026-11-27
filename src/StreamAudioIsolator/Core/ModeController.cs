using System.Windows.Threading;
using StreamAudioIsolator.Audio;
using StreamAudioIsolator.Interop;

namespace StreamAudioIsolator.Core;

public enum StreamMode
{
    Normal,
    Streaming
}

/// <summary>负责在「日常模式」和「直播模式」之间编排设备与路由。</summary>
public sealed class ModeController : IDisposable
{
    private readonly AudioDeviceService _devices = new();
    private readonly AppRoutingService _routing = new();
    private readonly LeakDetector _detector = new();
    private readonly MonitorPump _pump = new();
    private readonly AppSettings _settings;
    private readonly DispatcherTimer _scanTimer;
    private readonly object _gate = new();

    private StreamMode _mode = StreamMode.Normal;
    private bool _disposed;

    public ModeController(AppSettings settings)
    {
        _settings = settings;
        _pump.LevelChanged += (_, level) => LevelChanged?.Invoke(this, level);
        _pump.Faulted += (_, message) => Fault?.Invoke(this, message);

        // 语音软件可能在直播中途才启动，隔几秒复查一次是否还在往采集端点灌声音
        _scanTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromSeconds(4)
        };
        _scanTimer.Tick += (_, _) => Scan();
        _scanTimer.Start();
    }

    public event EventHandler<StreamMode>? ModeChanged;

    public event EventHandler<string>? Notice;

    public event EventHandler<float>? LevelChanged;

    public event EventHandler<string>? Fault;

    public event EventHandler<IReadOnlyList<LeakingApp>>? LeaksChanged;

    public StreamMode Mode
    {
        get
        {
            lock (_gate)
            {
                return _mode;
            }
        }
    }

    public bool RoutingAvailable => _routing.IsAvailable;

    public bool EnableStreaming()
    {
        lock (_gate)
        {
            if (_mode == StreamMode.Streaming)
            {
                return true;
            }

            if (string.IsNullOrWhiteSpace(_settings.BroadcastEndpointId)
                || string.IsNullOrWhiteSpace(_settings.MonitorEndpointId))
            {
                Notice?.Invoke(this, "还没配置端点，请先指定「直播采集端点」和「耳机」。");
                return false;
            }

            if (_settings.BroadcastEndpointId == _settings.MonitorEndpointId)
            {
                Notice?.Invoke(this, "直播采集端点和耳机不能是同一个设备，否则通话声一定会被录进去。");
                return false;
            }

            // 1) 游戏、音乐、浏览器：全部送到采集端点
            _devices.SetDefaultRender(_settings.BroadcastEndpointId, ERole.Console, ERole.Multimedia);

            // 2) 通话角色留在耳机。WebRTC 系的语音软件取的就是这一路默认设备
            _devices.SetDefaultRender(_settings.MonitorEndpointId, ERole.Communications);

            // 3) 如果系统恰好支持按应用路由，再补一道保险；不支持就静默跳过
            var routed = _routing.RouteRunningProcesses(
                _settings.VoiceProcessNames,
                _settings.MonitorEndpointId);

            // 4) 把采集端点上的声音回放到耳机，否则自己也听不到游戏声
            if (!_pump.Start(_settings.BroadcastEndpointId, _settings.MonitorEndpointId))
            {
                _devices.SetDefaultRender(
                    _settings.MonitorEndpointId,
                    ERole.Console,
                    ERole.Multimedia,
                    ERole.Communications);

                Notice?.Invoke(this, "监听回放没能启动，已恢复原来的设备设置。");
                return false;
            }

            _mode = StreamMode.Streaming;
            ModeChanged?.Invoke(this, _mode);

            Scan();

            if (routed > 0)
            {
                Notice?.Invoke(this, $"直播模式已开启，已额外隔离 {routed} 个语音进程。");
            }
            else
            {
                Notice?.Invoke(this, "直播模式已开启。游戏声走采集端点，通话声留在耳机。");
            }

            return true;
        }
    }

    public void DisableStreaming()
    {
        lock (_gate)
        {
            if (_mode == StreamMode.Normal)
            {
                return;
            }

            _pump.Stop();
            _devices.SetDefaultRender(
                _settings.MonitorEndpointId,
                ERole.Console,
                ERole.Multimedia,
                ERole.Communications);

            _mode = StreamMode.Normal;
            ModeChanged?.Invoke(this, _mode);
            LeaksChanged?.Invoke(this, Array.Empty<LeakingApp>());
            Notice?.Invoke(this, "已回到日常模式，所有声音都从耳机出。");
        }
    }

    public void Toggle()
    {
        if (Mode == StreamMode.Streaming)
        {
            DisableStreaming();
        }
        else
        {
            EnableStreaming();
        }
    }

    /// <summary>配置改过之后热更新：如果正在直播，立刻把新端点应用上去。</summary>
    public void ApplySettings()
    {
        lock (_gate)
        {
            if (_mode != StreamMode.Streaming)
            {
                return;
            }

            _pump.Stop();
            _pump.Start(_settings.BroadcastEndpointId, _settings.MonitorEndpointId);
            Scan();
        }
    }

    private void Scan()
    {
        if (_disposed || Mode != StreamMode.Streaming)
        {
            return;
        }

        try
        {
            var leaks = _detector.FindLeakingProcesses(
                _settings.BroadcastEndpointId,
                _settings.VoiceProcessNames);

            LeaksChanged?.Invoke(this, leaks);
        }
        catch
        {
        }
    }

    public void Dispose()
    {
        _disposed = true;
        _scanTimer.Stop();
        _pump.Dispose();
    }
}
