using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LayoutGrid = Avalonia.Controls.Grid;
#if SHARPCELL_PREVIEW
using SharpCell.Testing;
#endif

namespace SharpCell.Studio;

internal sealed class StudioComparison : UserControl
{
    private sealed record Change(string Sheet, string Address, string Kind, CellValue Before, CellValue After,
        string? BeforeFormula, string? AfterFormula, IReadOnlyList<string> Sources)
    {
        public string Location => $"{Sheet}!{Address}";
    }

    private const int PageSize = 20;
    private static readonly IBrush Ink = Brush.Parse("#152C40");
    private static readonly IBrush Muted = Brush.Parse("#52697D");
    private static readonly IBrush Teal = Brush.Parse("#087F75");
    private static readonly IBrush Line = Brush.Parse("#D9E3EB");
    private readonly Workbook book;
    private readonly Action<Cell> navigate;
    private readonly StackPanel body = new() { Margin = new(22, 16), Spacing = 12 };
    private readonly ScrollViewer scroll = new();
    private Workbook? earlier;
    private string file = "";

    private readonly Workbook opening;
    private readonly Action? pick;
    private readonly Action? export;
    internal Workbook Baseline => earlier ?? opening;

    internal void EnsureBaseline()
    {
        if (earlier is null) ShowComparison(opening, "Since opening");
    }

    internal StudioComparison(Workbook book, Action<Cell> navigate, Action? pick = null, Action? export = null)
    {
        this.book = book;
        opening = book.Clone();
        this.pick = pick;
        this.export = export;
        this.navigate = navigate;
        Background = Brush.Parse("#F5F7FA");
        scroll.Content = body;
        Content = scroll;

    }

    internal void InvalidateResults()
    {
        if (earlier is not { } previous) return;
        Reset();
        body.Children.Add(Label("The current workbook changed. Refresh to see the latest differences.", 14, Muted));
        body.Children.Add(Command("Refresh comparison", () => ShowComparison(previous, file), true));
    }

    private void Reset()
    {
        scroll.Offset = default;
        body.Children.Clear();
        var controls = new WrapPanel { ItemSpacing = 8, LineSpacing = 4 };
        controls.Children.Add(Command("Since opening", () => ShowComparison(opening, "Since opening"), earlier == opening));
        if (pick != null) controls.Children.Add(Command("Earlier file…", pick, earlier != opening));
        if (export != null) controls.Children.Add(Command("Export changes…", export));
        body.Children.Add(controls);
        controls.Children.Add(Label($"  {file}   →   Current workbook", 14, Muted));
    }

    internal void ShowComparison(Workbook earlier, string fileName)
    {
        var changes = Compare(earlier, book);
        this.earlier = earlier;
        file = fileName;
        Reset();
        if (changes.Count == 0)
        {
            body.Children.Add(Card(Label("No cell changes found.", 14, Teal, true)));
            return;
        }

        var locations = changes.ToDictionary(c => c.Location, StringComparer.OrdinalIgnoreCase);
        var counts = changes.SelectMany(c => c.Sources).GroupBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.Count(), StringComparer.OrdinalIgnoreCase);
        var filters = new WrapPanel();
        var rows = new StackPanel { Spacing = 4 };
        body.Children.Add(filters);
        body.Children.Add(rows);
        var groups = new Dictionary<string, List<Change>> { ["All"] = changes };
        foreach (var kind in new[] { "Input", "Formula", "Result" })
            groups[kind + "s"] = changes.Where(c => c.Kind == kind).ToList();

        void Show(string filter, int start)
        {
            scroll.Offset = default;
            filters.Children.Clear();
            rows.Children.Clear();
            foreach (var (name, group) in groups)
            {
                var tab = Command($"{name}   {group.Count:N0}", () => Show(name, 0), name == filter);
                tab.IsEnabled = group.Count > 0;
                filters.Children.Add(tab);
            }

            var items = groups[filter];
            var end = Math.Min(start + PageSize, items.Count);
            if (items.Count > PageSize)
            {
                var page = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
                if (start > 0) page.Children.Add(Command("Previous", () => Show(filter, start - PageSize)));
                page.Children.Add(Label($"{start + 1:N0}–{end:N0} of {items.Count:N0}", 13, Muted));
                if (end < items.Count) page.Children.Add(Command("Next", () => Show(filter, end)));
                rows.Children.Add(page);
            }

            var headings = Columns(Label("Cell", 12, Muted, true), Label("Before", 12, Muted, true),
                Label("After", 12, Muted, true));
            headings.Margin = new(15, 0);
            rows.Children.Add(headings);
            for (int i = start; i < end; i++)
            {
                var change = items[i];
                var address = new StackPanel { Spacing = 3 };
                address.Children.Add(new WrapPanel { ItemSpacing = 6, Children = { Link(change), Label(change.Kind, 12, Muted, true) } });
                if (counts.TryGetValue(change.Location, out var linked))
                    address.Children.Add(Label($"Linked results   ·   {linked}", 12, Muted));
                var card = new StackPanel { Spacing = 3 };
                card.Children.Add(Columns(address, Snapshot("Before", change.Before, change.BeforeFormula),
                    Snapshot("After", change.After, change.AfterFormula, change)));
                if (change.Sources.Count > 0)
                {
                    var sources = new WrapPanel();
                    sources.Children.Add(Label("Possible upstream edits   ", 13, Muted));
                    void ShowSources(int offset)
                    {
                        var last = Math.Min(offset + 6, change.Sources.Count);
                        for (var j = offset; j < last; j++)
                            sources.Children.Add(Link(locations[change.Sources[j]]));
                        if (last == change.Sources.Count) return;
                        var more = Command($"+{change.Sources.Count - last:N0} more", () =>
                        {
                            sources.Children.RemoveAt(sources.Children.Count - 1);
                            ShowSources(last);
                        });
                        sources.Children.Add(more);
                    }
                    ShowSources(0);
                    sources.Margin = new(0, 4, 0, 0);
                    card.Children.Add(sources);
                }
                rows.Children.Add(Card(card));
            }
        }
        Show("All", 0);
    }

    private Control Link(Change change)
    {
        if (!book.TryGetSheet(change.Sheet, out var sheet))
            return new StackPanel { Children = { Label(change.Location, 13, Ink, true), Label("Sheet removed", 12, Muted) } };
        var button = Command(change.Location, () => navigate(sheet![change.Address]));
        ToolTip.SetTip(button, $"Open {change.Location}");
        return button;
    }

    private static Control Snapshot(string title, CellValue value, string? formula, Change? change = null)
    {
        var panel = new StackPanel { Spacing = 2 };
        void Add(string text, IBrush color, bool bold)
        {
            var label = new SelectableTextBlock
            {
                Text = text, Foreground = color, FontSize = 14, TextWrapping = TextWrapping.Wrap,
                FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal
            };
            AutomationProperties.SetName(label, $"{title} {text}");
            panel.Children.Add(label);
        }
        var changed = change != null && change.BeforeFormula != formula;
        if (formula != null) Add(formula, changed ? Teal : Muted, changed);
        Add(value.Kind switch
        {
            CellValueKind.Empty => "Empty cell",
            CellValueKind.Text when value.AsText().Length > 0 => value.AsText(),
            _ => value.ToString()
        }, Ink, true);
        if (change != null && value.Kind == CellValueKind.Number && change.Before.Kind == CellValueKind.Number)
        {
            var delta = value.AsNumber() - change.Before.AsNumber();
            if (delta != 0) Add(FormattableString.Invariant($"Δ {(delta > 0 ? "+" : "")}{delta:G12}"), Teal, true);
        }
        else Add(value.Kind.ToString(), Muted, false);
        return panel;
    }

    private static LayoutGrid Columns(Control location, Control before, Control after)
    {
        LayoutGrid.SetColumn(before, 1);
        LayoutGrid.SetColumn(after, 2);
        return new LayoutGrid
        {
            ColumnDefinitions = new("1*,1.4*,1.4*"), ColumnSpacing = 18,
            Children = { location, before, after }
        };
    }

    private static Border Card(Control child) => new()
    {
        Child = child, Background = Brushes.White, BorderBrush = Line, BorderThickness = new(1),
        CornerRadius = new(9), Padding = new(14, 7)
    };

    private static TextBlock Label(string text, double size, IBrush color, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center
    };

    private static Button Command(string name, Action action, bool active = false)
    {
        var button = new Button
        {
            Content = name, Padding = new(10, 6), Margin = new(0, 0, 6, 2), CornerRadius = new(6),
            Background = active ? Teal : Brushes.White, Foreground = active ? Brushes.White : Teal,
            BorderBrush = active ? Teal : Line, BorderThickness = new(1), FontWeight = FontWeight.SemiBold,
            FontSize = 13
        };
        button.Click += (_, _) => action();
        return button;
    }

#if SHARPCELL_PREVIEW
    private static List<Change> Compare(Workbook earlier, Workbook current) =>
        WorkbookDiff.Compare(earlier, current).Select(c => new Change(c.Sheet, c.Address, c.Kind.ToString(),
            c.Before, c.After, c.BeforeFormula, c.AfterFormula, c.Sources)).ToList();
#else
    // Stable SharpCell has no WorkbookDiff. Walk each version separately to avoid joining unrelated paths.
    private static List<Change> Compare(Workbook earlier, Workbook current)
    {
        var changes = new List<Change>();
        var anchors = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sources = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var sheet in earlier.Sheets.Concat(current.Sheets).DistinctBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            earlier.TryGetSheet(sheet.Name, out var a);
            current.TryGetSheet(sheet.Name, out var b);
            foreach (var (row, column) in Positions(a).Union(Positions(b)).Order())
            {
                var left = a?[row, column];
                var right = b?[row, column];
                var before = left?.Value ?? CellValue.Empty;
                var after = right?.Value ?? CellValue.Empty;
                var formula = left?.Formula != right?.Formula;
                var oldAnchor = Anchor(left);
                var newAnchor = Anchor(right);
                bool oldSpill = oldAnchor != null, newSpill = newAnchor != null;
                if (!formula && before == after && oldSpill == newSpill) continue;
                if (oldAnchor != null) anchors.Add(oldAnchor.ToString());
                if (newAnchor != null) anchors.Add(newAnchor.ToString());
                var input = left?.Formula == null && !oldSpill && before != CellValue.Empty ||
                            right?.Formula == null && !newSpill && after != CellValue.Empty;
                var cell = (right ?? left)!;
                var links = new List<string>();
                var change = new Change(cell.Worksheet.Name, cell.Address, formula ? "Formula" : input ? "Input" : "Result",
                    before, after, left?.Formula, right?.Formula, links);
                changes.Add(change);
                if (change.Kind == "Result") sources.Add(change.Location, links);
            }
        }

        if (sources.Count == 0) return changes;
        anchors.ExceptWith(changes.Select(c => c.Location));
        foreach (var edit in changes.Where(c => c.Kind != "Result"))
        foreach (var workbook in new[] { earlier, current })
        {
            if (!workbook.TryGetSheet(edit.Sheet, out var sheet)) continue;
            var pending = new Queue<(Cell Cell, bool SpillOnly)>();
            pending.Enqueue((sheet![edit.Address], edit.Before == edit.After));
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { edit.Location };
            while (pending.TryDequeue(out var node))
            foreach (var reader in node.Cell.Dependents)
            {
                if (node.SpillOnly && reader.Formula != null) continue;
                var key = reader.ToString();
                if (!seen.Add(key)) continue;
                if (sources.TryGetValue(key, out var links))
                {
                    if (links.Count == 0 || links[^1] != edit.Location) links.Add(edit.Location);
                    pending.Enqueue((reader, false));
                }
                else if (anchors.Contains(key))
                    pending.Enqueue((reader, true));
            }
        }
        return changes;

        static IEnumerable<(int, int)> Positions(Worksheet? sheet) =>
            sheet?.Cells.Select(c => (c.Row, c.Column)) ?? [];
        static Cell? Anchor(Cell? cell) => cell is { Formula: null } && Audit.Inputs(cell) is [var area]
            ? area.Worksheet[area.FirstRow, area.FirstColumn] : null;
    }
#endif
}
