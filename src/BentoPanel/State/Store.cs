using System.IO;
using System.Text.Json;
using BentoPanel.Board;
using BentoPanel.Services;

namespace BentoPanel.State;

/// <summary>落盘状态：主题、卡片顺序、拖拽后的位置、隐藏的卡、窗口位置。重启后原样复原。</summary>
public sealed class AppState
{
    public string Theme { get; set; } = "fog";

    /// <summary>完整顺序（含隐藏的卡），隐藏的卡重新打开时回到原来的位置。</summary>
    public List<string> Order { get; set; } = [];

    /// <summary>
    /// 拖拽过的卡被钉在这里。没被拖过的卡继续跟着自动排（最矮列优先）。
    /// 之所以要单独记：光靠"顺序"没办法把卡放到指定列 —— 自动排永远往最矮最左的地方塞。
    /// </summary>
    public Dictionary<string, CardPos> Pins { get; set; } = [];

    public List<string> Hidden { get; set; } = [];

    public double? Left { get; set; }

    public double? Top { get; set; }

    public bool Topmost { get; set; } = true;

    /// <summary>毛玻璃主题的透明度（0.4~1.0，越大越不透明）。只有 glass 主题用得到。</summary>
    public double Opacity { get; set; } = 0.62;

    /// <summary>紧凑模式：行高与间距收窄一档。</summary>
    public bool Compact { get; set; }

    /// <summary>天气卡片看的城市。老存档里没有这一项就是 null，回落到深圳福田。</summary>
    [System.Text.Json.Serialization.JsonIgnore(
        Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public WeatherCity? WeatherCity { get; set; }

    public bool IsVisible(string id) => !Hidden.Contains(id);

    public void SetVisible(string id, bool visible)
    {
        if (visible)
        {
            Hidden.RemoveAll(x => x == id);
            if (!Order.Contains(id))
            {
                Order.Add(id);
            }
        }
        else if (!Hidden.Contains(id))
        {
            Hidden.Add(id);
        }
    }

    /// <summary>
    /// 拖拽排序用：只重排"可见卡"占的槽位，隐藏卡在 Order 里的位置不动，
    /// 这样把某张卡关掉再打开，它仍然回到原来的位置。
    /// </summary>
    public void ApplyVisibleOrder(IReadOnlyList<string> visibleOrder)
    {
        var set = visibleOrder.ToHashSet();
        var slots = new List<int>();

        for (int i = 0; i < Order.Count; i++)
        {
            if (set.Contains(Order[i]))
            {
                slots.Add(i);
            }
        }

        if (slots.Count != visibleOrder.Count)
        {
            return;
        }

        for (int i = 0; i < slots.Count; i++)
        {
            Order[slots[i]] = visibleOrder[i];
        }
    }

    /// <summary>把注册表里新增的卡按默认顺序补到末尾，老存档也能读到新卡。</summary>
    public void SyncOrder(IEnumerable<string> defaultOrder)
    {
        foreach (var id in defaultOrder)
        {
            if (!Order.Contains(id))
            {
                Order.Add(id);
            }
        }

        Order.RemoveAll(id => !defaultOrder.Contains(id));
    }
}

public static class Store
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "BentoPanel", "state.json");

    /// <summary>
    /// 进程里唯一那份 AppState。Load 时装上，换城市时要用它落盘 ——
    /// 卡片视图是静态工厂，拿不到窗口实例，又必须把选择存下去，只能从这里拿。
    /// 自检/离屏截图不调 Load，这里就是 null，换城市只改内存不写文件。
    /// </summary>
    public static AppState? Current { get; private set; }

    public static AppState Load()
    {
        AppState? loaded = null;

        try
        {
            if (File.Exists(Path))
            {
                var json = File.ReadAllText(Path);
                loaded = JsonSerializer.Deserialize<AppState>(json, Options);
            }
        }
        catch (Exception)
        {
            // 存档坏了就当第一次运行，别让面板起不来
        }

        Current = loaded ?? new AppState();
        return Current;
    }

    /// <summary>改完 Current 里的字段后调它落盘。没有 Current（自检）就什么也不做。</summary>
    public static void SaveCurrent()
    {
        if (Current is not null)
        {
            Save(Current);
        }
    }

    public static void Save(AppState state)
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, JsonSerializer.Serialize(state, Options));
        }
        catch (Exception)
        {
            // 写不了存档不影响使用
        }
    }
}
