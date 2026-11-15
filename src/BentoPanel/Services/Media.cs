using System.IO;
using System.Windows.Media.Imaging;
using Windows.Media.Control;

namespace BentoPanel.Services;

/// <summary>
/// 系统当前媒体会话。Win10 上有些播放器（尤其网页里的）拿不到封面和进度，
/// 这种情况只显示标题 + 播放/暂停，不报错。
/// </summary>
public static class Media
{
    private static GlobalSystemMediaTransportControlsSessionManager? _manager;
    private static bool _running;
    private static DateTime _lastCoverAt = DateTime.MinValue;

    public static string Title { get; private set; } = string.Empty;

    public static string Artist { get; private set; } = string.Empty;

    public static bool HasSession { get; private set; }

    public static bool Playing { get; private set; }

    public static double Position { get; private set; }

    public static double Duration { get; private set; }

    public static BitmapSource? Cover { get; private set; }

    public static void Start()
    {
        if (_running)
        {
            return;
        }

        _running = true;
        _ = LoopAsync();
    }

    public static async Task ToggleAsync()
    {
        var session = _manager?.GetCurrentSession();
        if (session is null)
        {
            return;
        }

        try
        {
            await session.TryTogglePlayPauseAsync();
        }
        catch (Exception)
        {
            // 有些播放器不允许外部控制，忽略
        }
    }

    public static async Task NextAsync()
    {
        var session = _manager?.GetCurrentSession();
        try
        {
            await session?.TrySkipNextAsync();
        }
        catch (Exception)
        {
            // 同上
        }
    }

    private static async Task LoopAsync()
    {
        while (true)
        {
            try
            {
                _manager ??= await GlobalSystemMediaTransportControlsSessionManager.RequestAsync();
                var session = _manager.GetCurrentSession();

                if (session is null)
                {
                    HasSession = false;
                    Title = string.Empty;
                    Artist = string.Empty;
                    Cover = null;
                    Playing = false;
                    Position = 0;
                    Duration = 0;
                }
                else
                {
                    HasSession = true;

                    var info = session.GetPlaybackInfo();
                    Playing = info?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing;

                    var timeline = session.GetTimelineProperties();
                    if (timeline is not null)
                    {
                        Position = timeline.Position.TotalSeconds;
                        Duration = timeline.EndTime.TotalSeconds;
                    }

                    var props = await session.TryGetMediaPropertiesAsync();
                    if (props is not null)
                    {
                        Title = props.Title ?? string.Empty;
                        Artist = props.Artist ?? string.Empty;

                        // 封面最长 5 秒取一次，避免每轮都去解一张图
                        if (Cover is null || (DateTime.UtcNow - _lastCoverAt).TotalSeconds > 5)
                        {
                            await LoadCoverAsync(props);
                        }
                    }
                }
            }
            catch (Exception)
            {
                HasSession = false;
            }

            await Task.Delay(1500);
        }
    }

    private static async Task LoadCoverAsync(GlobalSystemMediaTransportControlsSessionMediaProperties props)
    {
        try
        {
            var reference = props.Thumbnail;
            if (reference is null)
            {
                return;
            }

            using var stream = await reference.OpenReadAsync();
            if (stream is null || stream.Size == 0)
            {
                return;
            }

            var buffer = new MemoryStream();
            await stream.AsStreamForRead().CopyToAsync(buffer);

            if (buffer.Length == 0)
            {
                return;
            }

            buffer.Position = 0;

            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = buffer;
            image.DecodePixelWidth = 160;
            image.EndInit();
            image.Freeze();

            Cover = image;
            _lastCoverAt = DateTime.UtcNow;
        }
        catch (Exception)
        {
            // 封面失败不影响标题显示
        }
    }
}
