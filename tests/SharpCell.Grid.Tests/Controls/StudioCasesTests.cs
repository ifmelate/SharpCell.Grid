#if SHARPCELL_PREVIEW
using System.Text.Json;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.LogicalTree;
using SharpCell.Studio;

namespace SharpCell.Grid.Tests.Controls;

public class StudioCasesTests(HeadlessSession session)
{
    [Fact]
    public Task Inspect_opens_the_calculated_case_and_results_expire_on_edits() => session.Run(async () =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        sheet["A1"].Value = 2;
        sheet["A2"].Formula = "=A1*2";
        book.Recalculate();
        Workbook? inspected = null;
        Cell? target = null;
        var panel = new StudioCases(book, (copy, cell) => (inspected, target) = (copy, cell));
        var editor = panel.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
        editor.Text = """
            [
              {"name":"higher","set":{"Data!A1":5},"expect":{"Data!A2":4}},
              {"name":"baseline","expect":{"Data!A2":4}}
            ]
            """;
        Click(panel, "Run all");
        await panel.Pending;
        Assert.Contains("1 passed, 1 failed", Labels(panel));
        using var report = JsonDocument.Parse(panel.ResultsJson!);
        Assert.Equal("higher", report.RootElement[0].GetProperty("name").GetString());
        Assert.Equal(10, report.RootElement[0].GetProperty("failures")[0].GetProperty("actual").GetDouble());
        Click(panel, "Inspect Data!A2");
        Assert.NotSame(book, inspected);
        Assert.Same(inspected, target!.Worksheet.Workbook);
        Assert.Equal(10, target.Value.AsNumber());
        Assert.Equal(4, sheet["A2"].Value.AsNumber());
        panel.InvalidateResults();
        Assert.Null(panel.ResultsJson);
        Assert.DoesNotContain("Inspect Data!A2", Labels(panel));
        Click(panel, "Run all");
        await panel.Pending;
        Assert.NotNull(panel.ResultsJson);
        editor.Text = "[]";
        Assert.Null(panel.ResultsJson);
        Click(panel, "Run all");
        await panel.Pending;
        Assert.Contains(Labels(panel), t => t?.Contains("nonempty") == true);
    });

    [Fact]
    public async Task Limits_file_reads_and_requires_a_new_json_destination()
    {
        using var tooLarge = new MemoryStream(new byte[300000]);
        await Assert.ThrowsAsync<InvalidDataException>(() => StudioCases.ReadCases(tooLarge));
        Assert.Equal(256 * 1024 + 1, tooLarge.Position);
        using var small = new MemoryStream("[]"u8.ToArray());
        Assert.Equal("[]", await StudioCases.ReadCases(small));
        var directory = Directory.CreateTempSubdirectory();
        try
        {
            var json = Path.Combine(directory.FullName, "report.JSON");
            Assert.Throws<IOException>(() => StudioCases.SaveJson(Path.ChangeExtension(json, ".xlsx"), "[]"));
            StudioCases.SaveJson(json, "[]");
            Assert.Throws<IOException>(() => StudioCases.SaveJson(json, "[1]"));
            Assert.Equal("[]", await File.ReadAllTextAsync(json, TestContext.Current.CancellationToken));
        }
        finally { directory.Delete(recursive: true); }
    }

    [Fact]
    public Task Rejects_oversized_suites_before_running() => session.Run(async () =>
    {
        var book = new Workbook();
        book.AddSheet("Data");
        var panel = new StudioCases(book, (_, _) => { });
        var editor = panel.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn);
        async Task Reject(string text, string reason)
        {
            editor.Text = text;
            Click(panel, "Run all");
            await panel.Pending;
            Assert.Null(panel.ResultsJson);
            Assert.Contains(Labels(panel), t => t?.Contains(reason) == true);
        }
        await Reject(JsonSerializer.Serialize(Enumerable.Repeat(new { }, 51)), "50 cases");
        var values = Enumerable.Range(1, 501).ToDictionary(i => $"Data!A{i}", i => i);
        await Reject(JsonSerializer.Serialize(new[] { new { expect = values } }), "200 checks");
        await Reject(JsonSerializer.Serialize(new[] { new { set = values } }), "500 inputs");
        await Reject(new string(' ', 262145), "256 KiB");
    });

    [Fact]
    public Task Keeps_only_three_failed_scenarios_and_reuses_the_recorded_volatile_value() => session.Run(async () =>
    {
        var book = new Workbook();
        var sheet = book.AddSheet("Data");
        for (var row = 1; row <= 5; row++) sheet[row, 1].Formula = "=RAND()";
        book.Recalculate();
        Cell? inspected = null;
        var panel = new StudioCases(book, (_, cell) => inspected = cell);
        panel.GetLogicalDescendants().OfType<TextBox>().Single(t => t.AcceptsReturn).Text = JsonSerializer.Serialize(
            Enumerable.Range(1, 5).Select(i => new { name = $"test{i}", expect = new Dictionary<string, int> { [$"Data!A{i}"] = -1 } }));
        Click(panel, "Run all");
        await panel.Pending;
        Assert.Contains("Inspect Data!A3", Labels(panel));
        Assert.DoesNotContain("Inspect Data!A4", Labels(panel));
        Assert.Contains(Labels(panel), t => t?.Contains("first 3 failed cases") == true);
        using var report = JsonDocument.Parse(panel.ResultsJson!);
        Assert.Equal(5, report.RootElement.GetArrayLength());
        var recorded = report.RootElement[0].GetProperty("failures")[0].GetProperty("actual").GetDouble();
        Click(panel, "Inspect Data!A1");
        Assert.Equal(recorded, inspected!.Value.AsNumber());
        inspected.Value = 42;
        Click(panel, "Inspect Data!A1");
        Assert.Equal(recorded, inspected!.Value.AsNumber());
    });

    private static IEnumerable<string?> Labels(Control panel) =>
        panel.GetLogicalDescendants().OfType<TextBlock>().Select(t => t.Text);

    private static void Click(StudioCases panel, string label) =>
        panel.GetLogicalDescendants().OfType<Button>().Single(b => Labels(b).Contains(label))
            .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
}
#endif
