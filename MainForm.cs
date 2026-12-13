using System.Data;
using System.Drawing;
using System.Windows.Forms;
namespace AgriLink;

// Application shell: sidebar navigation, top bar with breadcrumb, and one page per module.
// Business rules are unchanged. Each page is a list of SQL reads plus actions that call Db and the services.
class MainForm : Form {
    public bool LoggedOut;
    readonly string user, role;
    readonly List<PageView> pages = new();
    readonly List<Button> navButtons = new();
    readonly List<Label> navCaptions = new();
    readonly ToolTip tips = new();
    readonly TableLayoutPanel shell = new();
    readonly FlowLayoutPanel navFlow = new();
    readonly Panel content = new();
    readonly Label brandLabel = new(), crumb = new(), heading = new(), toast = new(), userLabel = new();
    readonly Button collapseBtn = new();
    readonly System.Windows.Forms.Timer toastTimer = new();
    PageView current;
    bool collapsed;

    const int SidebarWide = 232, SidebarNarrow = 64;
    static readonly HashSet<string> NumericFields = new() { "qty", "onhand", "reserved", "available", "reorder", "target" };
    static readonly Dictionary<string, string> Headers = new() {
        ["id"] = "ID", ["customer"] = "Customer", ["product"] = "Product", ["qty"] = "Quantity",
        ["required"] = "Required date", ["status"] = "Status", ["code"] = "Code", ["name"] = "Name",
        ["onhand"] = "On hand", ["reserved"] = "Reserved", ["available"] = "Available",
        ["reorder"] = "Reorder level", ["target"] = "Target level", ["username"] = "Username",
        ["role"] = "Role", ["message"] = "Message", ["day"] = "Date", ["timein"] = "Time in",
        ["tech"] = "Technician", ["serial"] = "Serial number", ["receipt"] = "Purchase receipt",
        ["complaint"] = "Complaint", ["service"] = "Service ID", ["start"] = "Start", ["finish"] = "Finish",
        ["notice"] = "Notice",
    };

    // One toolbar button. Kind sets its style; Confirm asks before running; Done is the success message.
    sealed record Act(string Name, Action<int, string> Run, BtnKind Kind = BtnKind.Secondary, string Confirm = null, string Done = null);

    sealed class PageView {
        public string Group, Title, Roles;
        public Func<DataTable> Load;
        public TableLayoutPanel Root;
        public DataGridView Grid;
        public TextBox Search;
        public Label Count, Empty;
        public DataTable Data;
        public Button NavButton;
        public readonly List<Action> AfterLoad = new();
    }

    public MainForm(string u, string r) {
        user = u; role = r;
        var sales = new SalesOrderService(); var inv = new InventoryService(); var proc = new ProcurementService();
        var leave = new LeaveService(); var sched = new SchedulingService();
        sales.OrderSubmitted += inv.OnOrderSubmitted;               // SD -> WM
        inv.ReorderLevelReached += proc.OnReorderLevelReached;      // WM -> MM
        leave.LeaveApproved += sched.OnLeaveApproved;               // HCM -> CS

        Text = $"AgriLink - {user} ({role})";
        Font = Theme.Body; BackColor = Theme.Canvas;
        MinimumSize = new Size(1040, 640); Size = new Size(1240, 780);
        StartPosition = FormStartPosition.CenterScreen;

        // ---- Pages. A page is added only for roles the original app allowed. ----
        var kpis = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true };
        var kpiUpdates = BuildKpis(kpis);
        var dash = AddPage("Overview", "Dashboard", "*",
            () => role == "Admin"
                ? Db.Query("SELECT id,role,message,CASE isread WHEN 1 THEN 'Read' ELSE 'Unread' END AS status FROM notes ORDER BY id DESC")
                : Db.Query("SELECT id,role,message,CASE isread WHEN 1 THEN 'Read' ELSE 'Unread' END AS status FROM notes WHERE role=@p0 ORDER BY id DESC", role),
            new[] { new Act("Mark read", (id, k) => Db.Exec("UPDATE notes SET isread=1 WHERE id=@p0", id), Done: "Notification marked as read.") },
            header: kpis);
        dash?.AfterLoad.AddRange(kpiUpdates);

        AddPage("Administration", "Users", "Admin",
            () => Db.Query("SELECT username,role,CASE active WHEN 1 THEN 'Active' ELSE 'Inactive' END AS status FROM users"),
            new[] {
                new Act("Add", (i, k) => AddUser(), BtnKind.Primary, Done: "User account created."),
                new Act("Deactivate", (i, k) => Need(Db.Exec("UPDATE users SET active=0 WHERE username=@p0 AND username<>@p1", k, user)),
                    BtnKind.Danger, "Deactivate this account? The user will no longer be able to sign in.", "Account deactivated.")
            });

        AddPage("Supply Chain", "Sales Orders", "Sales,Manager",
            () => Db.Query("SELECT id,customer,product,qty,required,status FROM orders WHERE archived=0"),
            new[] {
                new Act("Create", (i, k) => Order(0), BtnKind.Primary, Done: "Order created as Draft."),
                new Act("Edit", (i, k) => { if (i == 0) throw new InvalidOperationException("Select an order to edit."); Order(i); }, Done: "Order updated."),
                new Act("Submit", (i, k) => { Need(i); sales.Submit(i); }, Done: "Order submitted."),
                new Act("Cancel order", (i, k) => Db.Tx(() => {
                        Db.Exec("UPDATE products SET reserved=reserved-(SELECT qty FROM orders WHERE id=@p0) WHERE code=(SELECT product FROM orders WHERE id=@p0 AND status='Reserved')", i);
                        Need(Db.Exec("UPDATE orders SET status='Cancelled' WHERE id=@p0 AND status IN ('Draft','Pending','Reserved')", i));
                    }), BtnKind.Danger, "Cancel this order and release its reserved stock?", "Order cancelled."),
                new Act("Archive", (i, k) => Need(Db.Exec("UPDATE orders SET archived=1 WHERE id=@p0 AND status='Cancelled'", i)),
                    BtnKind.Danger, "Archive this cancelled order? It will be hidden from the list.", "Order archived.")
            });

        AddPage("Supply Chain", "Inventory", "Warehouse,Sales,Manager",
            () => Db.Query("SELECT code,name,onhand,reserved,onhand-reserved AS available,reorder,target,CASE WHEN onhand-reserved<=reorder THEN 'Reorder' ELSE 'In stock' END AS status FROM products"));

        AddPage("Supply Chain", "Dispatch", "Warehouse",
            () => Db.Query("SELECT id,customer,product,qty,required,status FROM orders WHERE status='Reserved'"),
            new[] {
                new Act("Confirm dispatch", (i, k) => Db.Tx(() => {
                        Need(Db.Exec("UPDATE products SET onhand=onhand-(SELECT qty FROM orders WHERE id=@p0),reserved=reserved-(SELECT qty FROM orders WHERE id=@p0) WHERE code=(SELECT product FROM orders WHERE id=@p0 AND status='Reserved')", i));
                        Db.Exec("UPDATE orders SET status='Dispatched' WHERE id=@p0", i);
                    }), BtnKind.Primary, "Confirm dispatch? On-hand stock for this order will be reduced.", "Dispatch confirmed.")
            });

        AddPage("Supply Chain", "Purchase Requests", "Procurement,Warehouse",
            () => Db.Query("SELECT id,product,qty,status FROM requests"),
            role != "Procurement" ? Array.Empty<Act>() : new[] {
                new Act("Approve", (i, k) => Decide(i, "Approved"), BtnKind.Primary, Done: "Purchase request approved."),
                new Act("Reject", (i, k) => Decide(i, "Rejected"), BtnKind.Danger, "Reject this purchase request?", "Purchase request rejected.")
            });

        AddPage("Field Operations", "Attendance", "Technician,HR",
            () => Db.Query("SELECT username,day,timein,status FROM attendance"),
            new[] {
                new Act("Time in", (i, k) => {
                    if (Db.Exec("INSERT OR IGNORE INTO attendance VALUES(@p0,date('now','localtime'),time('now','localtime'),'Present')", user) == 0)
                        throw new InvalidOperationException("Already timed in today.");
                }, BtnKind.Primary, Done: "Time in recorded.")
            });

        AddPage("Field Operations", "Leave", "HR",
            () => Db.Query("SELECT id,tech,fromday AS from_date,today AS to_date,status FROM leaves"),
            new[] {
                new Act("File leave", (i, k) => {
                    var v = Ui.Ask("Leave", "Technician username", "From (yyyy-MM-dd)", "To (yyyy-MM-dd)"); if (v == null) return;
                    if (string.CompareOrdinal(Ui.Date(v[2]), Ui.Date(v[1])) < 0) throw new ArgumentException("To is before From.");
                    Db.Exec("INSERT INTO leaves(tech,fromday,today,status) VALUES(@p0,@p1,@p2,'Filed')", v[0], v[1], v[2]);
                }, BtnKind.Primary, Done: "Leave request filed."),
                new Act("Approve", (i, k) => { Need(Db.Int("SELECT COUNT(*) FROM leaves WHERE id=@p0 AND status='Filed'", i)); leave.Approve(i); },
                    BtnKind.Secondary, "Approve this leave? Affected appointments will be flagged for rescheduling.", "Leave approved.")
            });

        AddPage("Field Operations", "Service Requests", "Service,Technician,Manager",
            () => Db.Query("SELECT id,customer,serial,receipt,complaint,status FROM services"),
            new[] {
                new Act("Create", (i, k) => {
                    var v = Ui.Ask("Service request", "Customer", "Serial number", "Purchase receipt", "Complaint");
                    if (v != null) Db.Exec("INSERT INTO services(customer,serial,receipt,complaint,status) VALUES(@p0,@p1,@p2,@p3,'Open')", v[0], v[1], v[2], v[3]);
                }, BtnKind.Primary, Done: "Service request created."),
                new Act("Update status", (i, k) => {
                    Need(i);
                    var v = Ui.Ask("Status", "Open, In Progress or Closed"); if (v == null) return;
                    if (v[0] is not ("Open" or "In Progress" or "Closed")) throw new ArgumentException("Invalid status.");
                    Db.Exec("UPDATE services SET status=@p0 WHERE id=@p1", v[0], i);
                }, Done: "Service status updated.")
            });

        // Technicians can view the schedule but cannot assign work, so the action is only offered to managers.
        AddPage("Field Operations", "Schedule", "Manager,Technician",
            () => Db.Query("SELECT id,service,tech,start,finish,status FROM appts"),
            role == "Technician" ? Array.Empty<Act>() : new[] {
                new Act("Assign technician", (i, k) => {
                    var v = Ui.Ask("Assign", "Service request ID", "Technician username", "Start (yyyy-MM-dd HH:mm)", "End (yyyy-MM-dd HH:mm)");
                    if (v != null) sched.Assign(Ui.Positive(v[0]), v[1], Ui.Date(v[2], "yyyy-MM-dd HH:mm"), Ui.Date(v[3], "yyyy-MM-dd HH:mm"));
                }, BtnKind.Primary, Done: "Technician assigned.")
            });

        // Interactive prototypes (F-008 to F-011). Sample data only, kept in memory; see Prototypes.cs.
        AddPage("Prototypes", "Quality", "Warehouse,Quality",
            () => Proto.InspectionTable(),
            new[] { new Act("Record inspection", (i, k) => Proto.RecordInspection(), BtnKind.Primary, Done: "Inspection recorded.") },
            Proto.Notice);
        AddPage("Prototypes", "Maintenance", "Manager",
            () => Proto.MaintenanceTable(),
            new[] {
                new Act("Schedule task", (i, k) => Proto.ScheduleTask(), BtnKind.Primary, Done: "Maintenance task scheduled."),
                new Act("Mark completed", (i, k) => Proto.CompleteTask(i), Done: "Task marked completed.")
            },
            Proto.Notice);
        AddPage("Prototypes", "Transfers", "Warehouse,Manager",
            () => Proto.TransferTable(),
            new[] {
                new Act("New transfer", (i, k) => Proto.NewTransfer(), BtnKind.Primary, Done: "Transfer requested."),
                new Act("Release", (i, k) => Proto.Release(i), Done: "Transfer released."),
                new Act("Confirm receipt", (i, k) => Proto.Receive(i), Done: "Receipt confirmed.")
            },
            Proto.Notice);
        AddPage("Prototypes", "Reports", "Manager,Management",
            () => Proto.ReportTable(), null,
            "Counts from the live database and from this session's prototype data. Custom reports and export are not included.");

        // ---- Shell: sidebar | top bar / page area / notification strip ----
        BuildNav();
        shell.Dock = DockStyle.Fill; shell.ColumnCount = 2; shell.RowCount = 3;
        shell.Margin = Padding.Empty; shell.Padding = Padding.Empty; shell.BackColor = Theme.Canvas;
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, SidebarWide));
        shell.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        shell.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        shell.RowStyles.Add(new RowStyle(SizeType.Absolute, 38));
        var sidebar = BuildSidebar();
        shell.Controls.Add(sidebar, 0, 0); shell.SetRowSpan(sidebar, 3);
        shell.Controls.Add(BuildTopBar(), 1, 0);
        content.Dock = DockStyle.Fill; content.BackColor = Theme.Canvas;
        shell.Controls.Add(content, 1, 1);
        toast.Dock = DockStyle.Fill; toast.TextAlign = ContentAlignment.MiddleLeft;
        toast.Padding = new Padding(24, 0, 24, 0); toast.BackColor = Theme.Canvas; toast.ForeColor = Theme.Text;
        shell.Controls.Add(toast, 1, 2);
        toastTimer.Interval = 4000;
        toastTimer.Tick += (s, e) => { toast.Text = ""; toast.BackColor = Theme.Canvas; toastTimer.Stop(); };
        Controls.Add(shell);

        Load += (s, e) => { if (pages.Count > 0) ShowPage(pages[0]); };
    }

    // ---------------- Page construction ----------------

    bool Allowed(string roles) => role == "Admin" || roles == "*" || roles.Split(',').Contains(role);

    PageView AddPage(string group, string title, string roles, Func<DataTable> load,
                     Act[] acts = null, string note = null, Control header = null, bool searchable = true) {
        if (!Allowed(roles)) return null;
        acts ??= Array.Empty<Act>();
        var p = new PageView { Group = group, Title = title, Roles = roles, Load = load };

        var grid = new DataGridView {
            Dock = DockStyle.Fill, ReadOnly = true, AllowUserToAddRows = false, AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false, MultiSelect = false, RowHeadersVisible = false,
            SelectionMode = DataGridViewSelectionMode.FullRowSelect, AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill
        };
        Theme.StyleGrid(grid);
        p.Grid = grid;
        grid.DataBindingComplete += (s, e) => FormatColumns(grid);
        grid.CellFormatting += (s, e) => FormatCell(grid, e);

        var card = Theme.Card();
        card.Dock = DockStyle.Fill;
        p.Empty = new Label { Dock = DockStyle.Fill, TextAlign = ContentAlignment.MiddleCenter, ForeColor = Theme.TextMuted, Visible = false };
        card.Controls.Add(grid); card.Controls.Add(p.Empty);

        p.Count = new Label { Dock = DockStyle.Fill, ForeColor = Theme.TextMuted, Font = Theme.Small, TextAlign = ContentAlignment.MiddleLeft, Padding = new Padding(2, 8, 0, 0) };

        var rows = new List<Control>();
        if (header != null) rows.Add(header);
        if (note != null) rows.Add(Theme.Notice(note));
        if (searchable || acts.Length > 0) rows.Add(Toolbar(p, acts, searchable));
        rows.Add(card);
        rows.Add(p.Count);

        p.Root = new TableLayoutPanel {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = rows.Count, BackColor = Theme.Canvas,
            Padding = new Padding(24, 20, 24, 12), Visible = false
        };
        p.Root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        for (int i = 0; i < rows.Count; i++) {
            p.Root.RowStyles.Add(ReferenceEquals(rows[i], card) ? new RowStyle(SizeType.Percent, 100) : new RowStyle(SizeType.AutoSize));
            p.Root.Controls.Add(rows[i], 0, i);
        }
        if (p.Search != null) p.Search.TextChanged += (s, e) => ApplyFilter(p);
        content.Controls.Add(p.Root);
        pages.Add(p);
        return p;
    }

    FlowLayoutPanel Toolbar(PageView p, Act[] acts, bool searchable) {
        var bar = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Margin = new Padding(0, 0, 0, 12) };
        if (searchable) {
            p.Search = Theme.Input(280);
            p.Search.PlaceholderText = "Search this list";
            p.Search.Margin = new Padding(0, 4, 12, 8);
            bar.Controls.Add(p.Search);
        }
        foreach (var a in acts) {
            var b = Theme.Btn(a.Name, a.Kind);
            b.Click += (s, e) => Run(a, p);
            bar.Controls.Add(b);
        }
        return bar;
    }

    // Dashboard summary cards. Each card appears only for roles that can use its module.
    List<Action> BuildKpis(FlowLayoutPanel host) {
        var updates = new List<Action>();
        var defs = new (string Caption, string Roles, Func<int> Value)[] {
            ("Open sales orders", "Sales,Manager", () => Db.Int("SELECT COUNT(*) FROM orders WHERE archived=0 AND status IN ('Draft','Pending','Reserved')")),
            ("Stock at reorder level", "Warehouse,Sales,Manager", () => Db.Int("SELECT COUNT(*) FROM products WHERE onhand-reserved<=reorder")),
            ("Purchase requests to review", "Procurement,Warehouse", () => Db.Int("SELECT COUNT(*) FROM requests WHERE status='Draft'")),
            ("Leave requests to approve", "HR", () => Db.Int("SELECT COUNT(*) FROM leaves WHERE status='Filed'")),
            ("Open service requests", "Service,Technician,Manager", () => Db.Int("SELECT COUNT(*) FROM services WHERE status<>'Closed'")),
            ("Appointments to reschedule", "Manager,Technician", () => Db.Int("SELECT COUNT(*) FROM appts WHERE status='For Reschedule'")),
            ("Active user accounts", "Admin", () => Db.Int("SELECT COUNT(*) FROM users WHERE active=1")),
            ("Unread notifications", "*", () => role == "Admin"
                ? Db.Int("SELECT COUNT(*) FROM notes WHERE isread=0")
                : Db.Int("SELECT COUNT(*) FROM notes WHERE isread=0 AND role=@p0", role)),
        };
        foreach (var d in defs) {
            if (!Allowed(d.Roles)) continue;
            var value = new Label { Font = Theme.Display, ForeColor = Theme.Text, AutoSize = true, Location = new Point(16, 12) };
            var caption = new Label { Text = d.Caption, Font = Theme.Small, ForeColor = Theme.TextMuted, AutoSize = true, Location = new Point(18, 58) };
            var card = Theme.Card();
            card.Size = new Size(210, 88);
            card.Margin = new Padding(0, 0, 12, 12);
            card.Controls.Add(value); card.Controls.Add(caption);
            host.Controls.Add(card);
            updates.Add(() => value.Text = d.Value().ToString());
        }
        return updates;
    }

    // ---------------- Shell ----------------

    Control BuildTopBar() {
        var bar = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, BackColor = Theme.Surface, Padding = new Padding(24, 0, 20, 0), Margin = Padding.Empty };
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        bar.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        bar.Paint += (s, e) => { using var pen = new Pen(Theme.Border); e.Graphics.DrawLine(pen, 0, bar.Height - 1, bar.Width, bar.Height - 1); };

        crumb.Font = Theme.Small; crumb.ForeColor = Theme.TextMuted; crumb.AutoSize = true;
        heading.Font = Theme.Title; heading.ForeColor = Theme.Text; heading.AutoSize = true;
        var titles = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, Dock = DockStyle.Fill, WrapContents = false, Padding = new Padding(0, 12, 0, 0) };
        titles.Controls.Add(crumb); titles.Controls.Add(heading);

        userLabel.Text = $"{user}  ·  {role}"; userLabel.ForeColor = Theme.TextMuted; userLabel.AutoSize = true; userLabel.Margin = new Padding(0, 8, 16, 0);
        var logout = Theme.Btn("Log out");
        logout.Click += (s, e) => { LoggedOut = true; Close(); };
        var who = new FlowLayoutPanel { FlowDirection = FlowDirection.LeftToRight, AutoSize = true, WrapContents = false, Padding = new Padding(0, 14, 0, 0) };
        who.Controls.Add(userLabel); who.Controls.Add(logout);

        bar.Controls.Add(titles, 0, 0);
        bar.Controls.Add(who, 1, 0);
        return bar;
    }

    Control BuildSidebar() {
        var side = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, BackColor = Theme.Sidebar, Margin = Padding.Empty, Padding = Padding.Empty };
        side.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        side.RowStyles.Add(new RowStyle(SizeType.Absolute, 64));
        side.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        side.RowStyles.Add(new RowStyle(SizeType.Absolute, 48));

        brandLabel.Text = "AgriLink"; brandLabel.Font = Theme.Title; brandLabel.ForeColor = Color.White; brandLabel.AutoSize = true;
        brandLabel.Location = new Point(20, 18);
        var brand = new Panel { Dock = DockStyle.Fill, BackColor = Theme.Sidebar };
        brand.Controls.Add(brandLabel);

        navFlow.Dock = DockStyle.Fill; navFlow.FlowDirection = FlowDirection.TopDown; navFlow.WrapContents = false;
        navFlow.AutoScroll = true; navFlow.BackColor = Theme.Sidebar; navFlow.Padding = new Padding(10, 0, 10, 8);
        navFlow.Resize += (s, e) => SizeNavItems();

        collapseBtn.Text = "«   Collapse"; collapseBtn.Dock = DockStyle.Fill; collapseBtn.FlatStyle = FlatStyle.Flat;
        collapseBtn.ForeColor = Theme.SidebarText; collapseBtn.BackColor = Theme.Sidebar; collapseBtn.Font = Theme.Body;
        collapseBtn.TextAlign = ContentAlignment.MiddleLeft; collapseBtn.Padding = new Padding(20, 0, 0, 0);
        collapseBtn.Cursor = Cursors.Hand; collapseBtn.TabStop = false;
        collapseBtn.FlatAppearance.BorderSize = 0; collapseBtn.FlatAppearance.MouseOverBackColor = Theme.SidebarHover;
        collapseBtn.Click += (s, e) => ToggleSidebar();

        side.Controls.Add(brand, 0, 0);
        side.Controls.Add(navFlow, 0, 1);
        side.Controls.Add(collapseBtn, 0, 2);
        return side;
    }

    void BuildNav() {
        string lastGroup = null;
        foreach (var p in pages) {
            if (p.Group != lastGroup) {
                var cap = new Label {
                    Text = p.Group.ToUpperInvariant(), Font = Theme.Caption, ForeColor = Theme.SidebarCaption,
                    Height = 30, TextAlign = ContentAlignment.BottomLeft, Padding = new Padding(8, 0, 0, 4), Margin = new Padding(0, 6, 0, 0)
                };
                navFlow.Controls.Add(cap); navCaptions.Add(cap); lastGroup = p.Group;
            }
            var b = new Button {
                Text = p.Title, Tag = p, Height = 38, FlatStyle = FlatStyle.Flat, TextAlign = ContentAlignment.MiddleLeft,
                Padding = new Padding(14, 0, 0, 0), Margin = new Padding(0, 0, 0, 2), Font = Theme.Body,
                ForeColor = Theme.SidebarText, BackColor = Theme.Sidebar, Cursor = Cursors.Hand, TabStop = false
            };
            b.FlatAppearance.BorderSize = 0;
            b.FlatAppearance.MouseOverBackColor = Theme.SidebarHover; b.FlatAppearance.MouseDownBackColor = Theme.SidebarHover;
            b.Click += (s, e) => ShowPage(p);
            tips.SetToolTip(b, p.Title);
            navFlow.Controls.Add(b); navButtons.Add(b); p.NavButton = b;
        }
        SizeNavItems();
    }

    void SizeNavItems() {
        int w = Math.Max(40, navFlow.ClientSize.Width - navFlow.Padding.Horizontal);
        foreach (Control c in navFlow.Controls) c.Width = w;
    }

    void ToggleSidebar() {
        collapsed = !collapsed;
        shell.ColumnStyles[0].Width = collapsed ? SidebarNarrow : SidebarWide;
        brandLabel.Text = collapsed ? "AL" : "AgriLink";
        collapseBtn.Text = collapsed ? "»" : "«   Collapse";
        collapseBtn.TextAlign = collapsed ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft;
        collapseBtn.Padding = collapsed ? Padding.Empty : new Padding(20, 0, 0, 0);
        foreach (var c in navCaptions) c.Visible = !collapsed;
        foreach (var p in pages) {
            p.NavButton.Text = collapsed ? Initials(p.Title) : p.Title;
            p.NavButton.TextAlign = collapsed ? ContentAlignment.MiddleCenter : ContentAlignment.MiddleLeft;
            p.NavButton.Padding = collapsed ? Padding.Empty : new Padding(14, 0, 0, 0);
        }
        SizeNavItems();
    }

    static string Initials(string title) => string.Concat(title.Split(' ').Take(2).Select(w => char.ToUpperInvariant(w[0])));

    void ShowPage(PageView p) {
        if (current != null) current.Root.Visible = false;
        current = p;
        p.Root.Visible = true;
        crumb.Text = $"AgriLink  ›  {p.Group}  ›  {p.Title}";
        heading.Text = p.Title;
        foreach (var b in navButtons) {
            bool on = ReferenceEquals(b.Tag, p);
            b.BackColor = on ? Theme.SidebarHover : Theme.Sidebar;
            b.ForeColor = on ? Color.White : Theme.SidebarText;
            b.Font = on ? Theme.Semibold : Theme.Body;
        }
        Reload(p);
    }

    // ---------------- Data and actions ----------------

    void Reload(PageView p) {
        try {
            p.Data = p.Load();
            p.Grid.DataSource = p.Data;
            ApplyFilter(p);
            foreach (var update in p.AfterLoad) update();
        } catch (Exception ex) { ShowToast(ex.Message, true); }
    }

    void RefreshAll() { foreach (var p in pages) Reload(p); }

    // Search is case-insensitive and matches any column. Wildcard and quote characters are stripped
    // so user text can never change the filter expression.
    void ApplyFilter(PageView p) {
        if (p.Data == null) return;
        var text = p.Search?.Text.Trim() ?? "";
        p.Data.DefaultView.RowFilter = BuildFilter(p.Data, text);
        int n = p.Data.DefaultView.Count;
        p.Count.Text = $"{n} record{(n == 1 ? "" : "s")}" + (text.Length > 0 ? $" matching \"{text}\"" : "");
        p.Empty.Text = text.Length > 0 ? "No records match your search." : "No records yet.";
        p.Empty.Visible = n == 0;
        p.Grid.Visible = n > 0;
    }

    static string BuildFilter(DataTable t, string text) {
        var safe = new string(text.Where(c => char.IsLetterOrDigit(c) || c is ' ' or '-' or '.' or '_').ToArray());
        if (safe.Length == 0) return "";
        return string.Join(" OR ", t.Columns.Cast<DataColumn>()
            .Select(c => $"Convert([{c.ColumnName}], 'System.String') LIKE '*{safe}*'"));
    }

    void Run(Act a, PageView p) {
        var key = p.Grid.CurrentRow?.Cells[0].Value?.ToString() ?? "";
        if (a.Confirm != null) {
            if (key == "") { ShowToast("Select a record first.", true); return; }
            if (!Theme.Confirm(a.Confirm)) return;
        }
        Cursor = Cursors.WaitCursor;
        try {
            a.Run(int.TryParse(key, out var id) ? id : 0, key);
            ShowToast(a.Done ?? "Saved.", false);
        } catch (Exception ex) {
            ShowToast(ex.Message, true);
        } finally {
            Cursor = Cursors.Default;
        }
        RefreshAll();
    }

    void ShowToast(string text, bool error) {
        toast.Text = text;
        toast.BackColor = error ? Theme.DangerSoft : Theme.PrimarySoft;
        toast.ForeColor = error ? Theme.Danger : Theme.PrimaryDark;
        toastTimer.Stop(); toastTimer.Start();
    }

    // ---------------- Grid presentation ----------------

    static string Pretty(string field) {
        if (field.Length == 0) return field;
        return Headers.TryGetValue(field, out var h) ? h : char.ToUpperInvariant(field[0]) + field[1..].Replace('_', ' ');
    }

    static void FormatColumns(DataGridView g) {
        foreach (DataGridViewColumn c in g.Columns) {
            c.HeaderText = Pretty(c.DataPropertyName);
            if (NumericFields.Contains(c.DataPropertyName)) {
                c.DefaultCellStyle.Alignment = DataGridViewContentAlignment.MiddleRight;
                c.HeaderCell.Style.Alignment = DataGridViewContentAlignment.MiddleRight;
            }
        }
    }

    static void FormatCell(DataGridView g, DataGridViewCellFormattingEventArgs e) {
        if (e.RowIndex < 0 || e.Value == null) return;
        var field = g.Columns[e.ColumnIndex].DataPropertyName;
        if (field == "status" && !g.Rows[e.RowIndex].Selected) {
            var (back, fore) = Theme.Badge(e.Value.ToString());
            e.CellStyle.BackColor = back;
            e.CellStyle.ForeColor = fore;
            e.CellStyle.Font = Theme.Semibold;
        }
    }

    // ---------------- Business helpers (unchanged rules) ----------------

    static void AddUser() {
        var v = Ui.Ask("New user", "Username", "Password*", "Role (Admin, Sales, Warehouse, Procurement, Manager, HR, Technician, Service)");
        if (v == null) return;
        if (Db.Int("SELECT COUNT(*) FROM users WHERE username=@p0", v[0]) > 0) throw new ArgumentException("Username already exists.");
        if (!"Admin,Sales,Warehouse,Procurement,Manager,HR,Technician,Service,Quality,Management".Split(',').Contains(v[2])) throw new ArgumentException("Unknown role.");
        if (v[1].Length < 8) throw new ArgumentException("Password must be at least 8 characters.");
        Db.AddUser(v[0], v[1], v[2]);
    }

    static void Order(int id) {
        var v = Ui.Ask(id == 0 ? "New order" : "Edit order " + id, "Customer", "Product code (P-001)", "Quantity", "Required date (yyyy-MM-dd)"); if (v == null) return;
        int q = Ui.Positive(v[2]); Ui.Date(v[3]);
        if (Db.Int("SELECT COUNT(*) FROM products WHERE code=@p0", v[1]) == 0) throw new ArgumentException("Unknown product.");
        if (id == 0) Db.Exec("INSERT INTO orders(customer,product,qty,required,status) VALUES(@p0,@p1,@p2,@p3,'Draft')", v[0], v[1], q, v[3]);
        else Need(Db.Exec("UPDATE orders SET customer=@p0,product=@p1,qty=@p2,required=@p3 WHERE id=@p4 AND status IN ('Draft','Pending')", v[0], v[1], q, v[3], id));
    }

    static void Need(int rows) { if (rows == 0) throw new InvalidOperationException("Not allowed: select a record with a valid status."); }

    // FR-18 / BR-09: only a Procurement Officer may change a Draft request. Checked here as well as in the UI.
    void Decide(int id, string status) {
        if (role != "Procurement") throw new InvalidOperationException("Only a Procurement Officer can approve or reject requests.");
        Need(Db.Exec("UPDATE requests SET status=@p0 WHERE id=@p1 AND status='Draft'", status, id));
    }
}
