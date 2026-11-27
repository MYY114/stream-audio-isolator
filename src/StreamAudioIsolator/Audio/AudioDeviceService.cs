using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using StreamAudioIsolator.Interop;

namespace StreamAudioIsolator.Audio;

public sealed record AudioEndpointInfo(string Id, string FriendlyName, string DeviceName, bool IsVirtualCable)
{
    public override string ToString() => FriendlyName;
}

/// <summary>系统音频端点的枚举与默认设备切换。</summary>
public sealed class AudioDeviceService
{
    public IReadOnlyList<AudioEndpointInfo> GetRenderEndpoints()
    {
        var results = new List<AudioEndpointInfo>();
        using var enumerator = new MMDeviceEnumerator();
        var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        foreach (var device in collection)
        {
            try
            {
                results.Add(new AudioEndpointInfo(
                    device.ID,
                    device.FriendlyName,
                    device.DeviceFriendlyName,
                    LooksLikeVirtualCable(device)));
            }
            finally
            {
                device.Dispose();
            }
        }

        return results;
    }

    public string? GetDefaultRenderId(Role role = Role.Multimedia)
    {
        try
        {
            using var enumerator = new MMDeviceEnumerator();
            using var device = enumerator.GetDefaultAudioEndpoint(DataFlow.Render, role);
            return device.ID;
        }
        catch
        {
            return null;
        }
    }

    /// <summary>把指定端点设为系统默认播放设备。roles 传空则三个角色全设。</summary>
    public bool SetDefaultRender(string deviceId, params ERole[] roles)
    {
        if (string.IsNullOrWhiteSpace(deviceId))
        {
            return false;
        }

        if (roles.Length == 0)
        {
            roles = new[] { ERole.Console, ERole.Multimedia, ERole.Communications };
        }

        object? comObject = null;
        try
        {
            comObject = new CPolicyConfigClient();
            var policy = (IPolicyConfig)comObject;
            var anySuccess = false;
            foreach (var role in roles)
            {
                var hr = policy.SetDefaultEndpoint(deviceId, role);
                if (hr >= 0)
                {
                    anySuccess = true;
                }
            }

            return anySuccess;
        }
        catch
        {
            return false;
        }
        finally
        {
            if (comObject is not null)
            {
                Marshal.ReleaseComObject(comObject);
            }
        }
    }

    private static bool LooksLikeVirtualCable(MMDevice device)
    {
        var haystack = $"{device.FriendlyName} {device.DeviceFriendlyName}".ToLowerInvariant();
        return haystack.Contains("cable", StringComparison.Ordinal)
            || haystack.Contains("vb-audio", StringComparison.Ordinal)
            || haystack.Contains("voicemeeter", StringComparison.Ordinal)
            || haystack.Contains("virtual audio", StringComparison.Ordinal);
    }
}
