using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Microsoft.Data.Sqlite;
using Meetings.Data;
using Meetings.Theme;
using Meetings.Views;

namespace Meetings.Pages;

/// <summary>Settings: projects, the pick lists, severity levels, theme, the topic files folder, the database file.
/// Every list: + by the card title adds; a pencil edits and a trash can deletes, per row.</summary>
public sealed class SettingsPage : UserControl, IPage
{
    private readonly Store _store = App.Store;
    private readonly List<Action> _refresh = [];
    private readonly ComboBox _theme = Ui.Select(["Light", "Dark"], width: 200);
    private readonly TextBlock _imageDir = new() { Classes = { "body" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 12, 0, 0) };
    private bool _loading;

    public SettingsPage()
    {
        var grid = new Grid { ColumnDefinitions = new ColumnDefinitions("*,16,*"), Margin = new Thickness(0, 0, 16, 0) };
        var row = 0;
        void Add(Control left, Control? right = null)
        {
            if (row > 0) grid.RowDefinitions.Add(new RowDefinition(16, GridUnitType.Pixel));
            grid.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var r = grid.RowDefinitions.Count - 1;
            Grid.SetRow(left, r);
            if (right is null) Grid.SetColumnSpan(left, 3);
            else { Grid.SetRow(right, r); Grid.SetColumn(right, 2); grid.Children.Add(right); }
            grid.Children.Add(left);
            row++;
        }
        Add(ProjectsCard());
        Add(ListCard("Categories", "category", "categories"), SubcategoriesCard());
        Add(ListCard("People", "person", "people"), SeverityCard());
        Add(AppearanceCard(), FilesCard());
        Add(DataCard());

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var scroll = new ScrollViewer { Content = grid };
        Grid.SetRow(scroll, 1);
        root.Children.AddRange([Ui.Heading(new TextBlock { Text = "Settings" }), scroll]);
        Content = root;
    }

    public void OnShow()
    {
        _loading = true;
        _theme.SelectedItem = ThemeManager.IsDark ? "Dark" : "Light";
        _loading = false;
        _imageDir.Text = _store.ImageDir;
        foreach (var r in _refresh) r();
    }

    private static void Exists(string name, string? where = null) =>
        MainWindow.Shell.Status($"'{name}' already exists{(where is null ? "" : $" under {where}")}.", "danger");

    /// <summary>Run a write; a duplicate name becomes a status message instead of an error.</summary>
    private static bool Try(Action write, string name, string? where = null)
    {
        try { write(); return true; }
        catch (SqliteException e) when (Store.IsConstraint(e)) { Exists(name, where); return false; }
    }

    /// <summary>Delete after asking; when records still use it, explain instead.</summary>
    private static async Task<bool> Remove(string name, Action delete, string inUse)
    {
        if (!await ConfirmDialog.Ask($"Delete '{name}'?", "It will no longer be offered in lists.", "Delete", danger: true)) return false;
        try { delete(); return true; }
        catch (InUseException) { await ConfirmDialog.Tell("Still in use", inUse); return false; }
    }

    private Border Table(string title, string tip, Action add, DataGrid grid, Control? above = null, Button? addButton = null)
    {
        var body = new StackPanel();
        if (above is not null) body.Children.Add(above);
        grid.MaxHeight = 280;                              // longer lists scroll inside the card
        body.Children.Add(grid);
        var card = Ui.Card(title, body, add, tip, addButton);
        card.VerticalAlignment = VerticalAlignment.Stretch;
        return card;
    }

    // ---------------------------------------------------------------- lists
    private Border ProjectsCard()
    {
        var grid = Grids.New();
        void Refresh() => grid.ItemsSource = _store.Projects().Select(p => new ItemRow(p.Id, p.Name, p.When, p.Where)).ToList();
        async void AddNew()
        {
            if (await Dialogs.Project("Add project") is { } got && Try(() => _store.SaveProject(got.Name, got.When, got.Where), got.Name)) Refresh();
        }
        async void Edit(ItemRow r)
        {
            if (await Dialogs.Project("Edit project", r.Name, r.When, r.Where) is { } got && got != (r.Name, r.When, r.Where)
                && Try(() => _store.SaveProject(got.Name, got.When, got.Where, r.Id), got.Name)) Refresh();
        }
        async void Delete(ItemRow r)
        {
            if (await Remove(r.Name, () => _store.DeleteItem("projects", r.Id),
                    $"'{r.Name}' still has topics. Move them to another project first, or rename this one.")) Refresh();
        }
        grid.AddColumns([Grids.Text("Name", "Name", 3), Grids.Text("When", "When", 3), Grids.Text("Where", "Where", 3),
                               Grids.Icon<ItemRow>("pencil", "Edit", Edit), Grids.Icon<ItemRow>("trash-2", "Delete", Delete, danger: true)]);
        _refresh.Add(Refresh);
        return Table("Projects", "Add project", AddNew, grid);
    }

    private Border ListCard(string title, string noun, string table)
    {
        var grid = Grids.New();
        void Refresh() => grid.ItemsSource = _store.Items(table).Select(i => new ItemRow(i.Id, i.Name)).ToList();
        void Changed() { Refresh(); if (table == "categories") _refresh.ForEach(r => r()); }
        async void AddNew()
        {
            if (await Dialogs.Prompt($"Add {noun}") is { } name && Try(() => _store.AddItem(table, name), name)) Changed();
        }
        async void Edit(ItemRow r)
        {
            if (await Dialogs.Prompt($"Rename {noun}", r.Name) is { } name && name != r.Name && Try(() => _store.RenameItem(table, r.Id, name), name)) Changed();
        }
        async void Delete(ItemRow r)
        {
            var why = table == "categories" ? "still has sub-categories or is used by existing topics" : "is used by existing topics or actions";
            if (await Remove(r.Name, () => _store.DeleteItem(table, r.Id), $"'{r.Name}' {why}. Rename it, or change those records first.")) Changed();
        }
        grid.AddColumns([Grids.Text("Name", "Name", 6), Grids.Icon<ItemRow>("pencil", "Rename", Edit),
                               Grids.Icon<ItemRow>("trash-2", "Delete", Delete, danger: true)]);
        _refresh.Add(Refresh);
        return Table(title, $"Add {noun}", AddNew, grid);
    }

    /// <summary>Sub-categories of one category at a time: pick the category, then + / pencil / trash as usual.</summary>
    private Border SubcategoriesCard()
    {
        const string noneYet = "(add a category first)";
        var pick = Ui.Select([]);
        var grid = Grids.New();
        Button add = null!;
        long? CatId() => _store.Items("categories").FirstOrDefault(c => c.Name == pick.Value())?.Id;
        var loading = false;
        void Refresh()
        {
            var names = _store.Items("categories").Select(c => c.Name).ToList();
            loading = true;
            var keep = pick.Value();
            pick.ItemsSource = names.Count > 0 ? names : [noneYet];
            pick.SelectedItem = names.Contains(keep) ? keep : names.FirstOrDefault() ?? noneYet;
            loading = false;
            var cid = CatId();
            add.IsEnabled = cid is not null;
            grid.ItemsSource = cid is null ? [] : _store.Subcategories(cid).Select(s => new ItemRow(s.Id, s.Name)).ToList();
        }
        add = Ui.IconButton("plus", "Add sub-category", () => AddNew());
        pick.SelectionChanged += (_, _) => { if (!loading) Refresh(); };
        async void AddNew()
        {
            if (CatId() is { } cid && await Dialogs.Prompt($"Add sub-category to {pick.Value()}") is { } name
                && Try(() => _store.AddSubcategory(cid, name), name, pick.Value())) Refresh();
        }
        async void Edit(ItemRow r)
        {
            if (await Dialogs.Prompt("Rename sub-category", r.Name) is { } name && name != r.Name
                && Try(() => _store.RenameSubcategory(r.Id, name), name, pick.Value())) Refresh();
        }
        async void Delete(ItemRow r)
        {
            if (await Remove(r.Name, () => _store.DeleteSubcategory(r.Id),
                    $"Topics still use '{r.Name}'. Rename it, or change those topics first.")) Refresh();
        }
        grid.AddColumns([Grids.Text("Name", "Name", 6), Grids.Icon<ItemRow>("pencil", "Rename", Edit),
                               Grids.Icon<ItemRow>("trash-2", "Delete", Delete, danger: true)]);
        _refresh.Add(Refresh);
        var field = new Field("Category", pick) { Margin = new Thickness(0, 0, 0, Ui.Gap) };
        return Table("Sub-categories", "Add sub-category", () => AddNew(), grid, field, add);
    }

    /// <summary>Severity levels, lowest first (the order is the ranking). The color is the dot on the Topics list,
    /// the topic and the PDFs.</summary>
    private Border SeverityCard()
    {
        var grid = Grids.New();
        void Refresh()
        {
            var list = _store.Severities();
            grid.ItemsSource = list.Select((s, i) => new ItemRow(s.Id, s.Name, color: s.Color, notFirst: i > 0, notLast: i < list.Count - 1)).ToList();
        }
        async void AddNew()
        {
            if (await Dialogs.Severity("Add severity level") is { } got && Try(() => _store.AddSeverity(got.Name, got.Color), got.Name)) Refresh();
        }
        async void Edit(ItemRow r)
        {
            if (await Dialogs.Severity("Edit severity level", r.Name, r.Color) is { } got && got != (r.Name, r.Color)
                && Try(() => _store.UpdateSeverity(r.Id, got.Name, got.Color), got.Name)) Refresh();
        }
        async void Delete(ItemRow r)
        {
            if (await Remove(r.Name, () => _store.DeleteSeverity(r.Id),
                    $"Topics still use '{r.Name}'. Change those topics first, or rename this level instead.")) Refresh();
        }
        void Move(ItemRow r, int d) { _store.MoveSeverity(r.Id, d); Refresh(); }
        grid.AddColumns([Grids.Dot("Dot"), Grids.Text("Name (lowest first)", "Name", 5),
                               Grids.Icon<ItemRow>("arrow-up", "Move up", r => Move(r, -1), "NotFirst"),
                               Grids.Icon<ItemRow>("arrow-down", "Move down", r => Move(r, 1), "NotLast"),
                               Grids.Icon<ItemRow>("pencil", "Edit", Edit), Grids.Icon<ItemRow>("trash-2", "Delete", Delete, danger: true)]);
        _refresh.Add(Refresh);
        return Table("Severity levels", "Add severity level", AddNew, grid);
    }

    // ---------------------------------------------------------------- appearance, files, data
    private Border AppearanceCard()
    {
        _theme.HorizontalAlignment = HorizontalAlignment.Left;
        _theme.SelectionChanged += (_, _) => { if (!_loading) MainWindow.Shell.SetTheme(_theme.Value() == "Dark"); };
        var body = new StackPanel();
        body.Children.Add(new Field("Theme", _theme));
        return Ui.Card("Appearance", body);
    }

    private Border FilesCard()
    {
        var body = new StackPanel();
        body.Children.Add(Ui.Text("Every topic gets a folder here named by its number (TS-0003). Pictures you attach live in its "
            + "pictures sub-folder. Anything else you put in the folder is yours: evidence, analyses, notes. The app never reads, "
            + "changes or deletes it.", "weak", wrap: true));
        var choose = Ui.Button("Choose folder", ChooseFolder, "secondary");
        choose.HorizontalAlignment = HorizontalAlignment.Left;
        choose.Margin = new Thickness(0, Ui.Gap, 0, 0);
        body.Children.AddRange([choose, _imageDir]);
        return Ui.Card("Topic files", body);
    }

    private async void ChooseFolder()
    {
        if (await Ui.PickFolder("Topic files folder", _store.ImageDir) is not { } dir
            || Path.GetFullPath(dir) == Path.GetFullPath(_store.ImageDir)) return;
        var n = _store.TopicFolders().Count;
        if (n > 0 && !await ConfirmDialog.Ask("Move topic folders?",
                $"Move the {Ui.Plural(n, "existing topic folder")} (pictures and any files you added) to the new folder?", "Move folders"))
            return;
        try { _store.SetImageDir(dir); }
        catch (IOException e) { await ConfirmDialog.Tell("Could not change folder", e.Message); return; }
        if (!IsSeparateDb()) App.Settings.Set("image_dir", dir);
        _imageDir.Text = dir;
        MainWindow.Shell.Status("Topic files folder changed", "success");
    }

    /// <summary>The saved folder belongs to your real database; a demo or --db database doesn't save it.</summary>
    private bool IsSeparateDb() => Path.GetFullPath(_store.Path) != Path.GetFullPath(Path.Combine(Store.DataDir(), "meetings.db"));

    private Border DataCard()
    {
        var body = new StackPanel { Spacing = 4 };
        body.Children.AddRange([Ui.Text($"Database file:  {_store.Path}", wrap: true),
            Ui.Text("Everything is stored in this one SQLite file. Copy it to back up. The Python version of Meetings opens the same file.", "weak", wrap: true),
            Ui.Text($"Meetings {Program.Version}", "meta")]);
        return Ui.Card("Data", body);
    }
}
