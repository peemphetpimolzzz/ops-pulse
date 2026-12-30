using Microsoft.Data.Sqlite;
using OpsPulse.Api.Models;

namespace OpsPulse.Api.Data;

public sealed class SqliteDatabase
{
    private readonly string _connectionString;
    private readonly SemaphoreSlim _writeLock = new(1, 1);

    public SqliteDatabase(string dbPath)
    {
        var fullPath = Path.GetFullPath(dbPath);
        var dir = Path.GetDirectoryName(fullPath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = fullPath,
            Mode = SqliteOpenMode.ReadWriteCreate,
            Cache = SqliteCacheMode.Shared
        }.ToString();
    }

    public SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        using var pragma = conn.CreateCommand();
        pragma.CommandText = "PRAGMA journal_mode=WAL; PRAGMA foreign_keys=ON; PRAGMA busy_timeout=5000;";
        pragma.ExecuteNonQuery();
        return conn;
    }

    public void InitializeAndSeed()
    {
        using var conn = OpenConnection();
        using var ddl = conn.CreateCommand();
        ddl.CommandText = """
            CREATE TABLE IF NOT EXISTS users (
                id TEXT PRIMARY KEY,
                display_name TEXT NOT NULL,
                email TEXT NOT NULL UNIQUE,
                role TEXT NOT NULL,
                department TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS issue_tickets (
                id TEXT PRIMARY KEY,
                code TEXT NOT NULL UNIQUE,
                title TEXT NOT NULL,
                description TEXT NOT NULL,
                category TEXT NOT NULL,
                priority TEXT NOT NULL,
                status TEXT NOT NULL,
                department TEXT NOT NULL,
                reporter_id TEXT NOT NULL REFERENCES users(id),
                assignee_id TEXT REFERENCES users(id),
                created_at TEXT NOT NULL,
                updated_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS ticket_comments (
                id TEXT PRIMARY KEY,
                ticket_id TEXT NOT NULL REFERENCES issue_tickets(id) ON DELETE CASCADE,
                author_id TEXT NOT NULL REFERENCES users(id),
                body TEXT NOT NULL,
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS daily_reports (
                id TEXT PRIMARY KEY,
                report_date TEXT NOT NULL,
                shift TEXT NOT NULL,
                department TEXT NOT NULL,
                summary TEXT NOT NULL,
                blockers TEXT NOT NULL,
                author_id TEXT NOT NULL REFERENCES users(id),
                created_at TEXT NOT NULL
            );

            CREATE TABLE IF NOT EXISTS audit_logs (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                actor_id TEXT NOT NULL,
                actor_role TEXT NOT NULL,
                action TEXT NOT NULL,
                entity_type TEXT NOT NULL,
                entity_id TEXT NOT NULL,
                details TEXT NOT NULL,
                ip_hash TEXT NOT NULL,
                created_at TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_tickets_status ON issue_tickets(status);
            CREATE INDEX IF NOT EXISTS idx_audit_created ON audit_logs(created_at DESC);
            """;
        ddl.ExecuteNonQuery();

        using var countCmd = conn.CreateCommand();
        countCmd.CommandText = "SELECT COUNT(1) FROM users";
        var count = Convert.ToInt64(countCmd.ExecuteScalar());
        if (count > 0) return;

        var now = DateTimeOffset.UtcNow;
        var today = now.ToString("yyyy-MM-dd");
        using var tx = conn.BeginTransaction();

        Exec(conn, tx,
            "INSERT INTO users (id, display_name, email, role, department) VALUES ($id,$n,$e,$r,$d)",
            ("$id", "u-admin"), ("$n", "Narin K."), ("$e", "admin@opspulse.demo"), ("$r", Roles.Admin), ("$d", "Platform & Security"));
        Exec(conn, tx,
            "INSERT INTO users (id, display_name, email, role, department) VALUES ($id,$n,$e,$r,$d)",
            ("$id", "u-manager"), ("$n", "Suda T."), ("$e", "manager@opspulse.demo"), ("$r", Roles.Manager), ("$d", "Operations"));
        Exec(conn, tx,
            "INSERT INTO users (id, display_name, email, role, department) VALUES ($id,$n,$e,$r,$d)",
            ("$id", "u-staff"), ("$n", "Aran P."), ("$e", "staff@opspulse.demo"), ("$r", Roles.Staff), ("$d", "Field Operations"));

        Exec(conn, tx,
            """
            INSERT INTO issue_tickets (id, code, title, description, category, priority, status, department, reporter_id, assignee_id, created_at, updated_at)
            VALUES ($id,$code,$t,$desc,$cat,$pri,$st,$dep,$rep,$asg,$ca,$ua)
            """,
            ("$id", "t-1001"), ("$code", "OPS-1001"),
            ("$t", "UPS battery alert in Building B server room"),
            ("$desc", "UPS unit reported 24% battery capacity degradation during weekly self-test."),
            ("$cat", "Infrastructure"), ("$pri", TicketPriorities.Critical), ("$st", TicketStatuses.InProgress),
            ("$dep", "Platform & Security"), ("$rep", "u-staff"), ("$asg", "u-admin"),
            ("$ca", now.AddHours(-18).ToString("O")), ("$ua", now.AddHours(-4).ToString("O")));

        Exec(conn, tx,
            """
            INSERT INTO issue_tickets (id, code, title, description, category, priority, status, department, reporter_id, assignee_id, created_at, updated_at)
            VALUES ($id,$code,$t,$desc,$cat,$pri,$st,$dep,$rep,$asg,$ca,$ua)
            """,
            ("$id", "t-1002"), ("$code", "OPS-1002"),
            ("$t", "Quarterly RBAC access review for contractor accounts"),
            ("$desc", "Verify active roles and revoke expired temporary accounts before month-end."),
            ("$cat", "Security"), ("$pri", TicketPriorities.High), ("$st", TicketStatuses.Open),
            ("$dep", "Platform & Security"), ("$rep", "u-manager"), ("$asg", "u-manager"),
            ("$ca", now.AddDays(-2).ToString("O")), ("$ua", now.AddDays(-2).ToString("O")));

        Exec(conn, tx,
            """
            INSERT INTO issue_tickets (id, code, title, description, category, priority, status, department, reporter_id, assignee_id, created_at, updated_at)
            VALUES ($id,$code,$t,$desc,$cat,$pri,$st,$dep,$rep,$asg,$ca,$ua)
            """,
            ("$id", "t-1003"), ("$code", "OPS-1003"),
            ("$t", "Update onboarding checklist for hybrid staff"),
            ("$desc", "Add SSO hardware key setup and VPN quick-reference steps."),
            ("$cat", "HR & Comms"), ("$pri", TicketPriorities.Medium), ("$st", TicketStatuses.Resolved),
            ("$dep", "Operations"), ("$rep", "u-staff"), ("$asg", "u-manager"),
            ("$ca", now.AddDays(-5).ToString("O")), ("$ua", now.AddDays(-1).ToString("O")));

        Exec(conn, tx,
            """
            INSERT INTO daily_reports (id, report_date, shift, department, summary, blockers, author_id, created_at)
            VALUES ($id,$rd,$sh,$dep,$sum,$blk,$au,$ca)
            """,
            ("$id", "r-2001"), ("$rd", today), ("$sh", "Morning"), ("$dep", "Field Operations"),
            ("$sum", "Completed routine inspection across Zones A–C; all backup generators passed standby test."),
            ("$blk", "Awaiting vendor quote for Building B UPS battery replacement (OPS-1001)."),
            ("$au", "u-staff"), ("$ca", now.AddHours(-2).ToString("O")));

        Exec(conn, tx,
            """
            INSERT INTO audit_logs (actor_id, actor_role, action, entity_type, entity_id, details, ip_hash, created_at)
            VALUES ('system', 'Admin', 'seed_initialized', 'System', 'bootstrap', 'Seeded demo users, tickets, and daily report.', 'local', $ca)
            """,
            ("$ca", now.ToString("O")));

        tx.Commit();
    }

    public bool Ping()
    {
        try
        {
            using var conn = OpenConnection();
            using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1";
            return Convert.ToInt32(cmd.ExecuteScalar()) == 1;
        }
        catch
        {
            return false;
        }
    }

    public async Task<T> WithWriteLockAsync<T>(Func<SqliteConnection, T> work)
    {
        await _writeLock.WaitAsync();
        try
        {
            using var conn = OpenConnection();
            return work(conn);
        }
        finally
        {
            _writeLock.Release();
        }
    }

    public static void Exec(SqliteConnection conn, SqliteTransaction? tx, string sql, params (string Key, object? Value)[] parameters)
    {
        using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = sql;
        foreach (var (key, value) in parameters)
        {
            cmd.Parameters.AddWithValue(key, value ?? DBNull.Value);
        }
        cmd.ExecuteNonQuery();
    }

    public static void WriteAudit(
        SqliteConnection conn,
        string actorId,
        string actorRole,
        string action,
        string entityType,
        string entityId,
        string details,
        string ipHash)
    {
        Exec(conn, null,
            """
            INSERT INTO audit_logs (actor_id, actor_role, action, entity_type, entity_id, details, ip_hash, created_at)
            VALUES ($actor,$role,$action,$etype,$eid,$details,$ip,$ca)
            """,
            ("$actor", actorId),
            ("$role", actorRole),
            ("$action", action),
            ("$etype", entityType),
            ("$eid", entityId),
            ("$details", details),
            ("$ip", ipHash),
            ("$ca", DateTimeOffset.UtcNow.ToString("O")));
    }

    public List<UserDto> GetUsers()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, display_name, email, role, department FROM users ORDER BY id";
        using var reader = cmd.ExecuteReader();
        var list = new List<UserDto>();
        while (reader.Read())
        {
            list.Add(new UserDto(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4)));
        }
        return list;
    }

    public UserDto? GetUserByRole(string role)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, display_name, email, role, department FROM users WHERE role = $r ORDER BY id LIMIT 1";
        cmd.Parameters.AddWithValue("$r", role);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new UserDto(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4))
            : null;
    }

    public UserDto? GetUserById(string id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT id, display_name, email, role, department FROM users WHERE id = $id LIMIT 1";
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new UserDto(reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3), reader.GetString(4))
            : null;
    }

    public List<TicketDto> GetTickets(string? status = null, string? priority = null, string? category = null)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        var clauses = new List<string>();
        if (!string.IsNullOrWhiteSpace(status))
        {
            clauses.Add("t.status = $status");
            cmd.Parameters.AddWithValue("$status", status);
        }
        if (!string.IsNullOrWhiteSpace(priority))
        {
            clauses.Add("t.priority = $priority");
            cmd.Parameters.AddWithValue("$priority", priority);
        }
        if (!string.IsNullOrWhiteSpace(category))
        {
            clauses.Add("t.category = $category");
            cmd.Parameters.AddWithValue("$category", category);
        }
        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : "";
        cmd.CommandText = $"""
            SELECT t.id, t.code, t.title, t.description, t.category, t.priority, t.status,
                   t.department, t.reporter_id, r.display_name, t.assignee_id, a.display_name,
                   t.created_at, t.updated_at
            FROM issue_tickets t
            JOIN users r ON r.id = t.reporter_id
            LEFT JOIN users a ON a.id = t.assignee_id
            {where}
            ORDER BY t.updated_at DESC
            """;
        using var reader = cmd.ExecuteReader();
        var list = new List<TicketDto>();
        while (reader.Read())
        {
            list.Add(new TicketDto(
                reader.GetString(0),
                reader.GetString(1),
                reader.GetString(2),
                reader.GetString(3),
                reader.GetString(4),
                reader.GetString(5),
                reader.GetString(6),
                reader.GetString(7),
                reader.GetString(8),
                reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.GetString(12),
                reader.GetString(13)));
        }
        return list;
    }

    public TicketDto? GetTicketById(string id)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT t.id, t.code, t.title, t.description, t.category, t.priority, t.status,
                   t.department, t.reporter_id, r.display_name, t.assignee_id, a.display_name,
                   t.created_at, t.updated_at
            FROM issue_tickets t
            JOIN users r ON r.id = t.reporter_id
            LEFT JOIN users a ON a.id = t.assignee_id
            WHERE t.id = $id
            """;
        cmd.Parameters.AddWithValue("$id", id);
        using var reader = cmd.ExecuteReader();
        return reader.Read()
            ? new TicketDto(
                reader.GetString(0), reader.GetString(1), reader.GetString(2), reader.GetString(3),
                reader.GetString(4), reader.GetString(5), reader.GetString(6), reader.GetString(7),
                reader.GetString(8), reader.GetString(9),
                reader.IsDBNull(10) ? null : reader.GetString(10),
                reader.IsDBNull(11) ? null : reader.GetString(11),
                reader.GetString(12), reader.GetString(13))
            : null;
    }

    public List<CommentDto> GetComments(string ticketId)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT c.id, c.ticket_id, c.author_id, u.display_name, u.role, c.body, c.created_at
            FROM ticket_comments c
            JOIN users u ON u.id = c.author_id
            WHERE c.ticket_id = $tid
            ORDER BY c.created_at ASC
            """;
        cmd.Parameters.AddWithValue("$tid", ticketId);
        using var reader = cmd.ExecuteReader();
        var list = new List<CommentDto>();
        while (reader.Read())
        {
            list.Add(new CommentDto(
                reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetString(5), reader.GetString(6)));
        }
        return list;
    }

    public List<DailyReportDto> GetDailyReports()
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT d.id, d.report_date, d.shift, d.department, d.summary, d.blockers,
                   d.author_id, u.display_name, d.created_at
            FROM daily_reports d
            JOIN users u ON u.id = d.author_id
            ORDER BY d.report_date DESC, d.created_at DESC
            """;
        using var reader = cmd.ExecuteReader();
        var list = new List<DailyReportDto>();
        while (reader.Read())
        {
            list.Add(new DailyReportDto(
                reader.GetString(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetString(5),
                reader.GetString(6), reader.GetString(7), reader.GetString(8)));
        }
        return list;
    }

    public List<AuditLogDto> GetAuditLogs(int limit = 100)
    {
        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            SELECT id, actor_id, actor_role, action, entity_type, entity_id, details, ip_hash, created_at
            FROM audit_logs
            ORDER BY id DESC
            LIMIT $lim
            """;
        cmd.Parameters.AddWithValue("$lim", Math.Clamp(limit, 1, 500));
        using var reader = cmd.ExecuteReader();
        var list = new List<AuditLogDto>();
        while (reader.Read())
        {
            list.Add(new AuditLogDto(
                reader.GetInt64(0), reader.GetString(1), reader.GetString(2),
                reader.GetString(3), reader.GetString(4), reader.GetString(5),
                reader.GetString(6), reader.GetString(7), reader.GetString(8)));
        }
        return list;
    }

    public DashboardSummaryDto GetSummary()
    {
        var tickets = GetTickets();
        var open = tickets.Count(t => t.Status == TicketStatuses.Open);
        var inProg = tickets.Count(t => t.Status == TicketStatuses.InProgress);
        var resolved = tickets.Count(t => t.Status is TicketStatuses.Resolved or TicketStatuses.Closed);
        var criticalOpen = tickets.Count(t =>
            t.Priority == TicketPriorities.Critical &&
            t.Status is TicketStatuses.Open or TicketStatuses.InProgress);
        var reports = GetDailyReports().Count;
        var rate = tickets.Count == 0 ? 0.0 : Math.Round(resolved * 100.0 / tickets.Count, 1);
        return new DashboardSummaryDto(open, inProg, resolved, criticalOpen, tickets.Count, reports, rate);
    }
}
