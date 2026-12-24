using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Meetings.Data;
using Meetings.Theme;

namespace Meetings;

public partial class App : Application
{
    public static Store Store { get; private set; } = null!;
    public static Settings Settings { get; private set; } = null!;
    public static string? StartPage { get; private set; }
    public static long? StartTopic { get; private set; }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var args = desktop.Args ?? [];
            var folder = Store.DataDir();
            Settings = new Settings(Path.Combine(folder, "settings.json"));
            var demo = Program.Opt(args, "--demo") is not null;
            var db = Program.Opt(args, "--db") is { Length: > 0 } d ? d : null;
            // the saved topic files folder belongs to your real database, never the demo or a --db file
            Store = new Store(db ?? Path.Combine(folder, demo ? "demo.db" : "meetings.db"),
                              demo || db is not null ? null : Settings.Get("image_dir"));
            if (demo) Demo.Seed(Store);

            var theme = Program.Opt(args, "--theme") is { Length: > 0 } t ? t : Settings.Get("theme");
            ThemeManager.Apply(theme == "dark");
            StartPage = Program.Opt(args, "--page") is { Length: > 0 } p ? p : null;
            StartTopic = long.TryParse(Program.Opt(args, "--open"), out var id) ? id : null;
            desktop.MainWindow = new MainWindow();
            desktop.Exit += (_, _) => Store.Dispose();
        }
        base.OnFrameworkInitializationCompleted();
    }
}
