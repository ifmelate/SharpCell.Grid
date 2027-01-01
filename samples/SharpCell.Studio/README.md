# SharpCell Studio

Run the desktop inspector from the solution directory. Omit the file argument to explore the bundled budget.

```sh
dotnet run --project samples/SharpCell.Studio -f net10.0 -- report.xlsx
```

**Open workbook** launches a separate window. Workbooks are recalculated on load. Use **Save copy…** to write edits to a new local file with the same extension. Existing files are never replaced. Closing a window with edits prompts you to save a copy, cancel or discard. Exporting a report leaves the workbook marked as unsaved. Macro-enabled files can retain embedded macros. Saving a copy does not sanitize a file.

Drag the divider to resize the inspector. **Hide inspector** gives the sheet the full width of the window. **Show inspector** restores the last width. The main window remembers the inspector width and visibility in the local application data directory under `SharpCell/Studio/settings.json`. The default inspector narrows to 260 pixels in a compact window.

1. Select a formula. **Inputs** lists the direct references used in the last calculation. **Used by** lists direct dependents. Click a reference to visit it, including on another sheet. A range opens at its first cell.
2. Choose **Watch cell** to keep an address and its current value visible while editing other cells. Choose **Unwatch** on the same address to remove it. Watches stay at fixed addresses after row or column edits.
   Choose **Break on change** to jump to the first marked cell whose typed value changes after an edit, undo or redo. All breakpoint values refresh after each edit. This does not pause formula evaluation.
3. **Analyze** checks [19 rules](Analyzers.md). Filter by severity or text, suppress a finding for this window, inspect a cell or export the scan as JSON. Choose **Trace error** on a cell error to inspect its inputs. The arrow in the header returns to the previous panel.
4. **Compare** starts with **Since opening**. Choose **Earlier file…** to compare against another workbook. **Export changes…** writes a JSON report for the selected baseline. Numeric deltas show the current value minus the earlier value. Filter inputs, formulas and results or open a cell on the current sheet. The comparison stays available when switching tabs. After editing the workbook, choose **Refresh comparison** to update the results.

**Graph** places the selected cell between its inputs and its direct dependents. Each side shows four references at a time. Choose **Trace** to follow a reference inside the graph, including the first cell of a range. **Back** restores the previous focus and page. Click a card to visit its cell on the sheet or choose **Open in sheet** for the center cell.

**Errors** lists affected cells, including calculation diagnostics. Select a row to follow errors through the inputs read during calculation. A possible origin is an error with no error inputs found in a completed scan. Error handlers can mask an input error, so review the formula before changing it. Trace limits are 80 nodes and a scan budget of 50,000 references and populated cells.

Comparison matches populated cells by exact sheet name and address. It compares formulas and typed values, ignoring formatting. Row shifts and sheet renames can produce many differences. Volatile formulas may change between calculations. A result difference alone does not establish which edit caused it.

The inspector displays up to 100 references per direction. Analysis and comparison scan the populated cells in memory and may pause the UI on large books.

## Local preview

Run `samples/SharpCell.Studio/preview.sh [report.xlsx]` from the solution directory. The script builds local packages from `../SharpCell`. Set `SHARPCELL_SOURCE` to an absolute path to use a different checkout with the trace, profiling and workbook comparison APIs.

- Select a formula and click **Trace formula**. Studio replays it once using cached inputs and shows the expressions evaluated in order. Volatile and custom functions run again and can give different answers. Long traces show up to 256 steps including the final result. Editing or selecting another cell clears the replay.
- **Compare** matches sheets ignoring case. **Linked results** counts changed results connected to an edit through dependencies in either workbook. Expand **Possible upstream edits** for additional links. A result can be linked to several edits, so counts can overlap. These links indicate possible causes.
- **Profiler** measures individual formula evaluations on a copy. Choose **Run profile**, then click a result to inspect the original cell. A completed profile remains available until the workbook is edited. The time includes retries and excludes storing results. **Cancel** or switching tabs requests cancellation. Custom functions run again and can have external effects. Copying a large workbook may briefly pause the UI.

## Testing a model in the preview

Start from **Tests → New test** or choose **Create test** in the inspector to check a selected result. The sheet stays visible and read-only during setup. The test runs on a separate copy.

1. In the bundled budget choose **New test** and click the monthly rent in B2. The blue highlight marks an input. Enter 1350.
2. Click the remaining budget in F2. The green highlight marks a result. Enter 1040 as the independently verified expectation.
3. **Run test** compares the calculated results with the expectations. The sheet keeps its original values. **Inspect** opens a separate copy for a failed check.
4. **Save test** adds the scenario to this window's test list. Choose **Export tests** to keep a file for the next session. **Export results** writes a separate report from a list run. Reports can include sensitive cell values.

Choose **+ Change input** or **+ Check result** to pick more cells, including on other sheets. Remove an entry with ×. Studio suggests a test name using adjacent text when available. Edit it to distinguish scenarios. When starting from a selected result, verify its current value before accepting it. Expected Excel errors require confirmation. Under **Advanced**, override an inferred type or set an absolute tolerance.

Use **Tests → Run all** or **Run** on a single row. **Edit** opens a saved test beside the workbook. Use **Resume draft** to return to an unfinished test. Changes to the workbook invalidate earlier results.

Use **Import** to load CLI scenarios. Expand **Advanced · JSON** to edit the whole list directly. Try the following example on the bundled budget.

```json
[
  { "name": "Baseline", "expect": { "Budget!F2": 1190 } },
  { "name": "Inspect a mismatch", "set": { "Budget!F1": 3100 }, "expect": { "Budget!F2": 1190 } }
]
```

Choose **Run all**. The second check deliberately fails.

Studio accepts up to 256 KiB of case JSON, 50 scenarios, 200 expectations and 500 inputs per run. It retains calculated workbooks for the first three failed scenarios so you can inspect them without recomputing volatile formulas. Export includes all recorded failures. Split a suite to inspect further failures.

## Load limits in the preview

Studio applies `XlsxLoadOptions` to startup, open and comparison files. The defaults allow 32 MiB of input, 64 MiB per decompressed part, 128 MiB of total decompressed reads, 4,096 ZIP entries, 128 sheets, 500,000 cell records, 500,000 shared strings and 250,000 spill cells. The stable 0.13 packages use their original loader. Formula evaluation runs in the same process, with no total CPU or memory quota. Use trusted workbooks.

For local desktop packaging, see [packaging](packaging/).
