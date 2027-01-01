using System;
using System.Collections.Generic;

namespace SharpCell.Grid;

/// <summary>
/// What <see cref="GridPainter"/> paints on. Each UI framework implements it over its own drawing
/// API; coordinates are device-independent pixels from the grid's top-left corner.
/// </summary>
public interface IGridCanvas
{
    /// <summary>Fills a rectangle.</summary>
    void FillRectangle(GridRect rect, GridColor color);

    /// <summary>Draws the outline of a rectangle, the stroke centred on its edges.</summary>
    void StrokeRectangle(GridRect rect, GridColor color, double thickness);

    /// <summary>
    /// Draws a line, centred on the coordinates. One-pixel lines of the grid lie on pixel centres,
    /// such as <c>x = 63.5</c>.
    /// </summary>
    void DrawLine(double x1, double y1, double x2, double y2, GridColor color, double thickness = 1, GridDash dash = GridDash.Solid);

    /// <summary>
    /// Draws text placed inside the bounds and cut off at them: one line, or wrapped onto as many
    /// lines as the width needs.
    /// </summary>
    void DrawText(string text, GridRect bounds, GridTextAlignment alignment, GridVerticalAlignment verticalAlignment, GridColor color, GridFont font, bool wrap);

    /// <summary>
    /// Draws one line of text turned by an angle, as Excel's text orientation: the box around the
    /// turned text is placed inside the bounds by the alignments, and the text is cut off at them.
    /// Without an implementation of its own, a canvas draws the text unturned.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="bounds">Where the text may be drawn.</param>
    /// <param name="alignment">Where the turned text sits across the bounds.</param>
    /// <param name="verticalAlignment">Where it sits from top to bottom.</param>
    /// <param name="color">The text's colour.</param>
    /// <param name="font">The font.</param>
    /// <param name="angle">The angle in degrees, -90 to 90: positive turns the text counter-clockwise, reading upwards.</param>
    void DrawRotatedText(string text, GridRect bounds, GridTextAlignment alignment, GridVerticalAlignment verticalAlignment, GridColor color, GridFont font, double angle) =>
        DrawText(text, bounds, alignment, verticalAlignment, color, font, wrap: false);

    /// <summary>
    /// Fills a rectangle with a gradient from one point to another: the colour is the same along
    /// each line at right angles to it, and beyond the points it stays that of the first or last
    /// stop. Without an implementation of its own, a canvas fills strips across the gradient.
    /// </summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="x1">Where the gradient starts, across.</param>
    /// <param name="y1">Where it starts, down.</param>
    /// <param name="x2">Where it ends, across.</param>
    /// <param name="y2">Where it ends, down.</param>
    /// <param name="stops">The colours, in order of offset.</param>
    void FillLinearGradient(GridRect rect, double x1, double y1, double x2, double y2, IReadOnlyList<GridGradientStop> stops)
    {
        ArgumentNullException.ThrowIfNull(stops);
        var (dx, dy) = (x2 - x1, y2 - y1);
        var length = dx * dx + dy * dy;
        var across = Math.Abs(dx) >= Math.Abs(dy);
        var size = across ? rect.Width : rect.Height;
        var count = (int)Math.Clamp(Math.Ceiling(size), 1, 256);
        for (var i = 0; i < count; i++)
        {
            var (from, to) = (size * i / count, size * (i + 1) / count);
            var (x, y) = across ? (rect.X + (from + to) / 2, rect.Y + rect.Height / 2) : (rect.X + rect.Width / 2, rect.Y + (from + to) / 2);
            var offset = length == 0 ? 0 : ((x - x1) * dx + (y - y1) * dy) / length;
            var strip = across ? new GridRect(rect.X + from, rect.Y, to - from, rect.Height) : new GridRect(rect.X, rect.Y + from, rect.Width, to - from);
            FillRectangle(strip, GridGradientStop.ColorAt(stops, offset));
        }
    }

    /// <summary>
    /// Fills a rectangle with a pattern of pixels tiled from the canvas's top-left corner, so that
    /// neighbouring cells with the same pattern join up. Without an implementation of its own, a
    /// canvas fills the rectangle with the two colours blended by the pattern's coverage.
    /// </summary>
    /// <param name="rect">The rectangle.</param>
    /// <param name="pattern">The pattern's pixels.</param>
    /// <param name="foreground">The colour of the pattern's set pixels.</param>
    /// <param name="background">The colour of the others.</param>
    void FillPattern(GridRect rect, GridPattern pattern, GridColor foreground, GridColor background) =>
        FillRectangle(rect, GridGradientStop.Blend(background, foreground, pattern.Coverage));
}
