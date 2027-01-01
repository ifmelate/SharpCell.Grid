using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Platform.Storage;
using SharpCell.Xlsx;

namespace SharpCell.Studio;

internal sealed record StudioSettings(double Width = 320, bool Visible = true)
{
    internal static StudioSettings Read(string path)
    {
        try
        {
            var saved = JsonSerializer.Deserialize<StudioSettings>(File.ReadAllText(path));
            if (saved is { Width: >= 260 and <= 480 }) return saved;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { }
        return new();
    }

    internal void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(path))!);
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}

internal static class StudioFiles
{
    internal static Workbook Load(Stream input)
    {
#if SHARPCELL_PREVIEW
        var book = XlsxReader.Load(input, new XlsxLoadOptions());
#else
        var book = XlsxReader.Load(input);
#endif
        if (book.Sheets.Count == 0) throw new InvalidDataException("This workbook has no worksheets.");
        return book;
    }

    internal static void SaveCopy(Workbook book, string path) =>
        WriteNew(path, stream => XlsxWriter.Save(book, stream));

    internal static void WriteNew(string path, Action<Stream> write)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        try
        {
            using (output) write(output);
            File.Move(temporary, path);
        }
        finally
        {
            File.Delete(temporary);
        }
    }
}

internal sealed partial class StudioWindow
{
    private readonly string extension;
    private readonly TextBlock notice = Label("No autosave", 12, Muted);
    private readonly TextBlock dirty = Label("Unsaved edits   ·   ", 12, Avalonia.Media.Brush.Parse("#A53131"), true);
    internal bool HasEdits => dirty.IsVisible;
    internal Window? ClosePrompt { get; private set; }

    internal void Saved(bool changes)
    {
        if (!changes) dirty.IsVisible = false;
        notice.Text = changes ? "Changes exported" : "Copy saved";
    }

    private bool discarding;

    private void ConfirmClose(object? sender, WindowClosingEventArgs e)
    {
        if (!View.CommitEdit()) { e.Cancel = true; return; }
        if (discarding) return;
        var unsavedTests = false;
#if SHARPCELL_PREVIEW
        unsavedTests = cases?.HasUnsavedCases == true;
#endif
        if (!HasEdits && !unsavedTests) return;
        e.Cancel = true;
        if (ClosePrompt != null) return;
        var dialog = new Window
        {
            Width = 490, Height = 192, CanResize = false, Title = "Unsaved changes",
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light
        };
        ClosePrompt = dialog;
        dialog.Closed += (_, _) => ClosePrompt = null;
        var actions = new StackPanel
        {
            Orientation = Avalonia.Layout.Orientation.Horizontal, Spacing = 10,
            HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Right
        };
        actions.Children.Add(ActionButton("Cancel", dialog.Close));
        actions.Children.Add(ActionButton("Discard", () =>
        {
            dialog.Close();
            discarding = true;
            Close();
        }));
#if SHARPCELL_PREVIEW
        if (unsavedTests) actions.Children.Add(ActionButton("Review tests", () =>
        {
            dialog.Close();
            SelectTab("Tests");
            cases!.ReviewEdits();
        }, true));
#endif
        if (HasEdits) actions.Children.Add(ActionButton("Save copy…", async () =>
        {
            dialog.Close();
            await Save(false);
            if (!HasEdits) Close();
        }, true));
        dialog.Content = new StackPanel
        {
            Margin = new(20), Spacing = 14, Children =
            {
                Label(unsavedTests ? "Unsaved test changes" : "Save a copy before closing?", 18, Ink, true),
                Label(unsavedTests ? "Review and save the tests separately. Discard loses all unsaved changes in this window." :
                    "Discarding loses your workbook edits. Exporting a report does not save the workbook.", 14, Muted),
                actions
            }
        };
        _ = dialog.ShowDialog(this);
    }

    private StudioAnalyzer? analyzer;
#if SHARPCELL_PREVIEW
    private StudioCases? cases;
#endif
    private readonly Dictionary<(Worksheet Sheet, string Address), CellValue> breakpoints = new();

    internal void RememberLayout(string path)
    {
        var saved = StudioSettings.Read(path);
        var column = sheetView.ColumnDefinitions[2];
        column.Width = new GridLength(saved.Width);
        ShowInspector(saved.Visible);
        Closed += (_, _) => new StudioSettings((sidebar.IsVisible ? column.Width : expandedWidth).Value,
            sidebar.IsVisible).Save(path);
    }

    private void CheckBreakpoints()
    {
        Cell? hit = null;
        foreach (var key in breakpoints.Keys.ToArray())
        {
            var cell = key.Sheet[key.Address];
            if (cell.Value == breakpoints[key]) continue;
            breakpoints[key] = cell.Value;
            hit ??= cell;
        }
        dirty.IsVisible = true;
        notice.Text = "No autosave";
        if (hit is null) return;
        // Undo, paste and keyboard navigation finish selecting their target after Edited.
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (!IsVisible) return;
            ShowInspector(true);
            Navigate(hit);
        });
        notice.Text = $"Breakpoint · {hit} changed";
    }

    private async Task Save(bool changes)
    {
        try
        {
            if (!View.CommitEdit()) return;
            var suffix = changes ? "json" : extension;
            using var target = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                Title = "Choose a new file name",
                SuggestedFileName = changes ? "changes.json" : $"copy.{suffix}",
                DefaultExtension = suffix,
                FileTypeChoices = [new FilePickerFileType(suffix.ToUpperInvariant()) { Patterns = [$"*.{suffix}"] }]
            });
            if (target is null) return;
            var path = target.TryGetLocalPath();
            if (path is null || !path.EndsWith("." + suffix, StringComparison.OrdinalIgnoreCase))
                throw new IOException($"Choose a local .{suffix} file.");
            if (File.Exists(path)) throw new IOException("File already exists. Choose a new name.");
            if (changes) StudioFiles.WriteNew(path, stream => JsonSerializer.Serialize(stream, Audit.Compare(comparison.Baseline, book)));
            else StudioFiles.SaveCopy(book, path);
            Saved(changes);
        }
        catch (Exception error)
        {
            ShowFileError(error);
        }
    }

    private void ShowFileError(Exception error)
    {
        SelectTab("Sheet");
        ShowInspector(true);
        report.Children.Clear();
        report.Children.Add(Label(error.Message));
        report.Children.Add(ActionButton("Back to inspector", Inspect));
        sidebar.Content = report;
    }
}
