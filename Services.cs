namespace AgriLink;

public record OrderSubmittedEventArgs(int OrderId);
public record ReorderEventArgs(string Product);
public record LeaveApprovedEventArgs(string Tech, string From, string To);

static class Notify { public static void Send(string role, string msg) => Db.Exec("INSERT INTO notes(role,message) VALUES(@p0,@p1)", role, msg); }

class SalesOrderService {
    public event EventHandler<OrderSubmittedEventArgs> OrderSubmitted;   // EV-01
    public void Submit(int id) => Db.Tx(() => OrderSubmitted?.Invoke(this, new(id)));
}
class InventoryService {
    public event EventHandler<ReorderEventArgs> ReorderLevelReached;     // EV-02
    public void OnOrderSubmitted(object s, OrderSubmittedEventArgs e) {
        var o = Db.Query("SELECT product,qty,status FROM orders WHERE id=@p0", e.OrderId).Rows[0];
        if ((string)o[2] is not ("Draft" or "Pending")) throw new InvalidOperationException("Only Draft or Pending orders can be submitted.");
        string p = (string)o[0]; int q = Convert.ToInt32(o[1]);
        bool ok = Db.Exec("UPDATE products SET reserved=reserved+@p0 WHERE code=@p1 AND onhand-reserved>=@p0", q, p) == 1;
        Db.Exec("UPDATE orders SET status=@p0 WHERE id=@p1", ok ? "Reserved" : "Pending", e.OrderId);
        Notify.Send("Sales", $"Order {e.OrderId}: " + (ok ? "stock reserved" : "insufficient stock, Pending"));
        if (ok && Db.Int("SELECT onhand-reserved<=reorder FROM products WHERE code=@p0", p) == 1)
            ReorderLevelReached?.Invoke(this, new(p));
    }
}
class ProcurementService {
    public void OnReorderLevelReached(object s, ReorderEventArgs e) {
        if (Db.Int("SELECT COUNT(*) FROM requests WHERE product=@p0 AND status IN ('Draft','Approved')", e.Product) > 0) return;
        Db.Exec("INSERT INTO requests(product,qty,status) SELECT code,target-(onhand-reserved),'Draft' FROM products WHERE code=@p0", e.Product);
        Notify.Send("Procurement", $"Draft purchase request created for {e.Product}");
    }
}
class LeaveService {
    public event EventHandler<LeaveApprovedEventArgs> LeaveApproved;     // EV-03
    public void Approve(int id) => Db.Tx(() => {
        var l = Db.Query("SELECT tech,fromday,today FROM leaves WHERE id=@p0", id).Rows[0];
        Db.Exec("UPDATE leaves SET status='Approved' WHERE id=@p0", id);
        LeaveApproved?.Invoke(this, new((string)l[0], (string)l[1], (string)l[2]));
    });
}
class SchedulingService {
    public void OnLeaveApproved(object s, LeaveApprovedEventArgs e) {
        int n = Db.Exec("UPDATE appts SET status='For Reschedule' WHERE tech=@p0 AND status='Scheduled' AND substr(start,1,10) BETWEEN @p1 AND @p2", e.Tech, e.From, e.To);
        if (n > 0) Notify.Send("Manager", $"{n} appointment(s) of {e.Tech} need rescheduling");
    }
    public void Assign(int service, string tech, string start, string end) {
        if (Db.Int("SELECT COUNT(*) FROM users WHERE username=@p0 AND role='Technician' AND active=1", tech) == 0) throw new ArgumentException("Unknown technician.");
        if (Db.Int("SELECT COUNT(*) FROM services WHERE id=@p0 AND status<>'Closed'", service) == 0) throw new ArgumentException("No open service request with that ID.");
        if (string.CompareOrdinal(end, start) <= 0) throw new ArgumentException("End must be after start.");
        if (Db.Int("SELECT COUNT(*) FROM leaves WHERE tech=@p0 AND status='Approved' AND substr(@p1,1,10) BETWEEN fromday AND today", tech, start) > 0) throw new InvalidOperationException("Technician is on approved leave.");
        if (Db.Int("SELECT COUNT(*) FROM appts WHERE tech=@p0 AND status='Scheduled' AND start<@p2 AND finish>@p1", tech, start, end) > 0) throw new InvalidOperationException("Overlapping appointment.");
        Db.Exec("INSERT INTO appts(service,tech,start,finish,status) VALUES(@p0,@p1,@p2,@p3,'Scheduled')", service, tech, start, end);
        Notify.Send("Technician", $"{tech}: new appointment {start}");
    }
}
