using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using BentoPanel.Controls;
using BentoPanel.Services;

namespace BentoPanel.Cards;

/// <summary>
/// 待办清单浮层：加、删、勾、看已完成，全在这一块里完成，不用来回开窗。
/// 内容宽 280（外壳 312 = 280 + 两侧内边距 16），跟换城市浮层同一套规格。
/// </summary>
internal static class TodoEditor
{
    private const double ContentWidth = 280;
    private const double ListMaxHeight = 196;

    public static FrameworkElement Build(Action onChanged)
    {
        var root = new StackPanel { Width = ContentWidth };

        var count = new TextBlock
        {
            FontSize = 10.5,
            VerticalAlignment = VerticalAlignment.Center,
            Margin = new Thickness(6, 0, 0, 0),
        };
        count.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var head = new Grid { Margin = new Thickness(1, 0, 0, 10) };
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        head.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

        var title = new TextBlock { Text = "待办清单", FontSize = 13, FontWeight = FontWeights.Medium };
        title.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

        var close = new Border
        {
            Width = 22,
            Height = 22,
            CornerRadius = new CornerRadius(6),
            Background = Brushes.Transparent,
            VerticalAlignment = VerticalAlignment.Center,
            Cursor = Cursors.Hand,
            Child = CityPicker.Cross(10),
        };
        close.MouseEnter += (_, _) => close.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
        close.MouseLeave += (_, _) => close.Background = Brushes.Transparent;
        close.MouseLeftButtonDown += (_, e) => e.Handled = true;
        close.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            Overlay.Current?.Hide();
        };

        Grid.SetColumn(count, 1);
        Grid.SetColumn(close, 2);
        head.Children.Add(title);
        head.Children.Add(count);
        head.Children.Add(close);
        root.Children.Add(head);

        var list = new StackPanel();
        var scroller = new ScrollViewer
        {
            MaxHeight = ListMaxHeight,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Focusable = false,
            Content = list,
        };
        root.Children.Add(scroller);

        var empty = Kit.Sub("还没有待办，下面加一条");
        empty.Margin = new Thickness(1, 2, 0, 2);
        root.Children.Add(empty);

        // 分隔线 + 常驻输入：加完一条可以接着加，不用再点一次 +
        var divider = new Border { Height = 1, Margin = new Thickness(0, 12, 0, 10) };
        divider.SetResourceReference(Border.BackgroundProperty, "TrackBrush");
        root.Children.Add(divider);

        var plus = new Icon(IconKind.Plus, 11, "DimBrush") { VerticalAlignment = VerticalAlignment.Center };

        var placeholder = new TextBlock
        {
            Text = "添加一条，回车确认",
            FontSize = 11.5,
            Margin = new Thickness(7, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
            IsHitTestVisible = false,
        };
        placeholder.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

        var input = new TextBox
        {
            FontSize = 11.5,
            MaxLength = 60,
            Padding = new Thickness(0),
            BorderThickness = new Thickness(0),
            Background = Brushes.Transparent,
            Margin = new Thickness(6, 0, 0, 0),
            VerticalAlignment = VerticalAlignment.Center,
        };
        input.SetResourceReference(Control.ForegroundProperty, "TextBrush");

        var addRow = new Grid { Height = 22 };
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        addRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        Grid.SetColumn(input, 1);
        Grid.SetColumn(placeholder, 1);
        addRow.Children.Add(plus);
        addRow.Children.Add(input);
        addRow.Children.Add(placeholder);
        root.Children.Add(addRow);

        var hint = Kit.Sub("Enter 连续添加 · Esc 收起浮层", 10);
        hint.Margin = new Thickness(1, 6, 0, 0);
        root.Children.Add(hint);

        // ── 状态 ──
        bool doneOpen = false;

        void Render()
        {
            var items = TodoStore.Items;
            var done = items.Where(i => i.Done).ToList();

            list.Children.Clear();

            foreach (var item in items.Where(i => !i.Done))
            {
                list.Children.Add(Row(item, false));
            }

            if (done.Count > 0)
            {
                list.Children.Add(DoneGroup(done.Count));
            }

            if (doneOpen)
            {
                foreach (var item in done)
                {
                    list.Children.Add(Row(item, true));
                }
            }

            empty.Visibility = items.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            count.Text = items.Count == 0 ? string.Empty : $"{done.Count}/{items.Count}";
        }

        Border DoneGroup(int n)
        {
            var arrow = Arrow(doneOpen);

            var label = new TextBlock
            {
                Text = $"已完成 {n}",
                FontSize = 10.5,
                Margin = new Thickness(5, 0, 0, 0),
                VerticalAlignment = VerticalAlignment.Center,
            };
            label.SetResourceReference(TextBlock.ForegroundProperty, "DimBrush");

            var line = new StackPanel
            {
                Orientation = Orientation.Horizontal,
                VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(1, 0, 0, 0),
            };
            line.Children.Add(arrow);
            line.Children.Add(label);

            var group = new Border
            {
                Height = 22,
                CornerRadius = new CornerRadius(6),
                Background = Brushes.Transparent,
                Cursor = Cursors.Hand,
                Child = line,
                Margin = new Thickness(0, 4, 0, 0),
            };

            group.MouseEnter += (_, _) => group.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
            group.MouseLeave += (_, _) => group.Background = Brushes.Transparent;
            group.MouseLeftButtonDown += (_, e) => e.Handled = true;
            group.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                doneOpen = !doneOpen;
                Render();
            };

            return group;
        }

        Grid Row(TodoItem item, bool isDone)
        {
            var box = new Border
            {
                Width = 15,
                Height = 15,
                CornerRadius = new CornerRadius(5),
                BorderThickness = new Thickness(1.5),
                VerticalAlignment = VerticalAlignment.Center,
            };
            box.SetResourceReference(Border.BorderBrushProperty, "TrackBrush");
            box.SetResourceReference(Border.BackgroundProperty, isDone ? "TintGreenBrush" : "ChipBrush");

            var tick = new Icon(IconKind.Check, 9) { Visibility = isDone ? Visibility.Visible : Visibility.Collapsed };
            tick.SetResourceReference(Icon.ForegroundProperty, "DataGreenBrush");
            box.Child = tick;

            var text = new TextBlock
            {
                Text = item.Text,
                FontSize = 11.5,
                Margin = new Thickness(9, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center,
                TextTrimming = TextTrimming.CharacterEllipsis,
                TextDecorations = isDone ? TextDecorations.Strikethrough : null,
                Opacity = isDone ? 0.55 : 1.0,
            };
            text.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");

            var cross = CityPicker.Cross(9);
            var del = new Border
            {
                Width = 20,
                Height = 20,
                CornerRadius = new CornerRadius(5),
                Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                Cursor = Cursors.Hand,
                Child = cross,
            };
            del.MouseEnter += (_, _) =>
            {
                del.SetResourceReference(Border.BackgroundProperty, "ChipBrush");
                cross.SetResourceReference(Shape.StrokeProperty, "DangerBrush");
            };
            del.MouseLeave += (_, _) =>
            {
                del.Background = Brushes.Transparent;
                cross.SetResourceReference(Shape.StrokeProperty, "DimBrush");
            };
            del.MouseLeftButtonDown += (_, e) => e.Handled = true;
            del.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                TodoStore.Remove(item);
                Render();
                onChanged();
            };

            var row = new Grid { Height = 24, Background = Brushes.Transparent };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Grid.SetColumn(text, 1);
            Grid.SetColumn(del, 2);
            row.Children.Add(box);
            row.Children.Add(text);
            row.Children.Add(del);

            row.MouseEnter += (_, _) => row.SetResourceReference(Panel.BackgroundProperty, "ChipBrush");
            row.MouseLeave += (_, _) => row.Background = Brushes.Transparent;
            row.MouseLeftButtonDown += (_, e) => e.Handled = true;
            row.MouseLeftButtonUp += (_, e) =>
            {
                e.Handled = true;
                TodoStore.Toggle(item);
                Render();
                onChanged();
            };

            return row;
        }

        void Submit()
        {
            var text = input.Text?.Trim();
            if (string.IsNullOrEmpty(text))
            {
                return;
            }

            TodoStore.Add(text);
            input.Clear();
            Render();
            onChanged();
            input.Focus();
        }

        input.TextChanged += (_, _) =>
        {
            placeholder.Visibility = input.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
        };

        input.PreviewKeyDown += (_, e) =>
        {
            if (e.Key == Key.Enter)
            {
                e.Handled = true;
                Submit();
            }
            else if (e.Key == Key.Escape)
            {
                e.Handled = true;
                Overlay.Current?.Hide();
            }
        };

        input.Loaded += (_, _) => input.Focus();

        Render();
        return root;
    }

    /// <summary>折叠组的三角：收起时朝右，展开时朝下。坐标按最终像素画，不做缩放。</summary>
    private static Path Arrow(bool open)
    {
        var arrow = new Path
        {
            Data = Geometry.Parse(open ? "M1 2.2L3.5 4.7L6 2.2" : "M2.2 1L4.7 3.5L2.2 6"),
            StrokeThickness = 1.15,
            StrokeStartLineCap = PenLineCap.Round,
            StrokeEndLineCap = PenLineCap.Round,
            StrokeLineJoin = PenLineJoin.Round,
            Stretch = Stretch.None,
            Width = 7,
            Height = 6,
            VerticalAlignment = VerticalAlignment.Center,
            SnapsToDevicePixels = true,
        };
        arrow.SetResourceReference(Shape.StrokeProperty, "DimBrush");
        return arrow;
    }
}
