using System.Diagnostics;
using NAudio.CoreAudioApi;

namespace StreamAudioIsolator.Audio;

public sealed record LeakingApp(string ProcessName, int ProcessId);

/// <summary>
/// 检查「直播采集端点」上正在出声的应用会话。
/// 只要语音软件出现在这里，说明它还在往观众听得见的那条线里灌声音。
/// </summary>
public sealed class LeakDetector
{
    public IReadOnlyList<LeakingApp> FindLeakingProcesses(
        string broadcastDeviceId,
        IEnumerable<string> watchNames)
    {
        var names = watchNames.Where(n => !string.IsNullOrWhiteSpace(n)).ToList();
        if (names.Count == 0 || string.IsNullOrWhiteSpace(broadcastDeviceId))
        {
            return Array.Empty<LeakingApp>();
        }

        var result = new List<LeakingApp>();

        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDevice(broadcastDeviceId);
            var manager = device.AudioSessionManager;
            manager.RefreshSessions();
            var sessions = manager.Sessions;

            for (var i = 0; i < sessions.Count; i++)
            {
                var session = sessions[i];
                try
                {
                    // 1 = Active，0 = Inactive，2 = Expired
                    if ((int)session.State != 1)
                    {
                        continue;
                    }

                    var pid = (int)session.GetProcessID;
                    if (pid <= 0)
                    {
                        continue;
                    }

                    var name = GetProcessName(pid);
                    if (string.IsNullOrEmpty(name))
                    {
                        continue;
                    }

                    if (!names.Any(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    if (!result.Any(x => x.ProcessId == pid))
                    {
                        result.Add(new LeakingApp(name, pid));
                    }
                }
                catch
                {
                    // 会话可能在枚举时结束
                }
                finally
                {
                    session.Dispose();
                }
            }
        }
        catch
        {
            // 设备被移除等情况直接放弃这一轮检测
        }

        return result;
    }

    private static string? GetProcessName(int processId)
    {
        try
        {
            using var process = Process.GetProcessById(processId);
            return process.ProcessName;
        }
        catch
        {
            return null;
        }
    }
}
