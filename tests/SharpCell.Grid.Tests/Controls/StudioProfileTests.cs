#if SHARPCELL_PREVIEW
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;

namespace SharpCell.Grid.Tests.Controls;

public class StudioProfileTests(HeadlessSession session)
{
    [Fact]
    public Task Profiles_only_when_requested_and_opens_the_original_cell() => session.Run(async () =>
    {
        var book = new Workbook();
        book.AddSheet("First");
        var target = book.AddSheet("Second");
        var calls = 0;
        book.Functions.Add("TICK", _ => ++calls);
        target["C7"].Formula = "=TICK()";
        Cell? opened = null;
        var panel = new StudioProfile(book, cell => opened = cell);
        var window = new Window { Width = 800, Height = 480, Content = panel };
        window.Show();
        try
        {
            Assert.Equal(0, calls);
            var run = Assert.Single(panel.GetLogicalDescendants().OfType<Button>());
            run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await panel.Pending;
            Assert.Equal(1, calls);
            Assert.Equal(CellValue.Empty, target["C7"].Value);
            var row = Assert.Single(panel.GetLogicalDescendants().OfType<Button>(), b => b != run);
            row.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            Assert.Same(target, opened?.Worksheet);
            Assert.Equal("C7", opened?.Address);
            target["C7"].Value = 42;
            run.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await panel.Pending;
            Assert.Single(panel.GetLogicalDescendants().OfType<Button>());
        }
        finally
        {
            window.Close();
        }
    });
}
#endif
