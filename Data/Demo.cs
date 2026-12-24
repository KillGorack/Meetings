using SkiaSharp;

namespace Meetings.Data;

/// <summary>Sample data for --demo (a separate demo.db). Same records as the Python app's demo.</summary>
public static class Demo
{
    public static void Seed(Store s)
    {
        if (s.HasTopics) return;
        const string A = "Alex Rivera", S = "Sam Okafor", J = "Jordan Lee", P = "Priya Nair", M = "Maria Santos", T = "Tom Becker";
        var people = new[] { A, S, J, P, M, T }.ToDictionary(n => n, n => s.AddItem("people", n));
        var sev = s.Severities().ToDictionary(x => x.Name, x => x.Id);
        var first = s.Items("projects")[0].Id;
        s.SaveProject("Production", "Mondays at 10:00", "Room 111", first);
        var projects = new Dictionary<string, long>
        {
            ["Production"] = first,
            ["Logistics"] = s.SaveProject("Logistics", "Wednesdays at 14:00", "Teams"),
            ["Facilities"] = s.SaveProject("Facilities", "Every other Friday at 09:00", "Room 204"),
        };
        var cats = s.Items("categories").ToDictionary(c => c.Name, c => c.Id);
        var subs = new Dictionary<(string, string), long>();
        foreach (var (cat, names) in new (string, string[])[]
                 {
                     ("Quality", ["Leak", "Documentation", "Dimensional"]), ("Safety", ["Near-miss", "Ergonomics", "PPE"]),
                     ("Process", ["Scrap", "Cycle time"]), ("Equipment", ["Breakdown", "Preventive maintenance"]),
                     ("Supplier", ["Delivery", "Incoming quality"]),
                 })
            foreach (var n in names) subs[(cat, n)] = s.AddSubcategory(cats[cat], n);

        static string D(int days) => DateTime.Today.AddDays(days).ToString("yyyy-MM-dd");
        // project, title, severity, category, sub-category ("" = none), champion, status, created (days ago),
        // description, root cause, [(action, who, due in days, stage)]
        var rows = new (string, string, string, string, string, string, string, int, string, string, (string, string, int, string)[])[]
        {
            ("Production", "Seal leaks on pump housing", "High", "Quality", "Leak", A, "Open", 20,
             "Customers report oil weeping at the pump housing seal after about 200 hours.",
             "Seal compound hardens above 90 C; cure step runs too hot.",
             [("Measure oven temperature profile", S, -8, "Verified"), ("Trial lower cure temperature on 20 units", A, -1, "Implemented"),
              ("Update work instruction WI-114", P, 6, "Planning")]),
            ("Production", "Scrap rate up on line 2", "Medium", "Process", "Scrap", A, "Open", 3,
             "Scrap rose from 2% to 5% over two weeks.", "", []),
            ("Production", "Label printer jams on night shift", "Low", "Equipment", "Breakdown", S, "Closed", 45,
             "Printer jams about twice a shift on roll changes.", "Roll core diameter differs between vendors.",
             [("Standardize on 76 mm core rolls", S, -35, "Verified")]),
            ("Production", "Calibration records incomplete", "Low", "Quality", "Documentation", J, "Closed", 90,
             "Six gauges missing 2023 calibration entries.", "Records kept in two places.",
             [("Merge calibration logs", J, -62, "Verified")]),
            ("Production", "Bore diameter drifting on CNC 4", "High", "Quality", "Dimensional", M, "Open", 12,
             "Bore measured 0.03 mm over tolerance on 8 of the last 50 parts.", "",
             [("100% inspect bores until fixed", M, -5, "Implemented"), ("Check spindle runout", T, 2, "Defined"),
              ("Review tool-wear offsets", M, 7, "Planning")]),
            ("Production", "Customer complaint: scratched covers", "Medium", "Quality", "", P, "Open", 6,
             "Two customers returned covers with surface scratches.", "",
             [("Inspect packaging line for contact points", P, 3, "Defined"), ("Add foam separators to packaging", J, 10, "Planning")]),
            ("Production", "Wrong revision drawing at station 7", "Medium", "Quality", "", J, "Open", 4,
             "Operator was building to revision C; current is D.", "Printed copies not withdrawn after release.",
             [("Withdraw old printed drawings", J, -1, "Verified"), ("Switch station 7 to screen-only drawings", S, 14, "Planning")]),
            ("Production", "Changeover takes 90 minutes on press 3", "Low", "Process", "Cycle time", T, "Open", 25,
             "Target changeover is 45 minutes.", "",
             [("Video a changeover and list steps", T, -10, "Verified"), ("Move tool prep offline", T, 9, "Defined"),
              ("Add quick clamps to die", S, 20, "Planning")]),
            ("Production", "Operators lifting 25 kg housings", "Medium", "Safety", "Ergonomics", A, "Open", 15,
             "Housings lifted by hand from pallet to fixture, about 60 times per shift.", "",
             [("Request quote for vacuum lifter", A, -3, "Defined"), ("Interim: two-person lift rule", A, -12, "Verified")]),
            ("Production", "Hydraulic leak on press 1", "High", "Equipment", "Breakdown", T, "Open", 2,
             "Oil on floor under press 1 each morning.", "", [("Replace main cylinder seals", T, 1, "Planning")]),
            ("Production", "Lubrication schedule missed", "Low", "Equipment", "Preventive maintenance", S, "Open", 30,
             "PM checklist shows 4 missed lubrication tasks in October.", "No backup when the technician is off.",
             [("Assign backup technician", S, -15, "Verified"), ("Add PM tasks to the shift board", P, -2, "Implemented")]),
            ("Logistics", "Forklift near-miss at dock 3", "High", "Safety", "Near-miss", J, "Open", 5,
             "Forklift and pedestrian came within a meter at the dock 3 crossing.", "",
             [("Install convex mirror at crossing", J, 5, "Planning"), ("Paint pedestrian walkway", M, 12, "Planning")]),
            ("Logistics", "Late deliveries from fastener supplier", "Medium", "Supplier", "Delivery", P, "Open", 30,
             "Three of the last five orders arrived 4+ days late.", "Supplier changed shipping carrier without notice.",
             [("Request delivery plan from supplier", P, -10, "Verified"), ("Qualify second source", S, 14, "Defined")]),
            ("Logistics", "Bolts arriving with wrong coating", "Medium", "Supplier", "Incoming quality", P, "Open", 9,
             "Zinc-plated bolts received instead of zinc-flake.", "",
             [("Quarantine affected lots", P, -8, "Verified"), ("Raise supplier corrective action request", P, 4, "Defined")]),
            ("Logistics", "Pallets stacked above rack limit", "Low", "Safety", "", M, "Open", 7,
             "Rack labels show 3 high; pallets found 4 high in aisle C.", "",
             [("Remind team at shift meeting", M, -4, "Verified"), ("Add height marks on rack uprights", T, 6, "Planning")]),
            ("Logistics", "Stock count differences in aisle B", "Low", "Process", "", J, "Open", 18,
             "Cycle counts off by 2-5% on small parts.", "", [("Re-label bins in aisle B", J, -2, "Defined")]),
            ("Logistics", "Truck waiting times over 2 hours", "Medium", "", "", A, "Open", 11,
             "Drivers report long waits at the gate on Mondays.", "", [("Introduce dock booking slots", A, 15, "Planning")]),
            ("Facilities", "Roof leak above warehouse", "High", "Equipment", "", T, "Open", 8,
             "Water dripping near rack row 12 during rain.", "",
             [("Cover affected racks", T, -7, "Verified"), ("Get roofing contractor quote", M, 3, "Defined")]),
            ("Facilities", "Missing safety glasses at entrance", "Low", "Safety", "PPE", M, "Closed", 40,
             "Visitor glasses dispenser often empty.", "No one owned refilling it.",
             [("Add dispenser to the daily 5S round", M, -30, "Verified")]),
            ("Facilities", "Compressed air leaks", "Medium", "", "", S, "Open", 22,
             "Compressor runs at night with production stopped.", "",
             [("Ultrasonic leak survey", S, -6, "Implemented"), ("Fix tagged leaks", T, 8, "Planning")]),
        };
        foreach (var (proj, title, sevName, cat, sub, champ, status, ago, desc, rc, acts) in rows)
        {
            var created = DateTime.Today.AddDays(-ago);
            var id = s.SaveTopic(new Topic
            {
                ProjectId = projects[proj], Title = title, SeverityId = sev[sevName], Description = desc, RootCause = rc,
                CategoryId = cats.TryGetValue(cat, out var c) ? c : null,
                SubcategoryId = subs.TryGetValue((cat, sub), out var sc) ? sc : null,
                ChampionId = people[champ], Status = status, ClosedDate = status == "Closed" ? Store.Today() : "",
            }, $"{created:yyyy-MM-dd}T09:00:00");
            Pictures(s, id, title);
            foreach (var (text, owner, dueIn, stage) in acts)
                s.SaveAction(new ActionItem
                {
                    TopicId = id, Description = text, OwnerId = people[owner], DueDate = D(dueIn), Status = stage,
                    DoneDate = stage == Store.Done ? Store.Today() : "",
                });
            // make "updated" look lived-in: a few days after creation, never in the future
            var upd = created.AddDays(2 + id % 5);
            s.SetUpdated(id, $"{(upd > DateTime.Today ? DateTime.Today : upd):yyyy-MM-dd}T16:30:00");
        }
    }

    /// <summary>A generated placeholder picture for the first topics, so the demo shows one.</summary>
    private static void Pictures(Store s, long id, string title)
    {
        if (id > 3) return;
        SKColor[] palette = [new(120, 140, 160), new(160, 130, 110), new(110, 150, 130)];
        var tmp = Directory.CreateTempSubdirectory("meetings-demo-");
        try
        {
            using var bmp = new SKBitmap(640, 420);
            using (var g = new SKCanvas(bmp))
            {
                g.Clear(palette[id % 3]);
                using var white = new SKPaint { Color = SKColors.White, StrokeWidth = 2, IsAntialias = true };
                for (var k = 0; k < 640; k += 40) g.DrawLine(k, 0, k - 200, 420, white);
                using var frame = new SKPaint { Color = new SKColor(30, 30, 30), StrokeWidth = 4, Style = SKPaintStyle.Stroke };
                g.DrawRect(20, 20, 600, 380, frame);
                using var ink = new SKPaint { Color = new SKColor(20, 20, 20), IsAntialias = true };
                using var font = new SKFont { Size = 18 };
                g.DrawText($"{Topics.Number(id)} photo", 320, 200, SKTextAlign.Center, font, ink);
                g.DrawText(title, 320, 226, SKTextAlign.Center, font, ink);
            }
            var file = Path.Combine(tmp.FullName, $"demo-{id}.png");
            using (var f = File.Create(file)) bmp.Encode(f, SKEncodedImageFormat.Png, 90);
            s.AddImage(id, file);
        }
        finally { tmp.Delete(true); }
    }
}
