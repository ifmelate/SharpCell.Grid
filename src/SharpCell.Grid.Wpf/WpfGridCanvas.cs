using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;

namespace SharpCell.Grid.Wpf;

/// <summary>Paints a grid through a WPF drawing context.</summary>
internal sealed class WpfGridCanvas : IGridCanvas
{
    private readonly DrawingContext context;
    private readonly double pixelsPerDip;
    private readonly Dictionary<GridColor, SolidColorBrush> brushes = new();
    private readonly Dictionary<(GridColor, double, GridDash), Pen> pens = new();

    public WpfGridCanvas(DrawingContext context, double pixelsPerDip)
    {
        this.context = context;
        this.pixelsPerDip = pixelsPerDip;
    }

    public void FillRectangle(GridRect rect, GridColor color) => context.DrawRectangle(Brush(color), null, ToRect(rect));

    public void StrokeRectangle(GridRect rect, GridColor color, double thickness) =>
        context.DrawRectangle(null, Pen(color, thickness, GridDash.Solid), ToRect(rect));

    public void DrawLine(double x1, double y1, double x2, double y2, GridColor color, double thickness = 1, GridDash dash = GridDash.Solid) =>
        context.DrawLine(Pen(color, thickness, dash), new Point(x1, y1), new Point(x2, y2));

    public void DrawText(string text, GridRect bounds, GridTextAlignment alignment, GridVerticalAlignment verticalAlignment, GridColor color, GridFont font, bool wrap)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var formatted = Format(text, font, Brush(color), pixelsPerDip);
        if (wrap)
        {
            formatted.MaxTextWidth = bounds.Width;
            formatted.TextAlignment = alignment switch
            {
                GridTextAlignment.Left => TextAlignment.Left,
                GridTextAlignment.Right => TextAlignment.Right,
                _ => TextAlignment.Center,
            };
        }

        var width = wrap ? bounds.Width : formatted.WidthIncludingTrailingWhitespace;
        var x = wrap ? bounds.X : alignment switch
        {
            GridTextAlignment.Left => bounds.X,
            GridTextAlignment.Right => bounds.Right - width,
            _ => bounds.X + (bounds.Width - width) / 2,
        };
        var y = verticalAlignment switch
        {
            GridVerticalAlignment.Top => bounds.Y,
            GridVerticalAlignment.Bottom => bounds.Bottom - formatted.Height,
            _ => bounds.Y + (bounds.Height - formatted.Height) / 2,
        };

        // Whole pixels keep glyphs crisp.
        context.PushClip(new RectangleGeometry(ToRect(bounds)));
        context.DrawText(formatted, new Point(Math.Round(x), Math.Round(y)));
        context.Pop();
    }

    public void DrawRotatedText(string text, GridRect bounds, GridTextAlignment alignment, GridVerticalAlignment verticalAlignment, GridColor color, GridFont font, double angle)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        // The box around the turned text is placed by the alignments; the text turns about its centre.
        var formatted = Format(text, font, Brush(color), pixelsPerDip);
        var (width, height) = (formatted.Width, formatted.Height);
        var radians = angle * Math.PI / 180;
        var (cos, sin) = (Math.Abs(Math.Cos(radians)), Math.Abs(Math.Sin(radians)));
        var (boxWidth, boxHeight) = (width * cos + height * sin, width * sin + height * cos);
        var x = alignment switch
        {
            GridTextAlignment.Left => bounds.X + boxWidth / 2,
            GridTextAlignment.Right => bounds.Right - boxWidth / 2,
            _ => bounds.X + bounds.Width / 2,
        };
        var y = verticalAlignment switch
        {
            GridVerticalAlignment.Top => bounds.Y + boxHeight / 2,
            GridVerticalAlignment.Bottom => bounds.Bottom - boxHeight / 2,
            _ => bounds.Y + bounds.Height / 2,
        };

        // WPF turns clockwise for a positive angle, Excel counter-clockwise.
        var turn = Matrix.Identity;
        turn.Translate(-width / 2, -height / 2);
        turn.Rotate(-angle);
        turn.Translate(x, y);
        context.PushClip(new RectangleGeometry(ToRect(bounds)));
        context.PushTransform(new MatrixTransform(turn));
        context.DrawText(formatted, default);
        context.Pop();
        context.Pop();
    }

    public void FillLinearGradient(GridRect rect, double x1, double y1, double x2, double y2, IReadOnlyList<GridGradientStop> stops)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;
        var gradientStops = new GradientStopCollection();
        foreach (var stop in stops)
            gradientStops.Add(new System.Windows.Media.GradientStop(ToColor(stop.Color), stop.Offset));
        var brush = new LinearGradientBrush(gradientStops, new Point(x1, y1), new Point(x2, y2)) { MappingMode = BrushMappingMode.Absolute };
        brush.Freeze();
        context.DrawRectangle(brush, null, ToRect(rect));
    }

    public void FillPattern(GridRect rect, GridPattern pattern, GridColor foreground, GridColor background)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;
        context.DrawRectangle(PatternBrush(pattern, foreground, background), null, ToRect(rect));
    }

    private const int PatternSize = 8;

    private readonly Dictionary<(GridPattern, GridColor, GridColor), DrawingBrush> patternBrushes = new();

    // A tile of square pixels, repeated from the canvas's top-left corner, its edges never smoothed.
    private DrawingBrush PatternBrush(GridPattern pattern, GridColor foreground, GridColor background)
    {
        if (patternBrushes.TryGetValue((pattern, foreground, background), out var brush))
            return brush;

        var pixels = new GeometryGroup();
        for (var y = 0; y < PatternSize; y++)
        {
            for (var x = 0; x < PatternSize; x++)
            {
                if (pattern.IsSet(x, y))
                    pixels.Children.Add(new RectangleGeometry(new Rect(x, y, 1, 1)));
            }
        }

        var tile = new DrawingGroup();
        tile.Children.Add(new GeometryDrawing(Brush(background), null, new RectangleGeometry(new Rect(0, 0, PatternSize, PatternSize))));
        tile.Children.Add(new GeometryDrawing(Brush(foreground), null, pixels));
        RenderOptions.SetEdgeMode(tile, EdgeMode.Aliased);
        brush = new DrawingBrush(tile)
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            Viewbox = new Rect(0, 0, PatternSize, PatternSize),
            ViewboxUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, PatternSize, PatternSize),
            ViewportUnits = BrushMappingMode.Absolute,
        };
        brush.Freeze();
        patternBrushes[(pattern, foreground, background)] = brush;
        return brush;
    }

    private static Color ToColor(GridColor color) => Color.FromArgb(color.A, color.R, color.G, color.B);

    /// <summary>Lays out text in a font, for drawing or for measuring.</summary>
    public static FormattedText Format(string text, GridFont font, Brush brush, double pixelsPerDip)
    {
        var typeface = new Typeface(new FontFamily(font.Family), font.Italic ? FontStyles.Italic : FontStyles.Normal, font.Bold ? FontWeights.Bold : FontWeights.Normal, FontStretches.Normal);
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, font.Size, brush, pixelsPerDip);
        if (font.Underline || font.Strikethrough)
        {
            var decorations = new TextDecorationCollection();
            if (font.Underline)
                decorations.Add(TextDecorations.Underline);
            if (font.Strikethrough)
                decorations.Add(TextDecorations.Strikethrough);
            formatted.SetTextDecorations(decorations);
        }

        return formatted;
    }

    private SolidColorBrush Brush(GridColor color)
    {
        if (!brushes.TryGetValue(color, out var brush))
        {
            brush = new SolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
            brush.Freeze();
            brushes[color] = brush;
        }

        return brush;
    }

    private Pen Pen(GridColor color, double thickness, GridDash dash)
    {
        if (!pens.TryGetValue((color, thickness, dash), out var pen))
        {
            // Dash lengths are in multiples of the line's thickness.
            double[]? pattern = dash switch
            {
                GridDash.Dash => [3, 1],
                GridDash.Dot => [1, 1],
                GridDash.DashDot => [3, 1, 1, 1],
                GridDash.DashDotDot => [3, 1, 1, 1, 1, 1],
                GridDash.Hair => [1, 1],
                _ => null,
            };
            pen = new Pen(Brush(color), thickness)
            {
                StartLineCap = PenLineCap.Flat,
                EndLineCap = PenLineCap.Flat,
                DashCap = PenLineCap.Flat,
                DashStyle = pattern is null ? DashStyles.Solid : new DashStyle(pattern, 0),
            };
            pen.Freeze();
            pens[(color, thickness, dash)] = pen;
        }

        return pen;
    }

    private static Rect ToRect(GridRect rect) => new(rect.X, rect.Y, Math.Max(0, rect.Width), Math.Max(0, rect.Height));
}
