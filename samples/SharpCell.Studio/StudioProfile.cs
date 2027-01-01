#if SHARPCELL_PREVIEW
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Avalonia.Media;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Studio;

internal sealed class StudioProfile : UserControl
{
    private static readonly IBrush Ink = Brush.Parse("#152C40");
    private static readonly IBrush Muted = Brush.Parse("#52697D");
    private static readonly IBrush Teal = Brush.Parse("#087F75");
    private static readonly IBrush Line = Brush.Parse("#D9E4EA");
    private readonly StackPanel rows = new() { Spacing = 6 };
    private readonly TextBlock summary = Label("Ready to measure all sheets", 14, Ink, true);

    internal Task Pending { get; private set; } = Task.CompletedTask;

    internal StudioProfile(Workbook book, Action<Cell> navigate)
    {
        Background = Brush.Parse("#F5F7FA");
        var run = new Button
        {
            Content = Label("Run profile", 14, Brushes.White, true),
            Background = Teal, Padding = new Thickness(18, 10), CornerRadius = new CornerRadius(7),
            HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center
        };
        var intro = new StackPanel
        {
            Spacing = 5, Children =
            {
                Label("Formula performance", 20, Ink, true),
                Label("Run a full recalculation on a copy. Custom functions run again.", 13, Muted)
            }
        };
        var header = new LayoutGrid { ColumnDefinitions = new("*,Auto"), Children = { intro, run } };
        LayoutGrid.SetColumn(run, 1);
        rows.Children.Add(Card(new StackPanel
        {
            Spacing = 8, Children =
            {
                Label("Find slow formulas", 16, Ink, true),
                Label("Timings include retries for pending inputs. Each input has its own evaluation time.", 13, Muted),
                Label("Select a result to open its cell. Run again to check how consistent the timing is.", 13, Muted)
            }
        }));
        var body = new StackPanel
        {
            Margin = new Thickness(22, 18), MinWidth = 640, Spacing = 16,
            Children = { header, summary, rows }
        };
        var scroll = new ScrollViewer
        {
            Content = body, HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Auto
        };
        Content = scroll;
        CancellationTokenSource? active = null;
        DetachedFromVisualTree += (_, _) => active?.Cancel();
        run.Click += (_, _) =>
        {
            if (active is not null) active.Cancel();
            else Pending = Measure();
        };

        async Task Measure()
        {
            using var cancel = new CancellationTokenSource();
            active = cancel;
            run.Content = Label("Cancel", 14, Brushes.White, true);
            summary.Text = "Recalculating a copy…";
            rows.Children.Clear();
            try
            {
                // Keep UI edits independent if the user leaves this tab during calculation.
                var snapshot = book.Clone();
                var results = await Task.Run(() => snapshot.Profile(cancel.Token), cancel.Token);
                cancel.Token.ThrowIfCancellationRequested();
                Display(results);
            }
            catch (OperationCanceledException) { summary.Text = "Measurement cancelled"; }
            catch (Exception ex) { summary.Text = ex.Message; }
            finally
            {
                active = null;
                run.Content = Label("Run profile", 14, Brushes.White, true);
            }
        }

        void Display(IReadOnlyList<FormulaTiming> results)
        {
            var ticks = results.Sum(r => r.Elapsed.Ticks);
            var count = results.Count == 1 ? "1 formula" : $"{results.Count:N0} formulas";
            summary.Text = results.Count == 0 ? "No formulas to measure" :
                $"{count}   ·   {Duration(TimeSpan.FromTicks(ticks))} evaluating   ·   Slowest first";
            rows.Children.Clear();
            if (results.Count == 0) return;
            rows.Children.Add(Columns(Label("Cell", 12, Muted), Label("Formula", 12, Muted),
                Label("Attempts", 12, Muted), Label("Time", 12, Muted), Label("Share", 12, Muted)));
            void More(int start)
            {
                int end = Math.Min(start + 50, results.Count);
                for (int i = start; i < end; i++)
                    rows.Children.Add(Result(results[i], ticks, c => navigate(book[c.Worksheet.Name][c.Address])));
                if (end == results.Count) return;
                var more = new Button { Content = Label("Show more", 13, Teal, true) };
                more.Click += (_, _) =>
                {
                    rows.Children.Remove(more);
                    More(end);
                };
                rows.Children.Add(more);
            }
            More(0);
        };
    }

    private static Button Result(FormulaTiming timing, long total, Action<Cell> navigate)
    {
        var cell = timing.Cell;
        var address = $"{cell.Worksheet.Name}!{cell.Address}";
        var fraction = total == 0 ? 0 : (double)timing.Elapsed.Ticks / total;
        var share = new StackPanel
        {
            Spacing = 4, VerticalAlignment = VerticalAlignment.Center,
            Children =
            {
                Label($"{fraction:P1}", 12, Ink),
                new Border
                {
                    Background = Line, Height = 4, Width = 70, HorizontalAlignment = HorizontalAlignment.Left,
                    Child = new Border { Background = Teal, Width = 70 * fraction, HorizontalAlignment = HorizontalAlignment.Left }
                }
            }
        };
        var button = new Button
        {
            Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8), Padding = new Thickness(0, 10),
            HorizontalAlignment = HorizontalAlignment.Stretch, HorizontalContentAlignment = HorizontalAlignment.Stretch,
            Content = Columns(Label(address, 13, Teal, true), Label(cell.Formula ?? "", 13, Ink),
                Label($"{timing.Attempts:N0}", 13, Muted), Label(Duration(timing.Elapsed), 13, Ink, true), share)
        };
        ToolTip.SetTip(button, $"{address}   {cell.Formula}");
        button.Click += (_, _) => navigate(cell);
        return button;
    }

    private static LayoutGrid Columns(params Control[] fields)
    {
        var line = new LayoutGrid { ColumnDefinitions = new("140,*,74,98,72"), Margin = new Thickness(14, 0) };
        for (int i = 0; i < fields.Length; i++)
        {
            LayoutGrid.SetColumn(fields[i], i);
            line.Children.Add(fields[i]);
        }
        return line;
    }

    private static string Duration(TimeSpan time) => time.TotalMilliseconds >= 1
        ? $"{time.TotalMilliseconds:N2} ms" : $"{time.TotalMicroseconds:N1} µs";

    private static Border Card(Control child) => new()
    {
        Child = child, Padding = new Thickness(20), CornerRadius = new CornerRadius(10),
        Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(1)
    };

    private static TextBlock Label(string text, double size, IBrush brush, bool bold = false) => new()
    {
        Text = text, FontSize = size, Foreground = brush, VerticalAlignment = VerticalAlignment.Center,
        FontWeight = bold ? FontWeight.SemiBold : FontWeight.Normal, TextTrimming = TextTrimming.CharacterEllipsis,
        Margin = new Thickness(0, 0, 6, 0)
    };
}
#endif
