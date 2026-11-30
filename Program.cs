using Microsoft.EntityFrameworkCore;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddDbContext<Db>(o => o.UseSqlite("Data Source=samples.db"));
var app = builder.Build();

using (var scope = app.Services.CreateScope())
    scope.ServiceProvider.GetRequiredService<Db>().Database.EnsureCreated();

app.UseDefaultFiles();
app.UseStaticFiles();

static string StatusFor(int done) => done >= 6 ? "Delivered" : done >= 5 ? "InTransit" : done >= 3 ? "Stored" : "Received";

IQueryable<Sample> Full(Db db) => db.Samples.Include(s => s.Steps).Include(s => s.TempLogs).Include(s => s.Events);

app.MapGet("/api/meta", () => new
{
    types = Meta.Types.Select(t => new { name = t.Name, cooling = t.Cooling }),
    coolings = Meta.Coolings.Select(c => new { code = c.Code, label = c.Label, min = c.Min, max = c.Max }),
});

app.MapGet("/api/samples", async (Db db, string? q, string? status) =>
{
    var query = Full(db).AsQueryable();
    if (!string.IsNullOrWhiteSpace(status)) query = query.Where(s => s.Status == status);
    if (!string.IsNullOrWhiteSpace(q))
        query = query.Where(s => s.Code.Contains(q) || s.OwnerName.Contains(q) || s.OwnerPhone.Contains(q)
            || s.FlightNumber.Contains(q) || s.SampleType.Contains(q));
    var list = await query.OrderByDescending(s => s.Id).ToListAsync();
    foreach (var s in list) s.Steps = s.Steps.OrderBy(x => x.Order).ToList();
    return list;
});

app.MapGet("/api/samples/{id:int}", async (Db db, int id) =>
{
    var s = await Full(db).FirstOrDefaultAsync(x => x.Id == id);
    if (s is null) return Results.NotFound();
    s.Steps = s.Steps.OrderBy(x => x.Order).ToList();
    s.TempLogs = s.TempLogs.OrderByDescending(x => x.At).ToList();
    s.Events = s.Events.OrderByDescending(x => x.At).ToList();
    return Results.Ok(s);
});

app.MapPost("/api/samples", async (Db db, CreateSample d) =>
{
    if (string.IsNullOrWhiteSpace(d.OwnerName) || string.IsNullOrWhiteSpace(d.SampleType) ||
        string.IsNullOrWhiteSpace(d.FlightNumber) || string.IsNullOrWhiteSpace(d.Destination))
        return Results.BadRequest(new { error = "عبّي الحقول المطلوبة (المالك، النوع، الرحلة، الوجهة)." });
    if (d.ExpectedArrival is not null && d.ExpectedArrival <= d.ReceivedAt)
        return Results.BadRequest(new { error = "وقت الوصول لازم يكون بعد وقت الاستلام." });

    var c = Meta.Coolings.FirstOrDefault(x => x.Code == d.CoolingType);
    if (c.Code is null) return Results.BadRequest(new { error = "نوع التبريد غير صحيح." });

    var s = new Sample
    {
        OwnerName = d.OwnerName.Trim(), OwnerPhone = d.OwnerPhone?.Trim() ?? "", OwnerNationalId = d.OwnerNationalId,
        SampleType = d.SampleType, Quantity = Math.Max(1, d.Quantity), Biohazard = d.Biohazard,
        Priority = d.Priority == "Urgent" ? "Urgent" : "Normal",
        ReceivedAt = d.ReceivedAt, CoolingType = c.Code, TempMin = c.Min, TempMax = c.Max,
        FlightNumber = d.FlightNumber.Trim().ToUpper(), Carrier = d.Carrier?.Trim() ?? "",
        Origin = d.Origin?.Trim() ?? "", Destination = d.Destination.Trim(),
        ReceiverName = d.ReceiverName, ExpectedArrival = d.ExpectedArrival, Notes = d.Notes,
        Status = "Received",
    };
    for (int i = 0; i < Meta.StepTitles.Length; i++)
        s.Steps.Add(new Step { Order = i + 1, Title = Meta.StepTitles[i] });
    s.Steps[0].Done = true; s.Steps[0].DoneAt = d.ReceivedAt; s.Steps[0].DoneBy = "النظام";
    s.Events.Add(new CustodyEvent { At = DateTime.Now, Text = "تم تسجيل العينة واستلامها" });

    db.Samples.Add(s);
    await db.SaveChangesAsync();
    s.Code = $"SMP-{s.ReceivedAt:yyyyMMdd}-{s.Id:D4}";
    await db.SaveChangesAsync();
    return Results.Created($"/api/samples/{s.Id}", s);
});

app.MapPost("/api/samples/{id:int}/steps/{order:int}/toggle", async (Db db, int id, int order, ByDto dto) =>
{
    var s = await Full(db).FirstOrDefaultAsync(x => x.Id == id);
    if (s is null) return Results.NotFound();
    if (s.Status == "Cancelled") return Results.BadRequest(new { error = "العينة ملغاة." });
    var step = s.Steps.FirstOrDefault(x => x.Order == order);
    if (step is null) return Results.NotFound();

    if (!step.Done)
    {
        if (s.Steps.Any(x => x.Order < order && !x.Done))
            return Results.BadRequest(new { error = "لازم تكمّل الخطوات السابقة أول." });
        step.Done = true; step.DoneAt = DateTime.Now; step.DoneBy = string.IsNullOrWhiteSpace(dto.By) ? "موظف" : dto.By;
        s.Events.Add(new CustodyEvent { At = DateTime.Now, Text = $"اكتملت الخطوة: {step.Title} (بواسطة {step.DoneBy})" });
    }
    else
    {
        if (order == 1) return Results.BadRequest(new { error = "ما يمكن التراجع عن خطوة الاستلام." });
        if (s.Steps.Any(x => x.Order > order && x.Done))
            return Results.BadRequest(new { error = "تراجع عن الخطوات اللاحقة أول." });
        step.Done = false; step.DoneAt = null; step.DoneBy = null;
        s.Events.Add(new CustodyEvent { At = DateTime.Now, Kind = "warn", Text = $"تم التراجع عن الخطوة: {step.Title}" });
    }
    var done = s.Steps.Count(x => x.Done);
    s.Status = StatusFor(done);
    s.ActualArrival = done >= 6 ? DateTime.Now : null;
    await db.SaveChangesAsync();
    return Results.Ok(new { s.Status });
});

app.MapPost("/api/samples/{id:int}/temp", async (Db db, int id, TempDto t) =>
{
    var s = await db.Samples.Include(x => x.Events).FirstOrDefaultAsync(x => x.Id == id);
    if (s is null) return Results.NotFound();
    var bad = t.Value < s.TempMin || t.Value > s.TempMax;
    db.TempLogs.Add(new TempLog { SampleId = id, Value = t.Value, OutOfRange = bad, At = DateTime.Now, By = t.By });
    if (bad) s.Events.Add(new CustodyEvent { At = DateTime.Now, Kind = "warn",
        Text = $"تنبيه: درجة الحرارة {t.Value}°م خارج النطاق المسموح ({s.TempMin} إلى {s.TempMax})" });
    await db.SaveChangesAsync();
    return Results.Ok(new { outOfRange = bad });
});

app.MapPost("/api/samples/{id:int}/cancel", async (Db db, int id) =>
{
    var s = await db.Samples.Include(x => x.Events).FirstOrDefaultAsync(x => x.Id == id);
    if (s is null) return Results.NotFound();
    s.Status = "Cancelled";
    s.Events.Add(new CustodyEvent { At = DateTime.Now, Kind = "warn", Text = "تم إلغاء الشحنة" });
    await db.SaveChangesAsync();
    return Results.Ok();
});

app.MapGet("/api/stats", async (Db db) =>
{
    var all = await db.Samples.Include(s => s.TempLogs).ToListAsync();
    var now = DateTime.Now;
    return new
    {
        total = all.Count,
        received = all.Count(s => s.Status == "Received"),
        stored = all.Count(s => s.Status == "Stored"),
        inTransit = all.Count(s => s.Status == "InTransit"),
        delivered = all.Count(s => s.Status == "Delivered"),
        late = all.Count(s => s.Status is not ("Delivered" or "Cancelled") && s.ExpectedArrival < now),
        tempAlerts = all.Count(s => s.Status is not ("Delivered" or "Cancelled") && s.TempLogs.Any(t => t.OutOfRange)),
        urgent = all.Count(s => s.Priority == "Urgent" && s.Status is not ("Delivered" or "Cancelled")),
    };
});

app.Run();
