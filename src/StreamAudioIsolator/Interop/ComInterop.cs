using System.Runtime.InteropServices;

namespace StreamAudioIsolator.Interop;

/// <summary>设备角色。数值必须与 Windows CoreAudio 的定义一致。</summary>
public enum ERole
{
    Console = 0,
    Multimedia = 1,
    Communications = 2
}

/// <summary>音频数据流向。数值必须与 Windows CoreAudio 的定义一致。</summary>
public enum AudioDataFlow
{
    Render = 0,
    Capture = 1
}

/// <summary>
/// 未公开的 PolicyConfig COM 类，用于切换系统默认音频端点。
/// CLSID 在多个开源项目中被长期验证。
/// </summary>
[ComImport]
[Guid("870af99c-171d-4f9e-af0d-e63df40c2bc9")]
internal class CPolicyConfigClient
{
}

/// <summary>
/// 未公开的 IPolicyConfig 接口。vtable 顺序不可调整：前 10 个方法仅作占位，
/// 真正调用的只有 SetDefaultEndpoint 与 SetEndpointVisibility。
/// </summary>
[ComImport]
[Guid("f8679f50-850a-41cf-9c72-430f290290c8")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IPolicyConfig
{
    int GetMixFormat();
    int GetDeviceFormat();
    int ResetDeviceFormat();
    int SetDeviceFormat();
    int GetProcessingPeriod();
    int SetProcessingPeriod();
    int GetShareMode();
    int SetShareMode();
    int GetPropertyValue();
    int SetPropertyValue();

    [PreserveSig]
    int SetDefaultEndpoint([MarshalAs(UnmanagedType.LPWStr)] string deviceId, ERole role);

    [PreserveSig]
    int SetEndpointVisibility([MarshalAs(UnmanagedType.LPWStr)] string deviceId, int visible);
}

/// <summary>
/// 未公开的 IAudioPolicyConfigFactory，对应 Windows 设置里「应用音量和设备首选项」
/// 那个按应用选择输出设备的下拉框。Windows 10 1803 及以上可用。
/// 前 13 个方法同样只是 vtable 占位。
/// </summary>
[ComImport]
[Guid("ab3d4648-e242-459f-b02b-54156829313c")]
[InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioPolicyConfigFactory
{
    int __incomplete__add_CtxVolumeChange();
    int __incomplete__remove_CtxVolumeChanged();
    int __incomplete__add_RingerVibrateStateChanged();
    int __incomplete__remove_RingerVibrateStateChange();
    int __incomplete__SetVolumeGroupGainForId();
    int __incomplete__GetVolumeGroupGainForId();
    int __incomplete__GetActiveVolumeGroupForId();
    int __incomplete__SetVolumeGroupMuteForId();
    int __incomplete__GetVolumeGroupMuteForId();
    int __incomplete__GetVolumeGroupPeakForId();
    int __incomplete__NotifyAudioPolicyChange();
    int __incomplete__add_AudioPolicyChanged();
    int __incomplete__remove_AudioPolicyChanged();

    [PreserveSig]
    int SetPersistedDefaultAudioEndpoint(
        uint processId,
        AudioDataFlow flow,
        ERole role,
        [MarshalAs(UnmanagedType.HString)] string deviceId);

    [PreserveSig]
    int GetPersistedDefaultAudioEndpoint(
        uint processId,
        AudioDataFlow flow,
        ERole role,
        [MarshalAs(UnmanagedType.HString)] out string? deviceId);

    [PreserveSig]
    int ClearAllPersistedApplicationAudioEndpoints();
}

/// <summary>
/// 通过 WinRT 激活工厂拿到 IAudioPolicyConfigFactory 实例。
/// 该类型没有公开的激活入口，只能按内部类名激活。
/// </summary>
internal static class AudioPolicyFactory
{
    private const string ActivatableClassName = "Windows.Media.Devices.InternalAudioPolicyConfigFactory";

    private static readonly Guid FactoryIid = new("ab3d4648-e242-459f-b02b-54156829313c");

    private static IAudioPolicyConfigFactory? _cached;
    private static bool _unavailable;

    /// <summary>不可用时返回 null，调用方需要自行降级，不能假设一定拿得到。</summary>
    public static IAudioPolicyConfigFactory? TryGet()
    {
        if (_cached is not null)
        {
            return _cached;
        }

        if (_unavailable)
        {
            return null;
        }

        IntPtr hstring = IntPtr.Zero;
        try
        {
            var hr = WindowsCreateString(ActivatableClassName, (uint)ActivatableClassName.Length, out hstring);
            if (hr != 0 || hstring == IntPtr.Zero)
            {
                _unavailable = true;
                return null;
            }

            var iid = FactoryIid;
            RoGetActivationFactory(hstring, ref iid, out var factoryPtr);
            if (factoryPtr == IntPtr.Zero)
            {
                _unavailable = true;
                return null;
            }

            object rcw;
            try
            {
                rcw = Marshal.GetObjectForIUnknown(factoryPtr);
            }
            finally
            {
                Marshal.Release(factoryPtr);
            }

            _cached = (IAudioPolicyConfigFactory)rcw;
            return _cached;
        }
        catch
        {
            _unavailable = true;
            return null;
        }
        finally
        {
            if (hstring != IntPtr.Zero)
            {
                WindowsDeleteString(hstring);
            }
        }
    }

    [DllImport("combase.dll", PreserveSig = false)]
    private static extern void RoGetActivationFactory(
        IntPtr activatableClassId,
        ref Guid iid,
        out IntPtr factory);

    [DllImport("combase.dll")]
    private static extern int WindowsCreateString(
        [MarshalAs(UnmanagedType.LPWStr)] string sourceString,
        uint length,
        out IntPtr hstring);

    [DllImport("combase.dll")]
    private static extern int WindowsDeleteString(IntPtr hstring);
}
