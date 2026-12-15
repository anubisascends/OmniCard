using System.Text.Json;
using OmniCard.Data;
using OmniCard.Shared.Security;

namespace OmniCard.Web.Services.Staff;

/// <summary>Who did something, and the manager who approved it when they couldn't do it alone.</summary>
public sealed record AuditActor(int? UserId, string Name, int? ApprovedByUserId = null, string? ApprovedByName = null)
{
    public static readonly AuditActor System = new(null, "System");

    /// <summary><paramref name="userId"/> + <paramref name="name"/>, approved by <paramref name="approval"/> if any.</summary>
    public static AuditActor Of(int? userId, string name, StaffApproval? approval = null) =>
        new(userId, name, approval?.UserId, approval?.Name);
}

/// <summary>
/// Writes <see cref="AuditEvent"/>s. <see cref="Add"/> puts the event in the caller's context, so it is saved (or
/// rolled back) with what it records; the caller saves.
/// </summary>
public static class AuditLog
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static AuditEvent Add(OmniCardDbContext ctx, string kind, AuditActor who, string summary,
        int? siteId = null, int? orderId = null, int? customerId = null, decimal? amount = null, string? reason = null,
        object? details = null, DateTime? at = null)
    {
        var entry = new AuditEvent
        {
            At = at ?? DateTime.UtcNow,
            Kind = kind,
            UserId = who.UserId,
            UserName = Clip(who.Name, 256) ?? "",
            ApprovedByUserId = who.ApprovedByUserId,
            ApprovedByName = Clip(who.ApprovedByName, 256),
            SiteId = siteId,
            OrderId = orderId,
            CustomerId = customerId,
            Amount = amount,
            Summary = Clip(summary, AuditEvent.MaxSummaryLength) ?? "",
            Reason = Clip(string.IsNullOrWhiteSpace(reason) ? null : reason.Trim(), AuditEvent.MaxReasonLength),
            Details = details is null ? null : JsonSerializer.Serialize(details, Json),
        };
        ctx.AuditEvents.Add(entry);
        return entry;
    }

    /// <summary>Writes one event on its own (for actions that have no transaction of their own to join).</summary>
    public static void Write(Microsoft.EntityFrameworkCore.IDbContextFactory<OmniCardDbContext> dbFactory, string kind, AuditActor who,
        string summary, int? siteId = null, int? orderId = null, int? customerId = null, decimal? amount = null, string? reason = null,
        object? details = null)
    {
        using var ctx = dbFactory.CreateDbContext();
        Add(ctx, kind, who, summary, siteId, orderId, customerId, amount, reason, details);
        ctx.SaveChanges();
    }

    private static string? Clip(string? text, int max) => text is null ? null : text.Length <= max ? text : text[..max];
}
