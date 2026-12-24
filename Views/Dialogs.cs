using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Meetings.Data;

namespace Meetings.Views;

/// <summary>A modal form: H3 title, fields, then [Delete] ... [Cancel] [Save]. Save runs validate(); the dialog closes
/// only when it returns true. Run() returns "save", "delete" or null (cancelled).
/// deleteQuestion: show a red Delete button at the left that asks this (with deleteText as its confirm button).</summary>
public sealed class FormDialog : Window
{
    public static event Action<Window>? Shown;      // for the --snapshot check

    private readonly StackPanel _body = new() { Spacing = Ui.Gap };
    private readonly Func<bool> _validate;

    public FormDialog(string title, Func<bool> validate, double width = 480, string? deleteQuestion = null,
                      string deleteText = "Delete", string saveText = "Save", string cancelText = "Cancel")
    {
        _validate = validate;
        Title = title;
        Width = width;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        this[!BackgroundProperty] = this.GetResourceObservable("BaseBrush").ToBinding();

        var buttons = new DockPanel { Margin = new Thickness(0, 32, 0, 0) };
        if (deleteQuestion is not null)
        {
            var del = Ui.Button(deleteText, async () =>
            {
                if (await ConfirmDialog.Ask(deleteQuestion, "This cannot be undone.", deleteText, danger: true, owner: this))
                    Close("delete");
            }, "tertiary danger");
            del.MinWidth = 0;
            buttons.Children.Add(del);
        }
        var right = new StackPanel { Orientation = Orientation.Horizontal, Spacing = Ui.Gap, HorizontalAlignment = HorizontalAlignment.Right };
        right.Children.Add(Ui.Button(cancelText, () => Close(null), "secondary"));
        right.Children.Add(Ui.Button(saveText, Save));
        buttons.Children.Add(right);

        var root = new StackPanel { Margin = new Thickness(32) };
        root.Children.Add(new TextBlock { Classes = { "h3" }, Text = title, Margin = new Thickness(0, 0, 0, 24), TextTrimming = TextTrimming.CharacterEllipsis });
        root.Children.Add(_body);
        root.Children.Add(buttons);
        Content = root;

        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape) Close(null);
            else if (e.Key == Key.Enter && e.Source is not TextBox { AcceptsReturn: true }) Save();
        };
        Opened += (_, _) =>
        {
            _body.GetLogicalDescendants().OfType<TextBox>().FirstOrDefault()?.Focus();
            Shown?.Invoke(this);
        };
    }

    public FormDialog Add(params Control[] controls)
    {
        foreach (var c in controls) _body.Children.Add(c);
        return this;
    }

    private void Save()
    {
        if (_validate()) Close("save");
    }

    public Task<string?> Run(Window? owner = null) => ShowDialog<string?>(owner ?? MainWindow.Shell);

    /// <summary>Two controls side by side, equal widths, one gap between.</summary>
    public static Grid Pair(Control left, Control right, string columns = "*,16,*")
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions(columns) };
        Grid.SetColumn(right, 2);
        g.Children.Add(left);
        g.Children.Add(right);
        return g;
    }

    public static TextBox Area(string text, double height) =>
        new() { Text = text, Classes = { "area" }, AcceptsReturn = true, TextWrapping = TextWrapping.Wrap, Height = height };
}

public static class Dialogs
{
    private static string Trim(TextBox t) => t.Text?.Trim() ?? "";

    /// <summary>Ask for one name. Returns the trimmed text, or null if cancelled.</summary>
    public static async Task<string?> Prompt(string title, string value = "")
    {
        var box = new TextBox { Text = value };
        var f = new Field("Name", box, required: true);
        var dlg = new FormDialog(title, () => f.Error(Trim(box).Length > 0 ? null : "Type a name."), 420).Add(f);
        return await dlg.Run() == "save" ? Trim(box) : null;
    }

    /// <summary>A project: name, and when and where its meeting is (shown on the Protocol and Agenda).</summary>
    public static async Task<(string Name, string When, string Where)?> Project(string title, string name = "", string when = "", string where = "")
    {
        var nameBox = new TextBox { Text = name };
        var whenBox = new TextBox { Text = when, PlaceholderText = "e.g. Mondays at 10:00" };
        var whereBox = new TextBox { Text = where, PlaceholderText = "e.g. Room 111, or Teams" };
        var f = new Field("Name", nameBox, required: true);
        var dlg = new FormDialog(title, () => f.Error(Trim(nameBox).Length > 0 ? null : "Type a name."), 440)
            .Add(f, new Field("When", whenBox), new Field("Where", whereBox));
        return await dlg.Run() == "save" ? (Trim(nameBox), Trim(whenBox), Trim(whereBox)) : null;
    }

    /// <summary>A severity level: name and hex color, with a live swatch.</summary>
    public static async Task<(string Name, string Color)?> Severity(string title, string name = "", string color = "")
    {
        var nameBox = new TextBox { Text = name };
        var colorBox = new TextBox { Text = color, PlaceholderText = "#RRGGBB" };
        var fName = new Field("Name", nameBox, required: true);
        var fColor = new Field("Color (hex, e.g. #D32F2F)", colorBox, required: true);
        var swatch = Ui.Dot(Store.CleanColor(color) ?? "#00000000", 28);
        swatch.Margin = new Thickness(0, 22, 0, 0);
        swatch.VerticalAlignment = VerticalAlignment.Top;
        colorBox.TextChanged += (_, _) =>
        {
            if (Store.CleanColor(colorBox.Text ?? "") is { } c) swatch.Fill = new SolidColorBrush(Color.Parse(c));
        };
        var dlg = new FormDialog(title, () =>
            fName.Error(Trim(nameBox).Length > 0 ? null : "Type a name.")
            & fColor.Error(Store.CleanColor(colorBox.Text ?? "") is null ? "Use hex, like #D32F2F." : null), 420)
            .Add(fName, FormDialog.Pair(fColor, swatch, "*,16,Auto"));
        return await dlg.Run() == "save" ? (Trim(nameBox), Store.CleanColor(colorBox.Text!)!) : null;
    }

    /// <summary>Add or edit one action. Returns ("save", action), ("delete", null) or ("", null) when cancelled.</summary>
    public static async Task<(string Result, ActionItem? Action)> Action(ActionItem? action, long topicId, List<Named> people, string defaultOwner)
    {
        var a = action ?? new ActionItem { TopicId = topicId };
        var what = FormDialog.Area(a.Description, 90);
        var who = Ui.Select(people.Select(p => p.Name).Prepend(Store.None),
                            a.Owner.Length > 0 ? a.Owner : defaultOwner.Length > 0 ? defaultOwner : Store.None);
        var due = new TextBox { Text = a.DueDate, PlaceholderText = "YYYY-MM-DD" };
        var stage = Ui.Select(Store.Stages, a.Status);
        var fWhat = new Field("Action", what, required: true);
        var fDue = new Field("When is it due", due);
        var dlg = new FormDialog(action is null ? "Add action" : "Edit action", () =>
                fWhat.Error(Trim(what).Length > 0 ? null : "Describe the action.")
                & fDue.Error(Store.ValidDate(Trim(due)) ? null : "Use YYYY-MM-DD."),
                520, deleteQuestion: action is null ? null : "Delete action?")
            .Add(fWhat, FormDialog.Pair(new Field("Who does it", who), fDue), new Field("Completion", stage));
        var result = await dlg.Run();
        if (result != "save") return (result ?? "", null);
        var st = stage.Value();
        return ("save", new ActionItem
        {
            Id = a.Id, TopicId = topicId, Description = Trim(what), DueDate = Trim(due), Status = st,
            OwnerId = people.FirstOrDefault(p => p.Name == who.Value())?.Id,
            DoneDate = st == Store.Done ? (a.DoneDate.Length > 0 ? a.DoneDate : Store.Today()) : "",
        });
    }

    /// <summary>The topic's picture enlarged: Remove, Close, Replace. Returns "delete" (confirmed), "save" (replace) or null.</summary>
    public static async Task<string?> Picture(Picture pic)
    {
        var name = System.IO.Path.GetFileName(pic.Path);
        Control view;
        try
        {
            using var s = File.OpenRead(pic.Path);
            view = new Image { Source = Bitmap.DecodeToWidth(s, 1600), MaxWidth = 860, MaxHeight = 560, Stretch = Stretch.Uniform };
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
        {
            view = new TextBlock { Text = "This picture file is missing or unreadable.", Classes = { "body" } };
            view[!TextBlock.ForegroundProperty] = view.GetResourceObservable("DangerBrush").ToBinding();
        }
        return await new FormDialog(name, () => true, 924, deleteQuestion: "Remove picture?", deleteText: "Remove",
                                    saveText: "Replace", cancelText: "Close")
            .Add(view, new TextBlock { Classes = { "meta" }, Text = $"{name}   |   added {pic.AddedAt}" }).Run();
    }
}
