using System.Runtime.InteropServices;

namespace BentoPanel.Services;

/// <summary>
/// 默认播放设备的音量（WASAPI）。读写都是内存级往返，0ms 跟手，可以直接跟着拖动走。
/// 界面上的静音只是"填充降调 + 图标换灰"，音量值本身不动。
/// </summary>
public static class Volume
{
    private static IAudioEndpointVolume? _endpoint;
    private static DateTime _nextRetry = DateTime.MinValue;

    public static bool Available => _endpoint is not null;

    public static int Percent { get; private set; }

    public static bool Muted { get; private set; }

    /// <summary>每秒读一次，跟上音量键/托盘里的改动。</summary>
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
            _endpoint = null;
        }
    }

    public static void Set(int percent, bool muted)
    {
        if (!Ensure())
        {
            return;
        }

        try
        {
            Guid context = Guid.Empty;
            _endpoint!.SetMasterVolumeLevelScalar(Math.Clamp(percent, 0, 100) / 100f, ref context);
            _endpoint.SetMute(muted, ref context);
            Percent = Math.Clamp(percent, 0, 100);
            Muted = muted;
        }
        catch (Exception)
        {
            _endpoint = null;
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
            if (enumerator.GetDefaultAudioEndpoint(0 /* eRender */, 1 /* eMultimedia */, out var device) != 0 || device is null)
            {
                _nextRetry = DateTime.UtcNow.AddSeconds(30);
                return false;
            }

            Guid iid = typeof(IAudioEndpointVolume).GUID;
            if (device.Activate(ref iid, 0x17 /* CLSCTX_ALL */, IntPtr.Zero, out object raw) != 0 || raw is null)
            {
                _nextRetry = DateTime.UtcNow.AddSeconds(30);
                return false;
            }

            _endpoint = (IAudioEndpointVolume)raw;
            return true;
        }
        catch (Exception)
        {
            _nextRetry = DateTime.UtcNow.AddSeconds(30);
            return false;
        }
    }
}
