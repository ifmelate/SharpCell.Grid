using System;
using System.Collections.Generic;
using System.Globalization;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace SharpCell.Grid.Avalonia;

/// <summary>Paints a grid through an Avalonia drawing context.</summary>
internal sealed class AvaloniaGridCanvas : IGridCanvas
{
    private readonly DrawingContext context;
    private readonly Dictionary<GridColor, IImmutableSolidColorBrush> brushes = new();
    private readonly Dictionary<(GridColor, double, GridDash), ImmutablePen> pens = new();

    public AvaloniaGridCanvas(DrawingContext context)
    {
        this.context = context;
    }

    public void FillRectangle(GridRect rect, GridColor color) => context.FillRectangle(Brush(color), ToRect(rect));

    public void StrokeRectangle(GridRect rect, GridColor color, double thickness) =>
        context.DrawRectangle(null, Pen(color, thickness, GridDash.Solid), ToRect(rect));

    public void DrawLine(double x1, double y1, double x2, double y2, GridColor color, double thickness = 1, GridDash dash = GridDash.Solid) =>
        context.DrawLine(Pen(color, thickness, dash), new Point(x1, y1), new Point(x2, y2));

    public void DrawText(string text, GridRect bounds, GridTextAlignment alignment, GridVerticalAlignment verticalAlignment, GridColor color, GridFont font, bool wrap)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        var formatted = Format(text, font, Brush(color));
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

        // Whole pixels keep glyphs crisp and frames the same from run to run.
        using (context.PushClip(ToRect(bounds)))
            context.DrawText(formatted, new Point(Math.Round(x), Math.Round(y)));
    }

    public void DrawRotatedText(string text, GridRect bounds, GridTextAlignment alignment, GridVerticalAlignment verticalAlignment, GridColor color, GridFont font, double angle)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;

        // The box around the turned text is placed by the alignments; the text turns about its centre.
        var formatted = Format(text, font, Brush(color));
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

        // Avalonia turns clockwise for a positive angle, Excel counter-clockwise.
        var turn = Matrix.CreateTranslation(-width / 2, -height / 2) * Matrix.CreateRotation(-radians) * Matrix.CreateTranslation(x, y);
        using (context.PushClip(ToRect(bounds)))
        using (context.PushTransform(turn))
            context.DrawText(formatted, default);
    }

    public void FillLinearGradient(GridRect rect, double x1, double y1, double x2, double y2, IReadOnlyList<GridGradientStop> stops)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        // Relative points are turned into absolute ones over the rectangle, the gradient running at
        // right angles to its lines there.
        var gradientStops = new GradientStops();
        foreach (var stop in stops)
            gradientStops.Add(new global::Avalonia.Media.GradientStop(ToColor(stop.Color), stop.Offset));
        var brush = new LinearGradientBrush
        {
            GradientStops = gradientStops,
            StartPoint = new RelativePoint((x1 - rect.X) / rect.Width, (y1 - rect.Y) / rect.Height, RelativeUnit.Relative),
            EndPoint = new RelativePoint((x2 - rect.X) / rect.Width, (y2 - rect.Y) / rect.Height, RelativeUnit.Relative),
        };
        context.FillRectangle(brush, ToRect(rect));
    }

    public void FillPattern(GridRect rect, GridPattern pattern, GridColor foreground, GridColor background)
    {
        if (rect.Width <= 0 || rect.Height <= 0)
            return;

        // The tile is placed from the rectangle's corner, so it is moved back to the canvas's grid
        // of tiles; its pixels stay sharp, never smoothed.
        var (offsetX, offsetY) = (Modulo(rect.X, PatternSize), Modulo(rect.Y, PatternSize));
        var brush = new ImageBrush(PatternBitmap(pattern, foreground, background))
        {
            TileMode = TileMode.Tile,
            Stretch = Stretch.None,
            AlignmentX = AlignmentX.Left,
            AlignmentY = AlignmentY.Top,
            SourceRect = new RelativeRect(0, 0, PatternSize, PatternSize, RelativeUnit.Absolute),
            DestinationRect = new RelativeRect(-offsetX, -offsetY, PatternSize, PatternSize, RelativeUnit.Absolute),
        };
        using (context.PushRenderOptions(new RenderOptions { BitmapInterpolationMode = BitmapInterpolationMode.None, EdgeMode = EdgeMode.Aliased }))
            context.FillRectangle(brush, ToRect(rect));
    }

    private const int PatternSize = 8;

    private static double Modulo(double value, double size) => value - Math.Floor(value / size) * size;

    // The tiles drawn so far, which stay the same for each pattern and pair of colours.
    private static readonly Dictionary<(GridPattern, GridColor, GridColor), WriteableBitmap> PatternBitmaps = new();

    private static WriteableBitmap PatternBitmap(GridPattern pattern, GridColor foreground, GridColor background)
    {
        lock (PatternBitmaps)
        {
            if (PatternBitmaps.TryGetValue((pattern, foreground, background), out var bitmap))
                return bitmap;

            bitmap = new WriteableBitmap(new PixelSize(PatternSize, PatternSize), new Vector(96, 96), PixelFormat.Bgra8888, AlphaFormat.Unpremul);
            var pixels = new byte[PatternSize * PatternSize * 4];
            for (var y = 0; y < PatternSize; y++)
            {
                for (var x = 0; x < PatternSize; x++)
                {
                    var color = pattern.IsSet(x, y) ? foreground : background;
                    var i = (y * PatternSize + x) * 4;
                    (pixels[i], pixels[i + 1], pixels[i + 2], pixels[i + 3]) = (color.B, color.G, color.R, color.A);
                }
            }

            using (var buffer = bitmap.Lock())
            {
                for (var y = 0; y < PatternSize; y++)
                    Marshal.Copy(pixels, y * PatternSize * 4, buffer.Address + y * buffer.RowBytes, PatternSize * 4);
            }

            PatternBitmaps[(pattern, foreground, background)] = bitmap;
            return bitmap;
        }
    }

    private static Color ToColor(GridColor color) => Color.FromArgb(color.A, color.R, color.G, color.B);

    /// <summary>Lays out one line of text in a font, for drawing or for measuring.</summary>
    public static FormattedText Format(string text, GridFont font, IBrush? brush)
    {
        var typeface = new Typeface(new FontFamily(font.Family), font.Italic ? FontStyle.Italic : FontStyle.Normal, font.Bold ? FontWeight.Bold : FontWeight.Normal);
        var formatted = new FormattedText(text, CultureInfo.InvariantCulture, FlowDirection.LeftToRight, typeface, font.Size, brush);
        if (font.Underline || font.Strikethrough)
        {
            var decorations = new TextDecorationCollection();
            if (font.Underline)
                decorations.AddRange(TextDecorations.Underline);
            if (font.Strikethrough)
                decorations.AddRange(TextDecorations.Strikethrough);
            formatted.SetTextDecorations(decorations);
        }

        return formatted;
    }

    private IImmutableSolidColorBrush Brush(GridColor color)
    {
        if (!brushes.TryGetValue(color, out var brush))
            brushes[color] = brush = new ImmutableSolidColorBrush(Color.FromArgb(color.A, color.R, color.G, color.B));
        return brush;
    }

    private ImmutablePen Pen(GridColor color, double thickness, GridDash dash)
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
            var style = pattern is null ? null : new ImmutableDashStyle(pattern, 0);
            pens[(color, thickness, dash)] = pen = new ImmutablePen(Brush(color), thickness, style, PenLineCap.Flat);
        }

        return pen;
    }

    private static Rect ToRect(GridRect rect) => new(rect.X, rect.Y, rect.Width, rect.Height);
}
