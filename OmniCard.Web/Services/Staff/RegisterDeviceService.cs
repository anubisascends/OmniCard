using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Shared.Sites;

namespace OmniCard.Web.Services.Staff;

/// <summary>The registers: browsers an admin made counter registers (<see cref="RegisterDevice"/>).</summary>
public sealed class RegisterDeviceService(IDbContextFactory<OmniCardDbContext> dbFactory, TimeProvider? clock = null)
{
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    public RegisterDevice Enroll(string? name, int siteId, AuditActor by)
    {
        using var ctx = dbFactory.CreateDbContext();
        if (!ctx.Sites.Any(s => s.Id == siteId)) siteId = Site.DefaultSiteId;
        var device = new RegisterDevice { Name = Name(name), SiteId = siteId, CreatedAt = Now, CreatedBy = by.Name, LastSeenAt = Now };
        ctx.RegisterDevices.Add(device);
        ctx.SaveChanges();
        AuditLog.Add(ctx, AuditKinds.RegisterEnrolled, by, $"{by.Name} made a browser the register \"{device.Name}\".",
            siteId: siteId, details: new { device.Id, device.Name });
        ctx.SaveChanges();
        return device;
    }

    /// <summary>The register when it exists and isn't revoked (null otherwise); records it as seen.</summary>
    public RegisterDevice? Active(int? deviceId)
    {
        if (deviceId is not int id) return null;
        using var ctx = dbFactory.CreateDbContext();
        var device = ctx.RegisterDevices.FirstOrDefault(d => d.Id == id);
        if (device is null || device.RevokedAt is not null) return null;
        // A minute's resolution on "last seen" spares a write per request.
        if (device.LastSeenAt is null || Now - device.LastSeenAt.Value > TimeSpan.FromMinutes(1))
        {
            device.LastSeenAt = Now;
            ctx.SaveChanges();
        }
        return device;
    }

    public IReadOnlyList<RegisterDevice> List()
    {
        using var ctx = dbFactory.CreateDbContext();
        return ctx.RegisterDevices.AsNoTracking().OrderBy(d => d.RevokedAt != null).ThenBy(d => d.Name).ToList();
    }

    /// <summary>Renames a register or moves it to another site. False when there's no such (unrevoked) register.</summary>
    public bool Update(int id, string? name, int? siteId)
    {
        using var ctx = dbFactory.CreateDbContext();
        var device = ctx.RegisterDevices.FirstOrDefault(d => d.Id == id && d.RevokedAt == null);
        if (device is null) return false;
        if (name is not null) device.Name = Name(name);
        if (siteId is int site && ctx.Sites.Any(s => s.Id == site)) device.SiteId = site;
        ctx.SaveChanges();
        return true;
    }

    /// <summary>Stops a register being one: its PIN pad and PIN sign-ins stop working at once.</summary>
    public bool Revoke(int id, AuditActor by)
    {
        using var ctx = dbFactory.CreateDbContext();
        var device = ctx.RegisterDevices.FirstOrDefault(d => d.Id == id);
        if (device is null) return false;
        if (device.RevokedAt is null)
        {
            device.RevokedAt = Now;
            AuditLog.Add(ctx, AuditKinds.RegisterRevoked, by, $"{by.Name} stopped \"{device.Name}\" being a register.",
                siteId: device.SiteId, details: new { device.Id, device.Name }, at: Now);
            ctx.SaveChanges();
        }
        return true;
    }

    private static string Name(string? name)
    {
        var trimmed = (name ?? "").Trim();
        if (trimmed.Length == 0) trimmed = "Register";
        return trimmed.Length > RegisterDevice.MaxNameLength ? trimmed[..RegisterDevice.MaxNameLength] : trimmed;
    }
}
