using System.Data;
using System.Globalization;
namespace AgriLink;

// Interactive prototypes for F-008 to F-011 (EIS, feature scope). Per the project scope, these
// modules use sample data only: nothing here writes to agrilink.db, and no inspection or transfer
// changes stock. Records live in memory and reset when the app closes.
static class Proto {
    public const string Notice = "Interactive prototype: sample data kept for this session only. Nothing here changes stock or the database.";

    static readonly string[] Assets = { "Tractor T-01", "Tractor T-02", "Forklift F-01", "Service van V-01", "Diagnostic unit D-01" };
    static readonly string[] Locations = { "Central Warehouse", "Branch North", "Branch South" };

    sealed class Inspection { public int Id; public string Product, Supplier, Expiry, Packaging, Specification, Functionality, Status; }
    sealed class MaintTask {
        public int Id; public string Asset, Type; public DateTime Due; public bool Done;
        public string Status => Done ? "Completed" : Due < DateTime.Today ? "Overdue" : "Scheduled";
    }
    sealed class Transfer { public int Id; public string Product; public int Qty; public string From, To, Status; }

    static readonly List<Inspection> inspections = new();
    static readonly List<MaintTask> tasks = new();
    static readonly List<Transfer> transfers = new();
    static int lastId;
    static int NextId() => ++lastId;

    static Proto() {
        var today = DateTime.Today;
        tasks.Add(new MaintTask { Id = NextId(), Asset = "Tractor T-01", Type = "Preventive", Due = today.AddDays(-3) });
        tasks.Add(new MaintTask { Id = NextId(), Asset = "Forklift F-01", Type = "Preventive", Due = today.AddDays(12) });
        tasks.Add(new MaintTask { Id = NextId(), Asset = "Service van V-01", Type = "Corrective", Due = today.AddDays(-1) });
        tasks.Add(new MaintTask { Id = NextId(), Asset = "Diagnostic unit D-01", Type = "Preventive", Due = today.AddDays(-10), Done = true });
        transfers.Add(new Transfer { Id = NextId(), Product = "P-001", Qty = 40, From = "Central Warehouse", To = "Branch North", Status = "Requested" });
        transfers.Add(new Transfer { Id = NextId(), Product = "P-001", Qty = 20, From = "Central Warehouse", To = "Branch South", Status = "Released" });
        transfers.Add(new Transfer { Id = NextId(), Product = "P-001", Qty = 15, From = "Branch North", To = "Branch South", Status = "Received" });
    }

    // ---------- Tables ----------

    static DataTable Table(string[] cols, IEnumerable<object[]> rows) {
        var t = new DataTable();
        foreach (var c in cols) t.Columns.Add(c, typeof(object));
        foreach (var r in rows) t.Rows.Add(r);
        return t;
    }

    public static DataTable InspectionTable() => Table(
        new[] { "id", "product", "supplier", "expiry", "packaging", "specification", "functionality", "status" },
        inspections.Select(x => new object[] { x.Id, x.Product, x.Supplier, x.Expiry, x.Packaging, x.Specification, x.Functionality, x.Status }));

    public static DataTable MaintenanceTable() => Table(
        new[] { "id", "asset", "type", "due", "status" },
        tasks.Select(t => new object[] { t.Id, t.Asset, t.Type, t.Due.ToString("yyyy-MM-dd"), t.Status }));

    public static DataTable TransferTable() => Table(
        new[] { "id", "product", "qty", "from", "to", "status" },
        transfers.Select(t => new object[] { t.Id, t.Product, t.Qty, t.From, t.To, t.Status }));

    // Reports mixes live counts from the database (read only) with counts from this session's prototype data.
    public static DataTable ReportTable() {
        var rows = new List<object[]>();
        void Add(string metric, object value, string source) => rows.Add(new object[] { rows.Count + 1, metric, value, source });
        Add("Orders pending fulfillment", Db.Int("SELECT COUNT(*) FROM orders WHERE archived=0 AND status='Pending'"), "Database: Sales Orders");
        Add("Draft purchase requests", Db.Int("SELECT COUNT(*) FROM requests WHERE status='Draft'"), "Database: Purchase Requests");
        Add("Unresolved repair requests", Db.Int("SELECT COUNT(*) FROM services WHERE status<>'Closed'"), "Database: Service Requests");
        Add("Schedule conflicts to reschedule", Db.Int("SELECT COUNT(*) FROM appts WHERE status='For Reschedule'"), "Database: Schedule");
        Add("Overdue maintenance tasks", tasks.Count(t => t.Status == "Overdue"), "Prototype: Maintenance");
        Add("Transfers awaiting confirmation", transfers.Count(t => t.Status == "Released"), "Prototype: Transfers");
        Add("Batches rejected at inspection", inspections.Count(i => i.Status == "Rejected"), "Prototype: Quality");
        return Table(new[] { "id", "metric", "value", "source" }, rows);
    }

    // ---------- Actions ----------

    public static void RecordInspection() {
        var v = Ui.Ask("Record inspection", "Product code (P-001)", "Supplier", "Expiry date (yyyy-MM-dd)",
                       "Packaging (Pass or Fail)", "Specifications (Pass or Fail)", "Functionality (Pass or Fail)");
        if (v == null) return;
        if (Db.Int("SELECT COUNT(*) FROM products WHERE code=@p0", v[0]) == 0) throw new ArgumentException("Unknown product.");
        var expiry = Ui.Date(v[2]);
        bool pkg = Pass(v[3]), spec = Pass(v[4]), fn = Pass(v[5]);
        bool notExpired = string.CompareOrdinal(expiry, DateTime.Today.ToString("yyyy-MM-dd")) >= 0;
        inspections.Add(new Inspection {
            Id = NextId(), Product = v[0], Supplier = v[1], Expiry = expiry,
            Packaging = Result(pkg), Specification = Result(spec), Functionality = Result(fn),
            Status = pkg && spec && fn && notExpired ? "Accepted" : "Rejected"
        });
    }

    public static void ScheduleTask() {
        var v = Ui.Ask("Schedule maintenance", "Asset name", "Type (Preventive or Corrective)", "Due date (yyyy-MM-dd)");
        if (v == null) return;
        var asset = Assets.FirstOrDefault(a => string.Equals(a, v[0], StringComparison.OrdinalIgnoreCase))
            ?? throw new ArgumentException("Unknown asset. Use one of: " + string.Join(", ", Assets) + ".");
        var type = v[1].Trim().ToLowerInvariant() switch {
            "preventive" => "Preventive",
            "corrective" => "Corrective",
            _ => throw new ArgumentException("Type must be Preventive or Corrective.")
        };
        var due = DateTime.ParseExact(Ui.Date(v[2]), "yyyy-MM-dd", CultureInfo.InvariantCulture);
        tasks.Add(new MaintTask { Id = NextId(), Asset = asset, Type = type, Due = due });
    }

    public static void CompleteTask(int id) {
        var t = tasks.Find(x => x.Id == id) ?? throw new InvalidOperationException("Select a task first.");
        if (t.Done) throw new InvalidOperationException("This task is already completed.");
        t.Done = true;
    }

    public static void NewTransfer() {
        var v = Ui.Ask("New transfer", "Product code (P-001)", "Quantity", "From (Central Warehouse, Branch North, Branch South)", "To (Central Warehouse, Branch North, Branch South)");
        if (v == null) return;
        if (Db.Int("SELECT COUNT(*) FROM products WHERE code=@p0", v[0]) == 0) throw new ArgumentException("Unknown product.");
        int qty = Ui.Positive(v[1]);
        var from = Location(v[2]); var to = Location(v[3]);
        if (from == to) throw new ArgumentException("From and To must be different.");
        transfers.Add(new Transfer { Id = NextId(), Product = v[0], Qty = qty, From = from, To = to, Status = "Requested" });
    }

    public static void Release(int id) => Advance(id, "Requested", "Released");
    public static void Receive(int id) => Advance(id, "Released", "Received");

    static void Advance(int id, string from, string to) {
        var t = transfers.Find(x => x.Id == id) ?? throw new InvalidOperationException("Select a transfer first.");
        if (t.Status != from) throw new InvalidOperationException($"Only {from} transfers can be marked {to.ToLowerInvariant()}.");
        t.Status = to;
    }

    static string Location(string s) =>
        Locations.FirstOrDefault(l => string.Equals(l, s.Trim(), StringComparison.OrdinalIgnoreCase))
        ?? throw new ArgumentException("Location must be one of: " + string.Join(", ", Locations) + ".");

    static bool Pass(string s) => s.Trim().ToLowerInvariant() switch {
        "pass" => true,
        "fail" => false,
        _ => throw new ArgumentException("Enter Pass or Fail.")
    };
    static string Result(bool ok) => ok ? "Pass" : "Fail";
}
