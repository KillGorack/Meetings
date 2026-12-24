using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Meetings.Data;
using Meetings.Views;

namespace Meetings.Pages;

/// <summary>One topic: its fields, its actions (ordered with the arrows) and its pictures.
/// Shown in place of the Topics list; Esc or Back returns to it.</summary>
public sealed class DetailPage : UserControl
{
    private const double PictureWidth = 220;
    private readonly Store _store = App.Store;
    private long _id;
    private Topic? _record;
    private readonly List<Named> _people, _cats, _projects;
    private readonly List<SubCategory> _subs;
    private readonly List<Severity> _sevs;

    private readonly TextBlock _heading = new();
    private readonly Avalonia.Controls.Shapes.Ellipse _dot = Ui.Dot("#00000000", 18);
    private readonly Button _delete;
    private readonly ComboBox _project, _severity, _category, _subcategory, _champion, _status;
    private readonly TextBox _title = new(), _description = FormDialog.Area("", 120), _rootCause = FormDialog.Area("", 120);
    private readonly Field _fProject, _fTitle;
    private readonly DataGrid _actions = Grids.New(sortable: false);
    private readonly TextBlock _actionHint = new() { Classes = { "meta" }, Margin = new Thickness(0, 12, 0, 0) };
    private readonly Button _addAction;
    private readonly Button _picture = new() { Classes = { "picture" }, Padding = new Thickness(0), MinWidth = 0,
                                               Cursor = new Avalonia.Input.Cursor(Avalonia.Input.StandardCursorType.Hand) };
    private Dictionary<string, string> _snapshot = new();

    public long Id => _id;

    public DetailPage(long? id)
    {
        _id = id ?? 0;
        _people = _store.Items("people");
        _cats = _store.Items("categories");
        _projects = _store.Items("projects");
        _subs = _store.Subcategories();
        _sevs = _store.Severities();

        _project = Ui.Select(_projects.Select(p => p.Name));
        _severity = Ui.Select(_sevs.Select(s => s.Name));
        _category = Ui.Select(_cats.Select(c => c.Name).Prepend(Store.None));
        _subcategory = Ui.Select([Store.None]);
        _champion = Ui.Select(_people.Select(p => p.Name).Prepend(Store.None));
        _status = Ui.Select(Store.TopicStatuses);
        _severity.SelectionChanged += (_, _) => UpdateDot();
        _category.SelectionChanged += (_, _) => SyncSubs(null);
        _title.TextChanged += (_, _) => UpdateHeading();

        // heading: dot + number and title ... delete, PDF, folder, save, back (icons, like the Python app)
        _delete = Ui.IconButton("trash-2", "Delete this topic", Delete, danger: true);
        _dot.Margin = new Thickness(0, 0, 12, 0);
        var title = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };   // * so a long title is cut, not run under the buttons
        Grid.SetColumn(_heading, 1);
        title.Children.AddRange([_dot, _heading]);
        _heading.Classes.Add("h1");
        _heading.TextTrimming = TextTrimming.CharacterEllipsis;
        _heading.VerticalAlignment = VerticalAlignment.Center;
        var heading = new DockPanel { Margin = new Thickness(0, 0, 0, 24) };
        var tools = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, VerticalAlignment = VerticalAlignment.Center };
        var save = Ui.IconButton("save", "Save (Ctrl+S)", () => _ = Save());
        var back = Ui.IconButton("undo-2", "Back to the list (Esc)", Back);
        tools.Children.AddRange([_delete, Ui.IconButton("file-down", "Print this topic as PDF", PrintPdf),
                                 Ui.IconButton("folder-open", "Open this topic's folder", OpenFolder), save, back]);
        DockPanel.SetDock(tools, Dock.Right);
        heading.Children.AddRange([tools, title]);

        // topic card: Project | Title / five selects / Description | Root cause
        _fProject = new Field("Project", _project, required: true);
        _fTitle = new Field("Title", _title, required: true);
        var form = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*,16,*,16,*,16,*"), RowDefinitions = new RowDefinitions("Auto,16,Auto,16,Auto") };
        void Place(Control c, int row, int col, int span = 1)
        {
            Grid.SetRow(c, row);
            Grid.SetColumn(c, col);
            Grid.SetColumnSpan(c, span);
            form.Children.Add(c);
        }
        Place(_fProject, 0, 0, 3);
        Place(_fTitle, 0, 4, 5);
        var small = new (string, ComboBox)[] { ("Severity", _severity), ("Category", _category), ("Sub-category", _subcategory),
                                               ("Champion", _champion), ("Status", _status) };
        for (var i = 0; i < small.Length; i++) Place(new Field(small[i].Item1, small[i].Item2), 2, i * 2);
        Place(new Field("Description", _description), 4, 0, 5);
        Place(new Field("Root cause", _rootCause), 4, 6, 3);

        // actions card: the row order is the order on the sheet (set with the arrows), so no header sorting
        _actions.Columns.Add(Grids.Text("#", "No", 0));
        _actions.Columns.Add(Grids.Long("Action", "Description", 1));
        _actions.Columns.Add(Grids.Text("Who", "Owner", 0));
        _actions.Columns.Add(Grids.Flagged("Due", "Due", "Late", 0));
        _actions.Columns.Add(Grids.Tag("Completion", "Status", "StatusKind", 0));
        _actions.Columns.Add(Grids.Icon<ActionRow>("arrow-up", "Move up", r => MoveAction(r, -1), "NotFirst"));
        _actions.Columns.Add(Grids.Icon<ActionRow>("arrow-down", "Move down", r => MoveAction(r, 1), "NotLast"));
        _actions.LoadingRow += (_, e) => e.Row.Classes.Set("closed", e.Row.DataContext is ActionRow { Done: true });
        _actions.DoubleTapped += (_, e) =>
        {
            if (e.Source is Control { DataContext: ActionRow r } && e.Source is not Button) EditAction(r);
        };
        _addAction = Ui.IconButton("plus", "Add action", AddAction);
        var actionsBody = new StackPanel();
        actionsBody.Children.AddRange([_actions, _actionHint]);
        // topic card: the picture at the left, exactly as tall as the form
        var topicBody = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,24,*") };
        Grid.SetColumn(form, 2);
        _picture.Width = PictureWidth;                     // fixed width; the row gives it the form's height
        _picture.Click += (_, _) => PictureClicked();
        topicBody.Children.AddRange([_picture, form]);

        var cards = new StackPanel { Spacing = Ui.Gap, Margin = new Thickness(0, 0, 16, 0) };
        cards.Children.AddRange([Ui.Card(null, topicBody), Ui.Card("Actions", actionsBody, AddAction, addButton: _addAction)]);
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var scroll = new ScrollViewer { Content = cards };
        Grid.SetRow(scroll, 1);
        root.Children.AddRange([heading, scroll]);
        Content = root;
        Load();
    }

    // ---------------------------------------------------------------- values
    private Dictionary<string, string> Values() => new()
    {
        ["project"] = _project.Value(), ["title"] = _title.Text?.Trim() ?? "", ["severity"] = _severity.Value(),
        ["category"] = _category.Value(), ["subcategory"] = _subcategory.Value(), ["champion"] = _champion.Value(),
        ["status"] = _status.Value(), ["description"] = _description.Text?.Trim() ?? "", ["root_cause"] = _rootCause.Text?.Trim() ?? "",
    };

    public bool Dirty() => !Values().OrderBy(k => k.Key).SequenceEqual(_snapshot.OrderBy(k => k.Key));

    private static string OrNone(string s) => s.Length > 0 ? s : Store.None;

    private void Load()
    {
        var p = _id > 0 ? _store.GetTopic(_id) : null;
        if (p is null)
        {
            _id = 0;
            _project.SelectedItem = MainWindow.Shell.Project ?? _store.LastProject() ?? _projects.FirstOrDefault()?.Name;
            var names = _sevs.Select(s => s.Name).ToList();
            _severity.SelectedItem = names.Contains("Medium") ? "Medium" : names.ElementAtOrDefault(names.Count / 2);
            _status.SelectedItem = "Open";
            SyncSubs(Store.None);
        }
        else
        {
            _project.SelectedItem = p.Project;
            _title.Text = p.Title;
            _severity.SelectedItem = p.Severity;
            _category.SelectedItem = OrNone(p.Category);
            SyncSubs(OrNone(p.Subcategory));
            _champion.SelectedItem = OrNone(p.Champion);
            _status.SelectedItem = p.Status;
            _description.Text = p.Description;
            _rootCause.Text = p.RootCause;
        }
        _record = p;
        _snapshot = Values();
        UpdateDot();
        UpdateHeading();
        RefreshActions();
        RefreshPicture();
    }

    /// <summary>Offer only the chosen Category's sub-categories; keep the current pick if it still fits.</summary>
    private void SyncSubs(string? keep)
    {
        var names = _subs.Where(s => s.Category == _category.Value()).Select(s => s.Name).Prepend(Store.None).ToList();
        var current = keep ?? _subcategory.Value();
        _subcategory.ItemsSource = names;
        _subcategory.IsEnabled = names.Count > 1;
        _subcategory.SelectedItem = names.Contains(current) ? current : Store.None;
    }

    private void UpdateDot() =>
        _dot.Fill = _sevs.FirstOrDefault(s => s.Name == _severity.Value()) is { } s ? Hex.Brush(s.Color) : Avalonia.Media.Brushes.Transparent;

    private void UpdateHeading()
    {
        _heading.Text = _id > 0 ? $"{Topics.Number(_id)}   {(_title.Text?.Trim() is { Length: > 0 } t ? t : "Untitled")}" : "New topic";
        _delete.IsVisible = _id > 0;                        // nothing to delete until it is saved
    }

    // ---------------------------------------------------------------- save / delete / print
    /// <summary>Validate and write the topic. False if a field is wrong or the user cancelled closing it.</summary>
    public async Task<bool> Save()
    {
        var v = Values();
        var ok = _fProject.Error(_projects.Any(p => p.Name == v["project"]) ? null : "Choose a project (add projects in Settings).")
               & _fTitle.Error(v["title"].Length > 0 ? null : "Give the topic a title.");
        if (!ok) { MainWindow.Shell.Status("Fix the highlighted fields", "danger"); return false; }
        if (_id > 0 && v["status"] == "Closed" && _record?.Status != "Closed")
        {
            var n = _store.Actions(_id).Count(a => a.Status != Store.Done);
            if (n > 0 && !await ConfirmDialog.Ask("Close with open actions?",
                    $"{n} action{(n != 1 ? "s are" : " is")} not verified yet.", "Close anyway", danger: true))
                return false;
        }
        var cat = _cats.FirstOrDefault(c => c.Name == v["category"])?.Id;
        var wasClosed = _record?.ClosedDate ?? "";
        _id = _store.SaveTopic(new Topic
        {
            Id = _id, ProjectId = _projects.FirstOrDefault(p => p.Name == v["project"])?.Id, Title = v["title"],
            SeverityId = _sevs.FirstOrDefault(s => s.Name == v["severity"])?.Id, Description = v["description"],
            RootCause = v["root_cause"], CategoryId = cat,
            SubcategoryId = _subs.FirstOrDefault(s => s.CategoryId == cat && s.Name == v["subcategory"])?.Id,
            ChampionId = _people.FirstOrDefault(p => p.Name == v["champion"])?.Id, Status = v["status"],
            ClosedDate = v["status"] == "Closed" ? (wasClosed.Length > 0 ? wasClosed : Store.Today()) : "",
        });
        _record = _store.GetTopic(_id);
        _snapshot = v;
        UpdateHeading();
        RefreshActions();
        RefreshPicture();
        MainWindow.Shell.Status($"Saved {Topics.Number(_id)}", "success");
        return true;
    }

    private async void Back()
    {
        if (await MainWindow.Shell.Guard()) MainWindow.Shell.CloseDetail();
    }

    private async void Delete()
    {
        if (_id == 0) return;
        var n = _store.Actions(_id).Count;
        var extra = n > 0 ? $" and its {Ui.Plural(n, "action")}" : "";
        var mine = _store.UserFileCount(_id);
        var keep = mine > 0 ? $"\n\nThe folder {Topics.Number(_id)} and the {Ui.Plural(mine, "file")} you added there are not deleted." : "";
        if (!await ConfirmDialog.Ask($"Delete {Topics.Number(_id)}?",
                $"This deletes the topic{extra} and the pictures attached to it. It cannot be undone.{keep}", "Delete", danger: true))
            return;
        _store.DeleteTopic(_id);
        MainWindow.Shell.Status($"Deleted {Topics.Number(_id)}");
        _snapshot = Values();
        MainWindow.Shell.CloseDetail();
    }

    private async void PrintPdf()
    {
        if (_id == 0) { MainWindow.Shell.Status("Save the topic first."); return; }
        if (Dirty() && !await Save()) return;
        var p = _store.GetTopic(_id)!;
        var acts = _store.Actions(_id);
        var pics = _store.Images(_id).Select(i => i.Path).Where(File.Exists).ToList();
        await Ui.SavePdf($"{Topics.Number(_id)}.pdf", path => Pdf.TopicSheet(path, p, acts, pics));
    }

    private async void OpenFolder()
    {
        if (_id == 0) { MainWindow.Shell.Status("Save the topic first."); return; }
        await Ui.OpenFolder(_store.TopicDir(_id, create: true));
    }

    // ---------------------------------------------------------------- actions
    private void RefreshActions()
    {
        var list = _id > 0 ? _store.Actions(_id) : [];
        _actions.ItemsSource = list.Select((a, i) => new ActionRow(a, i + 1, list.Count)).ToList();
        _actions.IsVisible = list.Count > 0;
        _addAction.IsEnabled = _id > 0;
        _actionHint.Text = _id == 0 ? "Save the topic first, then add its actions."
            : list.Count == 0 ? "No actions yet. Add one with the + button."
            : "Double-click an action to edit it or change its stage.";
    }

    private async void AddAction()
    {
        if (_id == 0) return;
        var (result, a) = await Dialogs.Action(null, _id, _people, _champion.Value() is var c && c != Store.None ? c : "");
        if (result == "save") { _store.SaveAction(a!); RefreshActions(); }
    }

    private async void EditAction(ActionRow row)
    {
        var (result, a) = await Dialogs.Action(row.Action, _id, _people, "");
        if (result == "delete") _store.DeleteAction(row.Action.Id);
        else if (result == "save") _store.SaveAction(a!);
        else return;
        RefreshActions();
    }

    private void MoveAction(ActionRow row, int step)
    {
        if (_store.MoveAction(row.Action.Id, step)) RefreshActions();
    }

    // ---------------------------------------------------------------- picture
    // One picture per topic, shown beside the form and printed on the sheet. Other files go in the topic folder.
    private Picture? _current;

    private void RefreshPicture()
    {
        _current = _id > 0 ? _store.Images(_id).FirstOrDefault() : null;
        ToolTip.SetTip(_picture, _id == 0 ? null : _current is null ? "Add a picture" : "Click to enlarge, replace or remove");
        _picture.IsEnabled = _id > 0;
        Control face;
        if (_current is null)
        {
            var icon = new Meetings.Theme.Icon { Kind = "image-plus", Size = 32, HorizontalAlignment = HorizontalAlignment.Center };
            icon[!Meetings.Theme.Icon.ForegroundProperty] = icon.GetResourceObservable("TextWeakerBrush").ToBinding();
            var empty = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Spacing = 8, Margin = new Thickness(12) };
            empty.Children.AddRange([icon, new TextBlock { Classes = { "meta" }, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                                                           Text = _id == 0 ? "Save the topic first, then add a picture." : "Add a picture" }]);
            face = empty;
        }
        else
        {
            try
            {
                using var s = File.OpenRead(_current.Path);
                face = new Image { Source = Bitmap.DecodeToWidth(s, 800), Stretch = Stretch.UniformToFill };
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or InvalidOperationException)
            {
                face = new TextBlock { Text = "Picture missing", Classes = { "meta" }, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
            }
        }
        var frame = new Border { CornerRadius = new CornerRadius(4), ClipToBounds = true, Child = face, BorderThickness = new Thickness(1) };
        frame[!Border.BorderBrushProperty] = frame.GetResourceObservable(_current is null ? "LineStrongBrush" : "LineBrush").ToBinding();
        frame[!Border.BackgroundProperty] = frame.GetResourceObservable("StripeBrush").ToBinding();
        _picture.Content = frame;
    }

    private async void PictureClicked()
    {
        if (_id == 0) return;
        if (_current is null) { await ChoosePicture(); return; }
        switch (await Dialogs.Picture(_current))
        {
            case "delete":
                _store.DeleteImage(_current.Id);
                RefreshPicture();
                break;
            case "save":
                await ChoosePicture();
                break;
        }
    }

    /// <summary>Pick a picture; it replaces the current one (whose file stays in the topic folder).</summary>
    private async Task ChoosePicture()
    {
        if (await Ui.PickPicture() is not { } f) return;
        try { _store.SetPicture(_id, f); }
        catch (IOException e) { await ConfirmDialog.Tell("Could not add picture", $"{f}\n\n{e.Message}"); return; }
        RefreshPicture();
        MainWindow.Shell.Status("Picture saved", "success");
    }
}
