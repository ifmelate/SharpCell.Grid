namespace SharpCell.Studio;

// Only the bundled example gets presentation defaults. Files opened by the user retain their styles.
internal static class StudioDemo
{
    internal static void Format(Workbook book)
    {
        var sheet = book.Sheets[0];
        foreach (var column in new[] { 1, 2, 3, 5, 6 }) sheet.SetColumnWidth(column, 17);
        sheet.SetColumnWidth(4, 3);
        for (var row = 1; row <= 6; row++) sheet.SetRowHeight(row, 23);
        foreach (var cell in sheet.Cells)
        {
            var header = cell.Row == 1 && cell.Column <= 3;
            var total = cell.Row == 6 || cell.Address == "F2";
            var font = CellFont.Default with
            {
                Bold = header || total,
                Color = CellColor.FromRgb(header ? 0xFFFFFF : total ? 0x06685F : 0x152C40)
            };
            cell.Style = CellStyle.Default with
            {
                Font = font, VerticalAlignment = CellVerticalAlignment.Center,
                Fill = CellColor.FromRgb(header ? 0x28485D : total ? 0xDDF4EE : cell.Row % 2 == 0 ? 0xF1F6FA : 0xFFFFFF)
            };
            if (cell.Column > 1 && !header && cell.Column != 5)
                cell.NumberFormat = cell.Address == "F3" ? "0%" : "#,##0";
        }
    }
}
