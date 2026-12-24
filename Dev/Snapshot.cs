using Avalonia;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media.Imaging;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Meetings.Theme;
using Meetings.Views;

namespace Meetings.Dev;

/// <summary>Visual check: `Meetings --demo --snapshot DIR` renders the launcher and every page in light and dark,
/// a topic, the action dialog and the topic's failed validation to PNGs, then exits. Use with --demo or a scratch --db:
/// it saves nothing, but it does open the database. Popups (ComboBox lists, tooltips) are not captured.</summary>
public static class Snapshot
{
    public static bool Running { get; private set; }

    public static void RunIfRequested(MainWindow w)
    {
        var dir = Program.Opt(Environment.GetCommandLineArgs(), "--snapshot");
        if (string.IsNullOrEmpty(dir)) return;
        Running = true;
        Directory.CreateDirectory(dir);
        Window? dialog = null;
        FormDialog.Shown += d => dialog = d;
        ConfirmDialog.Shown += d => dialog = d;

        var steps = new List<(string? name, Action act)>();
        foreach (var dark in new[] { false, true })
        {
            var p = dark ? "dark_" : "";
            steps.Add((null, () => ThemeManager.Apply(dark)));
            steps.Add((p + "launcher", () => w.FindControl<Grid>("LauncherPanel")!.IsVisible = true));
            foreach (var page in new[] { "Topics", "Protocol", "Agenda", "Settings" })
                steps.Add((p + page.ToLowerInvariant(), () => w.ShowNow(page)));
            steps.Add((p + "topic", () => w.OpenTopic(1)));
        }
        steps.Add((null, () => w.ShowNow("Agenda")));
        steps.Add(("dark_agenda_end", () =>
            w.GetVisualDescendants().OfType<ScrollViewer>().LastOrDefault()?.ScrollToEnd()));
        steps.Add((null, () => w.OpenTopic(1)));
        steps.Add(("dark_topic_end", () =>                     // the actions, further down
            w.GetVisualDescendants().OfType<ScrollViewer>().LastOrDefault(v => v.Content is StackPanel)?.ScrollToEnd()));
        steps.Add((null, () => ThemeManager.Apply(false)));
        steps.Add((null, () => Click(w, "Add action")));
        steps.Add(("action_dialog", () => { }));
        steps.Add((null, () => dialog?.Close(null)));
        steps.Add(("topic_invalid", () =>
        {
            w.OpenTopic(null);
            Dispatcher.UIThread.Post(() => Click(w, "Save (Ctrl+S)"), DispatcherPriority.Background);
        }));

        var n = 0;
        var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(800) };
        timer.Tick += (_, _) =>
        {
            if (n > 0 && steps[n - 1].name is { } name)
                Save(name.EndsWith("dialog") && dialog is not null ? dialog : w, Path.Combine(dir, name + ".png"));
            if (n == steps.Count) { timer.Stop(); w.Close(); return; }
            steps[n++].act();
        };
        timer.Start();
    }

    /// <summary>Click the button whose tooltip (icon buttons) or text is this.</summary>
    private static void Click(Window w, string label)
    {
        var b = w.GetVisualDescendants().OfType<Button>()
                 .FirstOrDefault(x => ToolTip.GetTip(x) as string == label || x.Content as string == label);
        b?.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
    }

    private static void Save(Window w, string path)
    {
        var size = new PixelSize((int)w.Bounds.Width, (int)w.Bounds.Height);
        using var bmp = new RenderTargetBitmap(size, new Vector(96, 96));
        bmp.Render(w);
        bmp.Save(path);
    }
}
