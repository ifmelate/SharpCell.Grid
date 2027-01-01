using Avalonia;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;

namespace SharpCell.Grid.Tests.Controls;

public class StudioWorkflowTests(HeadlessSession session)
{
    private static void Click(Control root, string name) =>
        root.GetLogicalDescendants().OfType<Button>().First(b => b.Content is TextBlock t ? t.Text == name : b.Content as string == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));

    [Fact]
    public Task Export_keeps_edits_dirty_and_close_can_be_cancelled() => session.Run(() =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        var window = new StudioWindow(book, "Test");
        window.Show();
        window.Navigate(sheet["A1"]);
        Assert.True(window.View.BeginEdit("4"));
        Assert.True(window.View.CommitEdit());
        window.Saved(true);
        Assert.True(window.HasEdits);
        window.Close();
        Assert.True(window.IsVisible);
        Click(window.ClosePrompt!, "Cancel");
        Assert.True(window.IsVisible);
        window.Close();
        Click(window.ClosePrompt!, "Discard");
        Assert.False(window.IsVisible);
    });

    [Fact]
    public Task Finding_opens_trace_and_returns_to_the_same_analysis() => session.Run(() =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Formula = "=1/0";
        book.Recalculate();
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            Click(window, "Analyze");
            var analysis = window.GetLogicalDescendants().OfType<StudioAnalyzer>().Single();
            Click(window, "Trace error");
            Assert.Single(window.GetLogicalDescendants().OfType<StudioErrors>());
            Click(window, "← Analyze");
            Assert.Same(analysis, window.GetLogicalDescendants().OfType<StudioAnalyzer>().Single());
        }
        finally { window.Close(); }
    });

#if SHARPCELL_PREVIEW
    [Fact]
    public Task Form_changes_input_on_a_copy_and_appends_to_the_suite() => session.Run(async () =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Value = 2;
        sheet["B1"].Formula = "=A1*2";
        book.Recalculate();
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            window.Navigate(sheet["B1"]);
            Click(window, "Create test");
            Assert.True(window.View.IsEffectivelyVisible);
            Click(window, "+ Change input");
            using var frame = window.CaptureRenderedFrame();
            var view = window.View;
            var bounds = view.Painter.CellBounds(view.Viewport, new CellPosition(1, 1));
            var point = view.TranslatePoint(new Point(bounds.X + 8, bounds.Y + 8), window)!.Value;
            window.MouseDown(point, MouseButton.Left);
            window.MouseUp(point, MouseButton.Left);
            var fields = window.GetLogicalDescendants().OfType<TextBox>().ToList();
            fields.Single(x => x.PlaceholderText == "New value").Text = "5";
            fields.Single(x => x.PlaceholderText == "Expected value").Text = "10";
            Click(window, "Run test");
            await window.Tests.Pending;
            Assert.Contains("\"passed\": true", window.Tests.DraftResultsJson);
            Assert.Equal(2, sheet["A1"].Value.AsNumber());
            Assert.True(window.Tests.HasUnsavedCases);
            Click(window, "Save test");
            Assert.True(window.Tests.HasUnsavedCases);
            Assert.Contains("Data!A1", window.Tests.SuiteJson);
            Click(window, "Run all");
            await window.Tests.Pending;
            Assert.Contains("\"passed\": true", window.Tests.ResultsJson);
        }
        finally { window.Close(); if (window.ClosePrompt is { } dialog) Click(dialog, "Discard"); }
    });

    [Fact]
    public Task Multiple_cells_and_sheets_roundtrip_through_the_saved_list() => session.Run(async () =>
    {
        var book = new Workbook();
        var data = book.AddSheet("Data");
        var totals = book.AddSheet("Totals");
        data["A1"].Value = 2;
        data["B1"].Value = 3;
        totals["C1"].Formula = "=Data!A1+Data!B1";
        totals["C2"].Formula = "=Data!A1*Data!B1";
        book.Recalculate();
        var panel = new StudioCases(book, (_, _) => { });
        var form = panel.Form;
        panel.StartCase(null);
        void Pick(Cell cell, string field, string text)
        {
            panel.PickCell(cell);
            form.GetLogicalDescendants().OfType<TextBox>().Last(b => b.PlaceholderText == field).Text = text;
        }
        panel.PickCell(totals["C1"]);
        Assert.True(panel.Picking);
        Pick(data["A1"], "New value", "5");
        Click(form, "+ Change input");
        Pick(data["B1"], "New value", "7");
        Assert.True(panel.Picking);
        Pick(totals["C1"], "Expected value", "12");
        Click(form, "+ Check result");
        Pick(totals["C2"], "Expected value", "35");
        Click(form, "Save test");
        Click(panel, "Run all");
        await panel.Pending;
        Assert.Contains("\"passed\": true", panel.ResultsJson);
        Assert.Equal(5, totals["C1"].Value.AsNumber());
        var json = System.Text.Json.JsonSerializer.Deserialize<System.Text.Json.JsonElement[]>(panel.SuiteJson)!;
        panel.StartCase(null, json.Single(), 0);
        Assert.Equal(4, panel.Marks.Count());
        form.GetLogicalDescendants().OfType<TextBox>().Last(b => b.PlaceholderText == "Expected value").Text = "36";
        Click(form, "Save test");
        Click(panel, "Run");
        await panel.Pending;
        Assert.Contains("\"actual\": 35", panel.ResultsJson);
    });

    [Fact]
    public Task Profiler_survives_visits_until_the_next_edit() => session.Run(async () =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["B1"].Formula = "=A1*2";
        book.Recalculate();
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            Click(window, "Profiler");
            var profile = window.GetLogicalDescendants().OfType<StudioProfile>().Single();
            Click(profile, "Run profile");
            await profile.Pending;
            window.Navigate(sheet["B1"]);
            Click(window, "← Profiler");
            Assert.Same(profile, window.GetLogicalDescendants().OfType<StudioProfile>().Single());
            window.Navigate(sheet["A1"]);
            Assert.True(window.View.BeginEdit("4"));
            Assert.True(window.View.CommitEdit());
            Click(window, "Profiler");
            Assert.NotSame(profile, window.GetLogicalDescendants().OfType<StudioProfile>().Single());
        }
        finally { window.Saved(false); window.Close(); }
    });

    [Fact]
    public Task Selected_result_requires_explicit_expected_error_and_runs_without_json() => session.Run(async () =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Formula = "=1";
        sheet["B1"].Formula = "=1/0";
        book.Recalculate();
        var panel = new StudioCases(book, (_, _) => { });
        panel.StartCase(sheet["B1"]);
        Assert.Contains(panel.Form.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "Data!B1");
        Click(panel.Form, "Run test");
        await panel.Pending;
        Assert.Null(panel.DraftResultsJson);
        panel.Form.GetLogicalDescendants().OfType<CheckBox>().Single().IsChecked = true;
        Click(panel.Form, "Run test");
        await panel.Pending;
        Assert.Contains("\"passed\": true", panel.DraftResultsJson);
    });
#endif
}
