using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Themes.Fluent;
using SharpCell.Studio;

internal sealed class StudioApp : Application
{
    [STAThread]
    public static void Main(string[] args) =>
        AppBuilder.Configure<StudioApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);

    public override void Initialize() => Styles.Add(new FluentTheme());

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var path = desktop.Args is [var given, ..] ? given : Path.Combine(AppContext.BaseDirectory, "budget.xlsx");
            SharpCell.Workbook book;
            try
            {
                using var input = File.OpenRead(path);
                book = StudioFiles.Load(input);
                book.Recalculate();
            }
            catch (Exception error)
            {
                desktop.MainWindow = new Avalonia.Controls.Window
                {
                    Title = "SharpCell Studio · Cannot open workbook", Width = 480, Height = 210,
                    Content = new Avalonia.Controls.TextBlock { Text = error.Message, Margin = new Thickness(24),
                        TextWrapping = Avalonia.Media.TextWrapping.Wrap }
                };
                base.OnFrameworkInitializationCompleted();
                return;
            }
            var demo = desktop.Args is not { Length: > 0 };
            if (demo) StudioDemo.Format(book);
            var window = new StudioWindow(book, Path.GetFileName(path));
            window.RememberLayout(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SharpCell", "Studio", "settings.json"));
            if (demo) window.Opened += (_, _) => window.Navigate(book.Sheets[0]["F2"]);
            desktop.MainWindow = window;
        }
        base.OnFrameworkInitializationCompleted();
    }
}
