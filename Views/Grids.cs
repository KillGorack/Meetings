using Avalonia;
using Avalonia.Collections;
using Avalonia.Controls;
using Avalonia.Controls.Shapes;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Layout;
using Avalonia.Media;
using Meetings.Theme;

namespace Meetings.Views;

/// <summary>DataGrid columns built in code. Template cells use Margin 12,0 to line up with text cells.</summary>
public static class Grids
{
    public static DataGrid New(double height = double.NaN, bool sortable = true) =>
        new() { Height = height, CanUserSortColumns = sortable, CanUserReorderColumns = false };

    /// <summary>w > 0: a share of the free width; 0: as wide as the header or the widest cell.</summary>
    public static DataGridLength Star(double w) => w > 0 ? new(w, DataGridLengthUnitType.Star) : DataGridLength.Auto;

    public static DataGridTextColumn Text(string header, string path, double width, string? sortBy = null) =>
        new() { Header = header, Binding = new Binding(path), Width = Star(width), SortMemberPath = sortBy ?? path };

    /// <summary>Long text (titles, action descriptions): cut with an ellipsis, the whole text in a tooltip.</summary>
    public static DataGridTemplateColumn Long(string header, string path, double width) => new()
    {
        Header = header, Width = Star(width), SortMemberPath = path,
        MinWidth = header.Length * 8 + 40,                  // never narrower than its (bold 12px) header plus padding
        CellTemplate = new FuncDataTemplate<object>((_, _) =>
        {
            var t = new TextBlock
            {
                [!TextBlock.TextProperty] = new Binding(path), TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0),
            };
            t[!ToolTip.TipProperty] = new Binding(path);
            return t;
        }),
    };

    /// <summary>Text that turns red when the row's flag property is true (an overdue due date).</summary>
    public static DataGridTemplateColumn Flagged(string header, string path, string flag, double width) => new()
    {
        Header = header, Width = Star(width), SortMemberPath = path,
        CellTemplate = new FuncDataTemplate<object>((_, _) =>
        {
            var t = new TextBlock { [!TextBlock.TextProperty] = new Binding(path), VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0) };
            t.DataContextChanged += (_, _) =>
                t.Classes.Set("late", t.DataContext?.GetType().GetProperty(flag)?.GetValue(t.DataContext) is true);
            return t;
        }),
    };

    public static DataGridTemplateColumn Number(string header, string path, double width) => new()
    {
        Header = new TextBlock { Text = header, HorizontalAlignment = HorizontalAlignment.Right },
        Width = Star(width), SortMemberPath = path,
        CellTemplate = new FuncDataTemplate<object>((_, _) => new TextBlock
        {
            [!TextBlock.TextProperty] = new Binding(path), HorizontalAlignment = HorizontalAlignment.Right,
            VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0),
        }),
    };

    /// <summary>A severity dot; path = a brush property, tip = a text property shown on hover.</summary>
    public static DataGridTemplateColumn Dot(string path, string? sortBy = null, string? tip = null) => new()
    {
        Header = "", Width = new DataGridLength(40), SortMemberPath = sortBy, CanUserSort = sortBy is not null,
        CellTemplate = new FuncDataTemplate<object>((_, _) =>
        {
            var e = new Ellipse
            {
                Width = 12, Height = 12, Margin = new Thickness(16, 0, 0, 0), HorizontalAlignment = HorizontalAlignment.Left,
                [!Shape.FillProperty] = new Binding(path),
            };
            if (tip is not null) e[!ToolTip.TipProperty] = new Binding(tip);
            return e;
        }),
    };

    /// <summary>A tag (Label.tag); kindPath = a property giving neutral | primary | success | warning | danger | info.</summary>
    public static DataGridTemplateColumn Tag(string header, string path, string kindPath, double width) => new()
    {
        Header = header, Width = Star(width), SortMemberPath = path,
        CellTemplate = new FuncDataTemplate<object>((_, _) =>
        {
            var l = new Label { Classes = { "tag" }, Margin = new Thickness(12, 0), HorizontalAlignment = HorizontalAlignment.Left,
                                [!ContentControl.ContentProperty] = new Binding(path) };
            l.Bind(TagKind.KindProperty, new Binding(kindPath));
            return l;
        }),
    };

    /// <summary>A small icon button per row. visible: a bool property that hides it (e.g. no up arrow on the first row).</summary>
    public static DataGridTemplateColumn Icon<T>(string icon, string tip, Action<T> click, string? visible = null, bool danger = false) => new()
    {
        Header = "", Width = new DataGridLength(44), CanUserSort = false,
        CellTemplate = new FuncDataTemplate<T>((_, _) =>
        {
            var b = Ui.IconButton(icon, tip, () => { }, danger);
            b.Width = b.Height = 32;
            b.FontSize = 16;
            b.HorizontalAlignment = HorizontalAlignment.Center;
            b.Click += (s, _) => { if (((Control)s!).DataContext is T row) click(row); };
            if (visible is not null) b[!Visual.IsVisibleProperty] = new Binding(visible);
            return b;
        }),
    };

    public static void AddColumns(this DataGrid g, params DataGridColumn[] columns)
    {
        foreach (var c in columns) g.Columns.Add(c);
    }

    /// <summary>Rows in a sortable view: enumerate the view to get them in the order shown.</summary>
    public static DataGridCollectionView Rows<T>(IEnumerable<T> rows) => new(rows.ToList());
}
