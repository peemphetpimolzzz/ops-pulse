using System.Security.Claims;
using OpsPulse.Api.Data;
using OpsPulse.Api.Models;
using OpsPulse.Api.Security;

namespace OpsPulse.Api.Endpoints;

public static class TicketEndpoints
{
    public static void MapTicketEndpoints(this WebApplication app)
    {
        var group = app.MapGroup("/api/tickets").RequireAuthorization();

        group.MapGet("/", (string? status, string? priority, string? category, SqliteDatabase db) =>
        {
            var normStatus = string.IsNullOrWhiteSpace(status) ? null : TicketStatuses.Normalize(status);
            var normPriority = string.IsNullOrWhiteSpace(priority) ? null : TicketPriorities.Normalize(priority);
            var normCategory = string.IsNullOrWhiteSpace(category) ? null : TicketCategories.Normalize(category);
            return Results.Ok(db.GetTickets(normStatus, normPriority, normCategory));
        });

        group.MapGet("/{id}", (string id, SqliteDatabase db) =>
        {
            var ticket = db.GetTicketById(id);
            if (ticket is null) return Results.NotFound(new { message = "Ticket not found." });
            var comments = db.GetComments(id);
            return Results.Ok(new { ticket, comments });
        });

        group.MapPost("/", async (
            CreateTicketRequest req,
            HttpContext ctx,
            ClaimsPrincipal principal,
            SqliteDatabase db,
            SessionTokenService tokens) =>
        {
            var errors = new Dictionary<string, string[]>();
            if (string.IsNullOrWhiteSpace(req.Title) || req.Title.Trim().Length is < 3 or > 140)
                errors["title"] = ["Title must be between 3 and 140 characters."];
            if (string.IsNullOrWhiteSpace(req.Description) || req.Description.Trim().Length > 2000)
                errors["description"] = ["Description is required (max 2000 characters)."];
            var category = TicketCategories.Normalize(req.Category);
            if (category is null)
                errors["category"] = ["Category must be one of: Operations, Infrastructure, Security, HR & Comms."];
            var priority = TicketPriorities.Normalize(req.Priority);
            if (priority is null)
                errors["priority"] = ["Priority must be one of: Low, Medium, High, Critical."];
            if (string.IsNullOrWhiteSpace(req.Department) || req.Department.Trim().Length > 80)
                errors["department"] = ["Department is required (max 80 characters)."];

            if (errors.Count > 0) return Results.ValidationProblem(errors);

            var actorId = principal.GetUserId();
            var actorRole = principal.GetRole();
            var ipHash = tokens.HashIp(ctx.Connection.RemoteIpAddress?.ToString());
            var now = DateTimeOffset.UtcNow.ToString("O");
            var ticketId = $"t-{Guid.NewGuid():N}"[..12];
            var code = $"OPS-{Random.Shared.Next(2000, 9999)}";

            await db.WithWriteLockAsync(conn =>
            {
                SqliteDatabase.Exec(conn, null,
                    """
                    INSERT INTO issue_tickets (id, code, title, description, category, priority, status, department, reporter_id, assignee_id, created_at, updated_at)
                    VALUES ($id,$code,$t,$desc,$cat,$pri,$st,$dep,$rep,NULL,$ca,$ua)
                    """,
                    ("$id", ticketId), ("$code", code), ("$t", req.Title.Trim()), ("$desc", req.Description.Trim()),
                    ("$cat", category), ("$pri", priority), ("$st", TicketStatuses.Open),
                    ("$dep", req.Department.Trim()), ("$rep", actorId), ("$ca", now), ("$ua", now));

                SqliteDatabase.WriteAudit(conn, actorId, actorRole, "ticket_created", "Ticket", code,
                    $"Created {priority} {category} ticket: {req.Title.Trim()}", ipHash);
                return true;
            });

            var created = db.GetTicketById(ticketId);
            return Results.Created($"/api/tickets/{ticketId}", created);
        });

        group.MapPatch("/{id}/status", async (
            string id,
            UpdateTicketStatusRequest req,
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
                    SqliteDatabase.WriteAudit(conn, actorId, actorRole, "rbac_denied", "Ticket", id,
                        "Attempted status transition without Manager/Admin role", ipHash);
                    return true;
                });
                return Results.Json(
                    new { message = "Manager or Admin role required to transition ticket status." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var targetStatus = TicketStatuses.Normalize(req.Status);
            if (targetStatus is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["status"] = ["Status must be one of: Open, InProgress, Resolved, Closed."]
                });
            }

            var existing = db.GetTicketById(id);
            if (existing is null) return Results.NotFound(new { message = "Ticket not found." });

            if (!TicketStatuses.AllowedTransitions.TryGetValue(existing.Status, out var allowed) ||
                !allowed.Contains(targetStatus))
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["status"] = [$"Transition from '{existing.Status}' to '{targetStatus}' is not allowed."]
                });
            }

            var now = DateTimeOffset.UtcNow.ToString("O");
            await db.WithWriteLockAsync(conn =>
            {
                SqliteDatabase.Exec(conn, null,
                    "UPDATE issue_tickets SET status = $st, updated_at = $ua WHERE id = $id",
                    ("$st", targetStatus), ("$ua", now), ("$id", id));
                SqliteDatabase.WriteAudit(conn, actorId, actorRole, "ticket_status_updated", "Ticket", existing.Code,
                    $"{existing.Status} -> {targetStatus}", ipHash);
                return true;
            });

            return Results.Ok(db.GetTicketById(id));
        });

        group.MapPatch("/{id}/assign", async (
            string id,
            AssignTicketRequest req,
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
                    SqliteDatabase.WriteAudit(conn, actorId, actorRole, "rbac_denied", "Ticket", id,
                        "Attempted ticket assignment without Manager/Admin role", ipHash);
                    return true;
                });
                return Results.Json(
                    new { message = "Manager or Admin role required to assign tickets." },
                    statusCode: StatusCodes.Status403Forbidden);
            }

            var existing = db.GetTicketById(id);
            if (existing is null) return Results.NotFound(new { message = "Ticket not found." });

            var assignee = db.GetUserById(req.AssigneeId);
            if (assignee is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["assigneeId"] = ["Assignee user does not exist."]
                });
            }

            var now = DateTimeOffset.UtcNow.ToString("O");
            await db.WithWriteLockAsync(conn =>
            {
                SqliteDatabase.Exec(conn, null,
                    "UPDATE issue_tickets SET assignee_id = $asg, updated_at = $ua WHERE id = $id",
                    ("$asg", assignee.Id), ("$ua", now), ("$id", id));
                SqliteDatabase.WriteAudit(conn, actorId, actorRole, "ticket_assigned", "Ticket", existing.Code,
                    $"Assigned to {assignee.DisplayName} ({assignee.Role})", ipHash);
                return true;
            });

            return Results.Ok(db.GetTicketById(id));
        });

        group.MapPost("/{id}/comments", async (
            string id,
            CreateCommentRequest req,
            HttpContext ctx,
            ClaimsPrincipal principal,
            SqliteDatabase db,
            SessionTokenService tokens) =>
        {
            if (string.IsNullOrWhiteSpace(req.Body) || req.Body.Trim().Length > 1000)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["body"] = ["Comment body is required (max 1000 characters)."]
                });
            }

            var existing = db.GetTicketById(id);
            if (existing is null) return Results.NotFound(new { message = "Ticket not found." });

            var actorId = principal.GetUserId();
            var actorRole = principal.GetRole();
            var ipHash = tokens.HashIp(ctx.Connection.RemoteIpAddress?.ToString());
            var now = DateTimeOffset.UtcNow.ToString("O");
            var commentId = $"c-{Guid.NewGuid():N}"[..12];

            await db.WithWriteLockAsync(conn =>
            {
                SqliteDatabase.Exec(conn, null,
                    "INSERT INTO ticket_comments (id, ticket_id, author_id, body, created_at) VALUES ($id,$tid,$aid,$body,$ca)",
                    ("$id", commentId), ("$tid", id), ("$aid", actorId), ("$body", req.Body.Trim()), ("$ca", now));
                SqliteDatabase.Exec(conn, null,
                    "UPDATE issue_tickets SET updated_at = $ua WHERE id = $id",
                    ("$ua", now), ("$id", id));
                SqliteDatabase.WriteAudit(conn, actorId, actorRole, "ticket_commented", "Ticket", existing.Code,
                    "Added progress update comment", ipHash);
                return true;
            });

            var dto = new CommentDto(commentId, id, actorId, principal.GetDisplayName(), actorRole, req.Body.Trim(), now);
            return Results.Created($"/api/tickets/{id}/comments/{commentId}", dto);
        });
    }
}
