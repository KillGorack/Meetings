using Avalonia;
using Meetings.Data;

namespace Meetings;

/// <summary>Meetings: agendas, protocols and actions, kept in a local SQLite file.
///   Meetings                     your data (data folder/meetings.db)
///   Meetings --demo              sample data in a separate demo database
///   Meetings --db FILE           another database file
///   Meetings --theme light|dark  (remembered in settings)
///   Meetings --page Topics|Protocol|Agenda|Settings,  --open ID   start there (skips the launcher)
///   Meetings --selftest [DIR]    check the build: database, demo data, PDFs (written to DIR); no window
///   Meetings --snapshot DIR      render every page to PNG, then exit (visual check)</summary>
internal static class Program
{
    public static string Version => typeof(Program).Assembly.GetName().Version?.ToString(3) ?? "";

    [STAThread]
    public static int Main(string[] args)
    {
        if (Opt(args, "--version") is not null) { Console.WriteLine($"Meetings {Version}"); return 0; }
        if (Opt(args, "--selftest") is { } dir) return SelfTest.Run(dir);
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args);
        return 0;
    }

    /// <summary>The value after a flag; "" for a flag with no value; null if absent.</summary>
    public static string? Opt(string[] args, string flag)
    {
        var i = Array.IndexOf(args, flag);
        if (i < 0) return null;
        return i + 1 < args.Length && !args[i + 1].StartsWith("--") ? args[i + 1] : "";
    }

    // Also used by the IDE previewer.
    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect().LogToTrace();
}
