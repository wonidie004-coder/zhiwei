using System.IO;
using System.Text.Json;

namespace BentoPanel.Services;

public sealed class TodoItem
{
    public string Text { get; set; } = string.Empty;

    public bool Done { get; set; }
}

/// <summary>待办：存在 %APPDATA%\BentoPanel\todo.json，跟界面状态分开，删掉也不影响面板启动。</summary>
public static class TodoStore
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true, Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };
    private static List<TodoItem>? _items;
    private static bool _suppressSave;

    public static string Path { get; } = System.IO.Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "BentoPanel", "todo.json");

    public static IReadOnlyList<TodoItem> Items => Raw;

    /// <summary>
    /// 每次增删改都 +1。卡片每秒刷新一次，靠这个数判断"结构变没变"，
    /// 不用每次都比对整张列表 —— 也避开了"删一条又加一条、条数没变但内容全变"的漏判。
    /// </summary>
    public static int Version { get; private set; }

    private static List<TodoItem> Raw => _items ??= Load();

    public static void Add(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 60)
        {
            return;
        }

        Raw.Add(new TodoItem { Text = trimmed });
        Touch();
    }

    public static void Toggle(TodoItem item)
    {
        item.Done = !item.Done;
        Touch();
    }

    public static void Remove(TodoItem item)
    {
        Raw.Remove(item);
        Touch();
    }

    /// <summary>改名：空文字或超长都不落库，返回 false 让界面保持原样。</summary>
    public static bool UpdateText(TodoItem item, string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 60)
        {
            return false;
        }

        if (trimmed == item.Text)
        {
            return true;
        }

        item.Text = trimmed;
        Touch();
        return true;
    }

    /// <summary>撤销删除用：把条目插回原来的位置。</summary>
    public static void Insert(int index, TodoItem item)
    {
        Raw.Insert(Math.Clamp(index, 0, Raw.Count), item);
        Touch();
    }

    /// <summary>条目在列表里的位置（撤销时算回插的位置）。</summary>
    public static int IndexOf(TodoItem item) => Raw.IndexOf(item);

    private static void Touch()
    {
        Version++;
        Save();
    }

    private static List<TodoItem> Load()
    {
        try
        {
            if (File.Exists(Path))
            {
                var list = JsonSerializer.Deserialize<List<TodoItem>>(File.ReadAllText(Path), Options);
                if (list is not null)
                {
                    return list;
                }
            }
        }
        catch (Exception)
        {
            // 文件坏了就当空列表
        }

        return [];
    }

    /// <summary>自检用：只塞内存里的示例，不落盘、不污染用户文件。</summary>
    internal static void SetDemoForTest(params (string Text, bool Done)[] items)
    {
        _items = [.. items.Select(i => new TodoItem { Text = i.Text, Done = i.Done })];
        _suppressSave = true;
        Version++;
    }

    private static void Save()
    {
        if (_suppressSave)
        {
            return;
        }

        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            File.WriteAllText(Path, JsonSerializer.Serialize(Items, Options));
        }
        catch (Exception)
        {
            // 写不了不影响界面
        }
    }
}
