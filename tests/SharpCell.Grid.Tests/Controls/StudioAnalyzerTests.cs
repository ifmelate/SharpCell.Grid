using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;

namespace SharpCell.Grid.Tests.Controls;

public class StudioAnalyzerTests(HeadlessSession session)
{
    [Fact]
    public void Separates_errors_cycles_constants_and_gaps_from_spill_outputs()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Formula = "=1/0";
        sheet["A2"].Value = 0;
        sheet["A3"].Formula = "=1";
        sheet["A5"].Formula = "=2";
        sheet["B1"].Formula = "=SEQUENCE(2)";
        sheet["B3"].Formula = "=4";
        sheet["C1"].Formula = "=C1";
        book.Recalculate();
        var items = StudioAnalyzerRules.Scan(book).Issues;
        Assert.Contains(items, i => i.Cell.Address == "A1" && i.Id == "SC001" && i.Severity == "Error");
        Assert.Contains(items, i => i.Cell.Address == "A2" && i.Id == "SC002");
        Assert.Contains(items, i => i.Cell.Address == "C1" && i.Id == "SC003");
        Assert.Contains(items, i => i.Cell.Address == "A4" && i.Id == "SC005");
        Assert.DoesNotContain(items, i => i.Cell.Address == "B2");
    }

    [Fact]
    public void Checks_text_inputs_without_coercing_them()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Value = 1;
        sheet["A2"].Value = "N/A";
        sheet["A3"].Value = 3;
        sheet["B1"].Value = " 12 ";
        sheet["C1"].Value = "=RAND()";
        sheet["D1"].Value = "00015";
        book.Recalculate();
        var items = StudioAnalyzerRules.Scan(book).Issues;
        Assert.Contains(items, i => i.Id == "SC006" && i.Cell.Address == "B1");
        Assert.Contains(items, i => i.Id == "SC007" && i.Cell.Address == "B1");
        Assert.Contains(items, i => i.Id == "SC008" && i.Cell.Address == "C1");
        Assert.Contains(items, i => i.Id == "SC009" && i.Cell.Address == "A2");
        Assert.DoesNotContain(items, i => i.Cell.Address == "D1" || i.Id == "SC016");
        Assert.Equal(" 12 ", sheet["B1"].Value.AsText());
    }

    [Fact]
    public void Uses_sparse_dependencies_and_distinguishes_formula_text_from_reads()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1048576"].Value = 2;
        sheet["B1"].Formula = "=SUM(A:A)";
        sheet.SetRowHidden(1, true);
        sheet["C2"].Formula = "=D2+1";
        sheet["C3"].Formula = "=IFERROR(INDIRECT(\"A1\"),RAND())";
        sheet["C4"].Formula = "=\"RAND() IFERROR( #REF! INDIRECT(\"";
        sheet["C5"].Formula = "=IF(TRUE,1,#REF!)";
        sheet["C6"].Formula = "=IF(FALSE,Z10,1)";
        book.Recalculate();
        var report = StudioAnalyzerRules.Scan(book);
        Assert.False(report.Partial);
        Assert.Equal(["SC010", "SC011"], report.Issues.Where(i => i.Cell.Address == "B1").Select(i => i.Id).Order());
        Assert.Contains(report.Issues, i => i.Id == "SC014" && i.Cell.Address == "C2");
        Assert.Contains(report.Issues, i => i.Id == "SC015" && i.Cell.Address == "C3");
        Assert.Contains(report.Issues, i => i.Id == "SC016" && i.Cell.Address == "C3");
        Assert.Contains(report.Issues, i => i.Id == "SC017" && i.Cell.Address == "C3");
        Assert.Contains(report.Issues, i => i.Id == "SC018" && i.Cell.Address == "C5");
        Assert.DoesNotContain(report.Issues, i => i.Cell.Address is "C4" or "C6");
    }

    [Fact]
    public void Flags_large_formulas_and_many_distinct_inputs_across_sheets()
    {
        var book = new Workbook();
        var data = book.AddSheet("Data");
        var first = book.AddSheet("First");
        var last = book.AddSheet("Last");
        first["A1"].Value = 2;
        last["A1"].Value = 1;
        for (var row = 1; row <= 40; row++) data[2 * row, 1].Value = row;
        var terms = Enumerable.Range(1, 40).Select(i => $"A{i * 2}*100");
        data["B1"].Formula = "=First!A1+Last!A1+" + string.Join("+", terms);
        book.Recalculate();
        var items = StudioAnalyzerRules.Scan(book).Issues;
        Assert.Contains(items, i => i.Id == "SC012");
        Assert.Contains(items, i => i.Id == "SC013");
        Assert.Contains(items, i => i.Id == "SC019");
    }

    [Fact]
    public void Bounds_scans_and_labels_partial_results()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        for (var i = 1; i <= 30; i++) sheet[i, 1].Formula = "=1/0";
        book.Recalculate();
        var sample = StudioAnalyzerRules.Scan(book, maxCells: 5);
        Assert.True(sample.Partial);
        Assert.Equal(5, sample.Scanned);
        var capped = StudioAnalyzerRules.Scan(book, maxIssues: 3);
        Assert.True(capped.Partial);
        Assert.Equal(3, capped.Issues.Count);
    }

    [Fact]
    public Task Can_navigate_suppress_restore_export_and_refresh_after_edits() => session.Run(() =>
    {
        var book = new Workbook();
        book.AddSheet("First");
        var cell = book.AddSheet("Data")["B2"];
        cell.Formula = "=1/0";
        book.Recalculate();
        Cell? target = null;
        var panel = new StudioAnalyzer(book, c => target = c);
        void Click(string name) => panel.GetLogicalDescendants().OfType<Button>()
            .Single(b => b.Content is TextBlock t && t.Text == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Click("Export findings…");
        Assert.Contains(panel.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Export failed") == true);
        Click("Data!B2");
        Assert.Same(cell.Worksheet, target?.Worksheet);
        Click("Suppress");
        using var report = JsonDocument.Parse(panel.ExportJson());
        Assert.True(report.RootElement.GetProperty("issues")[0].GetProperty("suppressed").GetBoolean());
        Click("Suppressed");
        Click("Restore");
        cell.Formula = "=1";
        book.Recalculate();
        panel.InvalidateResults();
        Click("Rescan");
        using var refreshed = JsonDocument.Parse(panel.ExportJson());
        Assert.Equal(0, refreshed.RootElement.GetProperty("issues").GetArrayLength());
    });
}
