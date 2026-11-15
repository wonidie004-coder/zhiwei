using System.Runtime.InteropServices;

namespace BentoPanel.Services;

/// <summary>
/// 默认录音设备（麦克风）的静音开关（WASAPI eCapture）。
/// 跟 Volume 一个套路，只是数据流换成 eCapture=1。
/// 点一下切换静音，状态即时回读。
/// </summary>
public static class Mic
{
    private static IAudioEndpointVolume? _endpoint;
    private static IMMDevice? _device;
    private static IAudioMeterInformation? _meter;
    private static DateTime _nextRetry = DateTime.MinValue;

    /// <summary>连续枚举失败的次数。刚启动时是 0，还没确认，视为"扫描中"。</summary>
    private static int _failCount;

    /// <summary>连续失败多少次后，才从"扫描中"转成"无设备"。</summary>
    private const int FailThreshold = 3;

    public static bool Available => _endpoint is not null;

    /// <summary>
    /// 扫描中：还没成功抓到设备，且失败的次数还不够多，暂不判"无设备"。
    /// 程序刚启动的头几秒（WASAPI 可能尚未就绪）会落在这个状态。
    /// </summary>
    public static bool Scanning => _endpoint is null && _failCount < FailThreshold;

    public static bool Muted { get; private set; }

    public static int Percent { get; private set; }

    /// <summary>实时峰值电平 0~1（每秒读多次，麦克风拾音时在 0~1 之间跳）。</summary>
    public static double PeakLevel { get; private set; }

    /// <summary>每秒读一次，跟上系统里对麦克风的改动。</summary>
    public static void Refresh()
    {
        if (!Ensure())
        {
            return;
        }

        try
        {
            if (_endpoint!.GetMasterVolumeLevelScalar(out float level) == 0)
            {
                Percent = (int)Math.Round(level * 100);
            }

            if (_endpoint.GetMute(out bool mute) == 0)
            {
                Muted = mute;
            }
        }
        catch (Exception)
        {
            Reset();
        }
    }

    /// <summary>设置录音音量（0~100），不碰静音状态。</summary>
    public static void Set(int percent)
    {
        if (!Ensure())
        {
            return;
        }

        try
        {
            Guid context = Guid.Empty;
            _endpoint!.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref context);
            Percent = Math.Clamp(percent, 0, 100);
        }
        catch (Exception)
        {
            Reset();
        }
    }

    /// <summary>读一次峰值电平（0~1）。电平条每 50ms 调一次。</summary>
    public static void ReadPeak()
    {
        if (_meter is null)
        {
            if (_device is null && !Ensure())
            {
                return;
            }

            _meter = ActivateMeter(_device!);
            if (_meter is null)
            {
                return;
            }
        }

        try
        {
            // GetPeakValue 返回所有声道里最大的峰值（0~1），无需传数组，无越界风险
            if (_meter.GetPeakValue(out float peak) == 0)
            {
                PeakLevel = Math.Clamp(peak, 0, 1);
            }
        }
        catch (Exception)
        {
            _meter = null;
        }
    }

    private static IAudioMeterInformation? ActivateMeter(IMMDevice device)
    {
        try
        {
            Guid iid = typeof(IAudioMeterInformation).GUID;
            if (device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out object raw) != 0 || raw is null)
            {
                return null;
            }

            return (IAudioMeterInformation)raw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>清空所有 COM 引用，下次访问重新枚举激活。</summary>
    private static void Reset()
    {
        _endpoint = null;
        _device = null;
        _meter = null;
        _failCount = 0;
    }

    /// <summary>切换静音，返回切换后的状态。</summary>
    public static bool Toggle()
    {
        if (!Ensure())
        {
            return false;
        }

        try
        {
            Guid context = Guid.Empty;
            _endpoint!.SetMute(!Muted, ref context);
            Muted = !Muted;
            return Muted;
        }
        catch (Exception)
        {
            Reset();
            return false;
        }
    }

    private static bool Ensure()
    {
        if (_endpoint is not null)
        {
            return true;
        }

        if (DateTime.UtcNow < _nextRetry)
        {
            return false;
        }

        try
        {
            var enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorComObject();

            // 先试默认录音设备（eMultimedia 角色，比 eCommunications 更普适）
            if (enumerator.GetDefaultAudioEndpoint(1 /* eCapture */, 1 /* eMultimedia */, out var def) == 0 && def is not null)
            {
                _device = def;
                _endpoint = Activate(def);
                _meter = ActivateMeter(def);
            }

            // 默认设备抓不到（常见于默认录音是"立体声混音"/虚拟声卡，或根本没设默认），
            // 退而枚举所有激活的录音端点，挑第一个能拿到的真实麦克风。
            if (_endpoint is null)
            {
                var picked = PickFromActiveCapture(enumerator);
                if (picked is { } p)
                {
                    _device = p.Device;
                    _endpoint = p.Volume;
                    _meter = p.Meter;
                }
            }

            if (_endpoint is null)
            {
                _failCount++;
                // 扫描阶段（前几次失败）用 1 秒快速重试；确认无设备后用 30 秒慢速重试
                _nextRetry = DateTime.UtcNow.AddSeconds(_failCount >= FailThreshold ? 30 : 1);
                return false;
            }

            _failCount = 0;
            return true;
        }
        catch (Exception)
        {
            _failCount++;
            _nextRetry = DateTime.UtcNow.AddSeconds(_failCount >= FailThreshold ? 30 : 1);
            return false;
        }
    }

    /// <summary>从设备对象激活 IAudioEndpointVolume。</summary>
    private static IAudioEndpointVolume? Activate(IMMDevice device)
    {
        try
        {
            Guid iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out object raw) != 0 || raw is null)
            {
                return null;
            }

            return (IAudioEndpointVolume)raw;
        }
        catch (Exception)
        {
            return null;
        }
    }

    /// <summary>枚举所有激活的录音端点，逐个尝试激活，返回第一个成功者。</summary>
    private static (IMMDevice Device, IAudioEndpointVolume Volume, IAudioMeterInformation? Meter)? PickFromActiveCapture(IMMDeviceEnumerator enumerator)
    {
        try
        {
            // DEVICE_STATE_ACTIVE = 1：只枚举正在激活状态的设备
            if (enumerator.EnumAudioEndpoints(1 /* eCapture */, 1 /* DEVICE_STATE_ACTIVE */, out IntPtr collection) != 0 || collection == IntPtr.Zero)
            {
                return null;
            }

            var enumeratorCol = (IMMDeviceCollection)Marshal.GetObjectForIUnknown(collection);
            try
            {
                if (enumeratorCol.GetCount(out uint count) != 0 || count == 0)
                {
                    return null;
                }

                for (uint i = 0; i < count; i++)
                {
                    if (enumeratorCol.Item(i, out var device) != 0 || device is null)
                    {
                        continue;
                    }

                    var vol = Activate(device);
                    if (vol is not null)
                    {
                        return (device, vol, ActivateMeter(device));
                    }
                }
            }
            finally
            {
                Marshal.Release(collection);
            }

            return null;
        }
        catch (Exception)
        {
            return null;
        }
    }
}
