using System.Security.Claims;
using OpsPulse.Api.Data;
using OpsPulse.Api.Models;
using OpsPulse.Api.Security;

namespace OpsPulse.Api.Endpoints;

public static class AuditEndpoints
{
    public static void MapAuditEndpoints(this WebApplication app)
    {
        app.MapGet("/api/audit-logs", async (
            int? limit,
            HttpContext ctx,
            ClaimsPrincipal principal,
            SqliteDatabase db,
            SessionTokenService tokens) =>
        {
            var actorId = principal.GetUserId();
            var actorRole = principal.GetRole();
            var ipHash = tokens.HashIp(ctx.Connection.RemoteIpAddress?.ToString());

            if (actorRole != Roles.Admin)
            {
                await db.WithWriteLockAsync(conn =>
                {
                    SqliteDatabase.WriteAudit(conn, actorId, actorRole, "rbac_denied", "AuditLog", "list",
                        "Attempted audit log access without Admin role", ipHash);
                    return true;
                });
                return Results.Json(
                    new { message = "Admin role required to read audit logs." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            return Results.Ok(db.GetAuditLogs(limit ?? 100));
        }).RequireAuthorization();
    }
}
