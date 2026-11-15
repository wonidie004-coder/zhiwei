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

    private static List<TodoItem> Raw => _items ??= Load();

    public static void Add(string text)
    {
        var trimmed = text.Trim();
        if (trimmed.Length == 0 || trimmed.Length > 60)
        {
            return;
        }

        Raw.Add(new TodoItem { Text = trimmed });
        Save();
    }

    public static void Toggle(TodoItem item)
    {
        item.Done = !item.Done;
        Save();
    }

    public static void Remove(TodoItem item)
    {
        Raw.Remove(item);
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
