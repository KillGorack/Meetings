using System.Text.RegularExpressions;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Shapes;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Meetings.Pages;
using Meetings.Theme;
using Meetings.Views;

namespace Meetings;

/// <summary>A page shown in the content area. OnShow refreshes its data each time it's shown.</summary>
public interface IPage
{
    void OnShow();
}

public partial class MainWindow : Window
{
    public const string AllProjects = "All projects";

    private static readonly (string Name, string Icon, Func<Control> Create)[] Nav =
    [
        ("Topics", "clipboard-list", () => new TopicsPage()),
        ("Protocol", "scroll-text", () => new ReportPage(detail: true)),
        ("Agenda", "calendar", () => new ReportPage(detail: false)),
        ("Settings", "settings", () => new SettingsPage()),
    ];

    public static MainWindow Shell =>
        (MainWindow)((IClassicDesktopStyleApplicationLifetime)Application.Current!.ApplicationLifetime!).MainWindow!;

    /// <summary>The project the Topics, Protocol and Agenda are filtered to (null = all projects).</summary>
    public string? Project { get; set; }

    public DetailPage? Detail { get; private set; }

    private readonly Dictionary<string, Control> _pages = new();
    private readonly Dictionary<string, RadioButton> _nav = new();
    private string _current = "";
    private string _section = "Topics";          // the page Settings and Esc return to
    private bool _closing;

    public MainWindow()
    {
        InitializeComponent();
        foreach (var (name, icon, _) in Nav)
        {
            var rb = new RadioButton { Content = name, Tag = icon };
            rb.Classes.Add("sidenav");
            rb.Click += (_, _) => Go(name);          // Click, not IsCheckedChanged: Topics while in a topic is already checked
            SideNav.Children.Add(rb);
            _nav[name] = rb;
        }

        var clock = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
        clock.Tick += (_, _) => UpdateClock();
        clock.Start();
        UpdateClock();
        RestoreGeometry();

        void Key(Key key, Action run, KeyModifiers mods = KeyModifiers.Control) =>
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(key, mods), Command = new RelayCommand(run) });
        Key(Avalonia.Input.Key.N, () => OpenTopic(null));
        Key(Avalonia.Input.Key.F, () => { if (Detail is null && _current == "Topics") ((TopicsPage)_pages["Topics"]).FocusSearch(); });
        Key(Avalonia.Input.Key.S, () => Detail?.Save());
        Key(Avalonia.Input.Key.OemComma, ToggleSettings);
        Key(Avalonia.Input.Key.Q, Close);
        Key(Avalonia.Input.Key.Escape, Escape, KeyModifiers.None);

        Closing += OnClosing;
        Opened += (_, _) =>
        {
            if (App.StartTopic is { } id) OpenTopic(id);
            else if (App.StartPage is { } p && Nav.Any(n => n.Name == p)) ShowNow(p);
            else LauncherPanel.IsVisible = true;
            Dev.Snapshot.RunIfRequested(this);
        };
        LauncherPanel.IsVisible = false;
    }

    // ----------------------------- navigation -----------------------------
    /// <summary>Show a page, asking first if the open topic has unsaved changes.</summary>
    public async void Go(string name)
    {
        if (await Guard()) ShowNow(name);
        else Mark(Detail is not null ? "Topics" : _current);
    }

    public void ShowNow(string name)
    {
        LauncherPanel.IsVisible = false;
        Detail = null;
        _current = name;
        if (name != "Settings") _section = name;
        Mark(name);
        if (!_pages.TryGetValue(name, out var page))
            _pages[name] = page = Nav.First(n => n.Name == name).Create();
        PageHost.Content = page;
        (page as IPage)?.OnShow();
    }

    private void Mark(string name)
    {
        if (_nav.TryGetValue(name, out var rb)) rb.IsChecked = true;
    }

    /// <summary>Open a topic (null = new), asking first if the open one has unsaved changes.</summary>
    public async void OpenTopic(long? id)
    {
        if (!await Guard()) return;
        LauncherPanel.IsVisible = false;
        Detail = new DetailPage(id);
        PageHost.Content = Detail;
        _current = "Topics";
        Mark("Topics");
    }

    public void CloseDetail() => ShowNow("Topics");

    /// <summary>The page a list change should refresh (lists, settings changed under it).</summary>
    public void ResetPages()
    {
        _pages.Clear();
        ShowNow(_current.Length > 0 ? _current : "Topics");
    }

    /// <summary>True when it's fine to leave the open topic: no topic, no changes, or the user chose Discard.</summary>
    public async Task<bool> Guard()
    {
        if (Detail is null || !Detail.Dirty()) return true;
        return await ConfirmDialog.Ask("Discard changes?", "This topic has unsaved changes.", "Discard", danger: true);
    }

    private void ToggleSettings()
    {
        if (_current == "Settings" && Detail is null) Go(_section);
        else Go("Settings");
    }

    private async void Escape()
    {
        if (LauncherPanel.IsVisible) return;
        if (Detail is not null) { if (await Guard()) CloseDetail(); }
        else if (_current == "Settings") ShowNow(_section);
    }

    private async void OnClosing(object? sender, WindowClosingEventArgs e)
    {
        if (_closing || Dev.Snapshot.Running) return;
        e.Cancel = true;                         // ask first, then close for real
        if (!await Guard()) return;
        _closing = true;
        if (WindowState == WindowState.Normal)
            App.Settings.Set("geometry", $"{(int)Width}x{(int)Height}+{Position.X}+{Position.Y}");
        Close();
    }

    /// <summary>geometry "WxH+X+Y" (the Python app's format, same settings file).</summary>
    private void RestoreGeometry()
    {
        var m = Regex.Match(App.Settings.Get("geometry") ?? "", @"^(\d+)x(\d+)\+(-?\d+)\+(-?\d+)$");
        if (!m.Success) return;
        Width = Math.Max(MinWidth, int.Parse(m.Groups[1].Value));
        Height = Math.Max(MinHeight, int.Parse(m.Groups[2].Value));
        var pos = new PixelPoint(int.Parse(m.Groups[3].Value), int.Parse(m.Groups[4].Value));
        if (pos.X > 0 || pos.Y > 0) { WindowStartupLocation = WindowStartupLocation.Manual; Position = pos; }
    }

    // ------------------------------ feedback ------------------------------
    /// <summary>Message in the status bar. level: success | info | warning | danger</summary>
    public void Status(string message, string level = "info")
    {
        StatusText.Text = message;
        StatusDot[!Shape.FillProperty] = StatusDot.GetResourceObservable(char.ToUpper(level[0]) + level[1..] + "Brush").ToBinding();
    }

    private void UpdateClock() => ClockText.Text = DateTime.Now.ToString("ddd yyyy-MM-dd  HH:mm");

    public void SetTheme(bool dark)
    {
        ThemeManager.Apply(dark);
        App.Settings.Set("theme", dark ? "dark" : "light");
        (PageHost.Content as SettingsPage)?.OnShow();
    }

    // ------------------------------ handlers ------------------------------
    private async void Home_Click(object? sender, RoutedEventArgs e) { if (await Guard()) { Detail = null; LauncherPanel.IsVisible = true; } }
    private void Settings_Click(object? sender, RoutedEventArgs e) => ToggleSettings();
    private void Theme_Click(object? sender, RoutedEventArgs e) => SetTheme(!ThemeManager.IsDark);
    private void Tile_Click(object? sender, RoutedEventArgs e) => ShowNow((string)((Button)sender!).Tag!);
    private void Exit_Click(object? sender, RoutedEventArgs e) => Close();
}

/// <summary>Minimal ICommand for key bindings.</summary>
public sealed class RelayCommand(Action run) : ICommand
{
    public event EventHandler? CanExecuteChanged { add { } remove { } }
    public bool CanExecute(object? parameter) => true;
    public void Execute(object? parameter) => run();
}
