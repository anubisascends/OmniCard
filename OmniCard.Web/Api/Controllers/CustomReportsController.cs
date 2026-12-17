using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Reports;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Reports ▸ Custom SQL reports (<c>/api/reports/custom</c>), both editions. Everyone with
/// <see cref="Permissions.ReportsRead"/> lists, runs and prints the saved reports; writing SQL of one's own (running
/// it, the schema browser, saving, changing and deleting reports) also needs <see cref="Permissions.ReportsSql"/>.
/// The rules are <see cref="CustomSqlReportService"/>'s.
/// </summary>
[Route("api/reports/custom")]
[RequirePermission(Permissions.ReportsRead)]
public sealed class CustomReportsController(CustomSqlReportService reports, PermissionService permissions) : ApiControllerBase
{
    [HttpGet]
    public Task<IActionResult> State() =>
        Run(async userId => Ok(new CustomReportsStateDto(
            reports.List(),
            await CanWriteSql(userId),
            reports.Runner.Targets.Select(t => new DashboardSqlDatabaseDto(t.Key, t.Label)).ToList(),
            reports.Limits.MaxRows,
            reports.Limits.TimeoutSeconds,
            reports.Dialect)));

    [HttpGet("{id:int}")]
    public Task<IActionResult> Get(int id) => Run(_ => Task.FromResult<IActionResult>(Ok(reports.Get(id))));

    [HttpPost]
    [RequirePermission(Permissions.ReportsSql)]
    public Task<IActionResult> Create([FromBody] CustomReportSaveRequest request) =>
        Run(userId => Task.FromResult<IActionResult>(Ok(reports.Create(request, userId, UserName))));

    [HttpPut("{id:int}")]
    [RequirePermission(Permissions.ReportsSql)]
    public Task<IActionResult> Update(int id, [FromBody] CustomReportSaveRequest request) =>
        Run(_ => Task.FromResult<IActionResult>(Ok(reports.Update(id, request, UserName))));

    [HttpDelete("{id:int}")]
    [RequirePermission(Permissions.ReportsSql)]
    public Task<IActionResult> Delete(int id) =>
        Run(_ =>
        {
            reports.Delete(id);
            return Task.FromResult<IActionResult>(NoContent());
        });

    /// <summary>Runs a saved report, or (with <c>reports.sql</c>) the SQL in the body.</summary>
    [HttpPost("run")]
    public Task<IActionResult> RunQuery([FromBody] CustomReportRunRequest request, CancellationToken ct) =>
        Run(async userId => Ok(await reports.RunAsync(request, await CanWriteSql(userId), ct)));

    /// <summary>The result as a PDF (<c>format: pdf</c>) or CSV (<c>csv</c>) file.</summary>
    [HttpPost("export")]
    public Task<IActionResult> Export([FromBody] CustomReportExportRequest request, CancellationToken ct) =>
        Run(async userId =>
        {
            var (bytes, contentType, fileName) = await reports.ExportAsync(request, await CanWriteSql(userId), ct);
            return File(bytes, contentType, fileName);
        });

    /// <summary>The tables and columns a report may read in <paramref name="database"/>.</summary>
    [HttpGet("schema")]
    [RequirePermission(Permissions.ReportsSql)]
    public Task<IActionResult> Schema([FromQuery] string? database, CancellationToken ct) =>
        Run(async _ => Ok(await reports.SchemaAsync(database, ct)));

    // --- helpers ------------------------------------------------------------------------------------

    private string UserName => AppAuthGate.CurrentUsername(HttpContext) ?? "";

    private Task<bool> CanWriteSql(int userId) => permissions.HasPermissionAsync(userId, Permissions.ReportsSql);

    private async Task<IActionResult> Run(Func<int, Task<IActionResult>> action)
    {
        if (AppAuthGate.CurrentUserId(HttpContext) is not { } userId)
            return Unauthorized(new { error = "Not authenticated. Please sign in." });
        try
        {
            return await action(userId);
        }
        catch (CustomReportException ex)
        {
            return StatusCode(ex.Status, new { error = ex.Message });
        }
    }
}
