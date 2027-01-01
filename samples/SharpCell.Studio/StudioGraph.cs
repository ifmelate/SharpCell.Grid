using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Studio;

internal sealed class StudioGraph : UserControl
{
    private const int PageSize = 4;
    private const int CardHeight = 76;
    private const int Gap = 8;
    private static readonly IBrush Ink = Brush.Parse("#152C40");
    private static readonly IBrush Muted = Brush.Parse("#52697D");
    private static readonly IBrush Teal = Brush.Parse("#087F75");
    private static readonly IBrush Outline = Brush.Parse("#CDDAE4");

    private sealed class Visit(Cell cell)
    {
        internal Cell Cell { get; } = cell;
        internal int InputOffset { get; set; }
        internal int DependentOffset { get; set; }
    }

    private readonly Stack<Visit> history = new();
    private readonly Action<Cell> navigate;
    private readonly LayoutGrid grid = new()
    {
        ColumnDefinitions = new("*,54,1.15*,54,*"), RowDefinitions = new("Auto,Auto,Auto,Auto"),
        VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center,
        RowSpacing = 8,
        MinWidth = 668, Margin = new Thickness(22, 16)
    };

    protected override Size MeasureOverride(Size availableSize)
    {
        // A horizontally scrollable grid would otherwise measure long formulas at full width.
        grid.Width = Math.Clamp(availableSize.Width - grid.Margin.Left - grid.Margin.Right, grid.MinWidth, 1080);
        return base.MeasureOverride(availableSize);
    }

    internal StudioGraph(Cell cell, Action<Cell> navigate)
    {
        this.navigate = navigate;
        Background = Brush.Parse("#F5F7FA");
        Content = new ScrollViewer
        {
            Content = grid, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };

        ShowVisit(new Visit(cell));
    }

    private void ShowVisit(Visit visit)
    {
        grid.Children.Clear();
        var cell = visit.Cell;
        var back = new Button
        {
            Content = Label("Back", 13, Ink, true), IsEnabled = history.Count > 0,
            Background = Brushes.White, BorderBrush = Outline, CornerRadius = new CornerRadius(6)
        };
        if (history.TryPeek(out var parent))
            ToolTip.SetTip(back, $"Return to {parent.Cell.Worksheet.Name}!{parent.Cell.Address}");
        back.Click += (_, _) => { if (history.TryPop(out var previous)) ShowVisit(previous); };
        var header = new StackPanel
        {
            Orientation = Orientation.Horizontal, Spacing = 14, Margin = new Thickness(0, 0, 0, 4),
            Children =
            {
                back,
                Label("Dependency graph", 16, Ink, true),
                Label("Trace a connection here or select a card to open its cell.", 13, Muted)
            }
        };
        LayoutGrid.SetColumnSpan(header, 5);
        grid.Children.Add(header);

        void Trace(Cell target)
        {
            history.Push(visit);
            ShowVisit(new Visit(target));
        }

        void Place(Control control, int column, int row)
        {
            LayoutGrid.SetColumn(control, column);
            LayoutGrid.SetRow(control, row + 1);
            grid.Children.Add(control);
        }

        void Side<T>(string title, int column, IReadOnlyList<T> items, Func<T, Control> card)
        {
            var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = Gap };
            var links = new Links(column == 0);
            Place(Label($"{title}   ·   {items.Count}", 13, Muted, true), column, 0);
            Place(stack, column, 1);
            Place(links, column == 0 ? 1 : 3, 1);
            if (items.Count == 0)
            {
                stack.Children.Add(new Border
                {
                    BorderBrush = Outline, BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
                    Height = CardHeight, Padding = new Thickness(14, 0),
                    Child = Label($"No {title.ToLowerInvariant()}", 14, Muted)
                });
                return;
            }

            var offset = 0;
            var previous = new Button { Content = Label("Previous", 12, Ink) };
            var next = new Button { Content = Label("Next", 12, Ink) };
            var page = Label("", 12, Muted);
            void Show(int start)
            {
                offset = start;
                if (column == 0) visit.InputOffset = start;
                else visit.DependentOffset = start;
                stack.Children.Clear();
                var end = Math.Min(start + PageSize, items.Count);
                for (int i = start; i < end; i++) stack.Children.Add(card(items[i]));
                links.Count = end - start;
                links.InvalidateVisual();
                previous.IsEnabled = start > 0;
                next.IsEnabled = end < items.Count;
                page.Text = $"{start + 1}–{end}";
            }
            Show(column == 0 ? visit.InputOffset : visit.DependentOffset);
            if (items.Count <= PageSize) return;
            previous.Click += (_, _) => Show(offset - PageSize);
            next.Click += (_, _) => Show(offset + PageSize);
            Place(new StackPanel
            {
                Orientation = Orientation.Horizontal, Spacing = 6, Children = { previous, page, next }
            }, column, 2);
        }

        Side("Inputs", 0, Audit.Inputs(cell), range =>
        {
            var first = range.Worksheet[range.FirstRow, range.FirstColumn];
            var rows = range.LastRow - range.FirstRow + 1;
            var columns = range.LastColumn - range.FirstColumn + 1;
            return Card(first, Trace, rows == 1 && columns == 1 ? null : range.Address, $"{rows} × {columns}");
        });
        Place(Label("Selected cell", 13, Teal, true), 2, 0);
        var selected = new StackPanel { Spacing = 6 };
        selected.Children.Add(Label($"{cell.Worksheet.Name}!{cell.Address}", 15, Brushes.White, true));
        selected.Children.Add(Label(Value(cell), 24, Brushes.White, true));
        if (cell.Formula is { } formula)
        {
            var expression = Label(formula, 13, Brushes.White);
            expression.TextWrapping = TextWrapping.Wrap;
            expression.MaxLines = 4;
            selected.Children.Add(expression);
        }
        var open = new Button
        {
            Content = Label("Open in sheet", 13, Teal, true), Background = Brushes.White,
            BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(5),
            Margin = new Thickness(0, 6, 0, 0)
        };
        open.Click += (_, _) => navigate(cell);
        selected.Children.Add(open);
        Place(new Border
        {
            Child = selected, Background = Teal, CornerRadius = new CornerRadius(10),
            VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(16)
        }, 2, 1);
        Side("Dependents", 4, cell.Dependents, target => Card(target, Trace));
    }

    private static string Value(Cell cell) => cell.Text.Length == 0 ? "(blank)" : cell.Text;

    private Control Card(Cell cell, Action<Cell> trace, string? range = null, string? size = null)
    {
        var address = $"{cell.Worksheet.Name}!{range ?? cell.Address}";
        var detail = range is null ? Value(cell) : $"Range   ·   {size}";
        var button = new Button
        {
            HorizontalAlignment = HorizontalAlignment.Stretch, VerticalAlignment = VerticalAlignment.Stretch,
            HorizontalContentAlignment = HorizontalAlignment.Stretch, Background = Brushes.White,
            BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(7),
            Padding = new Thickness(10, 4),
            Content = new StackPanel
            {
                Spacing = 4, Children = { Label(address, 14, Teal, true), Label(detail, 15, Ink) }
            }
        };
        if (range is null && cell.Formula is { } formula)
            ((StackPanel)button.Content!).Children.Add(Label(formula, 12, Muted));
        ToolTip.SetTip(button, range is null ? $"{address}\n{cell.Formula ?? detail}" : $"Go to {address} at {cell.Address}");
        button.Click += (_, _) => navigate(cell);
        var follow = new Button
        {
            Content = Label("Trace", 12, Teal, true), Background = Brush.Parse("#E0F3EF"),
            BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(5),
            VerticalAlignment = VerticalAlignment.Center, Padding = new Thickness(8, 6),
            Margin = new Thickness(0, 0, 9, 0)
        };
        ToolTip.SetTip(follow, $"Trace {cell.Worksheet.Name}!{cell.Address}");
        follow.Click += (_, _) => trace(cell);
        LayoutGrid.SetColumn(follow, 1);
        return new Border
        {
            Height = CardHeight, Background = Brushes.White, BorderBrush = Outline,
            BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(8),
            Child = new LayoutGrid { ColumnDefinitions = new("*,Auto"), Children = { button, follow } }
        };
    }

    private static TextBlock Label(string text, int size, IBrush color, bool bold = false)
    {
        var label = new TextBlock
        {
            Text = text, FontSize = size, Foreground = color, TextTrimming = TextTrimming.CharacterEllipsis,
            FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center
        };
        if (text.Length > 20) ToolTip.SetTip(label, text);
        return label;
    }

    private sealed class Links(bool incoming) : Control
    {
        internal int Count { get; set; }
        private static readonly Pen Stroke = new(Teal, 1.5);

        public override void Render(DrawingContext context)
        {
            double mid = Bounds.Height / 2, width = Bounds.Width;
            for (int i = 0; i < Count; i++)
            {
                var delta = i - (Count - 1) / 2.0;
                var outer = mid + delta * (CardHeight + Gap);
                var inner = mid + delta * 16;
                var from = incoming ? outer : inner;
                var to = incoming ? inner : outer;
                var path = new StreamGeometry();
                using (var curve = path.Open())
                {
                    curve.BeginFigure(new Point(0, from), false);
                    curve.CubicBezierTo(new Point(width * .55, from), new Point(width * .45, to),
                        new Point(width - 1, to));
                    curve.EndFigure(false);
                }
                context.DrawGeometry(null, Stroke, path);
                context.DrawEllipse(Teal, null, new Point(2, from), 2.5, 2.5);
                context.DrawLine(Stroke, new Point(width - 7, to - 4), new Point(width - 1, to));
                context.DrawLine(Stroke, new Point(width - 7, to + 4), new Point(width - 1, to));
            }
        }
    }
}
