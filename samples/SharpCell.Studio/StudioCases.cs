#if SHARPCELL_PREVIEW
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using SharpCell.Testing;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Studio;

internal sealed partial class StudioCases : UserControl
{
    private const int MaxBytes = 256 * 1024;
    private const int MaxSnapshots = 3;
    private const string SizeError = "Case JSON exceeds 256 KiB. Split it into smaller files.";
    private sealed record Failure(string Address, object? Expected, object? Actual, double Tolerance, Cell? Snapshot);
    private sealed record Result(string Name, Failure[] Failures);

    private static readonly IBrush Ink = Brush.Parse("#152C40");
    private static readonly IBrush Muted = Brush.Parse("#52697D");
    private static readonly IBrush Teal = Brush.Parse("#087F75");
    private static readonly IBrush Red = Brush.Parse("#A53131");
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };
    private static readonly FilePickerFileType JsonFile = new("JSON") { Patterns = ["*.json"] };
    private readonly StackPanel rows = new() { Spacing = 10 };
    private readonly TextBlock summary = Label("Ready to run", 15, Ink);
    private readonly TextBlock fileStatus = Label("", 12, Muted);
    private readonly Button export = ActionButton("Export results");
    private readonly Button run = ActionButton("Run all", true);
    private readonly TextBox editor = new()
    {
        AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, FontSize = 14,
        Background = Brushes.White, Padding = new Thickness(14), CornerRadius = new CornerRadius(8)
    };
    private readonly Workbook book;
    private readonly Action<Workbook, Cell> inspect;
    private CancellationTokenSource? active;
    internal Task Pending { get; private set; } = Task.CompletedTask;
    internal string? ResultsJson { get; private set; }
    internal string? DraftResultsJson { get; private set; }

    private bool runningDraft;
    private readonly Dictionary<string, Result> outcomes = new();
    private readonly Expander advancedJson = new() { Header = "Advanced · JSON", HorizontalAlignment = HorizontalAlignment.Stretch };
    internal StudioCases(Workbook book, Action<Workbook, Cell> inspect)
    {
        this.book = book;
        this.inspect = inspect;
        Background = Brush.Parse("#F5F7FA");
        editor.Text = "[]";
        editor.Height = 200;
        editor.TextChanging += (_, _) => { suiteEdited = true; InvalidateResults(); };
        BuildForm();
        var create = Command("New test", async () =>
        {
            if (TopLevel.GetTopLevel(this) is Window window) await CreateFrom(window, null);
        }, true);
        var load = Command("Import", async () => await FileAction(null, ""));
        var save = Command("Export tests", async () =>
        {
            try
            {
                Validate(SuiteJson);
                await FileAction(SuiteJson, "model.cases.json");
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { fileStatus.Text = Preview(ex.Message); }
        });
        export.Click += async (_, _) => { if (ResultsJson != null) await FileAction(ResultsJson, "model.results.json"); };
        run.Click += (_, _) => BeginRun(false);
        var tools = new WrapPanel { ItemSpacing = 6, LineSpacing = 4, Children = { create, run, resume, load, save, export } };
        advancedJson.Content = editor;
        var body = new StackPanel
        {
            Margin = new(22,18), Spacing = 12, Children =
            {
                Label("Workbook tests", 20, Ink), tools, summary, fileStatus, rows, advancedJson
            }
        };
        Content = new ScrollViewer { Content = body };
        InvalidateResults();
    }

    private void Validate(string text)
    {
        CheckLimits(text);
        ModelCase.Read(book, text);
    }

    internal void InvalidateResults()
    {
        active?.Cancel();
        DraftResultsJson = null;
        ResultsJson = null;
        export.IsEnabled = false;
        feedback.Children.Clear();
        outcomes.Clear();
        fileStatus.Text = "";
        RenderSuite();
    }

    private static string Display(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.Null => "",
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Object => value.GetProperty("error").GetString()!,
        _ => value.ToString()
    };

    private string Describe(JsonElement item)
    {
        if (!item.TryGetProperty("set", out var inputs) || !inputs.EnumerateObject().Any()) return "Original inputs";
        return string.Join("   ·   ", inputs.EnumerateObject().Select(pair =>
            $"{Caption(ModelTest.Resolve(book, pair.Name))} → {Display(pair.Value)}"));
    }

    private void RenderSuite()
    {
        rows.Children.Clear();
        try
        {
            if (SuiteJson.Trim() == "[]")
            {
                summary.Text = "No tests yet";
                rows.Children.Add(Label("Choose New test, then click the cells to change and check. Your workbook stays untouched.", 14, Muted));
                return;
            }
            Validate(SuiteJson);
            var items = JsonSerializer.Deserialize<JsonElement[]>(SuiteJson)!;
            int passed = outcomes.Values.Count(x => x.Failures.Length == 0);
            summary.Text = outcomes.Count == 0 ? $"{items.Length} ready to run" :
                $"{passed} passed, {outcomes.Count - passed} failed" +
                (items.Length == outcomes.Count ? "" : $", {items.Length - outcomes.Count} not run");
            if (outcomes.Count - passed > MaxSnapshots)
                rows.Children.Add(Label($"Inspect is available for the first {MaxSnapshots} failed cases. Export includes all results.", 14, Muted));
            foreach (var (index, item) in items.Select((value, i) => (i, value)))
            {
                var name = item.GetProperty("name").GetString()!;
                outcomes.TryGetValue(name, out var result);
                var card = new LayoutGrid { ColumnDefinitions = new("*,1.4*,Auto"), ColumnSpacing = 16 };
                var actions = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, VerticalAlignment = VerticalAlignment.Center };
                actions.Children.Add(Command("Edit", async () =>
                {
                    if (TopLevel.GetTopLevel(this) is Window window) await CreateFrom(window, null, item, index);
                }));
                actions.Children.Add(Command("Run", () => BeginRun(false, item)));
                var details = new StackPanel { Spacing = 5, VerticalAlignment = VerticalAlignment.Center };
                details.Children.Add(Label(Preview(name), 15, Ink));
                details.Children.Add(Label(Preview(Describe(item)), 13, Muted));
                var status = new StackPanel { Spacing = 4, VerticalAlignment = VerticalAlignment.Center };
                if (result != null) ShowResult(status, result, item);
                else
                {
                    status.Children.Add(Label("Not run", 14, Muted));
                    foreach (var pair in item.GetProperty("expect").EnumerateObject())
                        status.Children.Add(Label(Preview($"{pair.Name}   ·   Expected {Display(pair.Value)}"), 13, Ink));
                }
                LayoutGrid.SetColumn(status, 1);
                LayoutGrid.SetColumn(actions, 2);
                card.Children.Add(details);
                card.Children.Add(status);
                card.Children.Add(actions);
                rows.Children.Add(new Border { Background = Brushes.White, Padding = new(14), CornerRadius = new(8), Child = card });
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            summary.Text = "Check your test definitions";
            rows.Children.Add(Label(Preview(ex.Message), 14, Red));
        }
    }

    private void BeginRun(bool draft, JsonElement? one = null)
    {
        if (active != null) { active.Cancel(); return; }
        Pending = Run(draft, one);
    }

    private async Task Run(bool draft, JsonElement? one)
    {
        using var cancel = new CancellationTokenSource();
        active = cancel;
        runningDraft = draft;
        var button = draft ? testRun : run;
        button.Content = Label("Cancel", 13, Brushes.White);
        feedback.Children.Clear();
        if (!draft)
        {
            outcomes.Clear();
            ResultsJson = null;
            export.IsEnabled = false;
            RenderSuite();
            summary.Text = "Running…";
        }
        try
        {
            var single = draft ? Draft() : one;
            var text = single is { } item ? JsonSerializer.Serialize(new[] { item }) : SuiteJson;
            CheckLimits(text);
            var snapshot = book.Clone();
            var results = await Task.Run(() => Calculate(snapshot, text, cancel.Token), cancel.Token);
            cancel.Token.ThrowIfCancellationRequested();
            var report = JsonSerializer.Serialize(results.Select(r => new
            {
                name = r.Name,
                passed = r.Failures.Length == 0,
                failures = r.Failures.Select(f => new
                {
                    cell = f.Address, expected = f.Expected, actual = f.Actual, tolerance = f.Tolerance
                })
            }), Json);
            if (draft)
            {
                DraftResultsJson = report;
                ShowResult(feedback, results.Single(), single!.Value);
                feedback.BringIntoView();
            }
            else
            {
                ResultsJson = report;
                foreach (var result in results) outcomes[result.Name] = result;
                export.IsEnabled = true;
                RenderSuite();
            }
        }
        catch (OperationCanceledException) { if (!draft) summary.Text = "Run cancelled"; }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            if (draft) ShowError(ex.Message);
            else { summary.Text = "Could not run tests"; rows.Children.Clear(); rows.Children.Add(Label(Preview(ex.Message), 14, Red)); }
        }
        finally
        {
            active = null;
            runningDraft = false;
            button.Content = Label(draft ? "Run test" : "Run all", 13, Brushes.White);
        }
    }

    private static Result[] Calculate(Workbook snapshot, string text, CancellationToken token)
    {
        var results = new List<Result>();
        var failed = 0;
        foreach (var scenario in ModelCase.Read(snapshot, text))
        {
            token.ThrowIfCancellationRequested();
            var failures = scenario.Run(token);
            // A Mismatch owns a cell handle and therefore the whole calculated workbook.
            var keep = failures.Count > 0 && ++failed <= MaxSnapshots;
            results.Add(new Result(scenario.Name, failures.Select(f => new Failure(
                f.Cell.ToString(), Typed(f.Expected), Typed(f.Cell.Value), f.Tolerance, keep ? f.Cell : null)).ToArray()));
        }
        return results.ToArray();
    }

    private void ShowResult(StackPanel card, Result result, JsonElement item)
    {
        var pass = result.Failures.Length == 0;
        card.Children.Add(Label(pass ? "✓ Passed" : "Failed", 15, pass ? Teal : Red));
        if (pass)
        {
            var exact = !item.TryGetProperty("tolerance", out var tolerance) || tolerance.GetDouble() == 0;
            foreach (var pair in item.GetProperty("expect").EnumerateObject())
            {
                var value = Preview(Display(pair.Value));
                card.Children.Add(Label($"{pair.Name}   ·   Expected {value}   ·   " +
                    (exact ? $"Actual {value}" : $"Within ±{tolerance.GetDouble()}"), 13, Ink));
            }
        }
        foreach (var failure in result.Failures)
        {
            var expected = Preview(JsonSerializer.Serialize(failure.Expected));
            var actual = Preview(JsonSerializer.Serialize(failure.Actual));
            card.Children.Add(Label($"{failure.Address}\nExpected {expected} ± {failure.Tolerance:R}\nActual {actual}", 13, Ink));
            if (failure.Snapshot is not { } cell) continue;
            var jump = ActionButton($"Inspect {cell}");
            jump.Click += (_, _) =>
            {
                // A scenario window is editable. Preserve the recorded calculation across repeat visits.
                var copy = cell.Worksheet.Workbook.Clone();
                inspect(copy, copy[cell.Worksheet.Name][cell.Address]);
            };
            card.Children.Add(jump);
        }
    }

    private static string Preview(string text) => text.Length <= 320 ? text : text[..320] + "…";

    private static void CheckLimits(string text)
    {
        if (Encoding.UTF8.GetByteCount(text) > MaxBytes) throw new InvalidDataException(SizeError);
        using var document = JsonDocument.Parse(text);
        if (document.RootElement.ValueKind != JsonValueKind.Array) return; // ModelCase.Read validates the schema.
        if (document.RootElement.GetArrayLength() > 50)
            throw new InvalidDataException("Run at most 50 cases at once. Split the suite.");
        int checks = 0, inputs = 0;
        foreach (var item in document.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            foreach (var field in item.EnumerateObject())
            {
                if (field.Value.ValueKind != JsonValueKind.Object) continue;
                if (field.NameEquals("expect") && (checks += field.Value.EnumerateObject().Count()) > 200)
                    throw new InvalidDataException("Run at most 200 checks across all cases. Split the suite.");
                if (field.NameEquals("set") && (inputs += field.Value.EnumerateObject().Count()) > 500)
                    throw new InvalidDataException("Use at most 500 inputs across all cases. Split the suite.");
            }
        }
    }

    internal static async Task<string> ReadCases(Stream stream)
    {
        var bytes = new byte[MaxBytes + 1];
        var length = await stream.ReadAtLeastAsync(bytes, bytes.Length, throwOnEndOfStream: false);
        if (length > MaxBytes) throw new InvalidDataException(SizeError);
        using var reader = new StreamReader(new MemoryStream(bytes, 0, length), new UTF8Encoding(false, true));
        return reader.ReadToEnd();
    }

    internal static void SaveJson(string? path, string content)
    {
        if (path is null || !path.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Choose a local .json file.");
        if (File.Exists(path)) throw new IOException("File already exists. Choose a new name.");
        StudioFiles.WriteNew(path, stream =>
        {
            using var writer = new StreamWriter(stream, leaveOpen: true);
            writer.Write(content);
        });
    }

    private async Task FileAction(string? content, string name)
    {
        if (TopLevel.GetTopLevel(this) is not { } top) return;
        try
        {
            if (content is null)
            {
                var files = await top.StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
                {
                    Title = "Load cases", FileTypeFilter = [JsonFile]
                });
                if (files.Count == 0) return;
                using var input = files[0];
                await using var stream = await input.OpenReadAsync();
                var incoming = await ReadCases(stream);
                Validate(incoming);
                if (suiteEdited && top is Window owner && !await ConfirmReplacement(owner, "Replace the unsaved JSON suite?")) return;
                editor.Text = incoming;
                suiteEdited = false;

                fileStatus.Text = $"Loaded {input.Name}";
                return;
            }
            if (name == "model.cases.json" && Encoding.UTF8.GetByteCount(content) > MaxBytes)
                throw new InvalidDataException(SizeError);
            using var file = await top.StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
            {
                SuggestedFileName = name, DefaultExtension = "json", FileTypeChoices = [JsonFile]
            });
            if (file is null) return;
            SaveJson(file.TryGetLocalPath(), content);
            if (name == "model.cases.json")
            {
                suiteEdited = false;
            }
            fileStatus.Text = $"Saved {file.Name}";
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { fileStatus.Text = ex.Message; }
    }

    private static object? Typed(CellValue value) => value.Kind switch
    {
        CellValueKind.Empty => null,
        CellValueKind.Boolean => value.AsBoolean(),
        CellValueKind.Number => value.AsNumber(),
        CellValueKind.Error => new { error = value.ToString() },
        _ => value.ToString()
    };

    private static TextBlock Label(string text, int size, IBrush color) => new()
    {
        Text = text, Foreground = color, FontSize = size, TextWrapping = TextWrapping.Wrap,
        FontWeight = size >= 15 ? FontWeight.SemiBold : FontWeight.Normal, VerticalAlignment = VerticalAlignment.Center
    };

    private static Button ActionButton(string text, bool primary = false) => new()
    {
        Content = Label(text, 13, primary ? Brushes.White : Teal), Background = primary ? Teal : Brushes.White,
        CornerRadius = new CornerRadius(6), Padding = new Thickness(12, 8), BorderBrush = Brush.Parse("#D9E4EA")
    };
}
#endif
