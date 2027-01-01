#if SHARPCELL_PREVIEW
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using SharpCell.Grid;
using SharpCell.Grid.Avalonia;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Studio;

internal sealed partial class StudioWindow
{
    private bool buildingTest;
    private readonly Canvas marks = new() { IsHitTestVisible = false, ClipToBounds = true };

    internal StudioCases Tests => cases ??= new StudioCases(book, (scenario, target) =>
    {
        var window = new StudioWindow(scenario, $"Scenario.{extension}");
        window.Opened += (_, _) => window.Navigate(target);
        window.Show();
    })
    {
        DisplayForm = DisplayTest,
        RefreshMarks = UpdateMarks
    };

    private Control TestGrid()
    {
        View.AddHandler(InputElement.PointerPressedEvent, (_, e) =>
        {
            if (!buildingTest || !Tests.Picking || View.Worksheet is not { } sheet ||
                !e.GetCurrentPoint(View).Properties.IsLeftButtonPressed) return;
            var point = e.GetPosition(View);
            if (View.Painter.Hit(View.Viewport, point.X, point.Y, sheet) is not { Part: GridPart.Cell } hit) return;
            e.Handled = true;
            Tests.PickCell(sheet[hit.Cell.Row, hit.Cell.Column]);
        }, RoutingStrategies.Tunnel);
        View.KeyDown += (_, e) =>
        {
            if (!buildingTest || !Tests.Picking) return;
            if (e.Key == Key.Escape) Tests.CancelPick();
            if (e.Key == Key.Enter && Current is { } cell) Tests.PickCell(cell);
        };
        View.PropertyChanged += (_, e) =>
        {
            if (buildingTest && (e.Property == SpreadsheetView.OffsetProperty ||
                e.Property == SpreadsheetView.WorksheetProperty || e.Property == BoundsProperty ||
                e.Property == SpreadsheetView.ZoomProperty)) UpdateMarks();
        };
        return new LayoutGrid { Children = { View, marks } };
    }

    private void DisplayTest(bool open)
    {
        if (!View.CommitEdit()) return;
        history.Clear();
        SelectTab(open ? "Sheet" : "Tests");
        if (!open) return;
        ShowInspector(true);
        buildingTest = true;
        View.IsReadOnly = true;
        toggle.IsVisible = false;
        sidebar.Content = Tests.Form;
        sidebar.Offset = default;
        UpdateMarks();
    }

    private void LeaveTest()
    {
        if (!buildingTest) return;
        buildingTest = false;
        View.IsReadOnly = false;
        sidebar.Content = inspector;
        marks.Children.Clear();
        Inspect();
    }

    private void UpdateMarks()
    {
        if (!buildingTest) return;
        marks.Children.Clear();
        var painter = View.Painter;
        var viewport = View.Viewport;
        var first = painter.CellBounds(viewport, new CellPosition(1, 1));
        var left = first.X + (painter.FrozenColumns == 0 ? viewport.OffsetX : 0);
        var top = first.Y + (painter.FrozenRows == 0 ? viewport.OffsetY : 0);
        var frozen = painter.CellBounds(viewport, new CellPosition(Math.Max(1, painter.FrozenRows), Math.Max(1, painter.FrozenColumns)));
        foreach (var (cell, input) in Tests.Marks)
        {
            if (cell.Worksheet != View.Worksheet) continue;
            var rect = painter.CellBounds(viewport, new CellPosition(cell.Row, cell.Column));
            var x = Math.Max(rect.X, painter.FrozenColumns > 0 && cell.Column > painter.FrozenColumns ? frozen.Right : left);
            var y = Math.Max(rect.Y, painter.FrozenRows > 0 && cell.Row > painter.FrozenRows ? frozen.Bottom : top);
            if (rect.Right <= x || rect.Bottom <= y || x >= viewport.Width || y >= viewport.Height) continue;
            var mark = new Border
            {
                Width = rect.Right - x, Height = rect.Bottom - y, BorderThickness = new(2),
                BorderBrush = input ? Brush.Parse("#275BC0") : Teal,
                Background = Brush.Parse(input ? "#19275BC0" : "#19087F75")
            };
            Canvas.SetLeft(mark, x);
            Canvas.SetTop(mark, y);
            marks.Children.Add(mark);
        }
    }
}
#endif
