using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;

namespace SharpCell.Grid.Tests.Controls;

public class StudioGraphTests(HeadlessSession session)
{
    [Fact]
    public Task Range_and_dependent_cards_navigate_across_sheets() => session.Run(() =>
    {
        var book = new Workbook();
        var input = book.AddSheet("Input");
        input["A2"].Value = 15;
        var total = book.AddSheet("Totals")["B2"];
        total.Formula = "=SUM(Input!A2:A20)" + string.Concat(Enumerable.Repeat("+0", 40));
        var result = book.AddSheet("Report")["C3"];
        result.Formula = "=Totals!B2*2";
        book.Recalculate();
        var visits = new List<string>();
        var graph = new StudioGraph(total, cell => visits.Add($"{cell.Worksheet.Name}!{cell.Address}"));
        var window = new Window { Width = 800, Height = 480, Content = graph };
        window.Show();
        try
        {
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            var scroll = Assert.IsType<ScrollViewer>(graph.Content);
            Assert.True(scroll.Extent.Width <= scroll.Viewport.Width);
            Assert.Contains("Totals!B2", Labels(graph));
            Assert.Contains("15", Labels(graph));
            Click(graph, "Input!A2:A20");
            Click(graph, "Report!C3");
            Assert.Equal(["Input!A2", "Report!C3"], visits);
        }
        finally { window.Close(); }
    });

    [Fact]
    public Task Trace_moves_the_focus_without_leaving_the_graph_and_back_restores_the_parent() => session.Run(() =>
    {
        var book = new Workbook();
        var input = book.AddSheet("Input");
        input["A2"].Value = 15;
        var total = book.AddSheet("Totals")["B2"];
        total.Formula = "=SUM(Input!A2:A20)";
        var result = book.AddSheet("Report")["C3"];
        result.Formula = "=Totals!B2*2";
        book.Recalculate();
        var visits = new List<string>();
        var graph = new StudioGraph(result, cell => visits.Add($"{cell.Worksheet.Name}!{cell.Address}"));
        Trace(graph, "Totals!B2");
        Assert.Contains("Input!A2:A20", Labels(graph));
        Trace(graph, "Input!A2");
        Assert.Contains("No inputs", Labels(graph));
        Assert.Empty(visits);
        Click(graph, "Open in sheet");
        Click(graph, "Back");
        Assert.Contains("Report!C3", Labels(graph));
        Click(graph, "Open in sheet");
        Click(graph, "Back");
        Assert.Contains("No dependents", Labels(graph));
        Assert.Equal(["Input!A2", "Totals!B2"], visits);
    });

    [Fact]
    public Task Large_fanout_is_paged_and_empty_inputs_have_no_links() => session.Run(() =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Value = 5;
        for (int i = 1; i <= 105; i++) sheet[i, 2].Formula = "=A1+1";
        book.Recalculate();
        var graph = new StudioGraph(sheet["A1"], _ => { });
        Assert.Contains("No inputs", Labels(graph));
        var first = Labels(graph).Where(text => text?.StartsWith("Data!B") == true).ToArray();
        Assert.Equal(4, first.Length);
        Click(graph, "Next");
        Assert.DoesNotContain(first[0], Labels(graph));
        var second = Labels(graph).First(text => text?.StartsWith("Data!B") == true);
        Trace(graph, second!);
        Click(graph, "Back");
        Assert.Contains(second, Labels(graph));
        Click(graph, "Previous");
        Assert.Contains(first[0], Labels(graph));
    });

    private static IEnumerable<string?> Labels(Control graph) =>
        graph.GetLogicalDescendants().OfType<TextBlock>().Select(text => text.Text);

    private static void Trace(StudioGraph graph, string address) =>
        graph.GetLogicalDescendants().OfType<Button>().Single(button =>
            Equals(ToolTip.GetTip(button), $"Trace {address}"))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    private static void Click(StudioGraph graph, string label) =>
        graph.GetLogicalDescendants().OfType<Button>().Single(button => Labels(button).Contains(label))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
