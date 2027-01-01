using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;

namespace SharpCell.Grid.Tests.Controls;

public class StudioErrorsTests(HeadlessSession session)
{
    [Fact]
    public void Follows_active_inputs_and_sparse_ranges_across_sheets()
    {
        var book = new Workbook();
        var data = book.AddSheet("Data");
        data["A1048576"].Formula = "=1/0";
        data["B1"].Formula = "=SUM(A:A)";
        var report = book.AddSheet("Report");
        report["B1"].Formula = "=NA()";
        report["A1"].Formula = "=IF(TRUE,Data!B1,B1)";
        book.Recalculate();

        var trace = StudioErrors.Trace(report["A1"]);
        Assert.Equal(["Report!A1", "Data!B1", "Data!A1048576"], trace.Select(x => x.Location));
        Assert.Equal("Possible origin", trace.Last().Status);
        Assert.Empty(StudioErrors.Trace(data["C1"]));
    }

    [Fact]
    public void Shows_multiple_possible_origins_and_marks_incomplete_scans()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Formula = "=1/0";
        sheet["A2"].Formula = "=1/0";
        sheet["B1"].Formula = "=SUM(A1:A2)";
        book.Recalculate();
        var trace = StudioErrors.Trace(sheet["B1"]);
        Assert.Equal(2, trace.Count(x => x.Status == "Possible origin"));
        Assert.Equal("Partial trace", StudioErrors.Trace(sheet["B1"], scanLimit: 1)[0].Status);
    }

    [Fact]
    public Task Shows_circular_reference_diagnostics_even_for_numeric_results() => session.Run(() =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Loop");
        sheet["A1"].Formula = "=B1";
        sheet["B1"].Formula = "=A1";
        book.Recalculate();
        var panel = new StudioErrors(book, null, _ => { });
        Assert.Contains(panel.GetLogicalDescendants().OfType<TextBlock>(),
            label => label.Text?.Contains("CircularReference") == true);
    });

    [Fact]
    public void Bounds_deep_chains_without_claiming_an_origin()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Formula = "=1/0";
        for (var row = 2; row <= 100; row++) sheet[row, 1].Formula = $"=A{row - 1}";
        book.Recalculate();
        var trace = StudioErrors.Trace(sheet["A100"]);
        Assert.Equal(80, trace.Count);
        Assert.Equal("Partial trace", trace.Last().Status);
        Assert.DoesNotContain(trace, x => x.Status == "Possible origin");
    }

    [Fact]
    public Task Can_open_a_source_on_another_sheet() => session.Run(() =>
    {
        var book = new Workbook();
        var data = book.AddSheet("Data");
        data["B2"].Formula = "=1/0";
        var report = book.AddSheet("Report");
        report["C3"].Formula = "=Data!B2";
        book.Recalculate();
        Cell? target = null;
        var panel = new StudioErrors(book, report["C3"], cell => target = cell);
        var button = panel.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "Data!B2");
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Assert.Same(data, target?.Worksheet);
        Assert.Equal("B2", target?.Address);
    });
}
