using Microsoft.EntityFrameworkCore;

public class Sample
{
    public int Id { get; set; }
    public string Code { get; set; } = "";
    public string OwnerName { get; set; } = "";
    public string OwnerPhone { get; set; } = "";
    public string? OwnerNationalId { get; set; }
    public string SampleType { get; set; } = "";
    public int Quantity { get; set; } = 1;
    public string? Biohazard { get; set; }          // مستوى الخطورة الحيوية
    public string Priority { get; set; } = "Normal"; // Normal / Urgent
    public DateTime ReceivedAt { get; set; }
    public string CoolingType { get; set; } = "Frozen";
    public double TempMin { get; set; }
    public double TempMax { get; set; }
    public string FlightNumber { get; set; } = "";
    public string Carrier { get; set; } = "";
    public string Origin { get; set; } = "";
    public string Destination { get; set; } = "";
    public string? ReceiverName { get; set; }       // المستلم في الوجهة
    public DateTime? ExpectedArrival { get; set; }
    public DateTime? ActualArrival { get; set; }
    public string Status { get; set; } = "Received";
    public string? Notes { get; set; }
    public List<Step> Steps { get; set; } = new();
    public List<TempLog> TempLogs { get; set; } = new();
    public List<CustodyEvent> Events { get; set; } = new();
}

public class Step
{
    public int Id { get; set; }
    public int SampleId { get; set; }
    public int Order { get; set; }
    public string Title { get; set; } = "";
    public bool Done { get; set; }
    public DateTime? DoneAt { get; set; }
    public string? DoneBy { get; set; }
}

public class TempLog
{
    public int Id { get; set; }
    public int SampleId { get; set; }
    public double Value { get; set; }
    public bool OutOfRange { get; set; }
    public DateTime At { get; set; }
    public string? By { get; set; }
}

public class CustodyEvent
{
    public int Id { get; set; }
    public int SampleId { get; set; }
    public DateTime At { get; set; }
    public string Text { get; set; } = "";
    public string Kind { get; set; } = "info"; // info / warn
}

public class Db : DbContext
{
    public Db(DbContextOptions<Db> o) : base(o) { }
    public DbSet<Sample> Samples => Set<Sample>();
    public DbSet<Step> Steps => Set<Step>();
    public DbSet<TempLog> TempLogs => Set<TempLog>();
    public DbSet<CustodyEvent> Events => Set<CustodyEvent>();
}

public record CreateSample(
    string OwnerName, string OwnerPhone, string? OwnerNationalId,
    string SampleType, int Quantity, string? Biohazard, string Priority,
    DateTime ReceivedAt, string CoolingType,
    string FlightNumber, string Carrier, string Origin, string Destination,
    string? ReceiverName, DateTime? ExpectedArrival, string? Notes);

public record ByDto(string? By);
public record TempDto(double Value, string? By);

public static class Meta
{
    public static readonly (string Code, string Label, double Min, double Max)[] Coolings =
    {
        ("Refrigerated", "تبريد (2 إلى 8°م)", 2, 8),
        ("Frozen", "تجميد (-25 إلى -15°م)", -25, -15),
        ("UltraLow", "تجميد عميق (-90 إلى -60°م)", -90, -60),
        ("DryIce", "ثلج جاف (-80 إلى -70°م)", -80, -70),
        ("LiquidNitrogen", "نيتروجين سائل (-196 إلى -150°م)", -196, -150),
        ("Ambient", "حرارة الغرفة (15 إلى 25°م)", 15, 25),
    };

    public static readonly (string Name, string Cooling)[] Types =
    {
        ("دم كامل", "Refrigerated"), ("بلازما", "Frozen"), ("مصل", "Frozen"),
        ("بول", "Refrigerated"), ("أنسجة", "Frozen"), ("DNA / RNA", "UltraLow"),
        ("مسحات (PCR)", "Refrigerated"), ("لقاحات", "Refrigerated"),
        ("خلايا جذعية", "LiquidNitrogen"), ("عينات ميكروبية", "Refrigerated"), ("أخرى", "Frozen"),
    };

    public static readonly string[] StepTitles =
    {
        "استلام العينة", "التحقق من البيانات والملصق", "التجميد / التبريد",
        "التغليف وتجهيز الحاوية", "التسليم لشركة الطيران / الناقل", "الوصول والتسليم للمستلم",
    };
}
