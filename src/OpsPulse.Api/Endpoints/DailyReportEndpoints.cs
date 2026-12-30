using System.Security.Claims;
using System.Text;
using OpsPulse.Api.Data;
using OpsPulse.Api.Models;
using OpsPulse.Api.Security;

namespace OpsPulse.Api.Endpoints;

public static class DailyReportEndpoints
{
    private static readonly HashSet<string> AllowedShifts = new(StringComparer.OrdinalIgnoreCase)
    {
        "Morning", "Afternoon", "Night"
    };

    public static void MapDailyReportEndpoints(this WebApplication app)
    {
        app.MapGet("/api/reports", (SqliteDatabase db) => Results.Ok(db.GetDailyReports()))
            .RequireAuthorization();

        app.MapPost("/api/reports", async (
            CreateDailyReportRequest req,
            HttpContext ctx,
            ClaimsPrincipal principal,
            SqliteDatabase db,
            SessionTokenService tokens) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (!DateOnly.TryParse(req.ReportDate, out var parsedDate))
                errors["reportDate"] = ["reportDate must be a valid YYYY-MM-DD date."];
            if (string.IsNullOrWhiteSpace(req.Shift) || !AllowedShifts.Contains(req.Shift.Trim()))
                errors["shift"] = ["Shift must be one of: Morning, Afternoon, Night."];
            if (string.IsNullOrWhiteSpace(req.Department) || req.Department.Trim().Length > 80)
                errors["department"] = ["Department is required (max 80 characters)."];
            if (string.IsNullOrWhiteSpace(req.Summary) || req.Summary.Trim().Length > 2000)
                errors["summary"] = ["Summary is required (max 2000 characters)."];
            if ((req.Blockers?.Length ?? 0) > 1000)
                errors["blockers"] = ["Blockers must be 1000 characters or fewer."];
            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var actorId = principal.GetUserId();
            var actorRole = principal.GetRole();
            var ipHash = tokens.HashIp(ctx.Connection.RemoteIpAddress?.ToString());
            var now = DateTimeOffset.UtcNow.ToString("O");
            var reportId = $"r-{Guid.NewGuid():N}"[..12];
            var normalizedShift = AllowedShifts.First(s => s.Equals(req.Shift.Trim(), StringComparison.OrdinalIgnoreCase));

            await db.WithWriteLockAsync(conn =>
            {
                SqliteDatabase.Exec(conn, null,
                    """
                    INSERT INTO daily_reports (id, report_date, shift, department, summary, blockers, author_id, created_at)
                    VALUES ($id,$rd,$sh,$dep,$sum,$blk,$au,$ca)
                    """,
                    ("$id", reportId), ("$rd", parsedDate.ToString("yyyy-MM-dd")), ("$sh", normalizedShift),
                    ("$dep", req.Department.Trim()), ("$sum", req.Summary.Trim()),
                    ("$blk", (req.Blockers ?? "").Trim()), ("$au", actorId), ("$ca", now));
                SqliteDatabase.WriteAudit(conn, actorId, actorRole, "daily_report_created", "DailyReport", reportId,
                    $"Submitted {normalizedShift} shift report for {req.Department.Trim()}", ipHash);
                return true;
            });

            var dto = new DailyReportDto(
                reportId,
                parsedDate.ToString("yyyy-MM-dd"),
                normalizedShift,
                req.Department.Trim(),
                req.Summary.Trim(),
                (req.Blockers ?? "").Trim(),
                actorId,
                principal.GetDisplayName(),
                now);
            return Results.Created($"/api/reports/{reportId}", dto);
        }).RequireAuthorization();

        app.MapGet("/api/reports/export.csv", async (
            HttpContext ctx,
            ClaimsPrincipal principal,
            SqliteDatabase db,
            SessionTokenService tokens) =>
        {
            var actorId = principal.GetUserId();
            var actorRole = principal.GetRole();
            var ipHash = tokens.HashIp(ctx.Connection.RemoteIpAddress?.ToString());

            if (actorRole is not (Roles.Manager or Roles.Admin))
            {
                await db.WithWriteLockAsync(conn =>
                {
                    SqliteDatabase.WriteAudit(conn, actorId, actorRole, "rbac_denied", "Export", "tickets.csv",
                        "Attempted CSV export without Manager/Admin role", ipHash);
                    return true;
                });
                return Results.Json(
                    new { message = "Manager or Admin role required to export CSV." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var tickets = db.GetTickets();
            var sb = new StringBuilder();
            sb.AppendLine("Code,Title,Category,Priority,Status,Department,Reporter,Assignee,UpdatedAt");
            foreach (var t in tickets)
            {
                sb.AppendJoin(',',
                    CsvSanitizer.Escape(t.Code),
                    CsvSanitizer.Escape(t.Title),
                    CsvSanitizer.Escape(t.Category),
                    CsvSanitizer.Escape(t.Priority),
                    CsvSanitizer.Escape(t.Status),
                    CsvSanitizer.Escape(t.Department),
                    CsvSanitizer.Escape(t.ReporterName),
                    CsvSanitizer.Escape(t.AssigneeName ?? ""),
                    CsvSanitizer.Escape(t.UpdatedAt));
                sb.AppendLine();
            }

            await db.WithWriteLockAsync(conn =>
            {
                SqliteDatabase.WriteAudit(conn, actorId, actorRole, "csv_exported", "Export", "tickets.csv",
                    $"Exported {tickets.Count} tickets to CSV", ipHash);
                return true;
            });

            return Results.File(
                Encoding.UTF8.GetBytes(sb.ToString()),
                "text/csv; charset=utf-8",
                "opspulse-tickets.csv");
        }).RequireAuthorization();
    }
}
