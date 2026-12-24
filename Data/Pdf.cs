using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using SkiaSharp;

namespace Meetings.Data;

/// <summary>PDF output: one topic sheet, the topic list, and the Protocol / Agenda report.
/// Print is deliberately neutral black/white/gray; only report headings use the accent color. The font is QuestPDF's
/// bundled Lato, so a PDF looks the same on every OS.</summary>
public static class Pdf
{
    public const string Accent = "#003C80";          // Corporate Dystopia primary (paper is light)
    private const string Gray = "#595959", Rule = "#8C99B3", Late = "#A81F1F", Muted = "#666666";

    static Pdf() => QuestPDF.Settings.License = LicenseType.Community;

    private static void Dot(IContainer c, string color, float mm) =>
        c.Width(mm, Unit.Millimetre).Height(mm, Unit.Millimetre)
         .Svg($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 10 10'><circle cx='5' cy='5' r='5' fill='{color}'/></svg>");

    private static void Footer(PageDescriptor page, string label) =>
        page.Footer().DefaultTextStyle(x => x.FontSize(8).FontColor(Muted)).Row(r =>
        {
            r.RelativeItem().Text($"{label}  |  Printed {Store.Today()}");
            r.AutoItem().Text(t => { t.Span("Page "); t.CurrentPageNumber(); });
        });

    // ---------------------------------------------------------------- topic sheet
    /// <summary>One topic on a landscape page, laid out like a standard form. The picture box is the same size on
    /// every sheet: the first picture fills it (cropped, never stretched), or it stays empty.</summary>
    public static void TopicSheet(string path, Topic p, List<ActionItem> actions, List<string> pictures)
    {
        var no = Topics.Number(p.Id);
        var where = string.Join(" » ", new[] { p.Category, p.Subcategory }.Where(x => x.Length > 0)) is { Length: > 0 } w ? w : "No category";
        var picture = pictures.Select(f => Cover(f, 78, 56)).FirstOrDefault(b => b is not null);
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(10, Unit.Millimetre);
            page.DefaultTextStyle(x => x.FontSize(9.5f).LineHeight(1.3f));
            page.Header().BorderBottom(0.8f).BorderColor(Rule).PaddingBottom(5).Row(r =>
            {
                r.ConstantItem(9, Unit.Millimetre).AlignMiddle().Element(c => Dot(c, p.SeverityColor, 4.6f));
                r.RelativeItem().AlignMiddle().Text($"{no}   {p.Title}").FontSize(18);
            });
            page.Content().Column(col =>
            {
                col.Item().BorderBottom(0.8f).BorderColor(Rule).PaddingVertical(6).Row(r =>
                {
                    r.RelativeItem().PaddingRight(6, Unit.Millimetre).Column(c =>
                    {
                        c.Item().Text(where).FontSize(10.5f);
                        c.Item().Text($"Champion: {Dash(p.Champion)}").FontSize(10.5f).Bold();
                        Label(c, "DESCRIPTION", 3);
                        c.Item().Text(Dash(p.Description));
                    });
                    r.RelativeItem().PaddingRight(6, Unit.Millimetre).Column(c =>
                    {
                        c.Item().Text($"Created: {p.CreatedAt[..Math.Min(10, p.CreatedAt.Length)]}").FontSize(10.5f);
                        c.Item().Text($"Updated: {p.UpdatedAt[..Math.Min(10, p.UpdatedAt.Length)]}").FontSize(10.5f);
                        Label(c, "ROOT CAUSE", 3);
                        c.Item().Text(p.RootCause.Length > 0 ? p.RootCause : "Not yet determined.");
                    });
                    r.ConstantItem(78, Unit.Millimetre).Height(56, Unit.Millimetre).Border(0.6f).BorderColor("#737373")
                     .Element(c => { if (picture is not null) c.Image(picture).FitUnproportionally(); });
                });
                col.Item().Height(6, Unit.Millimetre);
                col.Item().Table(t =>
                {
                    t.ColumnsDefinition(cd =>
                    {
                        cd.RelativeColumn(); cd.RelativeColumn(0.3f);
                        cd.ConstantColumn(30, Unit.Millimetre); cd.ConstantColumn(30, Unit.Millimetre);
                    });
                    t.Header(h =>
                    {
                        foreach (var x in new[] { "ACTIONS", "WHO", "DUE", "COMPLETION" })
                            h.Cell().BorderBottom(0.8f).BorderColor(Gray).PaddingBottom(3).Text(x).FontSize(8.5f).Bold().FontColor(Gray);
                    });
                    foreach (var a in actions)
                    {
                        var late = Store.IsOverdue(a.DueDate, a.Status != Store.Done);
                        Cell(t).Text(a.Description);
                        Cell(t).Text(Dash(a.Owner));
                        Cell(t).Text(Dash(a.DueDate)).FontColor(late ? Late : "#000000");
                        Cell(t).Text(a.Status);
                    }
                    if (actions.Count == 0) t.Cell().ColumnSpan(4).PaddingTop(3).Text("No actions recorded.");
                });
            });
            page.Footer().BorderTop(0.8f).BorderColor(Rule).PaddingTop(2, Unit.Millimetre).Row(r =>
            {
                r.RelativeItem().Text(Dash(p.Project, "No project")).FontSize(10).FontColor("#1A1A1A");
                r.AutoItem().DefaultTextStyle(x => x.FontSize(9).FontColor("#4D4D4D")).Text(t =>
                {
                    t.Span(p.Status).Bold();
                    if (p.Status == "Closed" && p.ClosedDate.Length > 0) t.Span($" {p.ClosedDate}");
                    t.Span($"   |   Printed {Store.Today()}");
                });
            });
        })).WithMetadata(new DocumentMetadata { Title = $"{no} {p.Title}", Author = "Meetings" }).GeneratePdf(path);
    }

    private static string Dash(string s, string empty = "-") => s.Length > 0 ? s : empty;

    private static void Label(ColumnDescriptor c, string text, float mmBefore) =>
        c.Item().PaddingTop(mmBefore, Unit.Millimetre).Text(text).FontSize(7.5f).Bold().FontColor(Gray);

    private static IContainer Cell(TableDescriptor t) =>
        t.Cell().BorderBottom(0.3f).BorderColor("#CCCCCC").PaddingTop(2).PaddingBottom(3).PaddingRight(6);

    /// <summary>The picture cropped from the centre to the box's shape (like CSS object-fit: cover), as JPEG.
    /// Null if the file can't be read.</summary>
    private static byte[]? Cover(string file, float boxW, float boxH)
    {
        using var src = SKBitmap.Decode(file);
        if (src is null) return null;
        var ratio = boxW / boxH;
        var crop = src.Width / (float)src.Height > ratio
            ? SKRectI.Create((src.Width - (int)(src.Height * ratio)) / 2, 0, (int)(src.Height * ratio), src.Height)
            : SKRectI.Create(0, (src.Height - (int)(src.Width / ratio)) / 2, src.Width, (int)(src.Width / ratio));
        var w = Math.Min(crop.Width, (int)(boxW / 25.4f * 220));               // 220 dpi is plenty
        using var outBmp = new SKBitmap(w, (int)(w / ratio));
        using (var g = new SKCanvas(outBmp))
        using (var img = SKImage.FromBitmap(src))
            g.DrawImage(img, crop, new SKRect(0, 0, outBmp.Width, outBmp.Height), new SKSamplingOptions(SKCubicResampler.Mitchell));
        using var data = outBmp.Encode(SKEncodedImageFormat.Jpeg, 88);
        return data.ToArray();
    }

    // ---------------------------------------------------------------- topic list
    /// <summary>columns: (heading, relative width); rows: cell texts; dots: severity color per row.</summary>
    public static void TopicList(string path, string title, string project, (string Head, float Width)[] columns,
                                 List<string[]> rows, List<string> dots)
    {
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4.Landscape());
            page.Margin(14, Unit.Millimetre);
            page.DefaultTextStyle(x => x.FontSize(8.5f));
            page.Header().Column(c =>
            {
                c.Item().Text(project).FontSize(22).Bold();
                c.Item().PaddingTop(3, Unit.Millimetre).PaddingBottom(5, Unit.Millimetre)
                 .Text($"{title}   |   {rows.Count} item(s)   |   {Store.Today()}").FontColor(Gray);
            });
            page.Content().Column(col => col.Item().Border(0.6f).BorderColor("#4D4D4D").Table(t =>
            {
                t.ColumnsDefinition(cd =>
                {
                    cd.ConstantColumn(8, Unit.Millimetre);
                    foreach (var (_, w) in columns) cd.RelativeColumn(w);
                });
                t.Header(h =>
                {
                    h.Cell().Background("#D9D9D9");
                    foreach (var (head, _) in columns) h.Cell().Background("#D9D9D9").Padding(3).Text(head).Bold();
                });
                for (var i = 0; i < rows.Count; i++)
                {
                    var bg = i % 2 == 0 ? "#FFFFFF" : "#F5F5F5";
                    t.Cell().Background(bg).BorderBottom(0.3f).BorderColor("#BFBFBF").AlignCenter().AlignMiddle().Element(c => Dot(c, dots[i], 3));
                    foreach (var cell in rows[i])
                        t.Cell().Background(bg).BorderBottom(0.3f).BorderColor("#BFBFBF").Padding(3).AlignMiddle().Text(cell);
                }
                if (rows.Count == 0) t.Cell().ColumnSpan((uint)columns.Length + 1).Padding(3).Text("Nothing open.");
            }));
            Footer(page, $"{project}  |  {title}");
        })).WithMetadata(new DocumentMetadata { Title = title, Author = "Meetings" }).GeneratePdf(path);
    }

    // ---------------------------------------------------------------- protocol / agenda
    /// <summary>Project > Category > Sub-category > Topic (title, description) > actions. Every action table sits at the
    /// same indent with the same column widths. The Agenda is detail=false: topic titles with the names under them,
    /// and the attendees under the meeting line.</summary>
    public static void Protocol(string path, string title, string project, string subtitle, List<Topic> rows,
                                string meeting, bool detail)
    {
        const float step = 6;                                   // mm per level
        var groups = Report.Group(rows);
        Document.Create(doc => doc.Page(page =>
        {
            page.Size(PageSizes.A4);
            page.MarginHorizontal(16, Unit.Millimetre);
            page.MarginTop(14, Unit.Millimetre);
            page.MarginBottom(12, Unit.Millimetre);
            page.DefaultTextStyle(x => x.FontSize(9.5f).LineHeight(1.3f));
            page.Content().Column(col =>
            {
                col.Item().DefaultTextStyle(x => x.FontSize(22)).Text(t => { t.Span(title).Bold(); t.Span($"  –  {project}"); });
                if (meeting.Length > 0) col.Item().Text(meeting).FontSize(10).FontColor(Gray);
                if (!detail && Report.Attendees(rows) is { Count: > 0 } att)
                    col.Item().DefaultTextStyle(x => x.FontSize(10).FontColor(Gray)).Text(t => { t.Span("Attendees:  ").Bold(); t.Span(string.Join(", ", att)); });
                col.Item().PaddingTop(2, Unit.Millimetre).PaddingBottom(3, Unit.Millimetre)
                   .Text($"{subtitle}   |   {rows.Count} topic(s)   |   {Store.Today()}").FontSize(8.5f).FontColor(Gray);
                if (rows.Count == 0) col.Item().Text("No topics match this project and filter.");

                // group headings ride along with the next topic, so a heading never sits alone at a page bottom
                var pending = new List<Action<ColumnDescriptor>>();
                void Heading(string text, int level, float size, float before, string? color = null) => pending.Add(c =>
                    c.Item().PaddingLeft(level * step, Unit.Millimetre).PaddingTop(before)
                     .Text(text).FontSize(size).Bold().FontColor(color ?? "#000000"));

                void TopicBlock(Topic p, int level) => col.Item().PreventPageBreak().Column(c =>
                {
                    foreach (var h in pending) h(c);
                    pending.Clear();
                    c.Item().PaddingLeft(level * step, Unit.Millimetre).PaddingTop(7).Text(t =>
                    {
                        t.Span($"{Topics.Number(p.Id)}   {p.Title}").FontSize(10).FontColor(Accent);
                        if (detail) t.Span($"   {Report.Info(p)}").FontSize(8.5f).FontColor(Muted);
                    });
                    if (!detail)
                    {
                        if (Report.Attendees([p]) is { Count: > 0 } who)
                            c.Item().PaddingLeft(level * step, Unit.Millimetre).Text(string.Join(", ", who)).FontSize(8.5f).FontColor(Gray);
                        return;
                    }
                    if (p.Description.Trim().Length > 0)
                        c.Item().PaddingLeft(level * step, Unit.Millimetre).Text(p.Description.Trim());
                    var acts = c.Item().PaddingLeft(4 * step, Unit.Millimetre).PaddingTop(1.5f, Unit.Millimetre);
                    if (p.Actions.Count == 0) { acts.Text("No actions.").FontSize(9).FontColor(Gray); return; }
                    acts.DefaultTextStyle(x => x.FontSize(9)).Table(t =>
                    {
                        t.ColumnsDefinition(cd => { cd.RelativeColumn(52); cd.RelativeColumn(19); cd.RelativeColumn(15); cd.RelativeColumn(14); });
                        t.Header(h =>
                        {
                            foreach (var x in new[] { "Action", "Who", "Stage", "Due" })
                                h.Cell().BorderBottom(0.6f).BorderColor(Gray).PaddingBottom(3).Text(x).Bold();
                        });
                        foreach (var a in p.Actions)
                        {
                            var done = a.Status == Store.Done;
                            var ink = done ? Muted : "#000000";
                            Cell(t).Text(a.Description).FontColor(ink);
                            Cell(t).Text(Dash(a.Owner)).FontColor(ink);
                            Cell(t).Text(a.Status).FontColor(ink);
                            Cell(t).Text(Dash(a.DueDate)).FontColor(Store.IsOverdue(a.DueDate, !done) ? Late : ink);
                        }
                    });
                });

                foreach (var proj in groups)
                {
                    if (groups.Count > 1 || proj.Name != project) Heading(proj.Name, 0, 15, 10);
                    foreach (var cat in proj.Categories)
                    {
                        Heading(cat.Name, 1, 13, 9, Accent);
                        foreach (var p in cat.Direct) TopicBlock(p, 2);
                        foreach (var (sub, topics) in cat.Subs)
                        {
                            Heading(sub, 2, 10.5f, 6, Accent);
                            foreach (var p in topics) TopicBlock(p, 3);
                        }
                    }
                }
            });
            Footer(page, $"{project}  |  {title}");
        })).WithMetadata(new DocumentMetadata { Title = $"{title} {project}", Author = "Meetings" }).GeneratePdf(path);
    }
}
