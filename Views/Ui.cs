using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Meetings.Data;

namespace Meetings.Views;

/// <summary>A labelled input with an error line under it: label, control, error text.</summary>
public sealed class Field : StackPanel
{
    public Control Control { get; }
    private readonly TextBlock _error = new() { Classes = { "meta" }, Margin = new Thickness(0, 4, 0, 0), IsVisible = false };

    public Field(string label, Control control, bool required = false)
    {
        Control = control;
        var head = new TextBlock { Classes = { "label" }, Text = label };
        if (required) head.Inlines!.Add(new Run(" *") { Classes = { "required" } });
        Children.Add(head);
        Children.Add(control);
        _error[!TextBlock.ForegroundProperty] = _error.GetResourceObservable("DangerBrush").ToBinding();
        Children.Add(_error);
    }

    /// <summary>Show a message (null clears it) and mark the control invalid.</summary>
    public bool Error(string? message)
    {
        _error.Text = message;
        _error.IsVisible = message is not null;
        Control.Classes.Set("invalid", message is not null);
        return message is null;
    }
}

/// <summary>Small builders for the controls every page uses, so their look stays in one place.</summary>
public static class Ui
{
    public const double Gap = 16;               // between fields, cards, buttons (spacing scale: 4 8 12 16 24 32 40)

    public static Button IconButton(string icon, string tip, Action click, bool danger = false)
    {
        var b = new Button { Tag = icon, Classes = { "icon" } };
        ToolTip.SetTip(b, tip);
        if (danger) b[!Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty] = b.GetResourceObservable("DangerBrush").ToBinding();
        b.Click += (_, _) => click();
        return b;
    }

    public static Button Button(string text, Action click, string? classes = null)
    {
        var b = new Button { Content = text, MinWidth = 110 };
        if (classes is not null) b.Classes.AddRange(classes.Split(' '));
        b.Click += (_, _) => click();
        return b;
    }

    public static TextBlock Text(string text, string classes = "body", bool wrap = false) =>
        new() { Text = text, Classes = { classes }, TextWrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap };

    public static ComboBox Select(IEnumerable<string> items, string? selected = null, double width = double.NaN)
    {
        var c = new ComboBox { ItemsSource = items.ToList(), Width = width, HorizontalAlignment = HorizontalAlignment.Stretch };
        c.SelectedItem = selected ?? c.Items.Cast<string>().FirstOrDefault();
        return c;
    }

    public static string Value(this ComboBox c) => c.SelectedItem as string ?? "";

    public static Ellipse Dot(string color, double size = 12) => new()
    {
        Width = size, Height = size, VerticalAlignment = VerticalAlignment.Center,
        Fill = Color.TryParse(color, out var c) ? new SolidColorBrush(c) : Brushes.Gray,
    };

    /// <summary>A white card: optional H3 title with an add (+) button at its right.</summary>
    public static Border Card(string? title, Control body, Action? add = null, string addTip = "", Button? addButton = null)
    {
        var stack = new StackPanel();
        if (title is not null)
        {
            var head = new DockPanel { Margin = new Thickness(0, 0, 0, 12), MinHeight = 36 };   // same height with or without +
            if (add is not null)
            {
                var plus = addButton ?? IconButton("plus", addTip, add);
                DockPanel.SetDock(plus, Dock.Right);
                head.Children.Add(plus);
            }
            head.Children.Add(new TextBlock { Classes = { "h3" }, Text = title, VerticalAlignment = VerticalAlignment.Center });
            stack.Children.Add(head);
        }
        stack.Children.Add(body);
        return new Border { Classes = { "card" }, Padding = new Thickness(24), Child = stack };
    }

    /// <summary>A page's heading row: H1 title at the left, controls at the right.</summary>
    public static DockPanel Heading(TextBlock title, params Control[] right)
    {
        var row = new DockPanel { Margin = new Thickness(0, 0, 0, 24), LastChildFill = true };
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        foreach (var c in right) tools.Children.Add(c);
        DockPanel.SetDock(tools, Dock.Right);
        row.Children.Add(tools);
        title.Classes.Add("h1");
        title.VerticalAlignment = VerticalAlignment.Center;
        title.TextTrimming = TextTrimming.CharacterEllipsis;
        row.Children.Add(title);
        return row;
    }

    public static string Plural(int n, string word) => $"{n} {word}{(n == 1 ? "" : "s")}";

    // ---------------------------------------------------------------- files
    private static IStorageProvider Storage => MainWindow.Shell.StorageProvider;

    private static async Task<IStorageFolder?> Start(string key) =>
        App.Settings.Folder(key) is { } d ? await Storage.TryGetFolderFromPathAsync(d) : null;

    private static void Remember(string key, string? file)
    {
        if (file is not null && System.IO.Path.GetDirectoryName(file) is { } dir) App.Settings.Set(key, dir);
    }

    /// <summary>Ask where to save a PDF (starts in the folder used last), run make(path), report the result.</summary>
    public static async Task SavePdf(string name, Action<string> make)
    {
        var file = await Storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "Save PDF", SuggestedFileName = name, DefaultExtension = "pdf",
            SuggestedStartLocation = await Start("last_pdf_dir"),
            FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"] }],
        });
        if (file?.TryGetLocalPath() is not { } path) return;
        Remember("last_pdf_dir", path);
        try { make(path); }
        catch (IOException e) { await ConfirmDialog.Tell("Could not save PDF", e.Message); return; }
        MainWindow.Shell.Status($"Saved {path}", "success");
    }

    public static async Task<string?> PickPicture()
    {
        var files = await Storage.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            Title = "Choose a picture", SuggestedStartLocation = await Start("last_pictures_dir"),
            FileTypeFilter = [new FilePickerFileType("Pictures") { Patterns = Store.ImageTypes.Select(e => "*" + e).ToList() },
                              FilePickerFileTypes.All],
        });
        var path = files.FirstOrDefault()?.TryGetLocalPath();
        Remember("last_pictures_dir", path);
        return path;
    }

    public static async Task<string?> PickFolder(string title, string start)
    {
        var picked = await Storage.OpenFolderPickerAsync(new FolderPickerOpenOptions
        {
            Title = title, SuggestedStartLocation = Directory.Exists(start) ? await Storage.TryGetFolderFromPathAsync(start) : null,
        });
        return picked.FirstOrDefault()?.TryGetLocalPath();
    }

    /// <summary>Open a folder in the system file manager.</summary>
    public static async Task OpenFolder(string path)
    {
        if (!await MainWindow.Shell.Launcher.LaunchDirectoryInfoAsync(new DirectoryInfo(path)))
            await ConfirmDialog.Tell("Could not open the folder", path);
    }
}
