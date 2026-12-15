using System.Collections.Concurrent;
using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Security;

namespace OmniCard.Web.Services.Staff;

/// <summary>A manager's say-so for one thing the signed-in user may not do alone.</summary>
public sealed record StaffApproval(int UserId, string Name, string Permission);

/// <summary>A person whose PIN the pad offers (a cashier to sign in, or a manager to approve).</summary>
public sealed record PinPerson(int Id, string Name);

public enum ApprovalResult { Ok, WrongPin, Locked, NoPin, NotAllowed, NotApprovable }

public sealed record ApprovalOutcome(ApprovalResult Result, string? Token = null, int AttemptsLeft = 0, string? ApproverName = null);

/// <summary>
/// Manager approval at a register: when the cashier lacks a permission an action needs, a manager who holds it types
/// their PIN on the register and the cashier gets a single-use token for that one permission (two minutes, bound to the
/// cashier and the register). The request is sent again with the token in <see cref="Header"/>; the action that uses it
/// records the approver in the audit log. Tokens live in memory only (a restart just means asking again).
/// </summary>
public sealed class StaffApprovalService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    UserService users,
    PermissionService permissions,
    TimeProvider? clock = null)
{
    public const string Header = "X-OmniCard-Approval";
    public static readonly TimeSpan Lifetime = TimeSpan.FromMinutes(2);

    /// <summary>What a manager can approve.</summary>
    public static readonly IReadOnlySet<string> Approvable = new HashSet<string>(StringComparer.Ordinal)
    {
        Permissions.SalesCounterPrice,
        Permissions.SalesCounterDiscount,
        Permissions.SalesCounterLargeDiscount,
        Permissions.SalesCounterRefund,
    };

    private sealed record Pending(int ForUserId, int DeviceId, StaffApproval Approval, DateTime Expires);

    private readonly ConcurrentDictionary<string, Pending> _tokens = new(StringComparer.Ordinal);
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    /// <summary>People with a PIN who hold <paramref name="permission"/> (admins hold everything), by name.</summary>
    public async Task<IReadOnlyList<PinPerson>> PeopleWithAsync(string permission)
    {
        List<(int Id, string Username)> withPin;
        using (var ctx = dbFactory.CreateDbContext())
            withPin = (await ctx.Users.AsNoTracking()
                    .Where(u => u.PinHash != null && u.SetupKeyHash == null)
                    .Select(u => new { u.Id, u.Username })
                    .ToListAsync())
                .Select(u => (u.Id, u.Username)).ToList();
        var people = new List<PinPerson>();
        foreach (var (id, name) in withPin)
            if (await permissions.HasPermissionAsync(id, permission))
                people.Add(new PinPerson(id, name));
        return people.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Checks the approver's PIN and that they hold <paramref name="permission"/>, and hands out a token.</summary>
    public async Task<ApprovalOutcome> IssueAsync(int forUserId, int deviceId, int approverId, string? pin, string permission)
    {
        if (!Approvable.Contains(permission))
            return new ApprovalOutcome(ApprovalResult.NotApprovable);
        var check = users.CheckPin(approverId, pin, Now);
        switch (check.Result)
        {
            case PinResult.NoPin: return new ApprovalOutcome(ApprovalResult.NoPin);
            case PinResult.Locked: return new ApprovalOutcome(ApprovalResult.Locked);
            case PinResult.Wrong: return new ApprovalOutcome(ApprovalResult.WrongPin, AttemptsLeft: check.AttemptsLeft);
        }
        var approver = check.User!;
        if (!await permissions.HasPermissionAsync(approver.Id, permission))
            return new ApprovalOutcome(ApprovalResult.NotAllowed, ApproverName: approver.Username);

        Purge();
        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(24)).Replace('+', '-').Replace('/', '_').TrimEnd('=');
        _tokens[token] = new Pending(forUserId, deviceId, new StaffApproval(approver.Id, approver.Username, permission), Now + Lifetime);
        return new ApprovalOutcome(ApprovalResult.Ok, token, ApproverName: approver.Username);
    }

    /// <summary>The approval behind <paramref name="token"/> when it is for <paramref name="permission"/>, this user and
    /// this register and hasn't expired; it is used up either way once it matches. Null otherwise.</summary>
    public StaffApproval? Consume(string? token, int forUserId, int? deviceId, string permission)
    {
        if (string.IsNullOrEmpty(token) || deviceId is null) return null;
        if (!_tokens.TryGetValue(token, out var pending)) return null;
        if (pending.ForUserId != forUserId || pending.DeviceId != deviceId || pending.Approval.Permission != permission)
            return null;
        if (!_tokens.TryRemove(token, out _)) return null;
        return pending.Expires >= Now ? pending.Approval : null;
    }

    private void Purge()
    {
        var now = Now;
        foreach (var (key, pending) in _tokens)
            if (pending.Expires < now) _tokens.TryRemove(key, out _);
    }
}
