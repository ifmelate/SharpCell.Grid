#if SHARPCELL_PREVIEW
using System.Globalization;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using SharpCell.Testing;
using LayoutGrid = Avalonia.Controls.Grid;

namespace SharpCell.Studio;

internal sealed partial class StudioCases
{
    private bool draftEdited;
    private bool suiteEdited;
    internal bool HasUnsavedCases => draftEdited || suiteEdited;

    private static Task<bool> ConfirmReplacement(Window owner, string title)
    {
        var dialog = new Window
        {
            Title = "Unsaved test changes", Width = 400, Height = 145, CanResize = false,
            WindowStartupLocation = WindowStartupLocation.CenterOwner,
            RequestedThemeVariant = Avalonia.Styling.ThemeVariant.Light
        };
        var cancel = ActionButton("Cancel");
        var replace = ActionButton("Replace");
        cancel.Click += (_, _) => dialog.Close(false);
        replace.Click += (_, _) => dialog.Close(true);
        dialog.Content = new StackPanel
        {
            Margin = new(20), Spacing = 16, Children =
            {
                Label(title, 16, Ink),
                new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { cancel, replace } }
            }
        };
        return dialog.ShowDialog<bool>(owner);
    }

    private static readonly IBrush Blue = Brush.Parse("#275BC0");
    private readonly TextBox caseName = new() { PlaceholderText = "Test name" };
    private readonly TextBox tolerance = new() { Text = "0" };
    private readonly StackPanel advanced = new() { Spacing = 5 };
    private readonly StackPanel inputs = new() { Spacing = 6 };
    private readonly StackPanel checks = new() { Spacing = 6 };
    private readonly StackPanel feedback = new() { Spacing = 5 };
    private readonly TextBlock hint = Label("", 13, Blue);
    private readonly Button testRun = ActionButton("Run test", true);
    private readonly Button resume = ActionButton("Resume draft");
    private readonly List<Entry> entries = new();
    private bool? pickingInput;
    private int? editing;
    private string? originalJson;
    private bool autoName;
    internal StackPanel Form { get; } = new() { Margin = new(14), Spacing = 10 };
    internal bool Picking => pickingInput.HasValue;
    internal IEnumerable<(Cell Cell, bool Input)> Marks => entries.Select(x => (x.Cell, x.Input));
    internal Action<bool>? DisplayForm { get; set; }
    internal Action? RefreshMarks { get; set; }
    internal string SuiteJson => editor.Text ?? "[]";
    internal void ReviewEdits() { if (draftEdited) DisplayForm?.Invoke(true); }

    private sealed record Entry(Cell Cell, bool Input, TextBox Value, ComboBox Type, CheckBox Confirm);

    private static string Caption(Cell cell)
    {
        if (cell.Column > 1 && cell.Worksheet[cell.Row, cell.Column - 1].Value is { Kind: CellValueKind.Text } value)
        {
            var name = value.AsText().Trim();
            if (name.Length is > 0 and <= 48) return name;
        }
        return cell.ToString();
    }

    private static Button Command(string name, Action click, bool primary = false)
    {
        var b = ActionButton(name, primary);
        b.Click += (_, _) => click();
        return b;
    }

    private void BuildForm()
    {
        var header = new DockPanel();
        var close = Command("Tests →", () => DisplayForm?.Invoke(false));
        DockPanel.SetDock(close, Dock.Right);
        header.Children.Add(close);
        header.Children.Add(Label("Test on sheet", 17, Ink));
        Form.Children.Add(header);
        Form.Children.Add(caseName);
        Form.Children.Add(hint);
        Form.Children.Add(Label("What if…", 15, Blue));
        Form.Children.Add(inputs);
        Form.Children.Add(Command("+ Change input", () => Pick(true)));
        Form.Children.Add(Label("Expected result", 15, Teal));
        Form.Children.Add(checks);
        Form.Children.Add(Command("+ Check result", () => Pick(false)));
        advanced.Children.Add(Label("Absolute tolerance", 13, Muted));
        advanced.Children.Add(tolerance);
        Form.Children.Add(new Expander { Header = "Advanced", Content = advanced, HorizontalAlignment = HorizontalAlignment.Stretch });
        Form.Children.Add(new WrapPanel { ItemSpacing = 6, LineSpacing = 4, Children = { testRun, Command("Save test", SaveTest) } });
        Form.Children.Add(feedback);
        caseName.TextChanging += (_, _) => { autoName = false; Changed(); };
        tolerance.TextChanging += (_, _) => Changed();
        testRun.Click += (_, _) => BeginRun(true);
        resume.Click += (_, _) => DisplayForm?.Invoke(true);
        resume.IsVisible = false;
    }

    private void Changed()
    {
        if (runningDraft) active?.Cancel();
        DraftResultsJson = null;
        draftEdited = resume.IsVisible = true;
        feedback.Children.Clear();
    }

    private void Pick(bool input)
    {
        pickingInput = input;
        hint.Foreground = input ? Blue : Teal;
        hint.Text = input ? "Select an input on the sheet." : "Select a result on the sheet.";
        hint.IsVisible = true;
    }

    internal void CancelPick()
    {
        pickingInput = null;
        hint.IsVisible = false;
    }

    internal void PickCell(Cell cell)
    {
        if (pickingInput is not { } input) return;
        if (input && (cell.Formula != null || cell.Precedents.Count != 0))
        {
            hint.Text = "Choose an input value instead of a formula.";
            return;
        }
        if (entries.Any(x => x.Input == input && x.Cell.ToString() == cell.ToString()))
        {
            hint.Text = "Already selected. Choose another cell.";
            return;
        }
        CancelPick();
        AddEntry(cell, input);
        if (autoName)
        {
            caseName.Text = SuggestedName();
            autoName = true;
        }
        if (input && checks.Children.Count == 0) Pick(false);
        var box = entries[^1].Value;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            box.BringIntoView();
            box.Focus();
            box.SelectAll();
        });
    }

    private string SuggestedName()
    {
        var input = entries.FirstOrDefault(x => x.Input);
        var output = entries.FirstOrDefault(x => !x.Input);
        if (input != null && output != null) return $"{Caption(input.Cell)} → {Caption(output.Cell)}";
        return input != null ? $"Change {Caption(input.Cell)}" : output != null ? $"Check {Caption(output.Cell)}" : "";
    }

    private void AddEntry(Cell cell, bool input, JsonElement? initial = null)
    {
        var color = input ? Blue : Teal;
        var title = new DockPanel();
        var card = new Border { Background = Brushes.White, BorderBrush = color, BorderThickness = new(3,0,0,0),
            CornerRadius = new(6), Padding = new(9,7) };
        var list = input ? inputs : checks;
        var value = new TextBox { PlaceholderText = input ? "New value" : "Expected value" };
        var type = new ComboBox { ItemsSource = new[] { "Auto", "Number", "Text", "Boolean", "Blank", "Error" },
            SelectedIndex = 0, HorizontalAlignment = HorizontalAlignment.Stretch };
        var confirm = new CheckBox { Content = "I expect this Excel error", IsVisible = false };
        var entry = new Entry(cell, input, value, type, confirm);
        var remove = Command("×", () =>
        {
            entries.Remove(entry);
            list.Children.Remove(card);
            Changed();
            RefreshMarks?.Invoke();
        });
        ToolTip.SetTip(remove, "Remove cell");
        remove.Padding = new(8,2);
        DockPanel.SetDock(remove, Dock.Right);
        title.Children.Add(remove);
        var caption = Caption(cell);
        title.Children.Add(Label(caption == cell.ToString() ? caption : $"{caption}  ·  {cell}", 13, color));
        var fields = new StackPanel { Spacing = 5, Children = { title } };
        fields.Children.Add(Label($"Current  {Preview(cell.Text)}", 12, Muted));
        fields.Children.Add(value);
        fields.Children.Add(confirm);
        var options = new Expander { Header = "Value type", Content = type, HorizontalAlignment = HorizontalAlignment.Stretch };
        // Keep type overrides together under Advanced.
        options.Header = $"{(input ? "Input" : "Result")}  {cell}";
        advanced.Children.Add(options);
        remove.Click += (_, _) => advanced.Children.Remove(options);
        card.Child = fields;
        entries.Add(entry);
        list.Children.Add(card);
        if (initial is JsonElement elem)
        {
            type.SelectedIndex = elem.ValueKind switch
            {
                JsonValueKind.String => 2, JsonValueKind.Number => 1, JsonValueKind.Null => 4,
                JsonValueKind.Object => 5, _ => 3
            };
            value.Text = Display(elem);
        }
        else if (!input && inputs.Children.Count == 0)
        {
            value.Text = cell.Value.Kind == CellValueKind.Text ? cell.Value.AsText() :
                cell.Value.Kind == CellValueKind.Number ? cell.Value.AsNumber().ToString("R", CultureInfo.InvariantCulture) :
                cell.Value.Kind == CellValueKind.Empty ? "" : cell.Value.ToString();
        }
        void Update()
        {
            confirm.IsVisible = !input && Kind(entry) == 5;
            confirm.IsChecked = false;
            Changed();
        }
        value.TextChanging += (_, _) => Update();
        type.SelectionChanged += (_, _) => Update();
        confirm.IsCheckedChanged += (_, _) => Changed();
        Update();
        if (initial.HasValue) confirm.IsChecked = true;
        RefreshMarks?.Invoke();
    }

    private static int Kind(Entry e)
    {
        if (e.Type.SelectedIndex > 0) return e.Type.SelectedIndex;
        var text = e.Value.Text ?? "";
        if (e.Cell.Value.Kind == CellValueKind.Text) return 2;
        if (e.Cell.Value.Kind == CellValueKind.Boolean) return 3;
        if (text.StartsWith('#')) return 5;
        if (bool.TryParse(text, out _)) return 3;
        if (text.Length == 0 && !e.Input && e.Cell.Value.Kind == CellValueKind.Empty) return 4;
        if (e.Cell.Value.Kind == CellValueKind.Number || TryNumber(text, out _)) return 1;
        return 2;
    }

    private static bool TryNumber(string? text, out double value) =>
        (double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out value) ||
         double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)) && double.IsFinite(value);

    private static object? Parse(Entry e)
    {
        var text = e.Value.Text ?? "";
        if (text.Length == 0 && e.Type.SelectedIndex == 0 && Kind(e) != 4)
            throw new FormatException($"Enter a value for {e.Cell} or choose Blank under Advanced.");
        return Kind(e) switch
        {
            1 when TryNumber(text, out var n) => n,
            2 => text,
            3 when bool.TryParse(text, out var b) => b,
            4 => null,
            5 when e.Input || e.Confirm.IsChecked == true => new { error = text.Trim() },
            5 => throw new FormatException($"Confirm the expected error for {e.Cell}."),
            _ => throw new FormatException($"Check the value for {e.Cell}.")
        };
    }

    private JsonElement Draft()
    {
        if (!entries.Any(e => !e.Input)) throw new FormatException("Select a result to check.");
        if (!TryNumber(tolerance.Text, out var tol) || tol < 0) throw new FormatException("Use a nonnegative tolerance.");
        return JsonSerializer.SerializeToElement(new
        {
            name = string.IsNullOrWhiteSpace(caseName.Text) ? SuggestedName() : caseName.Text.Trim(),
            set = entries.Where(x => x.Input).ToDictionary(x => x.Cell.ToString(), Parse),
            expect = entries.Where(x => !x.Input).ToDictionary(x => x.Cell.ToString(), Parse),
            tolerance = tol
        });
    }

    internal void StartCase(Cell? output, JsonElement? data = null, int? index = null)
    {
        if (runningDraft) active?.Cancel();
        DraftResultsJson = null;
        editing = index;
        originalJson = SuiteJson;
        inputs.Children.Clear();
        checks.Children.Clear();
        entries.Clear();
        advanced.Children.RemoveRange(2, advanced.Children.Count - 2);
        CancelPick();
        if (data is { } item)
        {
            foreach (var group in new[] { "set", "expect" })
                if (item.TryGetProperty(group, out var map))
                    foreach (var pair in map.EnumerateObject())
                        AddEntry(ModelTest.Resolve(book, pair.Name), group == "set", pair.Value);
            caseName.Text = item.GetProperty("name").GetString();
            tolerance.Text = item.TryGetProperty("tolerance", out var t) ? t.GetRawText() : "0";
        }
        else
        {
            tolerance.Text = "0";
            if (output != null) AddEntry(output, false);
            caseName.Text = SuggestedName();
            if (output == null) Pick(true);
        }
        autoName = data == null;
        draftEdited = resume.IsVisible = false;
        feedback.Children.Clear();
        RefreshMarks?.Invoke();
    }

    internal async Task CreateFrom(Window owner, Cell? cell, JsonElement? data = null, int? index = null)
    {
        if (draftEdited && !await ConfirmReplacement(owner, "Replace the unsaved test draft?")) return;
        StartCase(cell, data, index);
        DisplayForm?.Invoke(true);
    }

    private void SaveTest()
    {
        try
        {
            if (editing != null && originalJson != SuiteJson) throw new FormatException("The list changed. Reopen this test before replacing it.");
            var list = JsonSerializer.Deserialize<List<JsonElement>>(SuiteJson) ?? throw new FormatException("Expected a list of tests.");
            if (editing is { } index) list[index] = Draft();
            else list.Add(Draft());
            if (list.GroupBy(x => x.GetProperty("name").GetString()).Any(x => x.Count() > 1))
                throw new FormatException("That test name is already in use. Choose another name.");
            var json = JsonSerializer.Serialize(list, Json);
            CheckLimits(json);
            ModelCase.Read(book, json);
            editor.Text = json;
            draftEdited = resume.IsVisible = false;
            fileStatus.Text = "Saved in this window. Export tests to keep a file.";
            DisplayForm?.Invoke(false);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException) { ShowError(ex.Message); }
    }

    private void ShowError(string message)
    {
        feedback.Children.Clear();
        feedback.Children.Add(Label(Preview(message), 13, Red));
        feedback.BringIntoView();
    }
}
#endif
