using System.IO;
using System.Text.Json;
using BentoPanel.Board;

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

    public static AppState Load()
    {
        try
        {
            if (File.Exists(Path))
            {
                var json = File.ReadAllText(Path);
                var state = JsonSerializer.Deserialize<AppState>(json, Options);
                if (state is not null)
                {
                    return state;
                }
            }
        }
        catch (Exception)
        {
            // 存档坏了就当第一次运行，别让面板起不来
        }

        return new AppState();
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
