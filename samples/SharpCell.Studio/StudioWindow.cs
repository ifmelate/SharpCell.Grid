using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using SharpCell.Grid;
using SharpCell.Grid.Avalonia;
using SharpCell.Xlsx;
using Side = Avalonia.Controls.Dock;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Studio;

internal sealed partial class StudioWindow : Window
{
    private static readonly IBrush Ink = Brush.Parse("#152C40");
    private static readonly IBrush Muted = Brush.Parse("#52697D");
    private static readonly IBrush Teal = Brush.Parse("#087F75");
    private static readonly IBrush Line = Brush.Parse("#D9E3EB");
    private static readonly IBrush Paper = Brush.Parse("#F5F7FA");
    private static readonly IBrush Tint = Brush.Parse("#E1F4F0");

    internal SpreadsheetView View { get; } = new();
    private readonly StackPanel inspector = new() { Spacing = 8, Margin = new Thickness(14) };
    private readonly StackPanel report = new() { Spacing = 8, Margin = new Thickness(16) };
    private readonly ScrollViewer sidebar = new() { Background = Paper };
    private readonly ContentControl analysis = new()
    {
        HorizontalContentAlignment = HorizontalAlignment.Stretch, VerticalContentAlignment = VerticalAlignment.Stretch
    };
    private readonly LayoutGrid sheetView = new() { ColumnDefinitions = new("*,Auto,320") };
    private readonly GridSplitter splitter = new()
    {
        Width = 6, Background = Line, ResizeDirection = GridResizeDirection.Columns,
        ResizeBehavior = GridResizeBehavior.PreviousAndNext, VerticalAlignment = VerticalAlignment.Stretch
    };
    private readonly StudioComparison comparison;
    private readonly Button toggle;
    private GridLength expandedWidth;
    private readonly Dictionary<string, Button> tabs = new();
    private readonly TextBlock position = Label("");
    private readonly HashSet<(Worksheet Sheet, string Address)> watched = new();
    internal string WatchText => string.Join(Environment.NewLine, watched.Select(x =>
        $"{x.Sheet.Name}!{x.Address}   {x.Sheet[x.Address].Text}"));
    private readonly Workbook book;
    private readonly Button back;
    private readonly Stack<(string Tab, object? Panel)> history = new();
    private string activeTab = "Sheet";
#if SHARPCELL_PREVIEW
    private StudioProfile? profile;
#endif

    internal StudioWindow(Workbook book, string name)
    {
        this.book = book;
        extension = name.EndsWith(".xlsm", StringComparison.OrdinalIgnoreCase) ? "xlsm" : "xlsx";
        comparison = new StudioComparison(book, Navigate, async () => await Pick(true), async () => await Save(true));
        back = ActionButton("", GoBack);
        back.IsVisible = false;
        dirty.IsVisible = false;
        Closing += ConfirmClose;
        toggle = ActionButton("Hide inspector", () => ShowInspector(!sidebar.IsVisible));
        Title = $"{name} · SharpCell Studio";
        RequestedThemeVariant = ThemeVariant.Light;
        Background = Brushes.White;
        Foreground = Ink;
        Width = 1220;
        Height = 780;
        MinWidth = 820;
        MinHeight = 480;
        View.Worksheet = book.Sheets[0];
        var shell = new DockPanel();
        Dock(shell, Header(name), Side.Top);
        Dock(shell, Toolbar(), Side.Top);
        var footer = new DockPanel { LastChildFill = true };
        Dock(footer, notice, Side.Right);
#if SHARPCELL_PREVIEW
        var limits = Label("Load limits on   ·   ", 12, Teal, true);
        ToolTip.SetTip(limits, "Workbook load limits enabled. Formulas run locally without process isolation.");
        Dock(footer, limits, Side.Right);
#endif
        Dock(footer, dirty, Side.Right);
        footer.Children.Add(position);
        Dock(shell, Strip(footer, Paper, new Thickness(16, 5)), Side.Bottom);
        var bar = new FormulaBar { View = View };
        var worksheet = new DockPanel();
        Dock(worksheet, Strip(bar, Brushes.White, new Thickness(12, 8)), Side.Top);
        Dock(worksheet, new SheetTabs { View = View }, Side.Bottom);
#if SHARPCELL_PREVIEW
        worksheet.Children.Add(TestGrid());
#else
        worksheet.Children.Add(View);
#endif
        sheetView.ColumnDefinitions[2].MinWidth = 260;
        sheetView.ColumnDefinitions[2].MaxWidth = 480;
        SizeChanged += (_, e) =>
        {
            var column = sheetView.ColumnDefinitions[2];
            if (!sidebar.IsVisible) return;
            if (e.NewSize.Width < 950 && column.Width.Value == 320) column.Width = new GridLength(260);
            else if (e.NewSize.Width >= 950 && column.Width.Value == 260) column.Width = new GridLength(320);
        };
        LayoutGrid.SetColumn(splitter, 1);
        LayoutGrid.SetColumn(sidebar, 2);
        ToolTip.SetTip(splitter, "Drag to resize the inspector");
        sheetView.Children.Add(worksheet);
        sheetView.Children.Add(splitter);
        sheetView.Children.Add(sidebar);
        shell.Children.Add(new LayoutGrid { Children = { sheetView, analysis } });
        Content = shell;
        View.SizeChanged += (_, e) =>
        {
            if (View.ActiveCell is not { } focus || !sheetView.IsVisible) return;
            if (e.NewSize.Width >= e.PreviousSize.Width && e.NewSize.Height >= e.PreviousSize.Height) return;
            // Keep a visible selection in view without undoing a deliberate scroll away from it.
            var old = View.Viewport with { Width = e.PreviousSize.Width, Height = e.PreviousSize.Height };
            var target = View.Painter.ScrollIntoView(old, focus);
            var next = View.Painter.ScrollIntoView(View.Viewport, focus);
            View.Offset = new Vector(target.OffsetX == old.OffsetX ? next.OffsetX : old.OffsetX,
                target.OffsetY == old.OffsetY ? next.OffsetY : old.OffsetY);
        };
        View.PropertyChanged += (_, e) =>
        {
            if (e.Property == SpreadsheetView.ActiveCellProperty || e.Property == SpreadsheetView.WorksheetProperty)
                Inspect();
        };
        View.Edited += (_, _) =>
        {
            history.Clear();
            comparison.InvalidateResults();
            analyzer?.InvalidateResults();
#if SHARPCELL_PREVIEW
            profile = null;
            cases?.InvalidateResults();
#endif
            report.Children.Clear();
            SelectTab("Sheet");
            Inspect();
            CheckBreakpoints();
        };
        SelectTab("Sheet");
        Inspect();
    }

    private void ShowInspector(bool visible)
    {
        if (visible == sidebar.IsVisible) return;
        var column = sheetView.ColumnDefinitions[2];
        if (!visible) expandedWidth = column.Width;
        column.MinWidth = visible ? 260 : 0;
        column.Width = visible ? expandedWidth : new GridLength(0);
        sidebar.IsVisible = splitter.IsVisible = visible;
        ((TextBlock)toggle.Content!).Text = visible ? "Hide inspector" : "Show inspector";
    }

    private static void Dock(DockPanel parent, Control child, Side side)
    {
        DockPanel.SetDock(child, side);
        parent.Children.Add(child);
    }

    private static Border Strip(Control child, IBrush color, Thickness padding) => new()
    {
        Background = color, Child = child, Padding = padding, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1)
    };

    private static TextBlock Label(string text, double size = 14, IBrush? color = null, bool bold = false) => new()
    {
        Text = text, TextWrapping = TextWrapping.Wrap, FontSize = size, Foreground = color ?? Ink,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center
    };

    private static Button ActionButton(string text, Action action, bool primary = false)
    {
        var button = new Button
        {
            Content = Label(text, 13, primary ? Brushes.White : Ink, primary),
            HorizontalAlignment = HorizontalAlignment.Stretch, CornerRadius = new CornerRadius(6),
            Background = primary ? Teal : Brushes.White, BorderBrush = primary ? Teal : Line,
            BorderThickness = new Thickness(1), Padding = new Thickness(12, 8)
        };
        button.Click += (_, _) => action();
        return button;
    }

    private Control Header(string name)
    {
        var header = new DockPanel();
        var brand = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 11, Margin = new Thickness(0, 0, 22, 0) };
        brand.Children.Add(new Border
        {
            Background = Teal, CornerRadius = new CornerRadius(7), Width = 32, Height = 32,
            Child = new PathIcon { Width = 18, Height = 18, Foreground = Brushes.White,
                Data = Geometry.Parse("M0,0 H8 V8 H0 Z M10,0 H18 V8 H10 Z M0,10 H8 V18 H0 Z M10,10 H18 V13 H10 Z M10,15 H18 V18 H10 Z") }
        });
        brand.Children.Add(Label("SharpCell Studio", 17, Brushes.White, true));
        Dock(header, brand, Side.Left);
        var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        actions.Children.Add(back);
        actions.Children.Add(ActionButton("Open workbook…", async () => await Pick(false), true));
        Dock(header, actions, Side.Right);
        var file = Label(name, 14, Brush.Parse("#C3D7E5"));
        file.TextWrapping = TextWrapping.NoWrap;
        file.TextTrimming = TextTrimming.CharacterEllipsis;
        header.Children.Add(file);
        return new Border { Background = Ink, Child = header, Padding = new Thickness(18, 11) };
    }

    private Control Toolbar()
    {
        var panel = new DockPanel();
        var commands = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6 };
        commands.Children.Add(ActionButton("Save copy…", async () => await Save(false)));
        commands.Children.Add(toggle);
        Dock(panel, commands, Side.Right);
        var views = new WrapPanel { ItemSpacing = 4, LineSpacing = 4 };
        foreach (var name in new[] { "Sheet", "Graph", "Errors", "Analyze", "Compare",
#if SHARPCELL_PREVIEW
            "Tests", "Profiler",
#endif
        })
        {
            var button = ActionButton(name, () => { history.Clear(); SelectTab(name); });
            button.BorderThickness = new Thickness(0);
            button.Padding = new Thickness(10, 9);
            tabs.Add(name, button);
            views.Children.Add(button);
        }
        panel.Children.Add(views);
        return Strip(panel, Brushes.White, new Thickness(12, 6));
    }

    private Cell? Current => View.Worksheet is { } sheet && View.ActiveCell is { } pos ? sheet[pos.Row, pos.Column] : null;

    private void GoBack()
    {
        if (history.TryPop(out var previous)) SelectTab(previous.Tab, previous.Panel);
    }

    private void TraceError(Cell cell)
    {
        history.Push((activeTab, analysis.Content));
        SelectTab("Errors", new StudioErrors(book, cell, Navigate));
    }

    private void SelectTab(string name, object? restored = null)
    {
#if SHARPCELL_PREVIEW
        LeaveTest();
#endif
        activeTab = name;
        back.IsVisible = history.TryPeek(out var previous);
        if (back.IsVisible) ((TextBlock)back.Content!).Text = $"← {previous.Tab}";
        if (name == "Compare") comparison.EnsureBaseline();
        foreach (var (key, button) in tabs)
        {
            button.Background = key == name ? Tint : Brushes.White;
            var text = (TextBlock)button.Content!;
            text.Foreground = key == name ? Teal : Muted;
            text.FontWeight = key == name ? FontWeight.Bold : FontWeight.Medium;
        }
        sheetView.IsVisible = name == "Sheet";
        toggle.IsVisible = sheetView.IsVisible;
        analysis.IsVisible = !sheetView.IsVisible;
        analysis.Content = restored ?? name switch
        {
            "Graph" when Current is { } cell => new StudioGraph(cell, Navigate),
            "Graph" => Label("Select a cell on the sheet first."),
            "Errors" => new StudioErrors(book, Current, Navigate),
            "Compare" => comparison,
            "Analyze" => analyzer ??= new StudioAnalyzer(book, Navigate, TraceError),
#if SHARPCELL_PREVIEW
            "Tests" => Tests,
            "Profiler" => profile ??= new StudioProfile(book, Navigate),
#endif
            _ => null
        };
        if (sheetView.IsVisible) sidebar.Content = inspector;
    }

    internal void Navigate(Cell cell)
    {
        if (activeTab != "Sheet") history.Push((activeTab, analysis.Content));
        SelectTab("Sheet");
        View.Worksheet = cell.Worksheet;
        var pos = new CellPosition(cell.Row, cell.Column);
        View.Selection = GridSelection.Cell(pos, cell.Worksheet);
        var viewport = View.Painter.ScrollIntoView(View.Viewport, pos);
        View.Offset = new Vector(viewport.OffsetX, viewport.OffsetY);
        Inspect();
        View.Focus();
    }

    internal void ToggleWatch()
    {
        if (View.Worksheet is not { } sheet || View.ActiveCell is not { } pos) return;
        var key = (sheet, pos.ToString());
        if (!watched.Add(key)) watched.Remove(key);
        Inspect();
    }

    private static TextBlock Heading(string title) => Label(title, 12, Muted, true);

    private void Inspect()
    {
#if SHARPCELL_PREVIEW
        if (buildingTest) return;
#endif
        sidebar.Content = inspector;
        sidebar.Offset = default;
        var rows = inspector.Children;
        rows.Clear();
        var cell = Current;
        if (cell is null) { position.Text = "No selection"; return; }
        position.Text = $"{cell}     ·     {cell.Value.Kind}     ·     {book.Sheets.Count} sheet" + (book.Sheets.Count == 1 ? "" : "s");
        position.FontSize = 12;
        position.Foreground = Muted;
        rows.Add(Heading("CELL INSPECTOR"));
        var card = new StackPanel { Spacing = 6 };
        card.Children.Add(Label(cell.ToString(), 14, Teal, true));
        card.Children.Add(Label(cell.Value.Kind == CellValueKind.Empty ? "Empty cell" : cell.Text, 23,
            cell.Value.IsError ? Brush.Parse("#B73534") : Ink, true));
        if (cell.Formula is { } formula) card.Children.Add(Label(formula, 14, Muted));
        rows.Add(new Border { Background = Brushes.White, CornerRadius = new CornerRadius(8), BorderBrush = Line,
            BorderThickness = new Thickness(1), Padding = new Thickness(14), Child = card });
        var controls = new WrapPanel { ItemSpacing = 6, LineSpacing = 6 };
        rows.Add(controls);
#if SHARPCELL_PREVIEW
        if (cell.Formula is not null)
        {
            var steps = new StackPanel { Spacing = 6 };
            controls.Children.Add(ActionButton("Trace formula", () => ShowSteps(cell, steps), true));
            rows.Add(steps);
        }
#endif
        controls.Children.Add(ActionButton(watched.Contains((cell.Worksheet, cell.Address)) ? "Unwatch" : "Watch cell", ToggleWatch));
#if SHARPCELL_PREVIEW
        controls.Children.Add(ActionButton("Create test", async () =>
        {
            await Tests.CreateFrom(this, cell);
        }));
#endif
        var key = (cell.Worksheet, cell.Address);
        controls.Children.Add(ActionButton(breakpoints.ContainsKey(key) ? "Remove breakpoint" : "Break on change", () =>
        {
            if (!breakpoints.Remove(key)) breakpoints[key] = cell.Value;
            Inspect();
        }));
        StackPanel Group(string title, int count)
        {
            var links = new StackPanel { Spacing = 2 };
            rows.Add(Heading($"{title}   ·   {count}"));
            rows.Add(links);
            return links;
        }
        if (breakpoints.Count != 0)
        {
            var list = Group("BREAKPOINTS", breakpoints.Count);
            foreach (var (sheet, address) in breakpoints.Keys)
                Link(list, sheet[address], $"{sheet.Name}!{address}", sheet[address].Text);
        }
        if (watched.Count != 0)
        {
            var watch = Group("WATCHING", watched.Count);
            foreach (var (sheet, address) in watched)
                Link(watch, sheet[address], $"{sheet.Name}!{address}", sheet[address].Text);
        }
        var inputs = Audit.Inputs(cell);
        var sources = Group("INPUTS", inputs.Count);
        if (inputs.Count == 0) sources.Children.Add(Label("No references in this cell.", 13, Muted));
        foreach (var range in inputs.Take(100))
        {
            var first = range.Worksheet[range.FirstRow, range.FirstColumn];
            var single = range.FirstRow == range.LastRow && range.FirstColumn == range.LastColumn;
            Link(sources, first, range.ToString(), single ? first.Text : "Range");
        }
        var outputs = cell.Dependents;
        var uses = Group("USED BY", outputs.Count);
        if (outputs.Count == 0) uses.Children.Add(Label("No formulas read this cell.", 13, Muted));
        foreach (var next in outputs.Take(100)) Link(uses, next, next.ToString(), next.Text);
        if (inputs.Count > 100 || outputs.Count > 100) rows.Add(Label("Showing the first 100 per group."));
    }

    private void Link(StackPanel group, Cell target, string address, string value)
    {
        var location = Label(address, 13, Teal);
        var number = Label(value, 13, Ink, true);
        location.TextWrapping = number.TextWrapping = TextWrapping.NoWrap;
        location.TextTrimming = number.TextTrimming = TextTrimming.CharacterEllipsis;
        number.TextAlignment = TextAlignment.Right;
        LayoutGrid.SetColumn(number, 1);
        var button = new Button
        {
            Content = new LayoutGrid
            {
                ColumnDefinitions = new("3*,2*"), ColumnSpacing = 6, Children = { location, number }
            },
            Background = Brushes.White, BorderThickness = new Thickness(0), CornerRadius = new CornerRadius(4),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            MinHeight = 28, Padding = new Thickness(8, 4)
        };
        ToolTip.SetTip(button, $"{address}   {value}");
        button.Click += (_, _) => Navigate(target);
        group.Children.Add(button);
    }

#if SHARPCELL_PREVIEW
    private static void ShowSteps(Cell cell, StackPanel panel)
    {
        panel.Children.Clear();
        try
        {
            var steps = cell.Trace();
            panel.Children.Add(Heading("FORMULA TRACE"));
            panel.Children.Add(Label("Replay uses cached inputs. Volatile or custom functions may return different values.", 12, Muted));
            var index = 0;
            foreach (var step in steps)
            {
                if (step.Expression == "…")
                {
                    panel.Children.Add(Label("Intermediate steps omitted", 12, Muted));
                    continue;
                }
                var row = new DockPanel();
                Dock(row, new Border
                {
                    Background = Tint, CornerRadius = new CornerRadius(5), Padding = new Thickness(6, 3),
                    Margin = new Thickness(0, 0, 8, 0), VerticalAlignment = VerticalAlignment.Top,
                    Child = Label($"{++index:00}", 12, Teal, true)
                }, Side.Left);
                row.Children.Add(Label($"{step.Expression} → {step.Value}", 13, Ink));
                panel.Children.Add(new Border
                {
                    Background = Brushes.White, CornerRadius = new CornerRadius(6),
                    Padding = new Thickness(8), Child = row
                });
            }
            if (steps.Count == 0) panel.Children.Add(Label("No steps available."));
        }
        catch (Exception error)
        {
            panel.Children.Add(Label(error.Message));
        }
    }
#endif

    private async Task Pick(bool compare)
    {
        try
        {
            var files = await StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
            {
                Title = compare ? "Choose an earlier version" : "Open in a new window",
                FileTypeFilter = [new FilePickerFileType("Excel") { Patterns = ["*.xlsx", "*.xlsm"] }]
            });
            if (files.Count == 0) return;
            using var file = files[0];
            await using var stream = await file.OpenReadAsync();
            var other = await Task.Run(() =>
            {
                var loaded = StudioFiles.Load(stream);
                loaded.Recalculate();
                return loaded;
            });
            if (compare)
            {
                history.Clear();
                comparison.ShowComparison(other, file.Name);
                SelectTab("Compare");
            }
            else new StudioWindow(other, file.Name).Show();
        }
        catch (Exception error)
        {
            ShowFileError(error);
        }
    }
}
