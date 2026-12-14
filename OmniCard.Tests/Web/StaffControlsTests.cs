using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data;
using OmniCard.Shared.Security;
using OmniCard.Shared.Settings;
using OmniCard.Shared.Sites;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Tests.Web;

/// <summary>Staff controls: counter PINs (policy, lockout), registers, manager approval tokens and the audit log.</summary>
public class StaffControlsTests : IDisposable
{
    private readonly SqliteConnection _conn;
    private readonly DbContextOptions<OmniCardDbContext> _opts;
    private readonly Factory _factory;
    private readonly UserService _users;
    private readonly PermissionService _permissions;
    private readonly RegisterDeviceService _registers;
    private readonly StaffApprovalService _approvals;

    public StaffControlsTests()
    {
        _conn = new SqliteConnection("Data Source=:memory:");
        _conn.Open();
        _opts = new DbContextOptionsBuilder<OmniCardDbContext>().UseSqlite(_conn).Options;
        using (var ctx = new OmniCardDbContext(_opts)) ctx.Database.EnsureCreated();
        _factory = new Factory(_opts);
        _users = new UserService(_factory);
        _permissions = new PermissionService(_factory);
        _registers = new RegisterDeviceService(_factory);
        _approvals = new StaffApprovalService(_factory, _users, _permissions);
    }

    public void Dispose() => _conn.Dispose();

    [Theory]
    [InlineData("2580", null)]
    [InlineData("90210", null)]
    [InlineData("123", "4 to 8")]
    [InlineData("123456789", "4 to 8")]
    [InlineData("12a4", "4 to 8")]
    [InlineData("7777", "one digit")]
    [InlineData("1234", "straight run")]
    [InlineData("6543", "straight run")]
    public void PinPolicy_RefusesShortAndObviousPins(string pin, string? problem)
    {
        var found = PinPolicy.Problem(pin);
        if (problem is null) Assert.Null(found);
        else Assert.Contains(problem, found);
    }

    [Fact]
    public async Task SettingAPin_NeedsThePassword_AndTheRightPinSignsIn()
    {
        var cashier = SeedUser("Casey", pin: null);
        Assert.False(await _users.SetOwnPinAsync(cashier, "wrong", "2580"));
        await Assert.ThrowsAsync<InvalidOperationException>(() => _users.SetOwnPinAsync(cashier, "pw", "1111"));
        Assert.True(await _users.SetOwnPinAsync(cashier, "pw", "2580"));

        Assert.Equal(PinResult.Ok, _users.CheckPin(cashier, "2580", DateTime.UtcNow).Result);
        Assert.Equal(PinResult.Wrong, _users.CheckPin(cashier, "2581", DateTime.UtcNow).Result);
        Assert.True(await _users.ClearPinAsync(cashier));
        Assert.Equal(PinResult.NoPin, _users.CheckPin(cashier, "2580", DateTime.UtcNow).Result);
    }

    [Fact]
    public void FiveWrongPins_LockThePin_ForFifteenMinutes_AndAreAudited()
    {
        var cashier = SeedUser("Casey", pin: "2580");
        var now = new DateTime(2026, 12, 14, 15, 0, 0, DateTimeKind.Utc);
        for (var i = 1; i < PinPolicy.MaxFailedAttempts; i++)
        {
            var wrong = _users.CheckPin(cashier, "0000", now);
            Assert.Equal((PinResult.Wrong, PinPolicy.MaxFailedAttempts - i), (wrong.Result, wrong.AttemptsLeft));
        }
        var locked = _users.CheckPin(cashier, "0000", now);
        Assert.True(locked.JustLocked);
        // Even the right PIN is refused while it's locked, and works again afterwards.
        Assert.Equal(PinResult.Locked, _users.CheckPin(cashier, "2580", now.AddMinutes(14)).Result);
        Assert.Equal(PinResult.Ok, _users.CheckPin(cashier, "2580", now.AddMinutes(16)).Result);

        using var ctx = new OmniCardDbContext(_opts);
        var entry = Assert.Single(ctx.AuditEvents);
        Assert.Equal((AuditKinds.PinLockout, cashier), (entry.Kind, entry.UserId!.Value));
    }

    [Fact]
    public async Task Approval_IsSingleUse_ForOnePermission_CashierAndRegister()
    {
        var cashier = SeedUser("Casey", pin: "2580", Permissions.SalesCounterSell);
        var manager = SeedUser("Morgan", pin: "9731", Permissions.SalesCounterSell, Permissions.SalesCounterRefund);
        var register = _registers.Enroll("Front till", Site.DefaultSiteId, new AuditActor(1, "Admin")).Id;

        // Only people with a PIN who hold the permission are offered.
        Assert.Equal(["Morgan"], (await _approvals.PeopleWithAsync(Permissions.SalesCounterRefund)).Select(p => p.Name));

        Assert.Equal(ApprovalResult.WrongPin, (await _approvals.IssueAsync(cashier, register, manager, "1357", Permissions.SalesCounterRefund)).Result);
        Assert.Equal(ApprovalResult.NotAllowed, (await _approvals.IssueAsync(manager, register, cashier, "2580", Permissions.SalesCounterRefund)).Result);
        Assert.Equal(ApprovalResult.NotApprovable, (await _approvals.IssueAsync(cashier, register, manager, "9731", Permissions.SettingsEdit)).Result);

        var token = (await _approvals.IssueAsync(cashier, register, manager, "9731", Permissions.SalesCounterRefund)).Token;
        Assert.Null(_approvals.Consume(token, cashier, register, Permissions.SalesCounterPrice));   // another permission
        Assert.Null(_approvals.Consume(token, manager, register, Permissions.SalesCounterRefund));  // another cashier
        Assert.Null(_approvals.Consume(token, cashier, register + 1, Permissions.SalesCounterRefund)); // another register
        var approval = _approvals.Consume(token, cashier, register, Permissions.SalesCounterRefund);
        Assert.Equal(("Morgan", Permissions.SalesCounterRefund), (approval!.Name, approval.Permission));
        Assert.Null(_approvals.Consume(token, cashier, register, Permissions.SalesCounterRefund)); // used up
    }

    [Fact]
    public async Task Approval_Expires()
    {
        var clock = new Clock(new DateTimeOffset(2026, 12, 14, 15, 0, 0, TimeSpan.Zero));
        var approvals = new StaffApprovalService(_factory, _users, _permissions, clock);
        var cashier = SeedUser("Casey", pin: "2580", Permissions.SalesCounterSell);
        var manager = SeedUser("Morgan", pin: "9731", Permissions.SalesCounterPrice);
        var token = (await approvals.IssueAsync(cashier, 1, manager, "9731", Permissions.SalesCounterPrice)).Token;
        clock.Now += StaffApprovalService.Lifetime + TimeSpan.FromSeconds(1);
        Assert.Null(approvals.Consume(token, cashier, 1, Permissions.SalesCounterPrice));
    }

    [Fact]
    public void Registers_Enroll_Rename_AndRevoke_AreAudited()
    {
        var admin = new AuditActor(1, "Admin");
        var register = _registers.Enroll("  ", Site.DefaultSiteId, admin);
        Assert.Equal("Register", register.Name);
        Assert.NotNull(_registers.Active(register.Id));
        Assert.True(_registers.Update(register.Id, "Front till", null));
        Assert.True(_registers.Revoke(register.Id, admin));
        Assert.Null(_registers.Active(register.Id));
        Assert.False(_registers.Update(register.Id, "Back", null));

        using var ctx = new OmniCardDbContext(_opts);
        Assert.Equal([AuditKinds.RegisterEnrolled, AuditKinds.RegisterRevoked], ctx.AuditEvents.OrderBy(a => a.Id).Select(a => a.Kind));
    }

    [Fact]
    public void AuditLog_Filters_Pages_AndWritesSafeCsv()
    {
        using (var ctx = new OmniCardDbContext(_opts))
        {
            var other = new Site { Name = "Annex" };
            ctx.Sites.Add(other);
            ctx.SaveChanges();
            var t = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
            AuditLog.Add(ctx, AuditKinds.Void, new AuditActor(2, "Casey", 3, "Morgan"), "Sale #5 voided", siteId: Site.DefaultSiteId, orderId: 5, amount: 20m, at: t);
            AuditLog.Add(ctx, AuditKinds.Refund, new AuditActor(2, "Casey"), "Return on #6", siteId: other.Id, orderId: 6, amount: 5m, at: t.AddHours(1));
            AuditLog.Add(ctx, AuditKinds.StoreCreditAdjust, new AuditActor(3, "Morgan"), "=HYPERLINK(\"x\")", amount: -5m, reason: "Fix, \"typo\"", at: t.AddHours(2));
            ctx.SaveChanges();
        }
        var audit = new AuditLogService(_factory);

        var all = audit.Page(new AuditQuery(), 1, 2);
        Assert.Equal((3, 2), (all.Total, all.Items.Count));
        Assert.Equal(AuditKinds.StoreCreditAdjust, all.Items[0].Kind); // newest first

        Assert.Equal([5], audit.Page(new AuditQuery(Kinds: [AuditKinds.Void]), 1, 50).Items.Select(i => i.OrderId!.Value));
        // A person filter finds what they did and what they approved.
        Assert.Equal(2, audit.Page(new AuditQuery(UserId: 3), 1, 50).Total);
        // A reader of the default site only doesn't see the annex's refund; events at no site stay.
        Assert.Equal(2, audit.Page(new AuditQuery(SiteIds: [Site.DefaultSiteId]), 1, 50).Total);
        Assert.Equal(1, audit.Page(new AuditQuery(SiteIds: [Site.DefaultSiteId], SiteEventsOnly: true), 1, 50).Total);
        Assert.Equal(1, audit.Page(new AuditQuery(Text: "return"), 1, 50).Total);

        var csv = audit.Csv(new AuditQuery());
        Assert.Contains("'=HYPERLINK", csv);
        Assert.Contains("\"Fix, \"\"typo\"\"\"", csv);
        Assert.Equal(["Casey", "Morgan"], audit.People().Select(p => p.Name));
    }

    private int SeedUser(string name, string? pin, params string[] permissions)
    {
        using var ctx = new OmniCardDbContext(_opts);
        var role = new Role { Name = name + " role", Permissions = permissions.ToList() };
        ctx.Roles.Add(role);
        ctx.SaveChanges();
        var user = new User
        {
            Username = name,
            PasswordHash = PasswordHasher.Hash("pw"),
            PinHash = pin is null ? null : PasswordHasher.Hash(pin),
            RoleId = role.Id,
        };
        ctx.Users.Add(user);
        ctx.SaveChanges();
        return user.Id;
    }

    private sealed class Clock(DateTimeOffset now) : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Factory(DbContextOptions<OmniCardDbContext> o) : IDbContextFactory<OmniCardDbContext>
    {
        public OmniCardDbContext CreateDbContext() => new(o);
    }
}
