using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Grid.Tests.Controls;

public class StudioPanelTests(HeadlessSession session)
{
    [Fact]
    public Task Restores_manual_width_and_opens_comparison_at_minimum_size() => session.Run(() =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Sheet1");
        sheet["A1"].Formula = "=1/0";
        book.Recalculate();
        var window = new StudioWindow(book, "Test") { Width = 820, Height = 480 };
        window.Show();
        try
        {
            window.Navigate(sheet["A1"]);
            var splitter = window.GetLogicalDescendants().OfType<GridSplitter>().Single();
            var grid = Assert.IsType<LayoutGrid>(splitter.Parent);
            var column = grid.ColumnDefinitions[2];
            Assert.Equal(260, column.Width.Value);
            column.Width = new(360);
            using var initial = window.CaptureRenderedFrame();
            var width = window.View.Bounds.Width;
            Assert.True(width > 300);
            Click(window, "Hide inspector");
            using var hidden = window.CaptureRenderedFrame();
            Assert.False(splitter.IsVisible);
            Assert.True(window.View.Bounds.Width > width + 300);
            Click(window, "Show inspector");
            Assert.Equal(360, column.Width.Value);
            Click(window, "Hide inspector");
            Click(window, "Compare");
            Assert.False(window.View.IsEffectivelyVisible);
            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), x => x.Text == "No cell changes found.");
        }
        finally { window.Saved(false); window.Close(); }
    });

    [Fact]
    public Task Comparison_survives_tab_switches_and_defaults_to_opening_state() => session.Run(() =>
    {
        var book = new Workbook();
        book.AddSheet("Data");
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            Click(window, "Compare");
            var comparison = window.GetLogicalDescendants().OfType<StudioComparison>().Single();
            Assert.False(window.View.IsEffectivelyVisible);

            Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), x => x.Text == "No cell changes found.");
            Click(window, "Sheet");
            Click(window, "Compare");
            Assert.Same(comparison, window.GetLogicalDescendants().OfType<StudioComparison>().Single());
        }
        finally { window.Saved(false); window.Close(); }
    });

    [Fact]
    public Task Break_follows_a_changed_result_and_analysis_opens_in_its_own_tab() => session.Run(async () =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["B1"].Formula = "=A1+1";
        book.Recalculate();
        var window = new StudioWindow(book, "Test");
        window.Show();
        try
        {
            window.Navigate(sheet["B1"]);
            Click(window, "Break on change");
            foreach (var address in new[] { "C1", "A1" })
            {
                window.Navigate(sheet[address]);
                Assert.True(window.View.BeginEdit("4"));
                Assert.True(window.View.CommitEdit());
                await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { });
                Assert.Equal(address == "C1" ? "C1" : "B1", window.View.ActiveCell.ToString());
            }
            window.Navigate(sheet["A1"]);
            window.View.Undo();
            await global::Avalonia.Threading.Dispatcher.UIThread.InvokeAsync(() => { });
            Assert.Equal("B1", window.View.ActiveCell.ToString());
            Click(window, "Remove breakpoint");
            Click(window, "Analyze");
            Assert.False(window.View.IsEffectivelyVisible);
#if SHARPCELL_PREVIEW
            Click(window, "Tests");
            Assert.Contains(window.GetLogicalDescendants(), control => control is StudioCases);
#endif
        }
        finally { window.Saved(false); window.Close(); }
    });

    [Fact]
    public void Copy_roundtrips_and_refuses_overwrites_and_settings_recover_from_corruption()
    {
        var dir = Directory.CreateTempSubdirectory();
        try
        {
            var book = new Workbook();
            book.AddSheet("Data")["A1"].Formula = "=2+3";
            book.Recalculate();
            var path = Path.Combine(dir.FullName, "copy.xlsx");
            StudioFiles.SaveCopy(book, path);
            Assert.Equal("=2+3", SharpCell.Xlsx.XlsxReader.Load(path).Sheets[0]["A1"].Formula);
            Assert.Throws<IOException>(() => StudioFiles.SaveCopy(book, path));
            var failed = Path.Combine(dir.FullName, "failed.json");
            Assert.Throws<IOException>(() => StudioFiles.WriteNew(failed, stream =>
            {
                stream.WriteByte(42);
                throw new IOException("Interrupted");
            }));
            Assert.Single(dir.GetFiles());
            var settings = Path.Combine(dir.FullName, "settings.json");
            var value = new StudioSettings(375, false);
            value.Save(settings);
            Assert.Equal(value, StudioSettings.Read(settings));
            File.WriteAllText(settings, "{");
            Assert.Equal(new StudioSettings(), StudioSettings.Read(settings));
        }
        finally { dir.Delete(true); }
    }

    private static void Click(StudioWindow window, string name) =>
        window.GetLogicalDescendants().OfType<Button>().Single(button => button.Content is TextBlock t && t.Text == name)
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
