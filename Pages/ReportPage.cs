using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Layout;
using Avalonia.Media;
using Meetings.Data;
using Meetings.Views;

namespace Meetings.Pages;

/// <summary>The Protocol: a grouped, read-only report, Project > Category > Sub-category > Topic (title, description)
/// > its actions. The Agenda (detail = false) is the same grouping with topic titles only, the names under each title,
/// and the attendees (everyone named on an action) at the top.</summary>
public sealed class ReportPage : UserControl, IPage
{
    private const double Step = 24;                         // indent per level
    private static readonly string[] Filters = ["Open", "Closed", "All"];
    private readonly bool _detail;
    private readonly string _name;
    private readonly ComboBox _project = Ui.Select([], width: 200);
    private readonly ComboBox _filter = Ui.Select(Filters, width: 130);
    private readonly TextBlock _count = new() { Classes = { "meta" }, VerticalAlignment = VerticalAlignment.Center };
    private readonly StackPanel _body = new() { Margin = new Thickness(24, 16, 24, 24) };
    private List<Topic> _rows = [];
    private bool _loading;

    public ReportPage(bool detail)
    {
        _detail = detail;
        _name = detail ? "Protocol" : "Agenda";
        _project.SelectionChanged += (_, _) =>
        {
            if (_loading) return;
            MainWindow.Shell.Project = _project.Value() is var v && v != MainWindow.AllProjects ? v : null;
            OnShow();
        };
        _filter.SelectionChanged += (_, _) => { if (!_loading) OnShow(); };
        var root = new Grid { RowDefinitions = new RowDefinitions("Auto,*") };
        var heading = Ui.Heading(new TextBlock { Text = _name }, _count, _project, _filter,
                                 Ui.IconButton("file-down", $"Save the {_name.ToLowerInvariant()} as PDF", Export));
        var card = new Border
        {
            Classes = { "card" }, Padding = new Thickness(8),
            Child = new ScrollViewer { Content = _body },
        };
        Grid.SetRow(card, 1);
        root.Children.AddRange([heading, card]);
        Content = root;
    }

    public void OnShow()
    {
        _loading = true;
        Projects.Sync(_project);
        _loading = false;
        var f = _filter.Value();
        _rows = App.Store.Topics("", f == "All" ? null : [f], Projects.Id(MainWindow.Shell.Project));
        foreach (var t in _rows) t.Actions = App.Store.Actions(t.Id);
        _count.Text = Ui.Plural(_rows.Count, "topic");
        Render();
    }

    private string Meeting(string? project) => Report.MeetingLine(App.Store.Projects().FirstOrDefault(p => p.Name == project));

    // ---------------------------------------------------------------- screen
    private static TextBlock Line(int level, string text, string classes = "body", double top = 0, bool accent = false, bool bold = false)
    {
        var t = new TextBlock
        {
            Text = text, Classes = { classes }, TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(level * Step, top, 0, 0),
        };
        if (bold) t.FontWeight = FontWeight.Bold;          // otherwise the class decides (h3 is bold)
        if (accent) t[!TextBlock.ForegroundProperty] = t.GetResourceObservable("PrimaryBrush").ToBinding();
        return t;
    }

    private void Render()
    {
        _body.Children.Clear();
        var project = MainWindow.Shell.Project;
        _body.Children.Add(new TextBlock { Classes = { "h2" }, Text = project ?? MainWindow.AllProjects });
        if (Meeting(project) is { Length: > 0 } m) _body.Children.Add(Line(0, m, "weak", 4));
        if (!_detail && Report.Attendees(_rows) is { Count: > 0 } att)
        {
            var t = Line(0, "", "weak", 4);
            t.Inlines!.Add(new Run("Attendees:  ") { FontWeight = FontWeight.Bold });
            t.Inlines.Add(new Run(string.Join(", ", att)));
            _body.Children.Add(t);
        }
        if (_rows.Count == 0) _body.Children.Add(Line(0, "No topics match this project and filter.", "weak", 16));

        foreach (var proj in Report.Group(_rows))
        {
            if (project is null) _body.Children.Add(Line(0, proj.Name, "h3", 24));   // one project: the heading names it
            foreach (var cat in proj.Categories)
            {
                _body.Children.Add(Line(1, cat.Name, "h3", 16, accent: true));
                foreach (var t in cat.Direct) Topic(t, 2);
                foreach (var (sub, topics) in cat.Subs)
                {
                    _body.Children.Add(Line(2, sub, "body", 12, accent: true, bold: true));
                    foreach (var t in topics) Topic(t, 3);
                }
            }
        }
    }

    private void Topic(Topic t, int level)
    {
        var head = Line(level, "", "body", 10);
        var title = new Run($"{Topics.Number(t.Id)}   {t.Title}");
        title[!TextElement.ForegroundProperty] = head.GetResourceObservable("PrimaryBrush").ToBinding();
        head.Inlines!.Add(title);
        if (_detail && Report.Info(t) is { Length: > 0 } info)
        {
            var run = new Run($"   {info}") { FontSize = 12 };
            run[!TextElement.ForegroundProperty] = head.GetResourceObservable("TextWeakerBrush").ToBinding();
            head.Inlines.Add(run);
        }
        _body.Children.Add(head);
        if (!_detail)
        {
            if (Report.Attendees([t]) is { Count: > 0 } who) _body.Children.Add(Line(level, string.Join(", ", who), "meta", 2));
            return;
        }
        if (t.Description.Trim().Length > 0) _body.Children.Add(Line(level, t.Description.Trim(), "body", 4));
        _body.Children.Add(t.Actions.Count == 0 ? Line(4, "No actions.", "weak", 6) : Actions(t.Actions));
    }

    /// <summary>Action | Who | Stage | Due at one indent with the same column widths everywhere, so the columns line up
    /// down the whole report (same proportions as the PDF).</summary>
    private static Grid Actions(List<ActionItem> actions)
    {
        var g = new Grid { ColumnDefinitions = new ColumnDefinitions("52*,19*,15*,14*"), Margin = new Thickness(4 * Step, 6, 0, 0) };
        void Cell(int row, int col, string text, string brush, bool bold = false)
        {
            var c = new TextBlock { Text = text, Classes = { "body" }, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 12, 2),
                                    FontWeight = bold ? FontWeight.Bold : FontWeight.Normal };
            c[!TextBlock.ForegroundProperty] = c.GetResourceObservable(brush).ToBinding();
            Grid.SetRow(c, row);
            Grid.SetColumn(c, col);
            g.Children.Add(c);
        }
        g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
        string[] heads = ["Action", "Who", "Stage", "Due"];
        for (var i = 0; i < 4; i++) Cell(0, i, heads[i], "TextBrush", bold: true);
        for (var r = 0; r < actions.Count; r++)
        {
            var a = actions[r];
            var done = a.Status == Store.Done;
            var ink = done ? "TextWeakerBrush" : "TextBrush";
            g.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            Cell(r + 1, 0, a.Description, ink);
            Cell(r + 1, 1, a.Owner.Length > 0 ? a.Owner : "-", ink);
            Cell(r + 1, 2, a.Status, ink);
            Cell(r + 1, 3, a.DueDate.Length > 0 ? a.DueDate : "-", Store.IsOverdue(a.DueDate, !done) ? "DangerBrush" : ink);
        }
        var rule = new Border { Height = 1, VerticalAlignment = VerticalAlignment.Bottom };
        rule[!Border.BackgroundProperty] = rule.GetResourceObservable("LineBrush").ToBinding();
        Grid.SetColumnSpan(rule, 4);
        g.Children.Add(rule);
        return g;
    }

    // ---------------------------------------------------------------- PDF
    /// <summary>The report as on screen (same project and filter) as a PDF.</summary>
    private async void Export()
    {
        OnShow();
        var project = MainWindow.Shell.Project;
        var f = _filter.Value();
        var slug = System.Text.RegularExpressions.Regex.Replace((project ?? "all projects").ToLowerInvariant(), "[^a-z0-9]+", "-").Trim('-');
        var rows = _rows;
        await Ui.SavePdf($"{_name.ToLowerInvariant()}-{slug}.pdf", path => Pdf.Protocol(path, _name, project ?? MainWindow.AllProjects,
            f == "All" ? "All topics" : $"{f} topics", rows, Meeting(project), _detail));
    }
}
