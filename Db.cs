using System.Data;
using System.Security.Cryptography;
using Microsoft.Data.Sqlite;
namespace AgriLink;

static class Db {
    static SqliteConnection con; static SqliteTransaction tx;
    static SqliteCommand Cmd(string sql, object[] a) {
        var c = con.CreateCommand(); c.CommandText = sql; c.Transaction = tx;
        for (int i = 0; i < a.Length; i++) c.Parameters.AddWithValue("@p" + i, a[i]);
        return c;
    }
    public static int Exec(string sql, params object[] a) => Cmd(sql, a).ExecuteNonQuery();
    public static object One(string sql, params object[] a) => Cmd(sql, a).ExecuteScalar();
    public static int Int(string sql, params object[] a) => Convert.ToInt32(One(sql, a) ?? 0);
    public static DataTable Query(string sql, params object[] a) {
        var t = new DataTable(); using var r = Cmd(sql, a).ExecuteReader();
        for (int i = 0; i < r.FieldCount; i++) t.Columns.Add(r.GetName(i), typeof(object));
        while (r.Read()) { var v = new object[r.FieldCount]; r.GetValues(v); t.Rows.Add(v); }
        return t;
    }
    public static void Tx(Action work) {
        using (tx = con.BeginTransaction()) { try { work(); tx.Commit(); } finally { } }
        tx = null;
    }
    static string Hash(string pw, byte[] salt) =>
        Convert.ToBase64String(Rfc2898DeriveBytes.Pbkdf2(pw, salt, 100000, HashAlgorithmName.SHA256, 32));
    public static void AddUser(string user, string pw, string role) {
        var salt = RandomNumberGenerator.GetBytes(16);
        Exec("INSERT INTO users VALUES(@p0,@p1,@p2,@p3,1)", user, Convert.ToBase64String(salt), Hash(pw, salt), role);
    }
    public static string Login(string user, string pw) {
        var t = Query("SELECT salt,hash,role FROM users WHERE username=@p0 AND active=1", user);
        if (t.Rows.Count == 0) return null;
        var r = t.Rows[0];
        return Hash(pw, Convert.FromBase64String((string)r[0])) == (string)r[1] ? (string)r[2] : null;
    }
    public static void Init() {
        con = new SqliteConnection("Data Source=" + Path.Combine(AppContext.BaseDirectory, "agrilink.db")); con.Open();
        Exec(@"CREATE TABLE IF NOT EXISTS users(username TEXT PRIMARY KEY,salt TEXT,hash TEXT,role TEXT,active INT);
        CREATE TABLE IF NOT EXISTS products(code TEXT PRIMARY KEY,name TEXT,onhand INT,reserved INT,reorder INT,target INT);
        CREATE TABLE IF NOT EXISTS orders(id INTEGER PRIMARY KEY,customer TEXT,product TEXT,qty INT,required TEXT,status TEXT,archived INT DEFAULT 0);
        CREATE TABLE IF NOT EXISTS requests(id INTEGER PRIMARY KEY,product TEXT,qty INT,status TEXT);
        CREATE TABLE IF NOT EXISTS attendance(username TEXT,day TEXT,timein TEXT,status TEXT,PRIMARY KEY(username,day));
        CREATE TABLE IF NOT EXISTS leaves(id INTEGER PRIMARY KEY,tech TEXT,fromday TEXT,today TEXT,status TEXT);
        CREATE TABLE IF NOT EXISTS services(id INTEGER PRIMARY KEY,customer TEXT,serial TEXT,receipt TEXT,complaint TEXT,status TEXT);
        CREATE TABLE IF NOT EXISTS appts(id INTEGER PRIMARY KEY,service INT,tech TEXT,start TEXT,finish TEXT,status TEXT);
        CREATE TABLE IF NOT EXISTS notes(id INTEGER PRIMARY KEY,role TEXT,message TEXT,isread INT DEFAULT 0);");
        if (Int("SELECT COUNT(*) FROM users") > 0) return;
        foreach (var (u, role) in new[] { ("admin","Admin"),("sales01","Sales"),("wh01","Warehouse"),("po01","Procurement"),("bm01","Manager"),("hr01","HR"),("tech01","Technician"),("tech02","Technician"),("cs01","Service"),("qi01","Quality") })
            AddUser(u, "Test@1234", role);
        Exec("INSERT INTO products VALUES('P-001','Complete Fertilizer 50kg',100,0,30,150)");
    }
}
