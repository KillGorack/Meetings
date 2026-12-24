using Meetings.Data;

namespace Meetings;

/// <summary>--selftest [DIR]: check that a build works (database, demo data, PDFs) without opening a window.
/// Uses a fresh demo database in DIR (default: a new temp folder) and leaves the PDFs there to look at.</summary>
public static class SelfTest
{
    public static int Run(string dir)
    {
        var folder = dir.Length > 0 ? dir : Directory.CreateTempSubdirectory("meetings-selftest-").FullName;
        Directory.CreateDirectory(folder);
        var problems = new List<string>();

        var path = Path.Combine(folder, "selftest.db");
        if (File.Exists(path)) File.Delete(path);
        if (Directory.Exists(Path.Combine(folder, "selftest-files"))) Directory.Delete(Path.Combine(folder, "selftest-files"), true);
        using var store = new Store(path);
        Demo.Seed(store);
        var topics = store.Topics();
        if (topics.Count < 3) problems.Add("database round-trip failed");
        // the edit rules the screens rely on
        void Check(bool ok, string what) { if (!ok) problems.Add(what); }
        try { store.AddItem("people", "alex rivera"); problems.Add("duplicate name was accepted"); }
        catch (Microsoft.Data.Sqlite.SqliteException e) when (Store.IsConstraint(e)) { }
        try { store.DeleteItem("categories", store.Items("categories")[0].Id); problems.Add("deleted a category still in use"); }
        catch (InUseException) { }
        var acts = store.Actions(1);
        Check(store.MoveAction(acts[0].Id, 1) && store.Actions(1)[1].Id == acts[0].Id, "moving an action down failed");
        Check(!store.MoveAction(store.Actions(1)[0].Id, -1), "moved the first action up");
        var fresh = store.SaveTopic(new Topic { ProjectId = store.Items("projects")[0].Id, Title = "Scratch", SeverityId = store.Severities()[0].Id });
        store.AddImage(fresh, store.Images(1)[0].Path);
        var pic = store.Images(fresh)[0].Path;
        store.DeleteTopic(fresh);
        Check(store.GetTopic(fresh) is null && !File.Exists(pic) && !Directory.Exists(store.TopicDir(fresh)), "deleting a topic left its record or pictures");
        Check(store.Topics("pump seal").Count == 1 && store.Topics("TS-0001").Count == 1, "search failed");

        try
        {
            var t = store.GetTopic(1)!;
            Pdf.TopicSheet(Path.Combine(folder, "sheet.pdf"), t, store.Actions(1), store.Images(1).Select(i => i.Path).ToList());
            foreach (var p in topics) p.Actions = store.Actions(p.Id);
            var open = topics.Where(p => p.Status == "Open").ToList();
            Pdf.Protocol(Path.Combine(folder, "protocol.pdf"), "Protocol", "All projects", "Open topics", open, "", true);
            var prod = open.Where(p => p.Project == "Production").ToList();
            Pdf.Protocol(Path.Combine(folder, "agenda.pdf"), "Agenda", "Production", "Open topics", prod,
                         Report.MeetingLine(store.Projects().First(x => x.Name == "Production")), false);
            Pdf.TopicList(Path.Combine(folder, "topics.pdf"), "Open topics", "All projects",
                          [("No.", 1), ("Project", 1.4f), ("Title", 4), ("Status", 1.1f)],
                          open.Select(p => new[] { Topics.Number(p.Id), p.Project, p.Title, p.Status }).ToList(),
                          open.Select(p => p.SeverityColor).ToList());
            foreach (var f in new[] { "sheet", "protocol", "agenda", "topics" })
                if (new FileInfo(Path.Combine(folder, f + ".pdf")).Length < 1000) problems.Add($"{f}.pdf came out empty");
        }
        catch (Exception e) { problems.Add($"PDF failed: {e.Message}"); }

        Console.WriteLine($"Meetings {Program.Version} selftest: " + (problems.Count == 0 ? "OK" : "FAILED") + $"  ({folder})");
        foreach (var p in problems) Console.WriteLine("  - " + p);
        return problems.Count == 0 ? 0 : 1;
    }
}
