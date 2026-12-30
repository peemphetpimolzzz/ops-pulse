using System.Security.Claims;
using OpsPulse.Api.Data;
using OpsPulse.Api.Models;
using OpsPulse.Api.Security;

namespace OpsPulse.Api.Endpoints;

public static class AuthEndpoints
{
    public static void MapAuthEndpoints(this WebApplication app)
    {
        app.MapPost("/api/auth/demo-login", async (
            DemoLoginRequest req,
            HttpContext ctx,
            SqliteDatabase db,
            SessionTokenService tokens) =>
        {
            var role = Roles.Normalize(req.Role);
            if (role is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["role"] = ["Role must be one of: Staff, Manager, Admin."]
                });
            }

            var user = db.GetUserByRole(role);
            if (user is null)
            {
                return Results.NotFound(new { message = $"No demo account configured for role '{role}'." });
            }

            var token = tokens.CreateToken(user.Id, user.DisplayName, user.Role, user.Department);
            ctx.Response.Cookies.Append(SessionTokenService.CookieName, token, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Lax,
                Secure = ctx.Request.IsHttps,
                Path = "/",
                MaxAge = TimeSpan.FromHours(12)
            });

            var ipHash = tokens.HashIp(ctx.Connection.RemoteIpAddress?.ToString());
            await db.WithWriteLockAsync(conn =>
            {
                SqliteDatabase.WriteAudit(conn, user.Id, user.Role, "auth_login", "User", user.Id,
                    $"Demo sign-in as {user.Role}", ipHash);
                return true;
            });

            return Results.Ok(new { user, token });
        });

        app.MapPost("/api/auth/logout", (HttpContext ctx) =>
        {
            ctx.Response.Cookies.Delete(SessionTokenService.CookieName, new CookieOptions { Path = "/" });
            return Results.Ok(new { ok = true });
        });

        app.MapGet("/api/auth/me", (ClaimsPrincipal principal, SqliteDatabase db) =>
        {
            if (principal.Identity?.IsAuthenticated != true)
            {
                return Results.Unauthorized();
            }
            var user = db.GetUserById(principal.GetUserId());
            return user is null ? Results.Unauthorized() : Results.Ok(user);
        }).RequireAuthorization();

        app.MapGet("/api/users", (ClaimsPrincipal principal, SqliteDatabase db) =>
        {
            return Results.Ok(db.GetUsers());
        }).RequireAuthorization();

        app.MapPatch("/api/users/{id}/role", async (
            string id,
            UpdateUserRoleRequest req,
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
                    SqliteDatabase.WriteAudit(conn, actorId, actorRole, "rbac_denied", "User", id,
                        "Attempted role change without Admin role", ipHash);
                    return true;
                });
                return Results.Json(new { message = "Admin role required." }, statusCode: StatusCodes.Status403Forbidden);
            }

            var newRole = Roles.Normalize(req.Role);
            if (newRole is null)
            {
                return Results.ValidationProblem(new Dictionary<string, string[]>
                {
                    ["role"] = ["Role must be one of: Staff, Manager, Admin."]
                });
            }

            var target = db.GetUserById(id);
            if (target is null)
            {
                return Results.NotFound(new { message = "User not found." });
            }

            var updated = await db.WithWriteLockAsync(conn =>
            {
                SqliteDatabase.Exec(conn, null, "UPDATE users SET role = $r WHERE id = $id",
                    ("$r", newRole), ("$id", id));
                SqliteDatabase.WriteAudit(conn, actorId, actorRole, "user_role_updated", "User", id,
                    $"{target.Role} -> {newRole}", ipHash);
                return target with { Role = newRole };
            });

            return Results.Ok(updated);
        }).RequireAuthorization();
    }
}
