#if SHARPCELL_PREVIEW
using SharpCell.Testing;
#endif

namespace SharpCell.Studio;

internal sealed record Finding(string Sheet, string Address, string Kind, string Details);
internal sealed record Content(string? Formula, CellValue Value, bool Spill)
{
    public override string ToString() => Formula is null ? $"{Value.Kind} {Value}" : $"{Formula} → {Value}";
}

internal static class Audit
{
    internal static IReadOnlyList<CellRange> Inputs(Cell cell) => cell.Precedents;

    internal static IEnumerable<Finding> Problems(Workbook book)
    {
        foreach (var sheet in book.Sheets)
        foreach (var cell in sheet.Cells)
            if (StudioAnalyzerRules.Basic(cell) is { } issue)
                yield return new(sheet.Name, cell.Address, issue.Severity == "Error" ? "Error" : "Review", issue.Detail);
    }

#if SHARPCELL_PREVIEW
    internal static Workbook Capture(Workbook book) => book.Clone();

    internal static IEnumerable<Finding> Compare(Workbook previous, Workbook book)
    {
        var changes = WorkbookDiff.Compare(previous, book);
        var linked = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var change in changes)
        foreach (var source in change.Sources)
            linked[source] = linked.GetValueOrDefault(source) + 1;

        foreach (var change in changes)
        {
            var removed = change.AfterFormula is null && change.After == CellValue.Empty;
            var added = change.BeforeFormula is null && change.Before == CellValue.Empty;
            var kind = change.Kind != CellChangeKind.Input ? change.Kind.ToString() :
                added ? "Added" : removed ? "Removed" : "Input";
            var before = new Content(change.BeforeFormula, change.Before, false);
            var after = new Content(change.AfterFormula, change.After, false);
            var details = added ? $"After   {after}" : removed ? $"Before   {before}" :
                $"Before   {before}\nAfter   {after}";
            if (change.Kind != CellChangeKind.Result)
                details += $"\nLinked results   ·   {linked.GetValueOrDefault($"{change.Sheet}!{change.Address}")}";
            else if (change.Sources.Count > 0)
            {
                details += $"\nUpstream edits   ·   {string.Join(", ", change.Sources.Take(10))}";
                if (change.Sources.Count > 10) details += $" (+{change.Sources.Count - 10} more)";
            }
            yield return new(change.Sheet, change.Address, kind, details);
        }
    }
#else
    internal static IEnumerable<Finding> Compare(Workbook previous, Workbook book) =>
        Compare(Capture(previous), book);

    internal static Dictionary<(string Sheet, string Address), Content> Capture(Workbook book) =>
        book.Sheets.SelectMany(sheet => sheet.Cells).ToDictionary(
            cell => (cell.Worksheet.Name, cell.Address),
            cell => new Content(cell.Formula, cell.Value, cell.Formula is null && Inputs(cell).Count > 0));

    internal static IEnumerable<Finding> Compare(
        Dictionary<(string Sheet, string Address), Content> previous, Workbook book)
    {
        var current = Capture(book);
        foreach (var key in previous.Keys.Union(current.Keys))
        {
            previous.TryGetValue(key, out var before);
            current.TryGetValue(key, out var after);
            if (before == after) continue;
            var kind = before is null ? "Added" : after is null ? "Removed" :
                before.Formula != after.Formula ? "Formula" :
                after.Formula is not null || after.Spill || before.Spill ? "Result" : "Input";
            yield return new(key.Sheet, key.Address, kind, $"{before} → {after}");
        }
    }
#endif
}
