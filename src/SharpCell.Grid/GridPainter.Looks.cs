using System;
using System.Collections.Generic;
using System.Globalization;

namespace SharpCell.Grid;

// How cells look beyond a plain font and fill: gradients, patterns, text in runs of fonts, turned,
// stacked and shrunk text.
public sealed partial class GridPainter
{
    // Superscript and subscript as LibreOffice draws them after Office: at 58% of the size, raised
    // by 33% of it or lowered by 8%.
    private const double ScriptScale = 0.58;
    private const double SuperscriptRise = 0.33;
    private const double SubscriptDrop = 0.08;

    // The height of a line of text in ems: Calibri's ascent, descent and line gap.
    private const double LineHeight = 1.22;

    // Steps of a path gradient: about one for every two pixels from the inner rectangle out.
    private const int MaxPathSteps = 64;

    private static readonly GridColor AutomaticPattern = new(0, 0, 0);

    /// <summary>Whether a style fills its cell: with a colour, a pattern or a gradient.</summary>
    private static bool HasFill(CellStyle style) =>
        style.Gradient is not null || style.FillPattern != CellFillPattern.Solid || style.Fill is not null;

    // A cell's fill: a gradient over all else, then a pattern drawn over the fill colour, then the
    // fill colour alone. False when the style has none.
    private bool PaintFill(IGridCanvas canvas, GridRect bounds, CellStyle style)
    {
        if (style.Gradient is { } gradient)
        {
            PaintGradient(canvas, bounds, gradient);
            return true;
        }

        if (style.FillPattern != CellFillPattern.Solid)
        {
            // Excel draws an automatic pattern colour black, over white without a background colour.
            var foreground = style.PatternColor is { } pattern ? ColorOf(pattern) : AutomaticPattern;
            var background = style.Fill is { } fill ? ColorOf(fill) : Theme.Background;
            canvas.FillPattern(bounds, GridPattern.Of(style.FillPattern), foreground, background);
            return true;
        }

        if (style.Fill is { } solid)
        {
            canvas.FillRectangle(bounds, ColorOf(solid));
            return true;
        }

        return false;
    }

    private static void PaintGradient(IGridCanvas canvas, GridRect bounds, CellGradient gradient)
    {
        if (bounds.Width <= 0 || bounds.Height <= 0)
            return;
        var stops = new GridGradientStop[gradient.Stops.Count];
        for (var i = 0; i < stops.Length; i++)
            stops[i] = new GridGradientStop(gradient.Stops[i].Position, ColorOf(gradient.Stops[i].Color));

        if (gradient.Type == CellGradientType.Linear)
        {
            // The angle is that of the cell as a unit square, stretched over it: 0 runs from the
            // left edge to the right, 90 from top to bottom, 45 from corner to corner.
            var radians = gradient.Angle * Math.PI / 180;
            var (cos, sin) = (Math.Cos(radians), Math.Sin(radians));
            var reach = (Math.Abs(cos) + Math.Abs(sin)) / 2;
            canvas.FillLinearGradient(
                bounds,
                bounds.X + bounds.Width * (0.5 - reach * cos),
                bounds.Y + bounds.Height * (0.5 - reach * sin),
                bounds.X + bounds.Width * (0.5 + reach * cos),
                bounds.Y + bounds.Height * (0.5 + reach * sin),
                stops);
            return;
        }

        // A path gradient runs from the first stop's colour on an inner rectangle out to the last
        // one's on the cell's edges, painted as rectangles from the outside in. Its edges are each
        // measured from the cell's left or top edge, as in the file.
        var left = bounds.Width * Math.Min(gradient.Left, gradient.Right);
        var right = bounds.Width * Math.Max(gradient.Left, gradient.Right);
        var top = bounds.Height * Math.Min(gradient.Top, gradient.Bottom);
        var bottom = bounds.Height * Math.Max(gradient.Top, gradient.Bottom);
        var steps = (int)Math.Clamp(Math.Ceiling(Math.Max(bounds.Width, bounds.Height) / 2), 1, MaxPathSteps);
        for (var step = steps; step >= 1; step--)
        {
            var reach = (double)step / steps;
            var x1 = bounds.X + left * (1 - reach);
            var x2 = bounds.X + right + (bounds.Width - right) * reach;
            var y1 = bounds.Y + top * (1 - reach);
            var y2 = bounds.Y + bottom + (bounds.Height - bottom) * reach;
            canvas.FillRectangle(new GridRect(x1, y1, x2 - x1, y2 - y1), GridGradientStop.ColorAt(stops, (step - 0.5) / steps));
        }

        if (right > left && bottom > top)
            canvas.FillRectangle(new GridRect(bounds.X + left, bounds.Y + top, right - left, bottom - top), stops[0].Color);
    }

    /// <summary>Whether a cell's text is drawn on its own, never running on over its neighbours: turned, stacked or shrunk.</summary>
    private static bool StaysInCell(CellStyle style) => style.TextRotation != 0 || style.VerticalText || style.ShrinkToFit;

    /// <summary>A stretch of a cell's text in one font, as painted.</summary>
    /// <param name="Text">The text.</param>
    /// <param name="Font">The font at the zoom, made smaller for superscript and subscript.</param>
    /// <param name="Color">The text's colour.</param>
    /// <param name="Script">Whether the text is raised or lowered.</param>
    /// <param name="LineSize">The size of the font before superscript or subscript shrank it, which the line's height and the rise go by.</param>
    /// <param name="Run">Which of the cell's runs it comes from.</param>
    private readonly record struct Piece(string Text, GridFont Font, GridColor Color, CellFontScript Script, double LineSize, int Run);

    // A cell's text in pieces of their fonts, when it has runs or its font is raised or lowered;
    // null for text in one font on the line. A number format that changes the text, such as one
    // adding a unit, leaves it plain, as the runs no longer match what is shown.
    private List<Piece>? Pieces(Cell cell, CellStyle style)
    {
        var rich = cell.RichText;
        if (rich is null && style.Font.Script == CellFontScript.Normal)
            return null;
        var text = cell.Text;
        if (rich is not null && !string.Equals(rich.Text, text, StringComparison.Ordinal))
            return style.Font.Script == CellFontScript.Normal ? null : [Of(text, style.Font, 0)];
        if (rich is null)
            return [Of(text, style.Font, 0)];

        var pieces = new List<Piece>(rich.Runs.Count);
        for (var i = 0; i < rich.Runs.Count; i++)
            pieces.Add(Of(rich.Runs[i].Text, rich.Runs[i].Font ?? style.Font, i));
        return pieces;

        Piece Of(string text, CellFont font, int run)
        {
            var painted = Font(font);
            var size = painted.Size;
            if (font.Script != CellFontScript.Normal)
                painted = painted with { Size = size * ScriptScale };
            return new Piece(text, painted, font.Color is { } color ? ColorOf(color) : Theme.CellText, font.Script, size, run);
        }
    }

    private static double Width(List<Piece> pieces, Func<string, GridFont, double> measure)
    {
        var width = 0.0;
        foreach (var piece in pieces)
            width += measure(piece.Text, piece.Font);
        return width;
    }

    // A font made smaller so that text of a width fits the room, as Shrink to fit does.
    private static GridFont Shrunk(GridFont font, double width, double room) =>
        width > room && width > 0 ? font with { Size = font.Size * Math.Max(0, room) / width } : font;

    // Text in runs of fonts, laid out here and drawn piece by piece: each line's pieces side by
    // side, superscript raised and subscript lowered, wrapped text broken between words.
    private void PaintPieces(IGridCanvas canvas, List<Piece> pieces, GridRect inner, GridTextAlignment alignment, GridVerticalAlignment vertical, bool wrap, bool shrink, Func<string, GridFont, double> measure)
    {
        if (shrink && Width(pieces, measure) is var width && width > inner.Width && width > 0)
        {
            var scale = Math.Max(0, inner.Width) / width;
            for (var i = 0; i < pieces.Count; i++)
                pieces[i] = pieces[i] with { Font = pieces[i].Font with { Size = pieces[i].Font.Size * scale }, LineSize = pieces[i].LineSize * scale };
        }

        var lines = wrap ? Wrap(pieces, inner.Width, measure) : [pieces];
        // An empty line, between two line breaks, is as high as the tallest font.
        var tallest = 0.0;
        foreach (var piece in pieces)
            tallest = Math.Max(tallest, piece.LineSize * LineHeight);
        var heights = new double[lines.Count];
        var total = 0.0;
        for (var i = 0; i < lines.Count; i++)
        {
            foreach (var piece in lines[i])
                heights[i] = Math.Max(heights[i], piece.LineSize * LineHeight);
            if (lines[i].Count == 0)
                heights[i] = tallest;
            total += heights[i];
        }

        var y = vertical switch
        {
            GridVerticalAlignment.Top => inner.Y,
            GridVerticalAlignment.Bottom => inner.Bottom - total,
            _ => inner.Y + (inner.Height - total) / 2,
        };
        for (var i = 0; i < lines.Count; i++)
        {
            var line = lines[i];
            var lineWidth = Width(line, measure);
            var x = alignment switch
            {
                GridTextAlignment.Left => inner.X,
                GridTextAlignment.Right => inner.Right - lineWidth,
                _ => inner.X + (inner.Width - lineWidth) / 2,
            };
            foreach (var piece in line)
            {
                var pieceWidth = measure(piece.Text, piece.Font);
                var shift = piece.Script switch
                {
                    CellFontScript.Superscript => -piece.LineSize * SuperscriptRise,
                    CellFontScript.Subscript => piece.LineSize * SubscriptDrop,
                    _ => 0,
                };
                DrawPiece(canvas, piece, inner, x, pieceWidth, y + shift, heights[i]);
                x += pieceWidth;
            }

            y += heights[i];
        }
    }

    // A piece with its bottom on its line's, cut off at the cell. Where the cell cuts it below, it
    // is placed from its top instead, worked out from its own font, so that it does not move.
    private static void DrawPiece(IGridCanvas canvas, Piece piece, GridRect inner, double x, double width, double top, double height)
    {
        var (bottom, right) = (top + height, x + width);
        var cutBelow = bottom > inner.Bottom;
        var textTop = cutBelow ? bottom - piece.Font.Size * LineHeight : top;
        var (clipTop, clipBottom) = (Math.Max(textTop, inner.Y), Math.Min(bottom, inner.Bottom));
        var (clipLeft, clipRight) = (Math.Max(x, inner.X), x < inner.X ? Math.Min(right, inner.Right) : inner.Right);
        if (clipBottom <= clipTop || clipRight <= clipLeft)
            return;
        var vertical = cutBelow ? GridVerticalAlignment.Top : GridVerticalAlignment.Bottom;
        var horizontal = x < inner.X ? GridTextAlignment.Right : GridTextAlignment.Left;
        canvas.DrawText(piece.Text, new GridRect(clipLeft, clipTop, clipRight - clipLeft, clipBottom - clipTop), horizontal, vertical, piece.Color, piece.Font, wrap: false);
    }

    // Pieces broken into lines no wider than the room, between words: after spaces and at line
    // breaks. A word wider than the room has a line of its own. Spaces that end a line are dropped.
    private static List<List<Piece>> Wrap(List<Piece> pieces, double room, Func<string, GridFont, double> measure)
    {
        var lines = new List<List<Piece>> { new() };
        var lineWidth = 0.0;
        var afterSpace = true;
        foreach (var piece in pieces)
        {
            var text = piece.Text;
            var start = 0;
            while (start < text.Length)
            {
                if (text[start] == '\n')
                {
                    lines.Add([]);
                    (lineWidth, afterSpace, start) = (0, true, start + 1);
                    continue;
                }

                var end = start;
                while (end < text.Length && text[end] is not ' ' and not '\n')
                    end++;
                var wordEnd = end;
                while (end < text.Length && text[end] == ' ')
                    end++;

                var word = text[start..end];
                var line = lines[^1];
                var wordWidth = measure(text[start..wordEnd], piece.Font);
                if (afterSpace && line.Count > 0 && lineWidth + wordWidth > room)
                {
                    line = [];
                    lines.Add(line);
                    lineWidth = 0;
                }

                if (line.Count > 0 && line[^1].Run == piece.Run)
                    line[^1] = line[^1] with { Text = line[^1].Text + word };
                else
                    line.Add(piece with { Text = word });
                lineWidth += measure(word, piece.Font);
                afterSpace = end > wordEnd;
                start = end;
            }
        }

        foreach (var line in lines)
        {
            if (line.Count > 0 && line[^1].Text.TrimEnd(' ') is var kept && kept.Length != line[^1].Text.Length)
            {
                if (kept.Length == 0)
                    line.RemoveAt(line.Count - 1);
                else
                    line[^1] = line[^1] with { Text = kept };
            }
        }

        return lines;
    }

    // Stacked text: one character under another, centred unless aligned otherwise.
    private static string Stacked(string text)
    {
        var characters = new List<string>();
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
            characters.Add(elements.GetTextElement());
        return string.Join('\n', characters);
    }
}
