using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Meetings.Data;
using Meetings.Views;

namespace Meetings.Pages;

/// <summary>Topics list: search, Project and Open/Closed/All filters, sortable table. Double-click opens a topic.</summary>
public sealed class TopicsPage : UserControl, IPage
{
    private static readonly string[] Filters = ["Open", "Closed", "All"];
    private readonly TextBox _search = new() { Width = 300, PlaceholderText = "Search topics" };
    private readonly ComboBox _project = Ui.Select([], width: 200);
    private readonly ComboBox _filter = Ui.Select(Filters, width: 130);
    private readonly TextBlock _count = new() { Classes = { "meta" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly DataGrid _grid = Grids.New();
    private readonly DataGridColumn _projectColumn = Grids.Long("Project", "Project", 1.1);
    private readonly DataGridColumn _statusColumn = Grids.Tag("Status", "Status", "StatusKind", 0);
    private DataGridCollectionView? _view;
    private bool _loading;

    public TopicsPage()
    {
        // the dot is the severity (name on hover, sorts most severe first); Project shows only for "All projects",
        // Status only for "All" (otherwise every row says the same)
        _grid.Columns.Add(Grids.Dot("Dot", "Rank", "Severity"));
        _grid.Columns.Add(Grids.Text("No.", "No", 0, "Id"));
        _grid.Columns.Add(Grids.Long("Title", "Title", 3));
        _grid.Columns.Add(_projectColumn);
        _grid.Columns.Add(Grids.Long("Category", "Category", 1.1));
        _grid.Columns.Add(Grids.Long("Sub-category", "Subcategory", 1.4));
        _grid.Columns.Add(Grids.Long("Champion", "Champion", 1.3));
        _grid.Columns.Add(_statusColumn);
        _grid.Columns.Add(Grids.Number("Open actions", "OpenActions", 0));
        _grid.LoadingRow += (_, e) => e.Row.Classes.Set("closed", e.Row.DataContext is TopicRow { Closed: true });
        _grid.DoubleTapped += (_, _) => { if (_grid.SelectedItem is TopicRow r) MainWindow.Shell.OpenTopic(r.Id); };
        _grid.KeyDown += (_, e) => { if (e.Key == Key.Enter && _grid.SelectedItem is TopicRow r) { MainWindow.Shell.OpenTopic(r.Id); e.Handled = true; } };

        _search.TextChanged += (_, _) => Refresh();
        _search.KeyDown += (_, e) => { if (e.Key == Key.Escape && _search.Text?.Length > 0) { _search.Text = ""; e.Handled = true; } };
        _project.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            MainWindow.Shell.Project = _project.Value() is var v && v != MainWindow.AllProjects ? v : null;
            Refresh();
        };
        _filter.SelectionChanged += (_, _) => { if (!_loading) Refresh(); };

        var bar = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Margin = new Thickness(0, 0, 0, Ui.Gap) };
        bar.Children.AddRange([_search, _project, _filter]);
        var hint = new TextBlock { Classes = { "meta" }, Text = "Click a column to sort. Double-click a row to open it.", Margin = new Thickness(0, 12, 0, 0) };
        var card = new Border { Classes = { "card" }, Padding = new Thickness(8, 0, 8, 8), Child = _grid };

        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,Auto,*,Auto") };
        var heading = Ui.Heading(new TextBlock { Text = "Topics" }, _count,
            Ui.IconButton("file-down", "Save the list as PDF", Export),
            Ui.Button("New topic", () => MainWindow.Shell.OpenTopic(null)));
        Grid.SetRow(bar, 1);
        Grid.SetRow(card, 2);
        Grid.SetRow(hint, 3);
        root.Children.AddRange([heading, bar, card, hint]);
        Content = root;
    }

    public void OnShow() => Refresh();

    public void FocusSearch() => _search.Focus();

    private void Refresh()
    {
        var store = App.Store;
        _loading = true;
        Projects.Sync(_project);
        _loading = false;
        var f = _filter.Value();
        var rows = store.Topics(_search.Text ?? "", f == "All" ? null : [f], Projects.Id(MainWindow.Shell.Project))
                        .Select(t => new TopicRow(t)).ToList();
        var sorts = _view?.SortDescriptions.ToList() ?? [];
        _view = Grids.Rows(rows);
        _view.SortDescriptions.AddRange(sorts);                 // keep the sort the user picked
        _grid.ItemsSource = _view;
        _projectColumn.IsVisible = MainWindow.Shell.Project is null;
        _statusColumn.IsVisible = f == "All";
        _count.Text = Ui.Plural(rows.Count, "topic");
    }

    /// <summary>Print the list as it is on screen: same project, filter, search and sort order.</summary>
    private async void Export()
    {
        var shown = _view?.Cast<TopicRow>().ToList() ?? [];
        var project = MainWindow.Shell.Project;
        var cols = new List<(string, float)> { ("No.", 1), ("Title", 4), ("Severity", 1), ("Category", 1.5f), ("Sub-category", 1.6f),
                                               ("Champion", 1.7f), ("Status", 1.1f), ("Created", 1.3f), ("Updated", 1.3f), ("Open actions", 1.7f) };
        string[] Cells(Topic t) => [Topics.Number(t.Id), t.Title, t.Severity, t.Category, t.Subcategory, t.Champion, t.Status,
                                    t.CreatedAt[..10], t.UpdatedAt[..10], t.OpenActions.ToString()];
        var rows = shown.Select(r => Cells(r.Topic).ToList()).ToList();
        if (project is null)                                    // several projects on one sheet: say which
        {
            cols.Insert(1, ("Project", 1.4f));
            for (var i = 0; i < rows.Count; i++) rows[i].Insert(1, shown[i].Project);
        }
        var f = _filter.Value();
        var title = f == "All" ? "All topics" : $"{f} topics";
        await Ui.SavePdf($"{f.ToLowerInvariant()}-topics.pdf", path => Pdf.TopicList(path, title, project ?? MainWindow.AllProjects,
            [.. cols], rows.Select(r => r.ToArray()).ToList(), shown.Select(r => r.Topic.SeverityColor).ToList()));
    }
}

/// <summary>The app-wide Project filter, shared by Topics, Protocol and Agenda.</summary>
public static class Projects
{
    public static List<string> Names() => App.Store.Items("projects").Select(p => p.Name).Prepend(MainWindow.AllProjects).ToList();

    public static long? Id(string? name) => name is null ? null : App.Store.Items("projects").FirstOrDefault(p => p.Name == name)?.Id;

    /// <summary>Refill a Project select and keep it in step with the app-wide project.</summary>
    public static void Sync(ComboBox select)
    {
        var names = Names();
        if (MainWindow.Shell.Project is { } p && !names.Contains(p)) MainWindow.Shell.Project = null;
        if (select.ItemsSource is not List<string> old || !old.SequenceEqual(names)) select.ItemsSource = names;
        select.SelectedItem = MainWindow.Shell.Project ?? MainWindow.AllProjects;
    }
}
