using System.Diagnostics;
using StreamAudioIsolator.Interop;

namespace StreamAudioIsolator.Audio;

/// <summary>
/// 按进程把音频输出钉到指定端点，对应 Windows「应用音量和设备首选项」里的那个下拉框。
/// 该 API 是未公开的，拿不到时本类会安静降级，由调用方提示用户手动设置。
/// </summary>
public sealed class AppRoutingService
{
    private readonly Dictionary<int, string> _applied = new();
    private readonly object _gate = new();

    public bool IsAvailable => AudioPolicyFactory.TryGet() is not null;

    public bool Route(int processId, string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return false;
        }

        lock (_gate)
        {
            if (_applied.TryGetValue(processId, out var existing) && existing == deviceId)
            {
                return true;
            }
        }

        var factory = AudioPolicyFactory.TryGet();
        if (factory is null)
        {
            return false;
        }

        var anySuccess = false;
        foreach (var role in new[] { ERole.Console, ERole.Multimedia, ERole.Communications })
        {
            try
            {
                var hr = factory.SetPersistedDefaultAudioEndpoint(
                    (uint)processId,
                    AudioDataFlow.Render,
                    role,
                    deviceId);
                if (hr >= 0)
                {
                    anySuccess = true;
                }
            }
            catch
            {
                // 某些应用（受保护进程）会被拒绝，跳过即可
            }
        }

        if (anySuccess)
        {
            lock (_gate)
            {
                _applied[processId] = deviceId;
            }
        }

        return anySuccess;
    }

    /// <summary>把正在运行的语音软件全部路由到监听端点。</summary>
    public int RouteRunningProcesses(IEnumerable<string> processNames, string deviceId)
    {
        var names = processNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        if (names.Count == 0)
        {
            return 0;
        }

        var routed = 0;
        foreach (var process in Process.GetProcesses())
        {
            try
            {
                var name = process.ProcessName;
                if (string.IsNullOrEmpty(name))
                {
                    continue;
                }

                if (!names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                {
                    continue;
                }

                if (Route(process.Id, deviceId))
                {
                    routed++;
                }
            }
            catch
            {
                // 进程可能在枚举过程中退出
            }
            finally
            {
                process.Dispose();
            }
        }

        return routed;
    }
}
