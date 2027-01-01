#if SHARPCELL_PREVIEW
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
#endif
using SharpCell.Studio;

namespace SharpCell.Grid.Tests.Controls;

public class StudioTests(HeadlessSession session)
{
    [Fact]
    public void Trace_follows_only_the_active_branch_across_sheets()
    {
        var book = new Workbook();
        var input = book.AddSheet("Input");
        input["A1"].Value = 1;
        var sheet = book.AddSheet("Report");
        sheet["A1"].Formula = "=IF(Input!A1,Input!B1,Input!C1)";
        book.Recalculate();
        Assert.Equal(["A1", "B1"], Audit.Inputs(sheet["A1"]).Select(x => x.Address).Order());
        input["A1"].Value = 0;
        book.Recalculate();
        Assert.Equal(["A1", "C1"], Audit.Inputs(sheet["A1"]).Select(x => x.Address).Order());
    }

    [Fact]
    public void Flags_errors_and_constants_between_formulas()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Test");
        sheet["A1"].Formula = "=1/0";
        sheet["A2"].Value = 0;
        sheet["A3"].Formula = "=2";
        sheet["B1"].Value = "#REF!";
        book.Recalculate();
        Assert.Equal(["A1", "A2"], Audit.Problems(book).Select(x => x.Address));
    }

    [Fact]
    public void Diff_keeps_equal_result_formula_edits_and_distinguishes_downstream_values()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Test");
        sheet["A1"].Value = 1;
        sheet["A2"].Formula = "=A1+1";
        sheet["A3"].Formula = "=2";
        sheet["A4"].Value = "deleted";
        book.Recalculate();
        var previous = Audit.Capture(book);
        sheet["A1"].Value = 2;
        sheet["A3"].Formula = "=1+1";
        sheet["A4"].Value = CellValue.Empty;
        sheet["A5"].Value = true;
        book.Recalculate();
        Assert.Equal(["Input", "Result", "Formula", "Removed", "Added"],
            Audit.Compare(previous, book).OrderBy(x => x.Address).Select(x => x.Kind));
    }

    [Fact]
    public Task Inspector_navigates_to_a_different_sheet() => session.Run(() =>
    {
        var book = new Workbook();
        book.AddSheet("First");
        var target = book.AddSheet("Second");
        target["C7"].Value = 42;
        book.Recalculate();
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            window.Navigate(target["C7"]);
            Assert.Same(target, window.View.Worksheet);
            Assert.Equal(new CellPosition(7, 3), window.View.ActiveCell);
        }
        finally { window.Saved(false); window.Close(); }
    });

    [Fact]
    public Task Watch_tracks_edits_and_undo_across_sheets() => session.Run(() =>
    {
        var book = new Workbook();
        var input = book.AddSheet("Input");
        input["A1"].Value = 2;
        var total = book.AddSheet("Report")["B2"];
        total.Formula = "=Input!A1*3";
        book.Recalculate();
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            window.Navigate(total);
            window.ToggleWatch();
            window.Navigate(input["A1"]);
            Assert.True(window.View.BeginEdit("4"));
            Assert.True(window.View.CommitEdit());
            Assert.Contains("Report!B2   12", window.WatchText);
            window.View.Undo();
            Assert.Contains("Report!B2   6", window.WatchText);
            window.Navigate(total);
            window.ToggleWatch();
            Assert.Empty(window.WatchText);
        }
        finally { window.Saved(false); window.Close(); }
    });

    [Fact]
    public void Spill_outputs_are_results_and_are_never_flagged_as_constants()
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Report");
        sheet["A1"].Formula = "=SEQUENCE(2)";
        sheet["A3"].Formula = "=3";
        book.Recalculate();
        Assert.Empty(Audit.Problems(book));
        var previous = Audit.Capture(book);
        sheet["A1"].Formula = "=SEQUENCE(2,1,2)";
        book.Recalculate();
        Assert.Contains(Audit.Compare(previous, book), x => x.Address == "A2" && x.Kind == "Result");
    }

#if SHARPCELL_PREVIEW
    [Fact]
    public Task Formula_steps_are_explicit_and_expire_on_edit_and_navigation() => session.Run(() =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Test");
        sheet["A1"].Formula = "=2*3+1";
        book.Recalculate();
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            window.Navigate(sheet["A1"]);
            Assert.DoesNotContain("2*3 → 6", Labels(window));
            Click(window, "Trace formula");
            Assert.Contains("2*3 → 6", Labels(window));
            Assert.True(window.View.BeginEdit("=4*3+1"));
            Assert.True(window.View.CommitEdit());
            Assert.DoesNotContain("2*3 → 6", Labels(window));
            window.Navigate(sheet["A1"]);
            Click(window, "Trace formula");
            Assert.Contains("4*3 → 12", Labels(window));
            window.Navigate(sheet["B1"]);
            Assert.DoesNotContain("4*3 → 12", Labels(window));
            Assert.DoesNotContain("Trace formula", Labels(window));
        }
        finally { window.Saved(false); window.Close(); }
    });

    [Fact]
    public Task Changes_show_upstream_edits_and_clear_on_undo() => session.Run(() =>
    {
        var book = new Workbook();
        var input = book.AddSheet("Input");
        input["A1"].Value = 2;
        book.AddSheet("Output")["B2"].Formula = "=Input!A1*3";
        book.Recalculate();
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            window.Navigate(input["A1"]);
            Assert.True(window.View.BeginEdit("4"));
            Assert.True(window.View.CommitEdit());
            Click(window, "Compare");
            Assert.Contains("Linked results   ·   1", Labels(window));
            Assert.Contains("Possible upstream edits   ", Labels(window));
            Assert.Contains("Δ +6", Labels(window));
            var buttons = window.GetLogicalDescendants().OfType<Button>().Select(b => b.Content as string);
            Assert.Contains("Output!B2", buttons);
            Assert.Equal(2, buttons.Count(t => t == "Input!A1"));
            Click(window, "Sheet");
            window.View.Undo();
            Click(window, "Compare");
            Assert.DoesNotContain("Possible upstream edits   ", Labels(window));
            window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content as string == "Since opening")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains("No cell changes found.", Labels(window));
        }
        finally { window.Saved(false); window.Close(); }
    });

    private static IEnumerable<string?> Labels(StudioWindow window) =>
        window.GetLogicalDescendants().OfType<TextBlock>().Select(label => label.Text);

    private static void Click(StudioWindow window, string name) =>
        window.GetLogicalDescendants().OfType<Button>().Single(button => button.Content is TextBlock { Text: var text } && text == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#endif
}
