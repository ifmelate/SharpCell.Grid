using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Studio;

internal sealed class StudioAnalyzer : UserControl
{
    private const int PageSize = 20;
    private static readonly IBrush Ink = Brush.Parse("#152C40");
    private static readonly IBrush Muted = Brush.Parse("#52697D");
    private static readonly IBrush Teal = Brush.Parse("#087F75");
    private static readonly IBrush Line = Brush.Parse("#D9E3EB");
    private static readonly IBrush Red = Brush.Parse("#B73534");
    private static readonly IBrush Amber = Brush.Parse("#915709");
    private readonly Workbook book;
    private readonly Action<Cell> navigate;
    private readonly Action<Cell>? trace;
    private readonly HashSet<(Worksheet Sheet, string Address, string Id)> suppressed = new();
    private readonly TextBox search = new() { PlaceholderText = "Find a sheet, cell, rule ID or keyword", Width = 270 };
    private readonly TextBlock notice = Label("", 13, Muted);
    private readonly TextBlock summary = Label("", 13, Muted);
    private readonly WrapPanel filters = new() { ItemSpacing = 6, LineSpacing = 6 };
    private readonly StackPanel rows = new() { Spacing = 6 };
    private readonly ScrollViewer scroll = new();
    private AnalyzerReport? report;
    private string filter = "All";
    private int start;

    internal StudioAnalyzer(Workbook book, Action<Cell> navigate, Action<Cell>? trace = null)
    {
        this.book = book;
        this.navigate = navigate;
        this.trace = trace;
        Background = Brush.Parse("#F5F7FA");
        var heading = new DockPanel();
        var refresh = ButtonFor("Rescan", Scan, true);
        DockPanel.SetDock(refresh, Dock.Right);
        heading.Children.Add(refresh);
        var export = ButtonFor("Export findings…", async () => await Export());
        export.Margin = new(0, 0, 8, 0);
        DockPanel.SetDock(export, Dock.Right);
        heading.Children.Add(export);
        notice.IsVisible = false;
        heading.Children.Add(Label("Workbook analysis", 20, Ink, true));
        var tools = new WrapPanel { ItemSpacing = 10, LineSpacing = 6, Children = { filters, search } };
        var header = new StackPanel { Spacing = 8, Margin = new(0, 0, 0, 10), Children = { heading, summary, notice, tools } };
        DockPanel.SetDock(header, Dock.Top);
        scroll.Content = rows;
        Content = new DockPanel { Margin = new(20, 14), Children = { header, scroll } };
        search.TextChanged += (_, _) => ShowPage(0);
        AttachedToVisualTree += (_, _) => EnsureReport();
        Scan();
    }

    internal void InvalidateResults()
    {
        notice.IsVisible = false;
        report = null;
        rows.Children.Clear();
        filters.Children.Clear();
        summary.Text = "Workbook changed. Rescan to update the findings.";
    }

    private void EnsureReport()
    {
        if (report is null) Scan();
    }

    private void Scan()
    {
        notice.IsVisible = false;
        report = StudioAnalyzerRules.Scan(book);
        ShowPage(0);
    }

    private async Task Export()
    {
        notice.IsVisible = false;
        try
        {
            var owner = TopLevel.GetTopLevel(this) ?? throw new InvalidOperationException("No window available.");
            using var target = await owner.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Export all findings to a new file",
                SuggestedFileName = "findings.json", DefaultExtension = "json",
                FileTypeChoices = [new FilePickerFileType("JSON") { Patterns = ["*.json"] }]
            });
            if (target is null) return;
            var path = target.TryGetLocalPath();
            if (path is null || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                throw new IOException("Choose a local .json file.");
            if (File.Exists(path)) throw new IOException("File already exists. Choose a new name.");
            var json = ExportJson();
            StudioFiles.WriteNew(path, stream =>
            {
                using var writer = new StreamWriter(stream, leaveOpen: true);
                writer.Write(json);
            });
            notice.Foreground = Teal;
            notice.Text = $"All findings exported to {target.Name}, including suppressed items.";
        }
        catch (Exception error)
        {
            notice.Foreground = Red;
            notice.Text = $"Export failed · {error.Message}";
        }
        notice.IsVisible = true;
    }

    internal string ExportJson()
    {
        EnsureReport();
        var current = report!;
        return JsonSerializer.Serialize(new
        {
            scanned = current.Scanned,
            partial = current.Partial,
            issues = current.Issues.Select(i => new
            {
                sheet = i.Cell.Worksheet.Name, address = i.Cell.Address, id = i.Id, severity = i.Severity,
                title = i.Title, detail = i.Detail, suppressed = IsSuppressed(i)
            })
        }, new JsonSerializerOptions { WriteIndented = true });
    }

    private bool IsSuppressed(AnalyzerIssue issue) =>
        suppressed.Contains((issue.Cell.Worksheet, issue.Cell.Address, issue.Id));

    private void Toggle(AnalyzerIssue issue)
    {
        var key = (issue.Cell.Worksheet, issue.Cell.Address, issue.Id);
        if (!suppressed.Add(key)) suppressed.Remove(key);
        ShowPage(start);
    }

    private void ShowPage(int offset)
    {
        if (report is null) return;
        filters.Children.Clear();
        foreach (var name in new[] { "All", "Error", "Review", "Info", "Suppressed" })
            filters.Children.Add(ButtonFor(name, () => { filter = name; ShowPage(0); }, name == filter));
        var query = search.Text?.Trim() ?? "";
        var matches = report.Issues.Where(i => IsSuppressed(i) == (filter == "Suppressed") &&
            (filter is "All" or "Suppressed" || filter == i.Severity) &&
            (query == "" || $"{i.Cell} {i.Id} {i.Title} {i.Detail}".Contains(query, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(i => i.Severity switch { "Error" => 0, "Review" => 1, _ => 2 }).ToList();
        start = offset >= matches.Count ? Math.Max(0, offset - PageSize) : offset;
        var end = Math.Min(start + PageSize, matches.Count);
        var hidden = report.Issues.Count(IsSuppressed);
        var limit = report.Partial ? "Partial scan · limit reached   ·   " : "";
        summary.Text = $"{limit}{report.Scanned:N0} cells scanned   ·   {report.Issues.Count - hidden:N0} active   ·   " +
            $"{hidden:N0} suppressed in this window   ·   {matches.Count:N0} matching";
        summary.Foreground = report.Partial ? Amber : Muted;
        rows.Children.Clear();
        scroll.Offset = default;
        if (matches.Count == 0) rows.Children.Add(Label("No findings match this view.", 14, Muted));
        if (matches.Count > PageSize)
        {
            var pager = new WrapPanel { ItemSpacing = 8 };
            if (start > 0) pager.Children.Add(ButtonFor("Previous", () => ShowPage(start - PageSize)));
            pager.Children.Add(Label($"{start + 1:N0}–{end:N0} of {matches.Count:N0}", 13, Muted));
            if (end < matches.Count) pager.Children.Add(ButtonFor("Next", () => ShowPage(end)));
            rows.Children.Add(pager);
        }
        foreach (var issue in matches.Skip(start).Take(PageSize)) rows.Children.Add(Card(issue));
    }

    private Border Card(AnalyzerIssue issue)
    {
        var color = issue.Severity switch { "Error" => Red, "Review" => Amber, _ => Teal };
        var tag = Label($"{issue.Id}\n{issue.Severity}", 13, color, true);
        var details = new StackPanel { Spacing = 4 };
        details.Children.Add(Label(issue.Title, 14, Ink, true));
        details.Children.Add(Label(issue.Detail, 13, Muted));
        var open = ButtonFor($"{issue.Cell.Worksheet.Name}!{issue.Cell.Address}", () => navigate(issue.Cell));
        var mute = ButtonFor(IsSuppressed(issue) ? "Restore" : "Suppress", () => Toggle(issue));
        ToolTip.SetTip(mute, "Applies to this rule at this cell in the current window.");
        LayoutGrid.SetColumn(details, 1);
        var links = new WrapPanel { ItemSpacing = 6, Children = { open } };
        if (trace != null && issue.Id == "SC001")
            links.Children.Add(ButtonFor("Trace error", () => trace(issue.Cell)));
        LayoutGrid.SetColumn(links, 2);
        LayoutGrid.SetColumn(mute, 3);
        return new Border
        {
            Background = Brushes.White, CornerRadius = new(7), Padding = new(12, 10),
            BorderBrush = color, BorderThickness = new(3, 0, 0, 0),
            Child = new LayoutGrid
            {
                ColumnDefinitions = new("72,*,230,94"), ColumnSpacing = 10,
                Children = { tag, details, links, mute }
            }
        };
    }

    private static TextBlock Label(string text, double size, IBrush color, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = color, TextWrapping = TextWrapping.Wrap,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal,
        VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
    };

    private static Button ButtonFor(string text, Action action, bool active = false)
    {
        var button = new Button
        {
            Content = Label(text, 13, active ? Brushes.White : Ink, active),
            Background = active ? Teal : Brushes.White, BorderBrush = active ? Teal : Line,
            BorderThickness = new(1), Padding = new(10, 6), CornerRadius = new(6),
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center
        };
        button.Click += (_, _) => action();
        return button;
    }
}
