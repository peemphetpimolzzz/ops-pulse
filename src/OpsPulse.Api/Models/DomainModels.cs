namespace OpsPulse.Api.Models;

public static class Roles
{
    public const string Staff = "Staff";
    public const string Manager = "Manager";
    public const string Admin = "Admin";

    public static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        Staff, Manager, Admin
    };

    public static string? Normalize(string? role) => role?.Trim().ToLowerInvariant() switch
    {
        "staff" => Staff,
        "manager" => Manager,
        "admin" => Admin,
        _ => null
    };
}

public static class TicketStatuses
{
    public const string Open = "Open";
    public const string InProgress = "InProgress";
    public const string Resolved = "Resolved";
    public const string Closed = "Closed";

    public static readonly Dictionary<string, string[]> AllowedTransitions = new(StringComparer.Ordinal)
    {
        [Open] = [InProgress, Closed],
        [InProgress] = [Resolved, Open, Closed],
        [Resolved] = [Closed, InProgress],
        [Closed] = [Open]
    };

    public static string? Normalize(string? status) => status?.Trim().ToLowerInvariant() switch
    {
        "open" => Open,
        "inprogress" or "in_progress" or "in-progress" => InProgress,
        "resolved" => Resolved,
        "closed" => Closed,
        _ => null
    };
}

public static class TicketPriorities
{
    public const string Low = "Low";
    public const string Medium = "Medium";
    public const string High = "High";
    public const string Critical = "Critical";

    public static string? Normalize(string? priority) => priority?.Trim().ToLowerInvariant() switch
    {
        "low" => Low,
        "medium" => Medium,
        "high" => High,
        "critical" => Critical,
        _ => null
    };
}

public static class TicketCategories
{
    public static readonly HashSet<string> All = new(StringComparer.OrdinalIgnoreCase)
    {
        "Operations", "Infrastructure", "Security", "HR & Comms"
    };

    public static string? Normalize(string? category)
    {
        if (string.IsNullOrWhiteSpace(category)) return null;
        return All.FirstOrDefault(c => c.Equals(category.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record UserDto(
    string Id,
    string DisplayName,
    string Email,
    string Role,
    string Department
);

public sealed record TicketDto(
    string Id,
    string Code,
    string Title,
    string Description,
    string Category,
    string Priority,
    string Status,
    string Department,
    string ReporterId,
    string ReporterName,
    string? AssigneeId,
    string? AssigneeName,
    string CreatedAt,
    string UpdatedAt
);

public sealed record CommentDto(
    string Id,
    string TicketId,
    string AuthorId,
    string AuthorName,
    string AuthorRole,
    string Body,
    string CreatedAt
);

public sealed record DailyReportDto(
    string Id,
    string ReportDate,
    string Shift,
    string Department,
    string Summary,
    string Blockers,
    string AuthorId,
    string AuthorName,
    string CreatedAt
);

public sealed record AuditLogDto(
    long Id,
    string ActorId,
    string ActorRole,
    string Action,
    string EntityType,
    string EntityId,
    string Details,
    string IpHash,
    string CreatedAt
);

public sealed record DashboardSummaryDto(
    int OpenTickets,
    int InProgressTickets,
    int ResolvedTickets,
    int CriticalOpenTickets,
    int TotalTickets,
    int TotalDailyReports,
    double ResolutionRatePercent
);

public sealed record DemoLoginRequest(string Role);
public sealed record CreateTicketRequest(string Title, string Description, string Category, string Priority, string Department);
public sealed record UpdateTicketStatusRequest(string Status);
public sealed record AssignTicketRequest(string AssigneeId);
public sealed record CreateCommentRequest(string Body);
public sealed record CreateDailyReportRequest(string ReportDate, string Shift, string Department, string Summary, string? Blockers);
public sealed record UpdateUserRoleRequest(string Role);
