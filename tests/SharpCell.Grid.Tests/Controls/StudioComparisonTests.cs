using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;

namespace SharpCell.Grid.Tests.Controls;

public class StudioComparisonTests(HeadlessSession session)
{
    [Fact]
    public Task Filters_changes_links_inputs_and_refreshes_after_an_edit() => session.Run(() =>
    {
        var earlier = new Workbook();
        var data = earlier.AddSheet("Data");
        data["A1"].Value = 15;
        data["B1"].Formula = "=1+1";
        earlier.AddSheet("Totals")["C3"].Formula = "=Data!A1*2";
        earlier.Recalculate();
        var book = earlier.Clone();
        var current = book.Sheets[0];
        current["A1"].Value = 20;
        current["B1"].Formula = "=2";
        book.Recalculate();
        Cell? target = null;
        var view = new StudioComparison(book, cell => target = cell);
        view.EnsureBaseline();
        Assert.Contains("No cell changes found.", Text(view));
        view.ShowComparison(earlier, "before.xlsx");
        Click(view, "Formulas   1");
        Assert.Contains("=1+1", Text(view));
        Assert.Contains("=2", Text(view));
        Click(view, "Results   1");
        Assert.Contains("30", Text(view));
        Assert.Contains("40", Text(view));
        Assert.DoesNotContain("=1+1", Text(view));
        Click(view, "Data!A1");
        Assert.Same(current, target?.Worksheet);
        Click(view, "Totals!C3");
        Assert.Same(book.Sheets[1], target?.Worksheet);
        current["A1"].Value = 24;
        book.Recalculate();
        view.InvalidateResults();
        Assert.DoesNotContain("40", Text(view));
        Click(view, "Refresh comparison");
        Assert.Contains("48", Text(view));
        Click(view, "Inputs   1");
        Assert.Contains("24", Text(view));
    });

    [Fact]
    public Task Links_spill_growth_through_an_unchanged_anchor() => session.Run(() =>
    {
        var earlier = new Workbook();
        var data = earlier.AddSheet("Data");
        data["A1"].Value = 2;
        data["B1"].Formula = "=SEQUENCE(A1)";
        earlier.Recalculate();
        var book = earlier.Clone();
        book.Sheets[0]["A1"].Value = 3;
        book.Recalculate();
        var view = new StudioComparison(book, _ => { });
        view.ShowComparison(earlier, "v1.xlsx");
        Click(view, "Results   1");
        Assert.Contains("Data!B3", Buttons(view));
        Assert.Contains("Data!A1", Buttons(view));
    });

    [Fact]
    public Task Pages_changes_and_does_not_link_to_removed_sheets() => session.Run(() =>
    {
        var earlier = new Workbook();
        earlier.AddSheet("Removed")["A1"].Value = "Previous";
        var book = new Workbook();
        var sheet = book.AddSheet("New");
        for (int i = 1; i <= 25; i++) sheet[i, 1].Value = i;
        var view = new StudioComparison(book, _ => { });
        view.ShowComparison(earlier, "v1.xlsx");
        Assert.Contains("Removed!A1", Text(view));
        Assert.DoesNotContain("New!A25", Buttons(view));
        Click(view, "Next");
        Assert.Contains("New!A25", Buttons(view));
        Click(view, "Previous");
        Assert.Contains("Previous", Text(view));
        view.ShowComparison(book.Clone(), "v2.xlsx");
        Assert.Contains("No cell changes found.", Text(view));
    });

    private static IEnumerable<string> Text(Control panel) =>
        panel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text ?? "");

    private static IEnumerable<string> Buttons(Control panel) =>
        panel.GetLogicalDescendants().OfType<Button>().Select(b => b.Content as string ?? "");

    private static void Click(Control panel, string name) =>
        panel.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
