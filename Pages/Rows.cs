using Avalonia.Media;
using Meetings.Data;

namespace Meetings.Pages;

/// <summary>Row models for the tables: properties only (bindings need properties, the Store's types are plain).</summary>
public sealed class TopicRow(Topic t)
{
    public Topic Topic => t;
    public long Id => t.Id;
    public string No => Topics.Number(t.Id);
    public IBrush Dot => Hex.Brush(t.SeverityColor);
    public long Rank => -t.SeverityRank;                    // sort: most severe first
    public string Project => t.Project;
    public string Title => t.Title;
    public string Severity => t.Severity;
    public string Category => t.Category;
    public string Subcategory => t.Subcategory;
    public string Champion => t.Champion;
    public string Status => t.Status;
    public string StatusKind => t.Status == "Closed" ? "neutral" : "primary";
    public long OpenActions => t.OpenActions;
    public bool Closed => t.Status == "Closed";
}

public sealed class ActionRow(ActionItem a, int n, int count)
{
    public ActionItem Action => a;
    public int No => n;
    public string Description => a.Description;
    public string Owner => a.Owner;
    public string Due => a.DueDate;
    public string Status => a.Status;
    public string StatusKind => a.Status == Store.Done ? "success" : "neutral";
    public bool Late => Store.IsOverdue(a.DueDate, a.Status != Store.Done);
    public bool NotFirst => n > 1;
    public bool NotLast => n < count;
    public bool Done => a.Status == Store.Done;
}

/// <summary>A named list entry (projects, categories, people, sub-categories, severities) for the Settings tables.</summary>
public sealed class ItemRow(long id, string name, string when = "", string where = "", string color = "", bool notFirst = false, bool notLast = false)
{
    public long Id => id;
    public string Name => name;
    public string When => when;
    public string Where => where;
    public string Color => color;
    public IBrush Dot => Hex.Brush(color);
    public bool NotFirst => notFirst;
    public bool NotLast => notLast;
}

public static class Hex
{
    public static IBrush Brush(string hex) =>
        Avalonia.Media.Color.TryParse(hex, out var c) ? new SolidColorBrush(c) : Avalonia.Media.Brushes.Gray;
}
