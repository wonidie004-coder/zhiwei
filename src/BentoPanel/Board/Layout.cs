using BentoPanel.Cards;

namespace BentoPanel.Board;

public sealed record Placement(string Id, int Col, int Row, int Cols, int Rows);

/// <summary>拖拽后钉住的位置（0 起始）。</summary>
public sealed class CardPos
{
    public int Col { get; set; }

    public int Row { get; set; }
}

/// <summary>面板密度。紧凑模式只缩行高与间距，卡片内部字号不动，避免内容被挤坏。</summary>
public enum Density
{
    Normal,
    Compact,
}

/// <summary>
/// 版面几何 + 流式回填。
/// 栅格是 6 列的定尺栅格。没有被钉住的卡按"最矮列优先"自动落位；
/// 拖过的卡带一个 (列, 行)，先按它落，其余卡再填剩下的空 —— 这样才能把卡从左列拖到右列。
/// </summary>
public static class Layout
{
    public const int Cols = 6;
    public const double PanelWidth = 760;

    /// <summary>当前密度。切主题不碰它，切换密度后重排一次即可。</summary>
    public static Density Mode { get; set; } = Density.Normal;

    public static double RowHeight => Mode == Density.Compact ? 118 : 124;

    public static double Gap => Mode == Density.Compact ? 8 : 12;

    public static double Padding => Mode == Density.Compact ? 12 : 18;

    public static double ColumnWidth => (PanelWidth - 2 * Padding - (Cols - 1) * Gap) / Cols;

    public static double CardWidth(int cols) => cols * ColumnWidth + (cols - 1) * Gap;

    public static double CardHeight(int rows) => rows * RowHeight + (rows - 1) * Gap;

    public static double PanelHeight(int rows) => 2 * Padding + rows * RowHeight + (rows - 1) * Gap;

    public static double CardLeft(int col) => Padding + col * (ColumnWidth + Gap);

    public static double CardTop(int row) => Padding + row * (RowHeight + Gap);

    /// <summary>屏幕坐标 → 格子。按卡片左上角算，四舍五入到最近的格。</summary>
    public static (int Col, int Row) CellAt(double left, double top, int cols)
    {
        int width = Math.Clamp(cols, 1, Cols);

        int col = (int)Math.Round((left - Padding) / (ColumnWidth + Gap));
        int row = (int)Math.Round((top - Padding) / (RowHeight + Gap));

        return (Math.Clamp(col, 0, Cols - width), Math.Max(0, row));
    }

    /// <summary>
    /// 先钉后填：
    /// 钉住的卡尽量落在 (pin.Col, pin.Row)，被占了就沿着同一列往下顺延；
    /// 其余卡保持原来的"最矮列优先"，但会跳过已经被占的格子（所以会顺手把洞补上）。
    /// </summary>
    public static (Placement[] Placements, int Rows) Pack(
        IEnumerable<CardDefinition> cards,
        IReadOnlyDictionary<string, CardPos>? pins = null)
    {
        var list = cards as CardDefinition[] ?? cards.ToArray();
        var occ = new Occupancy(Cols);
        var result = new Placement[list.Length];
        var placed = new bool[list.Length];

        for (int i = 0; i < list.Length; i++)
        {
            if (pins is null || !pins.TryGetValue(list[i].Id, out var pin))
            {
                continue;
            }

            int w = Math.Clamp(list[i].Cols, 1, Cols);
            int h = Math.Max(1, list[i].Rows);
            int col = Math.Clamp(pin.Col, 0, Cols - w);
            int top = occ.FirstFit(col, w, h, Math.Max(0, pin.Row));

            occ.Occupy(col, top, w, h);
            result[i] = new Placement(list[i].Id, col, top, w, h);
            placed[i] = true;
        }

        for (int i = 0; i < list.Length; i++)
        {
            if (placed[i])
            {
                continue;
            }

            int w = Math.Clamp(list[i].Cols, 1, Cols);
            int h = Math.Max(1, list[i].Rows);

            int bestCol = 0;
            int bestTop = int.MaxValue;

            for (int col = 0; col + w <= Cols; col++)
            {
                int top = occ.FirstFit(col, w, h, 0);

                if (top < bestTop)
                {
                    bestTop = top;
                    bestCol = col;
                }
            }

            occ.Occupy(bestCol, bestTop, w, h);
            result[i] = new Placement(list[i].Id, bestCol, bestTop, w, h);
        }

        int rows = 0;
        foreach (var p in result)
        {
            rows = Math.Max(rows, p.Row + p.Rows);
        }

        return (result, rows);
    }

    /// <summary>占位表：记录每格有没有卡，用来"找空位"和"别叠上去"。</summary>
    private sealed class Occupancy
    {
        private readonly int _cols;
        private readonly List<bool[]> _rows = [];

        internal Occupancy(int cols)
        {
            _cols = cols;
        }

        internal int FirstFit(int col, int width, int height, int from)
        {
            for (int top = Math.Max(0, from); top < from + 512; top++)
            {
                if (Free(col, top, width, height))
                {
                    return top;
                }
            }

            return Math.Max(0, from);
        }

        internal void Occupy(int col, int top, int width, int height)
        {
            for (int r = top; r < top + height; r++)
            {
                var line = Line(r);

                for (int c = col; c < col + width; c++)
                {
                    line[c] = true;
                }
            }
        }

        private bool Free(int col, int top, int width, int height)
        {
            for (int r = top; r < top + height; r++)
            {
                var line = Line(r);

                for (int c = col; c < col + width; c++)
                {
                    if (c >= _cols || line[c])
                    {
                        return false;
                    }
                }
            }

            return true;
        }

        private bool[] Line(int row)
        {
            while (_rows.Count <= row)
            {
                _rows.Add(new bool[_cols]);
            }

            return _rows[row];
        }
    }
}
