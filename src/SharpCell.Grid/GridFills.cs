using System;
using System.Collections.Generic;
using System.Numerics;

namespace SharpCell.Grid;

/// <summary>A colour of a gradient at a place along it, from 0 (the start) to 1 (the end).</summary>
/// <param name="Offset">Where the colour is, from 0 to 1.</param>
/// <param name="Color">The colour.</param>
public readonly record struct GridGradientStop(double Offset, GridColor Color)
{
    /// <summary>The colour of a gradient at an offset, blended between the stops around it; the stops are in order of offset.</summary>
    public static GridColor ColorAt(IReadOnlyList<GridGradientStop> stops, double offset)
    {
        ArgumentNullException.ThrowIfNull(stops);
        if (stops.Count == 0)
            return default;
        if (offset <= stops[0].Offset)
            return stops[0].Color;
        for (var i = 1; i < stops.Count; i++)
        {
            var (from, to) = (stops[i - 1], stops[i]);
            if (offset > to.Offset)
                continue;
            var share = to.Offset > from.Offset ? (offset - from.Offset) / (to.Offset - from.Offset) : 1;
            return Blend(from.Color, to.Color, share);
        }

        return stops[^1].Color;
    }

    /// <summary>A colour part of the way from one to another, channel by channel.</summary>
    internal static GridColor Blend(GridColor from, GridColor to, double share)
    {
        byte Channel(byte a, byte b) => (byte)Math.Round(a + (b - a) * share);
        return new GridColor(Channel(from.R, to.R), Channel(from.G, to.G), Channel(from.B, to.B), Channel(from.A, to.A));
    }
}

/// <summary>
/// An 8 by 8 pixel pattern of a fill, tiled across it: a set bit is drawn in the pattern's colour,
/// a clear one in the background's, as Excel draws its pattern fills.
/// </summary>
/// <param name="Bits">The pixels, the top row in the highest byte and the leftmost pixel of a row in its highest bit.</param>
public readonly record struct GridPattern(ulong Bits)
{
    /// <summary>Whether the pixel at a column and row of the tile, each 0 to 7, is in the pattern's colour.</summary>
    public bool IsSet(int x, int y) => ((Bits >> (63 - ((y & 7) * 8) - (x & 7))) & 1) != 0;

    /// <summary>The share of the tile in the pattern's colour, from 0 to 1.</summary>
    public double Coverage => BitOperations.PopCount(Bits) / 64.0;

    /// <summary>
    /// The pixels of one of Excel's patterns; <see cref="CellFillPattern.Solid"/> is all set. Drawn
    /// after how Excel shows them, not taken from Excel's own bitmaps.
    /// </summary>
    public static GridPattern Of(CellFillPattern pattern) => pattern switch
    {
        CellFillPattern.DarkGray => Rows(0x77, 0xDD),
        CellFillPattern.MediumGray => Rows(0xAA, 0x55),
        CellFillPattern.LightGray => Rows(0x88, 0x22),
        CellFillPattern.Gray125 => Rows(0x88, 0x00, 0x22, 0x00),
        CellFillPattern.Gray0625 => Rows(0x80, 0x00, 0x08, 0x00),
        CellFillPattern.DarkHorizontal => Rows(0xFF, 0xFF, 0x00, 0x00),
        CellFillPattern.DarkVertical => Rows(0xCC),
        CellFillPattern.DarkDown => Rows(0xCC, 0x66, 0x33, 0x99),
        CellFillPattern.DarkUp => Rows(0x33, 0x66, 0xCC, 0x99),
        CellFillPattern.DarkGrid => Rows(0xCC, 0xCC, 0x33, 0x33),
        CellFillPattern.DarkTrellis => Rows(0xFF, 0x66, 0xFF, 0x99),
        CellFillPattern.LightHorizontal => Rows(0xFF, 0x00, 0x00, 0x00),
        CellFillPattern.LightVertical => Rows(0x88),
        CellFillPattern.LightDown => Rows(0x88, 0x44, 0x22, 0x11),
        CellFillPattern.LightUp => Rows(0x11, 0x22, 0x44, 0x88),
        CellFillPattern.LightGrid => Rows(0xFF, 0x88, 0x88, 0x88),
        CellFillPattern.LightTrellis => Rows(0x99, 0x66, 0x66, 0x99),
        _ => new GridPattern(ulong.MaxValue),
    };

    // A tile of rows repeated down its eight.
    private static GridPattern Rows(params byte[] rows)
    {
        var bits = 0UL;
        for (var y = 0; y < 8; y++)
            bits = (bits << 8) | rows[y % rows.Length];
        return new GridPattern(bits);
    }
}
