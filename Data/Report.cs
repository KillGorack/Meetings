namespace Meetings.Data;

/// <summary>Topics grouped for the Protocol and Agenda (screen and PDF):
/// Project > Category > (topics with no sub-category, then Sub-category > topics).
/// Topics without a category go under "(no category)", last. Names sort A-Z, topics by number.</summary>
public record CategoryGroup(string Name, List<Topic> Direct, List<(string Name, List<Topic> Topics)> Subs);
public record ProjectGroup(string Name, List<CategoryGroup> Categories);

public static class Report
{
    public static List<ProjectGroup> Group(IEnumerable<Topic> rows) =>
        rows.GroupBy(t => t.Project).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
            .Select(p => new ProjectGroup(p.Key, p
                .GroupBy(t => t.Category is { Length: > 0 } c ? c : Store.NoCategory)
                .OrderBy(g => g.Key == Store.NoCategory).ThenBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                .Select(c => new CategoryGroup(c.Key,
                    c.Where(t => t.Subcategory.Length == 0).OrderBy(t => t.Id).ToList(),
                    c.Where(t => t.Subcategory.Length > 0).GroupBy(t => t.Subcategory)
                     .OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase)
                     .Select(g => (g.Key, g.OrderBy(t => t.Id).ToList())).ToList()))
                .ToList()))
            .ToList();

    /// <summary>"When: Mondays at 10:00   |   Where: Room 111" (only the parts that are filled in).</summary>
    public static string MeetingLine(Project? p) => p is null ? "" : string.Join("   |   ",
        new[] { ("When", p.When), ("Where", p.Where) }.Where(x => x.Item2.Length > 0).Select(x => $"{x.Item1}: {x.Item2}"));

    /// <summary>Everyone named on an action of these topics, once each, A-Z.</summary>
    public static List<string> Attendees(IEnumerable<Topic> rows) =>
        rows.SelectMany(t => t.Actions).Select(a => a.Owner).Where(o => o.Length > 0).Distinct()
            .OrderBy(o => o, StringComparer.OrdinalIgnoreCase).ToList();

    /// <summary>"High  |  Alex Rivera  |  Closed": the topic's info line (status only when not Open).</summary>
    public static string Info(Topic t) => string.Join("  |  ",
        new[] { t.Severity, t.Champion, t.Status != "Open" ? t.Status : "" }.Where(x => x.Length > 0));
}
