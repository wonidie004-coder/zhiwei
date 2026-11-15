using System.Runtime.InteropServices;

namespace BentoPanel.Services;

/// <summary>
/// WASAPI 的 COM 类型定义，供 Volume（播放）和 Mic（录音）共用。
/// 这些 [ComImport] 类型绝不能重复定义——重复的同 GUID 类型会导致
/// InvalidCastException「Unable to cast 'X' to type 'X'」。
/// </summary>
internal static class AudioCom
{
    public const int ERender = 0;
    public const int ECapture = 1;

    public const int EMultimedia = 1;
    public const int ECommunications = 2;

    public const uint DeviceStateActive = 1;
    public const uint ClsCtxAll = 0x17;
}

[ComImport, Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
internal class MMDeviceEnumeratorComObject
{
}

[ComImport, Guid("A95664D2-9614-4F35-A746-DE8DB63617E6"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceEnumerator
{
    int EnumAudioEndpoints(int dataFlow, int stateMask, out IntPtr devices);

    int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice device);

    int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string id, out IMMDevice device);

    int RegisterEndpointNotificationCallback(IntPtr client);

    int UnregisterEndpointNotificationCallback(IntPtr client);
}

[ComImport, Guid("D666063F-1587-4E43-81F1-B948E807363F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDevice
{
    int Activate(ref Guid iid, uint clsCtx, IntPtr activationParams,
        [MarshalAs(UnmanagedType.IUnknown)] out object instance);

    int OpenPropertyStore(uint access, out IntPtr store);

    int GetId([MarshalAs(UnmanagedType.LPWStr)] out string id);

    int GetState(out uint state);
}

[ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IMMDeviceCollection
{
    int GetCount(out uint count);

    int Item(uint index, [MarshalAs(UnmanagedType.IUnknown)] out IMMDevice device);
}

// 方法顺序必须和 vtable 完全一致，少一个就会调错函数
[ComImport, Guid("5CDF2C82-841E-4546-9722-0CF74078229A"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioEndpointVolume
{
    int RegisterControlChangeNotify(IntPtr notify);

    int UnregisterControlChangeNotify(IntPtr notify);

    int GetChannelCount(out uint count);

    int SetMasterVolumeLevel(float level, ref Guid context);

    int SetMasterVolumeLevelScalar(float level, ref Guid context);

    int GetMasterVolumeLevel(out float level);

    int GetMasterVolumeLevelScalar(out float level);

    int SetChannelVolumeLevel(uint index, float level, ref Guid context);

    int SetChannelVolumeLevelScalar(uint index, float level, ref Guid context);

    int GetChannelVolumeLevel(uint index, out float level);

    int GetChannelVolumeLevelScalar(uint index, out float level);

    int SetMute([MarshalAs(UnmanagedType.Bool)] bool mute, ref Guid context);

    int GetMute([MarshalAs(UnmanagedType.Bool)] out bool mute);

    int GetVolumeStepInfo(out uint step, out uint stepCount);

    int VolumeStepUp(ref Guid context);

    int VolumeStepDown(ref Guid context);

    int QueryHardwareSupport(out uint mask);

    int GetVolumeRange(out float min, out float max, out float increment);
}

// 实时电平表：Windows「测试麦克风」用的就是 GetPeakValue（返回所有声道最大峰值）
[ComImport, Guid("C02216F6-8C67-4B5B-9D00-D008E73E0064"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
internal interface IAudioMeterInformation
{
    int GetPeakValue(out float peak);

    int GetMeteringChannelCount(out uint channelCount);

    int GetChannelsPeakValues(uint channelCount, [In, Out] float[] peakValues);

    int QueryHardwareSupport(out uint hardwareSupportMask);
}
