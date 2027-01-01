using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Studio;

internal sealed class StudioErrors : UserControl
{
    internal sealed record Step(Cell Cell, int Depth, string Status)
    {
        internal string Location => $"{Cell.Worksheet.Name}!{Cell.Address}";
    }

    // Precedents are reads, not proof of propagation (e.g. IFERROR can handle a read).
    internal static IReadOnlyList<Step> Trace(Cell start, int scanLimit = 50000)
    {
        const int maxSteps = 80;
        var steps = new List<Step>();
        var path = new HashSet<(Worksheet, string)>();
        var seen = new HashSet<(Worksheet, string)>();
        if (start.Value.IsError) Visit(start, 0);
        return steps;

        void Visit(Cell cell, int depth)
        {
            var key = (cell.Worksheet, cell.Address);
            if (!seen.Add(key))
            {
                steps.Add(new(cell, depth, path.Contains(key) ? "Cycle" : "Already shown"));
                return;
            }

            var index = steps.Count;
            steps.Add(new(cell, depth, "Partial trace"));
            path.Add(key);
            var complete = ScanInputs(cell, depth);
            path.Remove(key);
            if (complete)
                steps[index] = new(cell, depth, steps.Count == index + 1 ? "Possible origin" : "Has error inputs");
        }

        bool ScanInputs(Cell cell, int depth)
        {
            var direct = new HashSet<(Worksheet, string)>();
            foreach (var range in Audit.Inputs(cell))
            {
                if (--scanLimit < 0) return false;
                // CellRange.Cells enumerates populated cells even for whole columns.
                foreach (var input in range.Cells)
                {
                    if (--scanLimit < 0) return false;
                    if (!input.Value.IsError || !direct.Add((input.Worksheet, input.Address))) continue;
                    if (steps.Count >= maxSteps) return false;
                    Visit(input, depth + 1);
                }
            }
            return true;
        }
    }

    private static readonly IBrush Ink = Brush.Parse("#152C40");
    private static readonly IBrush Accent = Brush.Parse("#087F75");
    private static readonly IBrush Muted = Brush.Parse("#50657A");
    private readonly StackPanel chain = new() { Spacing = 8 };
    private readonly ScrollViewer scroll = new();
    private readonly ILookup<(Worksheet?, string?), CalculationDiagnostic> diagnostics;
    private readonly Action<Cell> navigate;

    internal StudioErrors(Workbook book, Cell? selected, Action<Cell> navigate)
    {
        this.navigate = navigate;
        Background = Brush.Parse("#F5F7FA");
        diagnostics = book.Diagnostics.ToLookup(d => (d.Sheet, d.Address));
        var issues = book.Sheets.SelectMany(s => s.Cells)
            .Where(c => c.Value.IsError || (diagnostics.Count != 0 && diagnostics.Contains((c.Worksheet, c.Address))))
            .Select(c => new Step(c, 0, "Diagnostic")).ToList();
        if (issues.Count == 0)
        {
            Content = new Border { Padding = new(20), Child = Label("No cell errors or calculation diagnostics.", Accent) };
            return;
        }

        var list = new ListBox
        {
            Background = Brushes.White,
            ItemsSource = issues.Select(x => $"{x.Location}   ·   {(x.Cell.Value.IsError ? x.Cell.Text : x.Status)}").ToList()
        };
        list.SelectionChanged += (_, _) =>
        {
            if (list.SelectedIndex >= 0) ShowTrace(issues[list.SelectedIndex]);
        };
        var sidebar = new DockPanel();
        var title = Label($"Affected cells   ·   {issues.Count}", Ink, true);
        title.Margin = new(0, 0, 0, 10);
        DockPanel.SetDock(title, Dock.Top);
        sidebar.Children.Add(title);
        sidebar.Children.Add(list);
        scroll.Content = chain;
        LayoutGrid.SetColumn(scroll, 1);
        Content = new LayoutGrid
        {
            ColumnDefinitions = new("2*,5*"), ColumnSpacing = 16, Margin = new(16),
            Children = { sidebar, scroll }
        };
        list.SelectedIndex = Math.Max(0, issues.FindIndex(x =>
            x.Cell.Worksheet == selected?.Worksheet && x.Cell.Address == selected?.Address));
        list.ScrollIntoView(list.SelectedIndex);
    }

    private void ShowTrace(Step issue)
    {
        chain.Children.Clear();
        chain.Children.Add(Label("Error trace", Ink, true));
        var steps = Trace(issue.Cell);
        if (steps.Count == 0) steps = [issue];
        else chain.Children.Add(Label("Indented cells are inputs with errors. A formula may handle an input error internally.", Muted));
        if (steps.Any(x => x.Status == "Partial trace"))
            chain.Children.Add(Label("Trace limit reached. Select an upstream cell in the list to continue.", Muted));
        foreach (var step in steps)
        {
            var cell = step.Cell;
            var open = new Button
            {
                Content = step.Location, Foreground = Accent, Background = Brush.Parse("#E5F5F2"),
                FontWeight = FontWeight.SemiBold, Padding = new(8, 4)
            };
            open.Click += (_, _) => navigate(cell);
            var details = new StackPanel { Spacing = 5 };
            var status = Label($"{cell.Text}   ·   {step.Status}", Ink, true);
            status.VerticalAlignment = VerticalAlignment.Center;
            LayoutGrid.SetColumn(status, 1);
            details.Children.Add(new LayoutGrid
            {
                ColumnDefinitions = new("Auto,*"), ColumnSpacing = 10, Children = { open, status }
            });
            if (cell.Formula is { } formula) details.Children.Add(Label(formula, Ink));
            foreach (var d in diagnostics[(cell.Worksheet, cell.Address)])
                details.Children.Add(Label($"{d.Kind}   ·   {d.Message}", Muted));
            if (step.Status == "Possible origin")
                details.Children.Add(Label(Hint(cell.Value.AsError()), Accent));
            chain.Children.Add(new Border
            {
                Background = Brushes.White, CornerRadius = new(7), Padding = new(12),
                Margin = new(Math.Min(step.Depth, 6) * 14, 0, 0, 0), Child = details
            });
        }
        scroll.Offset = default;
    }

    private static TextBlock Label(string text, IBrush color, bool bold = false) => new()
    {
        Text = text, Foreground = color, TextWrapping = TextWrapping.Wrap, FontSize = bold ? 14 : 13,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal
    };

    private static string Hint(ErrorKind error) => error switch
    {
        ErrorKind.Div0 => "Check the divisor for a zero or blank value.",
        ErrorKind.Value => "Check input types and unexpected text in numeric arguments.",
        ErrorKind.Ref => "Check for deleted cells and invalid references.",
        ErrorKind.Name => "Check function names and defined names.",
        ErrorKind.Num => "Check numeric limits and argument ranges.",
        ErrorKind.NA => "Check the lookup key and its match in the source data.",
        ErrorKind.Spill => "Check for occupied cells in the spill range.",
        ErrorKind.Null => "Check whether the referenced ranges intersect.",
        _ => "Inspect the formula and its inputs at this cell."
    };
}
