namespace StreamAudioIsolator.Core;

public sealed class AppSettings
{
    /// <summary>直播软件要抓的端点（CABLE Input）。</summary>
    public string BroadcastEndpointId { get; set; } = string.Empty;

    public string BroadcastEndpointName { get; set; } = string.Empty;

    /// <summary>你自己戴的耳机端点。</summary>
    public string MonitorEndpointId { get; set; } = string.Empty;

    public string MonitorEndpointName { get; set; } = string.Empty;

    /// <summary>需要被挡在直播之外的进程名（不带 .exe，忽略大小写）。</summary>
    public List<string> VoiceProcessNames { get; set; } = new()
    {
        "kook",
        "oopz",
        "qq",
        "discord",
        "yy",
        "wechat",
        "dingtalk",
        "feishu"
    };

    public string Hotkey { get; set; } = "Ctrl+Alt+S";

    public bool HotkeyEnabled { get; set; } = true;

    public bool LaunchOnStartup { get; set; }

    public bool ShowNotifications { get; set; } = true;
}
