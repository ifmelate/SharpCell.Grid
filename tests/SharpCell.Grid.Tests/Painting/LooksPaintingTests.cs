namespace SharpCell.Grid.Tests.Painting;

/// <summary>Patterns, gradients, text in runs of fonts, turned, stacked and shrunk text: what SharpCell 0.13 reads from files.</summary>
public class LooksPaintingTests
{
    private static readonly GridViewport Viewport = new(0, 0, 600, 300);
    private static readonly GridColor Black = new(0, 0, 0);
    private static readonly GridColor Red = new(0xFF, 0, 0);
    private static readonly GridColor Blue = new(0, 0, 0xFF);

    // Text half as wide as its font is high per character, so sizes show in widths.
    private static double Measure(string text, GridFont font) => text.Length * font.Size / 2;

    private static (Workbook Workbook, Worksheet Sheet) NewSheet()
    {
        var workbook = new Workbook();
        return (workbook, workbook.AddSheet("S"));
    }

    private static (RecordingCanvas Canvas, GridPainter Painter) Paint(Worksheet sheet)
    {
        var painter = new GridPainter { MeasureText = Measure };
        painter.Layout = SheetLayout.FromWorksheet(sheet, 7);
        var canvas = new RecordingCanvas();
        painter.Paint(canvas, sheet, Viewport, (CellPosition?)null);
        return (canvas, painter);
    }

    // What is drawn in the cells, not on the headers: column letters and row numbers aside.
    private static List<RecordingCanvas.Text> CellTexts(RecordingCanvas canvas) =>
        [.. canvas.Texts.Where(t => t.Bounds.X >= 40 && t.Bounds.Y >= 20)];

    private static RecordingCanvas.Text CellText(RecordingCanvas canvas, string text) => Assert.Single(CellTexts(canvas), t => t.Value == text);

    private static GridRect Bounds(GridPainter painter, string address) => painter.CellBounds(Viewport, Cells.Parse(address));

    [Theory]
    [InlineData(CellFillPattern.DarkGray, 0.75)]
    [InlineData(CellFillPattern.MediumGray, 0.5)]
    [InlineData(CellFillPattern.LightGray, 0.25)]
    [InlineData(CellFillPattern.Gray125, 0.125)]
    [InlineData(CellFillPattern.Gray0625, 0.0625)]
    [InlineData(CellFillPattern.Solid, 1)]
    public void Gray_patterns_cover_their_share_of_the_tile(CellFillPattern pattern, double coverage) =>
        Assert.Equal(coverage, GridPattern.Of(pattern).Coverage);

    [Fact]
    public void Stripes_down_to_the_right_move_right_row_by_row()
    {
        var pattern = GridPattern.Of(CellFillPattern.LightDown);
        for (var y = 0; y < 8; y++)
        {
            Assert.True(pattern.IsSet(y % 4, y));
            Assert.True(pattern.IsSet((y % 4) + 4, y));
            Assert.False(pattern.IsSet((y + 1) % 4, y));
        }
    }

    [Fact]
    public void A_pattern_is_drawn_in_its_colour_over_the_fill()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].Style = CellStyle.Default with { Fill = CellColor.FromRgb(0x0000FF), FillPattern = CellFillPattern.DarkUp, PatternColor = CellColor.FromRgb(0xFF0000) };

        var (canvas, painter) = Paint(sheet);

        var pattern = Assert.Single(canvas.Calls.OfType<RecordingCanvas.Pattern>());
        Assert.Equal(new RecordingCanvas.Pattern(Bounds(painter, "B2"), GridPattern.Of(CellFillPattern.DarkUp), Red, Blue), pattern);
    }

    [Fact]
    public void An_automatic_pattern_is_black_over_the_background()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].Style = CellStyle.Default with { FillPattern = CellFillPattern.Gray125 };

        var (canvas, painter) = Paint(sheet);

        var pattern = Assert.Single(canvas.Calls.OfType<RecordingCanvas.Pattern>());
        Assert.Equal(Black, pattern.Foreground);
        Assert.Equal(painter.Theme.Background, pattern.Background);
    }

    [Fact]
    public void A_patterned_cell_stops_text_running_on_like_a_filled_one()
    {
        // Text runs on over an empty patterned cell, but its gridline stays, as under a fill.
        var (_, sheet) = NewSheet();
        sheet["A1"].Value = "A long heading that runs on";
        sheet["B1"].Style = CellStyle.Default with { FillPattern = CellFillPattern.LightGray };

        var (canvas, painter) = Paint(sheet);

        var b1 = Bounds(painter, "B1");
        Assert.DoesNotContain(canvas.Calls.OfType<RecordingCanvas.Fill>(), f => f.Color == painter.Theme.Background && f.Rect.X == Math.Floor(b1.Right) - 1);
    }

    [Theory]
    [InlineData(0, 0, 0.5, 1, 0.5)]
    [InlineData(90, 0.5, 0, 0.5, 1)]
    [InlineData(45, 0, 0, 1, 1)]
    [InlineData(180, 1, 0.5, 0, 0.5)]
    public void A_linear_gradient_runs_across_the_cell_at_its_angle(double angle, double x1, double y1, double x2, double y2)
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].Style = CellStyle.Default with { Gradient = CellGradient.Linear(CellColor.FromRgb(0xFF0000), CellColor.FromRgb(0x0000FF), angle) };

        var (canvas, painter) = Paint(sheet);

        var gradient = Assert.Single(canvas.Calls.OfType<RecordingCanvas.Gradient>());
        var b2 = Bounds(painter, "B2");
        Assert.Equal(b2, gradient.Rect);
        Assert.Equal(b2.X + x1 * b2.Width, gradient.X1, 6);
        Assert.Equal(b2.Y + y1 * b2.Height, gradient.Y1, 6);
        Assert.Equal(b2.X + x2 * b2.Width, gradient.X2, 6);
        Assert.Equal(b2.Y + y2 * b2.Height, gradient.Y2, 6);
        Assert.Equal([new GridGradientStop(0, Red), new GridGradientStop(1, Blue)], gradient.Stops);
    }

    [Fact]
    public void A_gradient_from_the_centre_paints_rings_from_the_edge_colour_in()
    {
        var (_, sheet) = NewSheet();
        var gradient = new CellGradient([new GradientStop(0, CellColor.FromRgb(0xFF0000)), new GradientStop(1, CellColor.FromRgb(0x0000FF))])
        {
            Type = CellGradientType.Path,
            Left = 0.5,
            Right = 0.5,
            Top = 0.5,
            Bottom = 0.5,
        };
        sheet["B2"].Style = CellStyle.Default with { Gradient = gradient };

        var (canvas, painter) = Paint(sheet);

        var b2 = Bounds(painter, "B2");
        var rings = canvas.Calls.OfType<RecordingCanvas.Fill>().Where(f => f.Rect.X >= b2.X && f.Rect.Right <= b2.Right && f.Rect.Y >= b2.Y && f.Rect.Bottom <= b2.Bottom).ToList();
        Assert.True(rings.Count > 10);
        Assert.Equal(b2, rings[0].Rect);
        Assert.True(rings[0].Color.B > 240 && rings[0].Color.R < 15);
        var centre = rings[^1];
        Assert.Equal(b2.X + b2.Width / 2, centre.Rect.X + centre.Rect.Width / 2, 6);
        Assert.Equal(b2.Y + b2.Height / 2, centre.Rect.Y + centre.Rect.Height / 2, 6);
        Assert.True(centre.Color.R > 240 && centre.Color.B < 15);
    }

    [Fact]
    public void A_gradient_from_the_top_left_corner_grows_from_it()
    {
        var (_, sheet) = NewSheet();
        var gradient = new CellGradient([new GradientStop(0, CellColor.FromRgb(0xFF0000)), new GradientStop(1, CellColor.FromRgb(0x0000FF))]) { Type = CellGradientType.Path };
        sheet["B2"].Style = CellStyle.Default with { Gradient = gradient };

        var (canvas, painter) = Paint(sheet);

        var b2 = Bounds(painter, "B2");
        var rings = canvas.Calls.OfType<RecordingCanvas.Fill>().Where(f => f.Rect.X >= b2.X && f.Rect.Right <= b2.Right && f.Rect.Y >= b2.Y && f.Rect.Bottom <= b2.Bottom).ToList();
        Assert.All(rings, ring => Assert.Equal((b2.X, b2.Y), (ring.Rect.X, ring.Rect.Y)));
        Assert.True(rings[^1].Rect.Width < 3);
    }

    [Fact]
    public void Turned_text_is_drawn_at_its_angle_and_stays_in_its_cell()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].Value = "A heading much wider than its cell";
        sheet["B2"].Style = CellStyle.Default with { TextRotation = 45 };

        var (canvas, painter) = Paint(sheet);

        var text = Assert.Single(canvas.Calls.OfType<RecordingCanvas.RotatedText>());
        Assert.Equal(45, text.Angle);
        Assert.Equal(GridTextAlignment.Left, text.Alignment);
        Assert.True(text.Bounds.Right <= Bounds(painter, "B2").Right);
        Assert.Empty(CellTexts(canvas));
    }

    [Fact]
    public void Stacked_text_is_one_character_a_line_centred()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].Value = "Qtr";
        sheet["B2"].Style = CellStyle.Default with { VerticalText = true };

        var text = CellText(Paint(sheet).Canvas, "Q\nt\nr");

        Assert.Equal(GridTextAlignment.Center, text.Alignment);
        Assert.True(text.Wrap);
    }

    [Fact]
    public void Shrunk_text_gets_a_smaller_font_that_fits_and_does_not_run_on()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].Value = "Twenty characters!!!";
        sheet["B2"].Style = CellStyle.Default with { ShrinkToFit = true };

        var (canvas, painter) = Paint(sheet);

        var text = CellText(canvas, "Twenty characters!!!");
        Assert.True(text.Font.Size < 14.67);
        Assert.Equal(text.Bounds.Width, Measure(text.Value, text.Font), 6);
        Assert.True(text.Bounds.Right <= Bounds(painter, "B2").Right);
    }

    [Fact]
    public void A_shrunk_number_is_not_shown_as_hashes()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].Value = 123456789012.0;
        sheet["B2"].NumberFormat = "#,##0.00";
        sheet["B2"].Style = sheet["B2"].Style with { ShrinkToFit = true };

        var text = Assert.Single(CellTexts(Paint(sheet).Canvas));

        Assert.Equal("123,456,789,012.00", text.Value);
    }

    [Fact]
    public void Runs_are_drawn_one_after_another_in_their_fonts()
    {
        var (_, sheet) = NewSheet();
        var bold = CellFont.Default with { Bold = true, Color = CellColor.FromRgb(0xFF0000) };
        sheet["B2"].RichText = new RichText(new SharpCell.TextRun("Total "), new SharpCell.TextRun("due", bold));

        var (canvas, painter) = Paint(sheet);

        var (total, due) = (CellText(canvas, "Total "), CellText(canvas, "due"));
        Assert.False(total.Font.Bold);
        Assert.True(due.Font.Bold);
        Assert.Equal(Red, due.Color);
        Assert.Equal(painter.Theme.CellText, total.Color);
        Assert.Equal(total.Bounds.X + Measure("Total ", total.Font), due.Bounds.X, 6);
        Assert.Equal(total.Bounds.Bottom, due.Bounds.Bottom, 6);
    }

    [Fact]
    public void Superscript_is_smaller_and_raised()
    {
        var (_, sheet) = NewSheet();
        var raised = CellFont.Default with { Script = CellFontScript.Superscript };
        var lowered = CellFont.Default with { Script = CellFontScript.Subscript };
        sheet["B2"].RichText = new RichText(new SharpCell.TextRun("m"), new SharpCell.TextRun("2", raised));
        sheet["B3"].RichText = new RichText(new SharpCell.TextRun("H"), new SharpCell.TextRun("2", lowered), new SharpCell.TextRun("O"));
        sheet["B3"].Style = CellStyle.Default with { VerticalAlignment = CellVerticalAlignment.Center };

        var canvas = Paint(sheet).Canvas;

        var (m, two) = (CellText(canvas, "m"), CellTexts(canvas).First(t => t.Value == "2"));
        Assert.True(two.Font.Size < m.Font.Size * 0.6);
        Assert.True(two.Bounds.Bottom < m.Bounds.Bottom - 3);
        var (h, sub) = (CellText(canvas, "H"), CellTexts(canvas).Last(t => t.Value == "2"));
        Assert.True(sub.Font.Size < h.Font.Size * 0.6);
        Assert.True(sub.Bounds.Y > h.Bounds.Y);
    }

    [Fact]
    public void Rich_text_runs_on_over_empty_neighbours_by_its_whole_width()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].RichText = new RichText(new SharpCell.TextRun("A rather long "), new SharpCell.TextRun("bold ending", CellFont.Default with { Bold = true }));

        var (canvas, painter) = Paint(sheet);

        var ending = CellText(canvas, "bold ending");
        Assert.True(ending.Bounds.Right > Bounds(painter, "C2").X);
    }

    [Fact]
    public void Wrapped_rich_text_breaks_between_words_and_keeps_runs_together_on_a_line()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].RichText = new RichText(new SharpCell.TextRun("one two "), new SharpCell.TextRun("three", CellFont.Default with { Italic = true }));
        sheet["B2"].Style = CellStyle.Default with { WrapText = true };
        sheet.SetRowHeight(2, 60);

        var canvas = Paint(sheet).Canvas;

        // "one two three" is 13 characters of 7.3 pixels: wider than the 59 pixels inside the cell.
        var lines = CellTexts(canvas).GroupBy(t => t.Bounds.Bottom).OrderBy(g => g.Key).Select(g => string.Concat(g.OrderBy(t => t.Bounds.X).Select(t => t.Value))).ToList();
        Assert.Equal(["one two", "three"], lines);
    }

    [Fact]
    public void A_run_without_a_font_takes_the_cells()
    {
        var (_, sheet) = NewSheet();
        sheet["B2"].RichText = new RichText(new SharpCell.TextRun("plain"), new SharpCell.TextRun("bold", CellFont.Default with { Bold = true }));
        sheet["B2"].Style = CellStyle.Default with { Font = CellFont.Default with { Italic = true } };

        var canvas = Paint(sheet).Canvas;

        Assert.True(CellText(canvas, "plain").Font.Italic);
        Assert.False(CellText(canvas, "bold").Font.Italic);
    }

    [Fact]
    public void Empty_cells_show_the_fill_of_their_row_and_column()
    {
        var (_, sheet) = NewSheet();
        sheet.SetRowStyle(2, CellStyle.Default with { Fill = CellColor.FromRgb(0xFF0000) });
        sheet.SetColumnStyle(4, CellStyle.Default with { Fill = CellColor.FromRgb(0x0000FF) });

        var (canvas, painter) = Paint(sheet);

        var fills = canvas.Calls.OfType<RecordingCanvas.Fill>().ToList();
        Assert.Contains(fills, f => f.Color == Red && f.Rect == Bounds(painter, "B2"));
        Assert.Contains(fills, f => f.Color == Blue && f.Rect == Bounds(painter, "D5"));
    }

    [Fact]
    public void A_canvas_without_patterns_or_gradients_fills_with_their_colours()
    {
        var canvas = new PlainCanvas();
        IGridCanvas grid = canvas;

        grid.FillPattern(new GridRect(0, 0, 8, 8), GridPattern.Of(CellFillPattern.MediumGray), Black, new GridColor(0xFF, 0xFF, 0xFF));
        Assert.Equal(new GridColor(0x80, 0x80, 0x80), Assert.Single(canvas.Fills).Color);

        canvas.Fills.Clear();
        grid.FillLinearGradient(new GridRect(0, 0, 10, 4), 0, 2, 10, 2, [new GridGradientStop(0, Red), new GridGradientStop(1, Blue)]);
        Assert.Equal(10, canvas.Fills.Count);
        Assert.True(canvas.Fills[0].Color.R > canvas.Fills[^1].Color.R);
        Assert.True(canvas.Fills[0].Color.B < canvas.Fills[^1].Color.B);
    }

    [Fact]
    public void A_gradients_colour_blends_between_the_stops_around_it()
    {
        GridGradientStop[] stops = [new(0, Red), new(0.5, Black), new(1, Blue)];

        Assert.Equal(Red, GridGradientStop.ColorAt(stops, -1));
        Assert.Equal(new GridColor(0x80, 0, 0), GridGradientStop.ColorAt(stops, 0.25));
        Assert.Equal(Black, GridGradientStop.ColorAt(stops, 0.5));
        Assert.Equal(Blue, GridGradientStop.ColorAt(stops, 2));
    }

    private sealed class PlainCanvas : IGridCanvas
    {
        public List<RecordingCanvas.Fill> Fills { get; } = [];

        public void FillRectangle(GridRect rect, GridColor color) => Fills.Add(new RecordingCanvas.Fill(rect, color));

        public void StrokeRectangle(GridRect rect, GridColor color, double thickness)
        {
        }

        public void DrawLine(double x1, double y1, double x2, double y2, GridColor color, double thickness = 1, GridDash dash = GridDash.Solid)
        {
        }

        public void DrawText(string text, GridRect bounds, GridTextAlignment alignment, GridVerticalAlignment verticalAlignment, GridColor color, GridFont font, bool wrap)
        {
        }
    }
}
