using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using OpsPulse.Api.Models;
using OpsPulse.Api.Security;
using Xunit;

namespace OpsPulse.Api.Tests;

public sealed class OpsPulseFactory : WebApplicationFactory<Program>
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"opspulse-test-{Guid.NewGuid():N}.db");

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("OPSPULSE_DB_PATH", _dbPath);
        builder.UseSetting("OPSPULSE_SESSION_SECRET", "unit-test-secret-key-for-opspulse-integration-tests");
        builder.UseSetting("OPSPULSE_IP_SALT", "unit-test-ip-salt");
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing)
        {
            foreach (var ext in new[] { "", "-wal", "-shm" })
            {
                var p = _dbPath + ext;
                if (File.Exists(p))
                {
                    try { File.Delete(p); } catch { /* ignore */ }
                }
            }
        }
    }
}

public sealed class OpsPulseIntegrationTests
{
    private static async Task<(HttpClient Client, string Token)> CreateAuthedClientAsync(OpsPulseFactory factory, string role)
    {
        var client = factory.CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = false });
        var res = await client.PostAsJsonAsync("/api/auth/demo-login", new DemoLoginRequest(role));
        res.EnsureSuccessStatusCode();
        using var doc = JsonDocument.Parse(await res.Content.ReadAsStringAsync());
        var token = doc.RootElement.GetProperty("token").GetString()!;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return (client, token);
    }

    [Fact]
    public async Task Health_And_Static_Index_Include_Strict_Security_Headers()
    {
        using var factory = new OpsPulseFactory();
        var client = factory.CreateClient();

        var health = await client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);
        Assert.Equal(SecurityHeadersMiddleware.CspPolicy, health.Headers.GetValues("Content-Security-Policy").Single());
        Assert.Equal("nosniff", health.Headers.GetValues("X-Content-Type-Options").Single());
        Assert.Equal("DENY", health.Headers.GetValues("X-Frame-Options").Single());

        var home = await client.GetAsync("/");
        Assert.Equal(HttpStatusCode.OK, home.StatusCode);
        var html = await home.Content.ReadAsStringAsync();
        Assert.Contains("OpsPulse", html);
    }

    [Fact]
    public async Task Unauthenticated_Tickets_Returns_401()
    {
        using var factory = new OpsPulseFactory();
        var client = factory.CreateClient();
        var res = await client.GetAsync("/api/tickets");
        Assert.Equal(HttpStatusCode.Unauthorized, res.StatusCode);
    }

    [Fact]
    public async Task Staff_Can_Create_Ticket_And_Daily_Report()
    {
        using var factory = new OpsPulseFactory();
        var (staff, _) = await CreateAuthedClientAsync(factory, Roles.Staff);

        var ticketRes = await staff.PostAsJsonAsync("/api/tickets", new CreateTicketRequest(
            "AC sensor drift in Lab 2",
            "Temperature sensor reports +3C variance.",
            "Operations",
            "High",
            "Field Operations"));
        Assert.Equal(HttpStatusCode.Created, ticketRes.StatusCode);
        var created = await ticketRes.Content.ReadFromJsonAsync<TicketDto>();
        Assert.NotNull(created);
        Assert.Equal(TicketStatuses.Open, created!.Status);

        var reportRes = await staff.PostAsJsonAsync("/api/reports", new CreateDailyReportRequest(
            "2026-12-30",
            "Morning",
            "Field Operations",
            "Completed scheduled walkthrough.",
            "None"));
        Assert.Equal(HttpStatusCode.Created, reportRes.StatusCode);
    }

    [Fact]
    public async Task Staff_Cannot_Transition_Status_Or_Assign_Owner_And_Denial_Is_Audited()
    {
        using var factory = new OpsPulseFactory();
        var (staff, _) = await CreateAuthedClientAsync(factory, Roles.Staff);
        var (admin, _) = await CreateAuthedClientAsync(factory, Roles.Admin);

        var statusRes = await staff.PatchAsJsonAsync("/api/tickets/t-1002/status", new UpdateTicketStatusRequest("InProgress"));
        Assert.Equal(HttpStatusCode.Forbidden, statusRes.StatusCode);

        var assignRes = await staff.PatchAsJsonAsync("/api/tickets/t-1002/assign", new AssignTicketRequest("u-staff"));
        Assert.Equal(HttpStatusCode.Forbidden, assignRes.StatusCode);

        var auditRes = await admin.GetFromJsonAsync<List<AuditLogDto>>("/api/audit-logs?limit=20");
        Assert.NotNull(auditRes);
        Assert.Contains(auditRes!, a => a.Action == "rbac_denied" && a.ActorRole == Roles.Staff);
    }

    [Fact]
    public async Task Manager_Can_Transition_And_Assign_Ticket_And_Invalid_Transition_Rejected()
    {
        using var factory = new OpsPulseFactory();
        var (manager, _) = await CreateAuthedClientAsync(factory, Roles.Manager);

        var invalid = await manager.PatchAsJsonAsync("/api/tickets/t-1002/status", new UpdateTicketStatusRequest("Resolved"));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var assign = await manager.PatchAsJsonAsync("/api/tickets/t-1002/assign", new AssignTicketRequest("u-staff"));
        Assert.Equal(HttpStatusCode.OK, assign.StatusCode);

        var inProg = await manager.PatchAsJsonAsync("/api/tickets/t-1002/status", new UpdateTicketStatusRequest("InProgress"));
        Assert.Equal(HttpStatusCode.OK, inProg.StatusCode);

        var resolved = await manager.PatchAsJsonAsync("/api/tickets/t-1002/status", new UpdateTicketStatusRequest("Resolved"));
        Assert.Equal(HttpStatusCode.OK, resolved.StatusCode);
        var dto = await resolved.Content.ReadFromJsonAsync<TicketDto>();
        Assert.Equal(TicketStatuses.Resolved, dto!.Status);
    }

    [Fact]
    public async Task Only_Admin_Can_Read_Audit_Logs_And_Update_User_Role()
    {
        using var factory = new OpsPulseFactory();
        var (staff, _) = await CreateAuthedClientAsync(factory, Roles.Staff);
        var (manager, _) = await CreateAuthedClientAsync(factory, Roles.Manager);
        var (admin, _) = await CreateAuthedClientAsync(factory, Roles.Admin);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/audit-logs")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await manager.GetAsync("/api/audit-logs")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.GetAsync("/api/audit-logs")).StatusCode);

        Assert.Equal(HttpStatusCode.Forbidden, (await manager.PatchAsJsonAsync("/api/users/u-staff/role", new UpdateUserRoleRequest("Manager"))).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await admin.PatchAsJsonAsync("/api/users/u-staff/role", new UpdateUserRoleRequest("Manager"))).StatusCode);
    }

    [Fact]
    public async Task Csv_Export_Requires_Manager_And_Escapes_Formula_Injection()
    {
        using var factory = new OpsPulseFactory();
        var (staff, _) = await CreateAuthedClientAsync(factory, Roles.Staff);
        var (manager, _) = await CreateAuthedClientAsync(factory, Roles.Manager);

        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/reports/export.csv")).StatusCode);

        var create = await staff.PostAsJsonAsync("/api/tickets", new CreateTicketRequest(
            "=CMD|' /C calc'!A0",
            "Formula injection test ticket",
            "Security",
            "Medium",
            "Security"));
        Assert.Equal(HttpStatusCode.Created, create.StatusCode);

        var csvRes = await manager.GetAsync("/api/reports/export.csv");
        Assert.Equal(HttpStatusCode.OK, csvRes.StatusCode);
        var csv = await csvRes.Content.ReadAsStringAsync();
        Assert.Contains("\"'=CMD|' /C calc'!A0\"", csv);
    }

    [Fact]
    public async Task Ticket_Comment_And_Dashboard_Summary_Work()
    {
        using var factory = new OpsPulseFactory();
        var (staff, _) = await CreateAuthedClientAsync(factory, Roles.Staff);

        var comment = await staff.PostAsJsonAsync("/api/tickets/t-1001/comments", new CreateCommentRequest("Vendor contacted for quote."));
        Assert.Equal(HttpStatusCode.Created, comment.StatusCode);

        var detail = await staff.GetStringAsync("/api/tickets/t-1001");
        Assert.Contains("Vendor contacted for quote.", detail);

        var summary = await staff.GetFromJsonAsync<DashboardSummaryDto>("/api/dashboard/summary");
        Assert.NotNull(summary);
        Assert.Equal(3, summary!.TotalTickets);
        Assert.Equal(1, summary.TotalDailyReports);
    }
}
