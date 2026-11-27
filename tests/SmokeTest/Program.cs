using NAudio.CoreAudioApi;
using StreamAudioIsolator.Interop;

Console.OutputEncoding = System.Text.Encoding.UTF8;

Console.WriteLine("=== 直播音频隔离器 · 环境自检 ===\n");
Console.WriteLine($"系统: {Environment.OSVersion.VersionString}");
Console.WriteLine($"进程: {(Environment.Is64BitProcess ? "x64" : "x86")}\n");

using var enumerator = new MMDeviceEnumerator();

Console.WriteLine("[播放端点]");
var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
var hasVirtualCable = false;

foreach (var device in collection)
{
    try
    {
        var name = device.FriendlyName;
        var isVirtual = name.Contains("CABLE", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("VB-Audio", StringComparison.OrdinalIgnoreCase)
                        || name.Contains("VoiceMeeter", StringComparison.OrdinalIgnoreCase);

        if (isVirtual)
        {
            hasVirtualCable = true;
        }

        Console.WriteLine($"  {(isVirtual ? "[虚拟声卡]" : "          ")} {name}");
    }
    finally
    {
        device.Dispose();
    }
}

Console.WriteLine();
Console.WriteLine(hasVirtualCable
    ? "虚拟声卡: 已安装"
    : "虚拟声卡: 未安装。请先安装 VB-CABLE (https://vb-audio.com/Cable/)，重启后再运行本工具。");

var factory = AudioPolicyFactory.TryGet();
Console.WriteLine(factory is null
    ? "按应用路由: 不可用。工具会自动改用「设备角色分离 + 漏音检测」方案，功能不受影响。"
    : "按应用路由: 可用。直播模式会额外把语音进程钉到耳机上。");

Console.WriteLine("\n[三个角色的默认播放设备]");
foreach (var role in new[] { Role.Console, Role.Multimedia, Role.Communications })
{
    try
    {
        using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, role);
        Console.WriteLine($"  {role,-15} -> {device.FriendlyName}");
    }
    catch
    {
        Console.WriteLine($"  {role,-15} -> <无>");
    }
}

Console.WriteLine("\n自检结束。");
