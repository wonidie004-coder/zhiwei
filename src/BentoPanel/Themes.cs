using System.Windows;
using System.Windows.Media;

namespace BentoPanel;

/// <summary>
/// 一套实心配色。v3.4 起只有实心底：不读壁纸、不做模糊，对比度永远稳定。
/// 每套只换三样东西——板底、卡片、强调色。
/// </summary>
public sealed record Palette
{
    public required string Key { get; init; }
    public required string Name { get; init; }
    public bool Dark { get; init; }

    /// <summary>板底（窗口底色）。</summary>
    public required Color Board { get; init; }
    /// <summary>卡片填充，不透明。</summary>
    public required Color Card { get; init; }
    public required Color CardHover { get; init; }
    public required Color CardBorder { get; init; }
    public required Color Text { get; init; }
    public required Color Muted { get; init; }
    public required Color Dim { get; init; }
    /// <summary>进度条 / 环形底槽。</summary>
    public required Color Track { get; init; }
    /// <summary>胶囊、图标淡底这类"再低一档的填充"。</summary>
    public required Color Chip { get; init; }
    public required Color Accent { get; init; }
    /// <summary>涨跌色：涨红跌绿（A 股习惯）。</summary>
    public required Color Up { get; init; }
    public required Color Down { get; init; }
}

public static class Themes
{
    private static Color A(byte a, byte r, byte g, byte b) => Color.FromArgb(a, r, g, b);
    private static Color H(string hex) => (Color)ColorConverter.ConvertFromString(hex)!;

    // 数据色不跟主题走，换主题时 CPU 永远是蓝、内存永远是紫
    public static readonly Color DataBlue = H("#0A84FF");
    public static readonly Color DataViolet = H("#7B61FF");
    public static readonly Color DataWarm = H("#FF9F0A");
    public static readonly Color DataGreen = H("#34C759");

    public static readonly Palette[] All =
    [
        new()
        {
            Key = "fog", Name = "雾白",
            Board = H("#EAEDF3"), Card = H("#FFFFFF"), CardHover = H("#FBFBFD"),
            CardBorder = A(0x0B, 0x10, 0x13, 0x1C),
            Text = H("#10131C"), Muted = H("#4E5464"), Dim = H("#7C8394"),
            Track = A(0x1C, 0x10, 0x13, 0x1C), Chip = A(0x1A, 0x78, 0x78, 0x80),
            Accent = H("#0A84FF"), Up = H("#CE3A2A"), Down = H("#1B7F45"),
        },
        new()
        {
            Key = "light", Name = "轻白",
            Board = H("#F2F3F7"), Card = H("#FFFFFF"), CardHover = H("#FBFBFD"),
            CardBorder = A(0x0B, 0x10, 0x13, 0x1C),
            Text = H("#10131C"), Muted = H("#4E5464"), Dim = H("#7C8394"),
            Track = A(0x1C, 0x10, 0x13, 0x1C), Chip = A(0x1A, 0x78, 0x78, 0x80),
            Accent = H("#34C759"), Up = H("#CE3A2A"), Down = H("#1B7F45"),
        },
        new()
        {
            Key = "frost", Name = "霜蓝",
            Board = H("#DCEAF2"), Card = H("#FFFFFF"), CardHover = H("#F8FBFD"),
            CardBorder = A(0x0B, 0x10, 0x22, 0x2A),
            Text = H("#0D1B24"), Muted = H("#46606E"), Dim = H("#7A93A1"),
            Track = A(0x1C, 0x0D, 0x1B, 0x24), Chip = A(0x1A, 0x5A, 0x7A, 0x8A),
            Accent = H("#1B7FA8"), Up = H("#C63A2E"), Down = H("#1B7D63"),
        },
        new()
        {
            Key = "mint", Name = "薄荷",
            Board = H("#EEF6F2"), Card = H("#FFFFFF"), CardHover = H("#F8FCFA"),
            CardBorder = A(0x0B, 0x10, 0x2A, 0x22),
            Text = H("#10251E"), Muted = H("#4C655B"), Dim = H("#7C968B"),
            Track = A(0x1C, 0x10, 0x25, 0x1E), Chip = A(0x1A, 0x60, 0x80, 0x74),
            Accent = H("#1F7A5C"), Up = H("#C63A2E"), Down = H("#1B7D63"),
        },
        new()
        {
            Key = "dune", Name = "沙丘",
            Board = H("#F8F3EB"), Card = H("#FFFDF8"), CardHover = H("#FFFEFB"),
            CardBorder = A(0x0B, 0x2A, 0x22, 0x18),
            Text = H("#2A2318"), Muted = H("#6B5C46"), Dim = H("#9A8A72"),
            Track = A(0x1C, 0x2A, 0x23, 0x18), Chip = A(0x1A, 0x8A, 0x74, 0x58),
            Accent = H("#B07A3C"), Up = H("#C63A2E"), Down = H("#1B7D63"),
        },
        new()
        {
            Key = "peach", Name = "蜜桃",
            Board = H("#FDF1EE"), Card = H("#FFFFFF"), CardHover = H("#FFFCFB"),
            CardBorder = A(0x0B, 0x2E, 0x1B, 0x18),
            Text = H("#2E1B18"), Muted = H("#75564F"), Dim = H("#A2877F"),
            Track = A(0x1C, 0x2E, 0x1B, 0x18), Chip = A(0x1A, 0x9A, 0x76, 0x6E),
            Accent = H("#E0653F"), Up = H("#C63A2E"), Down = H("#1B7D63"),
        },
        new()
        {
            Key = "mono", Name = "单色",
            Board = H("#E9EAEE"), Card = H("#FFFFFF"), CardHover = H("#FAFAFB"),
            CardBorder = A(0x0B, 0x10, 0x13, 0x1C),
            Text = H("#10131C"), Muted = H("#52575F"), Dim = H("#82878F"),
            Track = A(0x1C, 0x10, 0x13, 0x1C), Chip = A(0x1A, 0x78, 0x78, 0x80),
            Accent = H("#D93A2B"), Up = H("#D93A2B"), Down = H("#5C6270"),
        },
        new()
        {
            Key = "graphite", Name = "石墨", Dark = true,
            Board = H("#141416"), Card = H("#1C1C1F"), CardHover = H("#232327"),
            CardBorder = A(0x1A, 0xFF, 0xFF, 0xFF),
            Text = H("#F0F0F2"), Muted = H("#A6A6AE"), Dim = H("#7C7C86"),
            Track = A(0x24, 0xFF, 0xFF, 0xFF), Chip = A(0x1E, 0xFF, 0xFF, 0xFF),
            Accent = H("#EDEDED"), Up = H("#FF6B5E"), Down = H("#3DD68C"),
        },
        new()
        {
            Key = "ink", Name = "墨蓝", Dark = true,
            Board = H("#0D1420"), Card = H("#131C2B"), CardHover = H("#182335"),
            CardBorder = A(0x1A, 0xFF, 0xFF, 0xFF),
            Text = H("#E8EDF5"), Muted = H("#93A3BC"), Dim = H("#6E7F99"),
            Track = A(0x24, 0xFF, 0xFF, 0xFF), Chip = A(0x1E, 0xFF, 0xFF, 0xFF),
            Accent = H("#D4A24C"), Up = H("#FF6B5E"), Down = H("#3DD68C"),
        },
        new()
        {
            Key = "night", Name = "极夜", Dark = true,
            Board = H("#0A0C12"), Card = H("#131620"), CardHover = H("#191D28"),
            CardBorder = A(0x1A, 0xFF, 0xFF, 0xFF),
            Text = H("#EEF1F7"), Muted = H("#9AA3B6"), Dim = H("#6F788C"),
            Track = A(0x24, 0xFF, 0xFF, 0xFF), Chip = A(0x1E, 0xFF, 0xFF, 0xFF),
            Accent = H("#30D158"), Up = H("#FF6B5E"), Down = H("#3DD68C"),
        },
        new()
        {
            // 透明主题：板底深色半透明，桌面壁纸的"颜色"透进来，但不透文字细节。
            // 窗口 AllowsTransparency=True、没有 DWM 模糊，纯靠 alpha 做毛玻璃观感。
            // Board 82% 不透明：卡片间隙能透出壁纸色温（毛玻璃的通透感），
            // 但卡片本身 95% 实心挡住桌面文字穿透。
            Key = "glass", Name = "毛玻璃", Dark = true,
            Board = A(0xD1, 0x0A, 0x0C, 0x12), Card = A(0xF2, 0x1A, 0x1C, 0x22),
            CardHover = A(0xF7, 0x22, 0x24, 0x2B),
            CardBorder = A(0x3D, 0xFF, 0xFF, 0xFF),
            Text = H("#F2F3F7"), Muted = H("#AEB4C0"), Dim = H("#838B9A"),
            Track = A(0x30, 0xFF, 0xFF, 0xFF), Chip = A(0x28, 0xFF, 0xFF, 0xFF),
            Accent = H("#4DA3FF"), Up = H("#FF6B5E"), Down = H("#3DD68C"),
        },
    ];

    public static readonly string[] Keys = [.. All.Select(p => p.Key)];

    public static Palette Get(string? key) =>
        All.FirstOrDefault(p => p.Key == key) ?? All[0];

    public static Palette Current { get; private set; } = All[0];

    /// <summary>glass 主题当前的透明度（0.4~1.0）。非 glass 主题返回 1。</summary>
    public static double GlassOpacity { get; private set; } = 0.62;

    /// <summary>毛玻璃透明度的下限：低于 0.4 板底几乎全透明，文字看不清，所以夹在这里。</summary>
    public const double MinGlassOpacity = 0.4;

    /// <summary>毛玻璃透明度的上限。</summary>
    public const double MaxGlassOpacity = 1.0;

    /// <summary>glass 主题下动态改板底透明度。别的主题是实心，调了没意义，直接忽略。</summary>
    public static void SetGlassOpacity(double opacity)
    {
        GlassOpacity = Math.Clamp(opacity, MinGlassOpacity, MaxGlassOpacity);

        if (Current.Key != "glass")
        {
            return;
        }

        var p = Current;
        byte a = (byte)Math.Round(GlassOpacity * 255);
        Application.Current.Resources["BoardBrush"] = F(new SolidColorBrush(
            Color.FromArgb(a, p.Board.R, p.Board.G, p.Board.B)));
    }

    /// <summary>只替换 Application.Resources 里的画刷，靠 DynamicResource 自动刷新，切主题不重启。</summary>
    public static void Apply(string? key)
    {
        var p = Get(key);
        var r = Application.Current.Resources;

        // 板底：glass 主题用当前透明度动态算 alpha，其余主题直接用 Palette 里的实心/半透明色
        if (p.Key == "glass")
        {
            byte ba = (byte)Math.Round(GlassOpacity * 255);
            r["BoardBrush"] = F(new SolidColorBrush(Color.FromArgb(ba, p.Board.R, p.Board.G, p.Board.B)));
        }
        else
        {
            r["BoardBrush"] = F(new SolidColorBrush(p.Board));
        }

        r["CardBrush"] = F(new SolidColorBrush(p.Card));
        r["CardHoverBrush"] = F(new SolidColorBrush(p.CardHover));
        r["CardBorderBrush"] = F(new SolidColorBrush(p.CardBorder));
        r["TextBrush"] = F(new SolidColorBrush(p.Text));
        r["MutedBrush"] = F(new SolidColorBrush(p.Muted));
        r["DimBrush"] = F(new SolidColorBrush(p.Dim));
        r["TrackBrush"] = F(new SolidColorBrush(p.Track));
        r["ChipBrush"] = F(new SolidColorBrush(p.Chip));
        r["AccentBrush"] = F(new SolidColorBrush(p.Accent));
        r["UpBrush"] = F(new SolidColorBrush(p.Up));
        r["DownBrush"] = F(new SolidColorBrush(p.Down));

        r["DataBlueBrush"] = F(new SolidColorBrush(DataBlue));
        r["DataVioletBrush"] = F(new SolidColorBrush(DataViolet));
        r["DataWarmBrush"] = F(new SolidColorBrush(DataWarm));
        r["DataGreenBrush"] = F(new SolidColorBrush(DataGreen));

        // 图标淡底：11% 的同色，靠"图标色 + 一层自己的淡影"做出按钮体积感
        r["TintBlueBrush"] = F(Tint(DataBlue, p.Dark ? 0.18 : 0.11));
        r["TintVioletBrush"] = F(Tint(DataViolet, p.Dark ? 0.18 : 0.11));
        r["TintWarmBrush"] = F(Tint(DataWarm, p.Dark ? 0.18 : 0.11));
        r["TintGreenBrush"] = F(Tint(DataGreen, p.Dark ? 0.18 : 0.11));
        r["TintInkBrush"] = F(new SolidColorBrush(Color.FromArgb(p.Dark ? (byte)0x1E : (byte)0x14,
            p.Text.R, p.Text.G, p.Text.B)));

        // 控制中心横条：轨道只比浮层面深一档，白色填充才跳得出来（原来 23% 太深，整条像块灰砖）
        r["SliderTrackBrush"] = F(new SolidColorBrush(p.Dark
            ? Color.FromArgb(0x1F, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x16, 0x3C, 0x3C, 0x43)));
        r["SliderFillBrush"] = F(new SolidColorBrush(p.Dark ? H("#E6E7EC") : Colors.White));

        // ── 浮层 / 菜单 ────────────────────────────────────────
        // 浮层面：比卡片再低一档，这样白色的滑块填充才看得出来（纯白浮层会让 14% 的填充彻底消失）
        // 透明主题下浮层也半透明，但比板底更实一档（+0.25），否则点开跟背景糊在一起、文字看不清
        r["SunkenBrush"] = F(new SolidColorBrush(p.Key == "glass"
            ? Color.FromArgb((byte)Math.Round(Math.Clamp(GlassOpacity + 0.25, 0.65, 0.95) * 255), 0x16, 0x18, 0x1E)
            : p.Dark ? H("#15171D") : H("#F1F3F7")));

        // 菜单：亮色下跟卡片同色，暗色下要比卡片亮一档，否则跟背景糊在一起
        r["MenuBgBrush"] = F(new SolidColorBrush(p.Key == "glass"
            ? Color.FromArgb((byte)Math.Round(Math.Clamp(GlassOpacity + 0.28, 0.68, 0.96) * 255), 0x20, 0x22, 0x29)
            : p.Dark ? H("#22252C") : Colors.White));
        r["MenuHoverBrush"] = F(new SolidColorBrush(p.Dark
            ? Color.FromArgb(0x14, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x0E, 0x10, 0x13, 0x1C)));
        r["MenuLineBrush"] = F(new SolidColorBrush(p.Dark
            ? Color.FromArgb(0x18, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x13, 0x10, 0x13, 0x1C)));

        // 勾选位：蓝色对勾；退出一类破坏性动作用红
        r["CheckBrush"] = F(new SolidColorBrush(p.Dark ? H("#4DA3FF") : H("#0A84FF")));
        r["DangerBrush"] = F(new SolidColorBrush(p.Dark ? H("#FF6B5E") : H("#CE3A2A")));

        // 卡片管理的开关
        r["ToggleOnBrush"] = F(new SolidColorBrush(DataGreen));
        r["ToggleOffBrush"] = F(new SolidColorBrush(p.Dark
            ? Color.FromArgb(0x3D, 0xFF, 0xFF, 0xFF)
            : Color.FromArgb(0x38, 0x3C, 0x3C, 0x43)));

        Current = p;
    }

    private static SolidColorBrush Tint(Color c, double alpha) =>
        new(Color.FromArgb((byte)Math.Round(alpha * 255), c.R, c.G, c.B));

    private static Brush F(Brush b)
    {
        b.Freeze();
        return b;
    }
}
