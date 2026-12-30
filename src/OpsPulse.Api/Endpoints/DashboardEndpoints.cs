using OpsPulse.Api.Data;

namespace OpsPulse.Api.Endpoints;

public static class DashboardEndpoints
{
    public static void MapDashboardEndpoints(this WebApplication app)
    {
        app.MapGet("/api/dashboard/summary", (SqliteDatabase db) => Results.Ok(db.GetSummary()))
            .RequireAuthorization();
    }
}
