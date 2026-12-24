using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Meetings.Data;

// SQLite storage: topics, their actions and pictures, and the maintained pick lists.
// Same schema and file layout as the Python Meetings app, so either app can open the same database.

public record Named(long Id, string Name);
public record Project(long Id, string Name, string When, string Where);
public record SubCategory(long Id, long CategoryId, string Name, string Category);
public record Severity(long Id, string Name, string Color, long SortOrder);
public record Picture(long Id, long TopicId, string File, string AddedAt, string Path);

public class Topic
{
    public long Id;
    public long? ProjectId, SeverityId, CategoryId, SubcategoryId, ChampionId;
    public string Title = "", Description = "", RootCause = "", Status = "Open", ClosedDate = "";
    public string CreatedAt = "", UpdatedAt = "";
    public string Severity = "", SeverityColor = "#888888", Project = "", Category = "", Subcategory = "", Champion = "";
    public long SeverityRank, OpenActions;
    public List<ActionItem> Actions = [];       // filled by the Protocol / Agenda
}

public class ActionItem
{
    public long Id, TopicId;
    public long? OwnerId;
    public string Description = "", DueDate = "", Status = Store.Stages[0], DoneDate = "", Owner = "";
}

/// <summary>A list entry can't be deleted because records still point at it.</summary>
public class InUseException : Exception;

public static class Topics
{
    public static string Number(long id) => $"TS-{id:0000}";
}

public sealed class Store : IDisposable
{
    public static readonly (string Name, string Color)[] DefaultSeverities = [("Low", "#3B82C4"), ("Medium", "#F2B01E"), ("High", "#D32F2F")];
    public static readonly string[] TopicStatuses = ["Open", "Closed"];
    public static readonly string[] Stages = ["Planning", "Defined", "Implemented", "Verified"];   // open until Verified
    public const string Done = "Verified";
    public const string None = "(none)";
    public const string NoCategory = "(no category)";
    public static readonly string[] Lists = ["projects", "categories", "people"];
    public static readonly string[] ImageTypes = [".png", ".jpg", ".jpeg", ".gif", ".bmp", ".webp"];
    private static readonly string[] DefaultCategories = ["Quality", "Safety", "Process", "Equipment", "Supplier"];

    private const string Schema = """
        CREATE TABLE IF NOT EXISTS severities (
            id INTEGER PRIMARY KEY,
            name TEXT NOT NULL UNIQUE COLLATE NOCASE,
            color TEXT NOT NULL DEFAULT '#888888',
            sort_order INTEGER NOT NULL
        );
        CREATE TABLE IF NOT EXISTS projects   (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE,
                                                 meeting_when TEXT NOT NULL DEFAULT '', meeting_where TEXT NOT NULL DEFAULT '');
        CREATE TABLE IF NOT EXISTS categories (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE);
        CREATE TABLE IF NOT EXISTS people     (id INTEGER PRIMARY KEY, name TEXT NOT NULL UNIQUE COLLATE NOCASE);
        CREATE TABLE IF NOT EXISTS subcategories (
            id INTEGER PRIMARY KEY,
            category_id INTEGER NOT NULL REFERENCES categories(id) ON DELETE RESTRICT,
            name TEXT NOT NULL COLLATE NOCASE,
            UNIQUE(category_id, name)
        );
        CREATE TABLE IF NOT EXISTS topics (
            id INTEGER PRIMARY KEY,
            project_id INTEGER REFERENCES projects(id) ON DELETE RESTRICT,
            title TEXT NOT NULL,
            severity_id INTEGER REFERENCES severities(id) ON DELETE RESTRICT,
            description TEXT NOT NULL DEFAULT '',
            root_cause TEXT NOT NULL DEFAULT '',
            category_id INTEGER REFERENCES categories(id) ON DELETE RESTRICT,
            subcategory_id INTEGER REFERENCES subcategories(id) ON DELETE RESTRICT,
            champion_id INTEGER REFERENCES people(id) ON DELETE RESTRICT,
            status TEXT NOT NULL DEFAULT 'Open',
            closed_date TEXT NOT NULL DEFAULT '',
            created_at TEXT NOT NULL,
            updated_at TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS images (
            id INTEGER PRIMARY KEY,
            topic_id INTEGER NOT NULL REFERENCES topics(id) ON DELETE CASCADE,
            file TEXT NOT NULL,
            added_at TEXT NOT NULL
        );
        CREATE TABLE IF NOT EXISTS actions (
            id INTEGER PRIMARY KEY,
            topic_id INTEGER NOT NULL REFERENCES topics(id) ON DELETE CASCADE,
            description TEXT NOT NULL,
            owner_id INTEGER REFERENCES people(id) ON DELETE RESTRICT,
            due_date TEXT NOT NULL DEFAULT '',
            status TEXT NOT NULL DEFAULT 'Planning',
            done_date TEXT NOT NULL DEFAULT '',
            sort_order INTEGER NOT NULL DEFAULT 0
        );
        """;

    private readonly SqliteConnection _db;
    public string Path { get; }
    public string ImageDir { get; private set; }

    // ---------------------------------------------------------------- helpers
    public static string DataDir() => OperatingSystem.IsWindows()
        ? System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Meetings")
        : System.IO.Path.Combine(Environment.GetEnvironmentVariable("XDG_DATA_HOME") is { Length: > 0 } x
            ? x : System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), ".local", "share"), "meetings");

    public static string Today() => DateTime.Today.ToString("yyyy-MM-dd");
    private static string Now() => DateTime.Now.ToString("yyyy-MM-ddTHH:mm:ss");

    public static bool ValidDate(string text) =>
        text.Length == 0 || (text.Length == 10 && DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out _));

    public static bool IsOverdue(string due, bool open = true) => open && due.Length > 0 && string.CompareOrdinal(due, Today()) < 0;

    /// <summary>'#f00', 'ff0000' or '#FF0000' -> '#FF0000'; null if not a hex color.</summary>
    public static string? CleanColor(string text)
    {
        var t = text.Trim().TrimStart('#');
        if (t.Length == 3) t = string.Concat(t.Select(c => $"{c}{c}"));
        return t.Length == 6 && t.All(Uri.IsHexDigit) ? "#" + t.ToUpperInvariant() : null;
    }

    public static bool IsConstraint(SqliteException e) => e.SqliteErrorCode == 19;

    // ---------------------------------------------------------------- open
    public Store(string path, string? imageDir = null)
    {
        Path = System.IO.Path.GetFullPath(path);
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        ImageDir = !string.IsNullOrEmpty(imageDir) ? imageDir
            : System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Path)!, System.IO.Path.GetFileNameWithoutExtension(Path) + "-files");
        _db = new SqliteConnection($"Data Source={Path}");
        _db.Open();
        Exec("PRAGMA foreign_keys = ON");
        Exec(Schema);
        if (Scalar("SELECT COUNT(*) FROM projects") == 0) Exec("INSERT INTO projects(name) VALUES ($a)", "General");
        if (Scalar("SELECT COUNT(*) FROM severities") == 0)
            for (var i = 0; i < DefaultSeverities.Length; i++)
                Exec("INSERT INTO severities(name, color, sort_order) VALUES ($a,$b,$c)", DefaultSeverities[i].Name, DefaultSeverities[i].Color, i + 1);
        if (Scalar("SELECT COUNT(*) FROM categories") == 0)
            foreach (var c in DefaultCategories) Exec("INSERT INTO categories(name) VALUES ($a)", c);
    }

    public void Dispose() => _db.Dispose();

    private SqliteCommand Cmd(string sql, object?[] args)
    {
        var cmd = _db.CreateCommand();
        cmd.CommandText = sql;
        for (var i = 0; i < args.Length; i++)
            cmd.Parameters.AddWithValue(Param(i), args[i] ?? DBNull.Value);
        return cmd;
    }

    /// <summary>Parameter names in order: $a, $b ... $z, then $z26, $z27 ...</summary>
    private static string Param(int i) => i < 26 ? "$" + (char)('a' + i) : "$z" + i;

    private int Exec(string sql, params object?[] args) { using var c = Cmd(sql, args); return c.ExecuteNonQuery(); }
    private long Scalar(string sql, params object?[] args) { using var c = Cmd(sql, args); return c.ExecuteScalar() is long n ? n : 0; }
    private long Insert(string sql, params object?[] args)
    {
        Exec(sql, args);
        return Scalar("SELECT last_insert_rowid()");
    }

    private List<T> Query<T>(string sql, Func<SqliteDataReader, T> map, params object?[] args)
    {
        using var c = Cmd(sql, args);
        using var r = c.ExecuteReader();
        var list = new List<T>();
        while (r.Read()) list.Add(map(r));
        return list;
    }

    private static string S(SqliteDataReader r, string col) => r[col] is string s ? s : "";
    private static long? N(SqliteDataReader r, string col) => r[col] is long n ? n : null;

    /// <summary>Delete, turning a foreign-key refusal into InUseException.</summary>
    private void DeleteGuarded(string sql, long id)
    {
        try { Exec(sql, id); }
        catch (SqliteException e) when (IsConstraint(e)) { throw new InUseException(); }
    }

    // ---------------------------------------------------------------- pick lists
    public List<Named> Items(string table)
    {
        if (!Lists.Contains(table)) throw new ArgumentException(table);
        return Query($"SELECT id, name FROM {table} ORDER BY name", r => new Named((long)r["id"], S(r, "name")));
    }

    public long AddItem(string table, string name)
    {
        if (!Lists.Contains(table)) throw new ArgumentException(table);
        return Insert($"INSERT INTO {table}(name) VALUES ($a)", name.Trim());
    }

    public void RenameItem(string table, long id, string name)
    {
        if (!Lists.Contains(table)) throw new ArgumentException(table);
        Exec($"UPDATE {table} SET name=$a WHERE id=$b", name.Trim(), id);
    }

    public void DeleteItem(string table, long id)
    {
        if (!Lists.Contains(table)) throw new ArgumentException(table);
        DeleteGuarded($"DELETE FROM {table} WHERE id=$a", id);
    }

    // ---------------------------------------------------------------- projects
    public List<Project> Projects() => Query("SELECT id, name, meeting_when, meeting_where FROM projects ORDER BY name",
        r => new Project((long)r["id"], S(r, "name"), S(r, "meeting_when"), S(r, "meeting_where")));

    public long SaveProject(string name, string when, string where, long? id = null)
    {
        if (id is { } pid)
        {
            Exec("UPDATE projects SET name=$a, meeting_when=$b, meeting_where=$c WHERE id=$d", name.Trim(), when.Trim(), where.Trim(), pid);
            return pid;
        }
        return Insert("INSERT INTO projects(name, meeting_when, meeting_where) VALUES ($a,$b,$c)", name.Trim(), when.Trim(), where.Trim());
    }

    // ---------------------------------------------------------------- sub-categories
    public List<SubCategory> Subcategories(long? categoryId = null) => Query(
        "SELECT s.id, s.category_id, s.name, c.name AS category FROM subcategories s JOIN categories c ON c.id = s.category_id"
        + (categoryId is null ? "" : " WHERE s.category_id = $a") + " ORDER BY c.name, s.name",
        r => new SubCategory((long)r["id"], (long)r["category_id"], S(r, "name"), S(r, "category")), categoryId);

    public long AddSubcategory(long categoryId, string name) =>
        Insert("INSERT INTO subcategories(category_id, name) VALUES ($a,$b)", categoryId, name.Trim());

    public void RenameSubcategory(long id, string name) => Exec("UPDATE subcategories SET name=$a WHERE id=$b", name.Trim(), id);
    public void DeleteSubcategory(long id) => DeleteGuarded("DELETE FROM subcategories WHERE id=$a", id);

    // ---------------------------------------------------------------- severities
    public List<Severity> Severities() => Query("SELECT id, name, color, sort_order FROM severities ORDER BY sort_order",
        r => new Severity((long)r["id"], S(r, "name"), S(r, "color"), (long)r["sort_order"]));

    public long AddSeverity(string name, string color) =>
        Insert("INSERT INTO severities(name, color, sort_order) VALUES ($a,$b,$c)", name.Trim(), color,
               Scalar("SELECT COALESCE(MAX(sort_order), 0) FROM severities") + 1);

    public void UpdateSeverity(long id, string name, string color) =>
        Exec("UPDATE severities SET name=$a, color=$b WHERE id=$c", name.Trim(), color, id);

    /// <summary>direction -1 = earlier in the list (lower), +1 = later (higher severity).</summary>
    public void MoveSeverity(long id, int direction)
    {
        var rows = Severities();
        var i = rows.FindIndex(r => r.Id == id);
        var j = i + direction;
        if (i < 0 || j < 0 || j >= rows.Count) return;
        Exec("UPDATE severities SET sort_order=$a WHERE id=$b", rows[j].SortOrder, rows[i].Id);
        Exec("UPDATE severities SET sort_order=$a WHERE id=$b", rows[i].SortOrder, rows[j].Id);
    }

    public void DeleteSeverity(long id) => DeleteGuarded("DELETE FROM severities WHERE id=$a", id);

    // ---------------------------------------------------------------- topics
    private const string TopicSql = """
        SELECT p.id, p.project_id, p.title, p.severity_id, p.description, p.root_cause, p.category_id, p.subcategory_id,
               p.champion_id, p.status, p.closed_date, p.created_at, p.updated_at,
               sv.name AS severity, sv.color AS severity_color, sv.sort_order AS severity_rank,
               pr.name AS project, c.name AS category, sc.name AS subcategory, h.name AS champion,
               (SELECT COUNT(*) FROM actions a WHERE a.topic_id = p.id AND a.status <> 'Verified') AS open_actions
        FROM topics p
        LEFT JOIN severities sv ON sv.id = p.severity_id
        LEFT JOIN projects pr ON pr.id = p.project_id
        LEFT JOIN categories c ON c.id = p.category_id
        LEFT JOIN subcategories sc ON sc.id = p.subcategory_id
        LEFT JOIN people h ON h.id = p.champion_id
        """;

    private static Topic MapTopic(SqliteDataReader r) => new()
    {
        Id = (long)r["id"], ProjectId = N(r, "project_id"), Title = S(r, "title"), SeverityId = N(r, "severity_id"),
        Description = S(r, "description"), RootCause = S(r, "root_cause"), CategoryId = N(r, "category_id"),
        SubcategoryId = N(r, "subcategory_id"), ChampionId = N(r, "champion_id"), Status = S(r, "status"),
        ClosedDate = S(r, "closed_date"), CreatedAt = S(r, "created_at"), UpdatedAt = S(r, "updated_at"),
        Severity = S(r, "severity"), SeverityColor = r["severity_color"] is string c ? c : "#888888",
        SeverityRank = N(r, "severity_rank") ?? 0, Project = S(r, "project"), Category = S(r, "category"),
        Subcategory = S(r, "subcategory"), Champion = S(r, "champion"), OpenActions = (long)r["open_actions"],
    };

    /// <summary>Topics, newest first. Every word of search must match one of the text fields or the number.
    /// statuses null = all; projectId null = all projects.</summary>
    public List<Topic> Topics(string search = "", string[]? statuses = null, long? projectId = null)
    {
        var sql = TopicSql + " WHERE 1=1";
        var args = new List<object?>();
        string P(object? v) { args.Add(v); return Param(args.Count - 1); }
        if (projectId is not null) sql += $" AND p.project_id = {P(projectId)}";
        foreach (var word in search.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var w = P($"%{word}%");
            sql += $" AND (p.title LIKE {w} OR p.description LIKE {w} OR p.root_cause LIKE {w} OR c.name LIKE {w}"
                 + $" OR sc.name LIKE {w} OR h.name LIKE {w} OR pr.name LIKE {w} OR printf('TS-%04d', p.id) LIKE {w})";
        }
        if (statuses is { Length: > 0 }) sql += $" AND p.status IN ({string.Join(",", statuses.Select(P))})";
        return Query(sql + " ORDER BY p.id DESC", MapTopic, args.ToArray());
    }

    /// <summary>Project of the most recently created topic (the default for the next new one).</summary>
    public string? LastProject() => Query("SELECT pr.name FROM topics p JOIN projects pr ON pr.id = p.project_id ORDER BY p.id DESC LIMIT 1",
        r => S(r, "name")).FirstOrDefault();

    public Topic? GetTopic(long id) => Query(TopicSql + " WHERE p.id = $a", MapTopic, id).FirstOrDefault();

    /// <summary>Mark a topic as updated now (any change to it, its actions or pictures).</summary>
    public void Touch(long id) => Exec("UPDATE topics SET updated_at=$a WHERE id=$b", Now(), id);

    /// <summary>Insert (Id 0) or update. created_at is set once; updated_at on every save.</summary>
    public long SaveTopic(Topic t, string? createdAt = null)
    {
        object?[] v = [t.ProjectId, t.Title, t.SeverityId, t.Description, t.RootCause, t.CategoryId, t.SubcategoryId,
                       t.ChampionId, t.Status, t.ClosedDate];
        var now = Now();
        if (t.Id > 0)
        {
            Exec("UPDATE topics SET project_id=$a, title=$b, severity_id=$c, description=$d, root_cause=$e, category_id=$f, "
               + "subcategory_id=$g, champion_id=$h, status=$i, closed_date=$j, updated_at=$k WHERE id=$l", [.. v, now, t.Id]);
            return t.Id;
        }
        return Insert("INSERT INTO topics(project_id, title, severity_id, description, root_cause, category_id, subcategory_id, "
                    + "champion_id, status, closed_date, created_at, updated_at) VALUES ($a,$b,$c,$d,$e,$f,$g,$h,$i,$j,$k,$l)",
                      [.. v, createdAt ?? now, createdAt ?? now]);
    }

    /// <summary>Delete the record, its actions and the pictures the app attached. The topic's folder
    /// and any files you put there are never touched (only removed if completely empty).</summary>
    public void DeleteTopic(long id)
    {
        foreach (var img in Images(id)) TryDelete(img.Path);
        Exec("DELETE FROM topics WHERE id=$a", id);
        foreach (var folder in new[] { System.IO.Path.Combine(TopicDir(id), "pictures"), TopicDir(id) })
            try { if (Directory.Exists(folder) && !Directory.EnumerateFileSystemEntries(folder).Any()) Directory.Delete(folder); }
            catch (IOException) { }
    }

    // ---------------------------------------------------------------- pictures and folders
    private static void TryDelete(string path)
    {
        try { File.Delete(path); } catch (IOException) { } catch (UnauthorizedAccessException) { }
    }

    /// <summary>files folder/TS-0003: yours to fill. The app only keeps its own pictures in 'pictures'.</summary>
    public string TopicDir(long id, bool create = false)
    {
        var folder = System.IO.Path.Combine(ImageDir, Data.Topics.Number(id));
        if (create) Directory.CreateDirectory(folder);
        return folder;
    }

    /// <summary>Files in the topic folder the app did not put there (for the delete warning).</summary>
    public int UserFileCount(long id)
    {
        var folder = TopicDir(id);
        if (!Directory.Exists(folder)) return 0;
        var managed = Images(id).Select(i => System.IO.Path.GetFullPath(i.Path)).ToHashSet();
        return Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Count(f => !managed.Contains(System.IO.Path.GetFullPath(f)));
    }

    public List<Picture> Images(long topicId) => Query("SELECT * FROM images WHERE topic_id=$a ORDER BY id",
        r => new Picture((long)r["id"], (long)r["topic_id"], S(r, "file"), S(r, "added_at"), System.IO.Path.Combine(ImageDir, S(r, "file"))), topicId);

    /// <summary>Copy a picture into files folder/TS-0003/pictures and attach it to the topic.</summary>
    public long AddImage(long topicId, string source)
    {
        var folder = System.IO.Path.Combine(TopicDir(topicId), "pictures");
        Directory.CreateDirectory(folder);
        var stem = System.IO.Path.GetFileNameWithoutExtension(source);
        var ext = System.IO.Path.GetExtension(source);
        var target = System.IO.Path.Combine(folder, System.IO.Path.GetFileName(source));
        for (var n = 1; File.Exists(target); n++) target = System.IO.Path.Combine(folder, $"{stem}-{n}{ext}");
        File.Copy(source, target);
        var id = Insert("INSERT INTO images(topic_id, file, added_at) VALUES ($a,$b,$c)", topicId,
                        $"{Data.Topics.Number(topicId)}/pictures/{System.IO.Path.GetFileName(target)}", Today());
        Touch(topicId);
        return id;
    }

    /// <summary>Make this the topic's one picture. Pictures attached before are detached, not deleted: their files
    /// stay in the topic's pictures folder.</summary>
    public long SetPicture(long topicId, string source)
    {
        Exec("DELETE FROM images WHERE topic_id=$a", topicId);
        return AddImage(topicId, source);
    }

    public void DeleteImage(long imageId)
    {
        var row = Query("SELECT file, topic_id FROM images WHERE id=$a", r => (File: S(r, "file"), Topic: (long)r["topic_id"]), imageId);
        if (row.Count > 0) TryDelete(System.IO.Path.Combine(ImageDir, row[0].File));
        Exec("DELETE FROM images WHERE id=$a", imageId);
        if (row.Count > 0) Touch(row[0].Topic);
    }

    public List<string> TopicFolders() => Directory.Exists(ImageDir)
        ? Directory.GetDirectories(ImageDir).Where(d => System.IO.Path.GetFileName(d).StartsWith("TS-")).Order().ToList()
        : [];

    /// <summary>Point at a new files folder, moving every topic folder (pictures and your own files).</summary>
    public void SetImageDir(string newDir)
    {
        Directory.CreateDirectory(newDir);
        if (System.IO.Path.GetFullPath(newDir) != System.IO.Path.GetFullPath(ImageDir))
        {
            var folders = TopicFolders();
            foreach (var f in folders)
                if (Directory.Exists(System.IO.Path.Combine(newDir, System.IO.Path.GetFileName(f))))
                    throw new IOException($"{System.IO.Path.Combine(newDir, System.IO.Path.GetFileName(f))} already exists; not overwriting it.");
            foreach (var f in folders) MoveDir(f, System.IO.Path.Combine(newDir, System.IO.Path.GetFileName(f)));
        }
        ImageDir = newDir;
    }

    /// <summary>Directory.Move fails across drives; copy then delete in that case.</summary>
    private static void MoveDir(string from, string to)
    {
        try { Directory.Move(from, to); return; }
        catch (IOException) when (Directory.Exists(from) && !Directory.Exists(to)) { }
        foreach (var dir in Directory.GetDirectories(from, "*", SearchOption.AllDirectories))
            Directory.CreateDirectory(dir.Replace(from, to));
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories))
            File.Copy(file, file.Replace(from, to));
        Directory.Delete(from, true);
    }

    // ---------------------------------------------------------------- actions
    private const string ActionSql = "SELECT a.*, h.name AS owner FROM actions a LEFT JOIN people h ON h.id = a.owner_id";

    private static ActionItem MapAction(SqliteDataReader r) => new()
    {
        Id = (long)r["id"], TopicId = (long)r["topic_id"], Description = S(r, "description"), OwnerId = N(r, "owner_id"),
        DueDate = S(r, "due_date"), Status = S(r, "status"), DoneDate = S(r, "done_date"), Owner = S(r, "owner"),
    };

    public List<ActionItem> Actions(long topicId) =>
        Query(ActionSql + " WHERE a.topic_id=$a ORDER BY a.sort_order, a.id", MapAction, topicId);

    public long SaveAction(ActionItem a)
    {
        long id;
        if (a.Id > 0)
        {
            Exec("UPDATE actions SET topic_id=$a, description=$b, owner_id=$c, due_date=$d, status=$e, done_date=$f WHERE id=$g",
                 a.TopicId, a.Description, a.OwnerId, a.DueDate, a.Status, a.DoneDate, a.Id);
            id = a.Id;
        }
        else
            id = Insert("INSERT INTO actions(topic_id, description, owner_id, due_date, status, done_date, sort_order) VALUES ($a,$b,$c,$d,$e,$f,$g)",
                        a.TopicId, a.Description, a.OwnerId, a.DueDate, a.Status, a.DoneDate,
                        Scalar("SELECT COALESCE(MAX(sort_order), 0) FROM actions WHERE topic_id=$a", a.TopicId) + 1);
        Touch(a.TopicId);
        return id;
    }

    /// <summary>Swap an action with its neighbour above (-1) or below (+1). False at the end of the list.</summary>
    public bool MoveAction(long id, int step)
    {
        var topic = Scalar("SELECT topic_id FROM actions WHERE id=$a", id);
        var ids = Query("SELECT id FROM actions WHERE topic_id=$a ORDER BY sort_order, id", r => (long)r["id"], topic);
        int i = ids.IndexOf(id), j = i + step;
        if (i < 0 || j < 0 || j >= ids.Count) return false;
        (ids[i], ids[j]) = (ids[j], ids[i]);
        for (var n = 0; n < ids.Count; n++) Exec("UPDATE actions SET sort_order=$a WHERE id=$b", n + 1, ids[n]);
        Touch(topic);
        return true;
    }

    public void DeleteAction(long id)
    {
        var topic = Scalar("SELECT topic_id FROM actions WHERE id=$a", id);
        Exec("DELETE FROM actions WHERE id=$a", id);
        if (topic > 0) Touch(topic);
    }

    // ---------------------------------------------------------------- demo data
    internal bool HasTopics => Scalar("SELECT COUNT(*) FROM topics") > 0;
    internal void SetUpdated(long id, string updatedAt) => Exec("UPDATE topics SET updated_at=$a WHERE id=$b", updatedAt, id);
}
