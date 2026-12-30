using OpsPulse.Api.Data;

namespace OpsPulse.Api.Endpoints;

public static class HealthEndpoints
{
    public static void MapHealthEndpoints(this WebApplication app)
    {
        app.MapGet("/api/health", (SqliteDatabase db) =>
        {
            var dbOk = db.Ping();
            return Results.Json(
                new { status = dbOk ? "ok" : "error", database = dbOk ? "connected" : "disconnected" },
                statusCode: dbOk ? StatusCodes.Status200OK : StatusCodes.Status503ServiceUnavailable);
        });
    }
}
