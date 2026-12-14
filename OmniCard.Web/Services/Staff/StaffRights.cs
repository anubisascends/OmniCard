using OmniCard.Web.Data;

namespace OmniCard.Web.Services.Staff;

/// <summary>
/// The signed-in user's rights for one request, with a manager's approval when the request carries one
/// (<see cref="StaffApprovalService.Header"/>, taken at this register). Scoped: one per request.
/// </summary>
public sealed class StaffRights(
    IHttpContextAccessor http,
    PermissionService permissions,
    StaffApprovalService approvals,
    RegisterDeviceService registers,
    AppEdition edition)
{
    private HttpContext Ctx => http.HttpContext ?? throw new InvalidOperationException("No request.");

    public int? UserId => AppAuthGate.CurrentUserId(Ctx);
    public string Name => AppAuthGate.CurrentUsername(Ctx) ?? "";

    /// <summary>Whether the user may do what <paramref name="permission"/> covers: they hold it, or a manager approved it
    /// for them at this register (then <c>Approval</c> names the manager). No signed-in user (a passphrase-only site) is
    /// unrestricted, like the rest of the API there.</summary>
    public async Task<(bool Allowed, StaffApproval? Approval)> CanAsync(string permission)
    {
        if (!edition.Offers(permission)) return (false, null);
        if (UserId is not int id) return (true, null);
        if (await permissions.HasPermissionAsync(id, permission)) return (true, null);
        var token = Ctx.Request.Headers[StaffApprovalService.Header].ToString();
        if (string.IsNullOrEmpty(token)) return (false, null);
        var device = registers.Active(await RegisterAuth.DeviceIdAsync(Ctx));
        var approval = approvals.Consume(token, id, device?.Id, permission);
        return (approval is not null, approval);
    }

    /// <summary><see cref="CanAsync"/> without using up an approval: only the user's own rights.</summary>
    public async Task<bool> HoldsAsync(string permission) =>
        edition.Offers(permission) && (UserId is not int id || await permissions.HasPermissionAsync(id, permission));
}
