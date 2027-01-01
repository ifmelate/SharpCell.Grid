using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;
using SharpCell.Xlsx;

namespace SharpCell.Grid.Tests.Controls;

public class StudioLayoutTests(HeadlessSession session)
{
    [Fact]
    public Task Can_switch_views_and_return_to_the_selected_cell() => session.Run(async () =>
    {
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        var book = XlsxReader.Load(Path.Combine(root, "samples/SharpCell.Grid.Sample/budget.xlsx"));
        StudioDemo.Format(book);
        book.Recalculate();
        var window = new StudioWindow(book, "budget.xlsx");
        window.Show();
        try
        {
            window.Navigate(book.Sheets[0]["F2"]);
            void Frame(string name)
            {
                using var frame = window.CaptureRenderedFrame();
                Assert.NotNull(frame);
                if (Environment.GetEnvironmentVariable("SHARPCELL_STUDIO_FRAMES") is { } folder)
                    frame.Save(Path.Combine(folder, name + ".png"), new global::Avalonia.Media.Imaging.PngBitmapEncoderOptions());
            }
            Frame("inspector");
#if SHARPCELL_PREVIEW
            void Click(string name) =>
                window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is TextBlock t && t.Text == name)
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Click("Tests");
            Frame("tests-empty");
            Click("New test");
            window.Tests.PickCell(book.Sheets[0]["B2"]);
            var form = window.Tests.Form;
            form.GetLogicalDescendants().OfType<TextBox>().Single(b => b.PlaceholderText == "New value").Text = "1350";
            Click("+ Check result");
            window.Tests.PickCell(book.Sheets[0]["F2"]);
            form.GetLogicalDescendants().OfType<TextBox>().Single(b => b.PlaceholderText == "Expected value").Text = "1040";
            Click("Run test");
            await window.Tests.Pending;
            Assert.Contains("\"passed\": true", window.Tests.DraftResultsJson);
            Frame("test-builder");
            Click("Save test");
            Click("Run all");
            await window.Tests.Pending;
            Frame("test-list");
            Click("Sheet");
#endif
            window.Width = window.MinWidth;
            window.Height = window.MinHeight;
            await Task.Yield();
            Frame("compact");
            var selected = window.View.Painter.CellBounds(window.View.Viewport, new CellPosition(2, 6));
            Assert.True(selected.Right <= window.View.Bounds.Width + 1);
            window.Width = 1220;
            window.Height = 780;
            foreach (var name in new[] { "Graph", "Compare", "Errors", "Analyze",
#if SHARPCELL_PREVIEW
                "Profiler", "Tests",
#endif
                "Sheet" })
            {
                if (name == "Errors")
                {
                    book.Sheets[0]["B2"].Formula = "=1/0";
                    book.Recalculate();
                }
                var tab = window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is TextBlock t && t.Text == name);
                tab.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Assert.Equal(name == "Sheet", window.View.IsEffectivelyVisible);
                if (name == "Compare")
                {
                    var previous = book.Clone();
                    previous.Sheets[0]["B2"].Value = 1050;
                    previous.Sheets[0]["C3"].Formula = "=B3*10";
                    previous.Recalculate();
                    var comparison = window.GetLogicalDescendants().OfType<StudioComparison>().Single();
                    comparison.ShowComparison(previous, "budget-previous.xlsx");
                    Assert.Contains(comparison.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "=B3*10");
                }
                if (name == "Errors")
                {
                    Assert.Contains(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text?.Contains("Possible origin") == true);
                }
#if SHARPCELL_PREVIEW
                if (name == "Profiler")
                {
                    var profile = window.GetLogicalDescendants().OfType<StudioProfile>().Single();
                    var run = profile.GetLogicalDescendants().OfType<Button>().Single();
                    run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    await profile.Pending;
                    Assert.True(profile.GetLogicalDescendants().OfType<Button>().Count() > 1);
                }
#endif
                Frame(name.ToLowerInvariant());
            }
            Assert.Equal(new CellPosition(2, 6), window.View.ActiveCell);
            Assert.True(window.View.BeginEdit("=1+2"));
            Assert.True(window.View.CommitEdit());
            var compare = window.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is TextBlock { Text: "Compare" });
            compare.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Contains(window.GetLogicalDescendants().OfType<Button>(), b => b.Content as string == "Refresh comparison");
            Assert.DoesNotContain(window.GetLogicalDescendants().OfType<TextBlock>(), t => t.Text == "=B3*10");
        }
        finally
        {
            window.Saved(false);
            window.Close();
            if (window.ClosePrompt is { } dialog)
                dialog.GetLogicalDescendants().OfType<Button>().Single(b => b.Content is TextBlock { Text: "Discard" })
                    .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
    });
}
