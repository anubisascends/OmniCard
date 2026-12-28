using System.Security.Cryptography;
using System.Text;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.CustomerHolds;
using OmniCard.Shared.Kiosk;
using OmniCard.Shared.Sales;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Mapping;
using OmniCard.Web.Services.CustomerHolds;
using OmniCard.Web.Services.Email;
using OmniCard.Web.Services.Rewards;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.Kiosk;

/// <summary>A customer signed in at a kiosk. Made only by <see cref="KioskCustomerService"/>; every account request takes
/// its customer from here, never from the request.</summary>
public sealed record KioskCustomerSession(string Token, int DeviceId, int CustomerId, DateTime LastSeen);

/// <summary>
/// Customers' accounts at the kiosk: the PIN they sign in with, who is signed in on which device, and what they may see
/// and change (rewards, store credit, address, buy list).
///
/// <para><b>Sessions</b> live in memory under a random token (the app is one process), so signing out, a new PIN,
/// deleting the customer or turning accounts off ends them at once, and a restart signs everybody out. A token works
/// only on the kiosk it was made on, and a kiosk has one at a time.</para>
///
/// <para><b>Guessing.</b> Every failed sign-in answers the same, whether the login exists, the PIN is wrong or the
/// account is locked. <see cref="PinPolicy.MaxFailedAttempts"/> wrong PINs lock that customer for
/// <see cref="PinPolicy.LockFor"/>, and <see cref="MaxDeviceFailures"/> failures on one kiosk pause sign-in there. The
/// limit is per kiosk, not per address: only an enrolled device gets this far, and a proxy can give them all one
/// address.</para>
///
/// <para><b>Signing up</b> only ever makes a new customer. An email or phone already on file is refused, PIN or no PIN:
/// nothing here proves whose it is, so letting it in would hand that customer's account to whoever types it. The refusal
/// does tell that it is on file, so it counts as a failed try on the kiosk.</para>
///
/// <para><b>A PIN by email.</b> A customer on file proves who they are with a code sent to the address on file, never to
/// one they give. Asking for a code answers at once and the same whether or not the address is on file (the mail goes out
/// in the background, so not even the time tells).</para>
/// </summary>
public sealed class KioskCustomerService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IKioskSettingsService settingsService,
    CustomerHoldService holds,
    RewardService rewards,
    CounterSettingsService counterSettings,
    KioskService kiosk,
    KioskCatalog catalog,
    IEmailService email,
    ILogger<KioskCustomerService> logger,
    TimeProvider time)
{
    public const int MaxDeviceFailures = 10;
    public static readonly TimeSpan DeviceFailureWindow = TimeSpan.FromMinutes(5);

    /// <summary>The most accounts made on one kiosk in <see cref="SignUpWindow"/>, so nobody fills the customer list.</summary>
    public const int MaxDeviceSignUps = 20;
    public static readonly TimeSpan SignUpWindow = TimeSpan.FromHours(1);

    public const int MaxNameLength = 80;

    /// <summary>How many of the latest store credit entries a customer sees.</summary>
    public const int StoreCreditHistoryLength = 20;

    public static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(10);
    /// <summary>Wrong codes before the customer must ask for a new one.</summary>
    public const int MaxCodeTries = 5;
    /// <summary>Codes asked for in <see cref="CodeWindow"/>: for one address (so nobody's inbox is filled), and on one kiosk.</summary>
    public const int MaxCodesPerAddress = 5;
    public const int MaxCodesPerDevice = 20;
    public static readonly TimeSpan CodeWindow = TimeSpan.FromHours(1);

    /// <summary>The kiosk signs the customer out itself; the server waits this much longer, for one whose page is gone.</summary>
    public static readonly TimeSpan TimeoutGrace = TimeSpan.FromSeconds(30);

    private const string SignInFailed = "Invalid credentials or PIN.";
    private const int MaxCandidates = 10;
    private const int MinPhoneDigits = 7;
    private const int MaxLoginLength = 256;

    // Checked when nobody has the login, so that answer takes as long as a wrong PIN.
    private static readonly string DummyHash = PasswordHasher.Hash("no such customer");

    private readonly object _sync = new();
    private readonly Dictionary<string, KioskCustomerSession> _sessions = [];
    private readonly Dictionary<int, List<DateTime>> _deviceFailures = [];
    private readonly Dictionary<int, List<DateTime>> _deviceSignUps = [];
    private readonly Dictionary<int, PinCodes> _codes = [];
    private readonly List<(int DeviceId, string Email, DateTime At)> _codesSent = [];

    /// <summary>The codes last asked for on a kiosk: one per customer with that address (none when it isn't on file).</summary>
    private sealed record PinCodes(string EmailKey, Dictionary<string, int> CustomerByCode, DateTime Expires)
    {
        public int Tries { get; set; }
    }

    private DateTime Now => time.GetUtcNow().UtcDateTime;

    private static bool On(KioskSettings s) => s.Enabled && s.CustomerAccounts;

    // ── Signing in and out ───────────────────────────────────────────────────────────────────────

    public KioskCustomerSession SignIn(KioskDevice device, string? login, string? pin)
    {
        if (!On(settingsService.Get())) throw new KioskException(409, "accounts-off", "Customer accounts are turned off.");
        lock (_sync)
        {
            RequireDeviceTries(device.Id);
            using var ctx = dbFactory.CreateDbContext();
            var now = Now;
            var candidates = Candidates(ctx, login);
            var offered = pin is { Length: <= 32 } ? pin : "";
            if (offered.Length == 0) offered = "x"; // no PIN is that; still does the work
            if (candidates.Count == 0) PasswordHasher.Verify(offered, DummyHash);
            // A locked account is checked too (same time), but can't sign in.
            var right = candidates.Where(c => PasswordHasher.Verify(offered, c.PinHash)).ToList();
            if (right.Count != 1 || right[0].LockedUntil > now)
            {
                if (right.Count == 0) CountFailure(ctx, candidates, device, now);
                FailedOn(device.Id, now);
                throw new KioskException(401, "bad-login", SignInFailed);
            }

            var row = right[0];
            row.FailedAttempts = 0;
            row.LockedUntil = null;
            ctx.SaveChanges();
            return StartSession(device, row.CustomerId, now);
        }
    }

    /// <summary>Makes a new customer with a PIN and signs them in. Never touches a customer already on file.</summary>
    public KioskCustomerSession SignUp(KioskDevice device, KioskCustomerSignUpRequest request)
    {
        var settings = settingsService.Get();
        if (!On(settings) || !settings.AllowSignUp)
            throw new KioskException(409, "sign-up-off", "Ask at the counter for an account.");

        var name = (request.Name ?? "").Trim();
        if (name.Length == 0) throw new KioskException(400, "bad-name", "Enter your name.");
        if (name.Length > MaxNameLength || name.Any(char.IsControl)) throw new KioskException(400, "bad-name", "That name can't be used.");
        var email = Blank(request.Email);
        var phone = Blank(request.Phone);
        if (email is null && phone is null)
            throw new KioskException(400, "no-login", "Enter your email address or phone number: you sign in with it.");
        if (email is not null && !IsEmail(email)) throw new KioskException(400, "bad-email", "That email address doesn't look right.");
        if (phone is not null && !IsPhone(phone)) throw new KioskException(400, "bad-phone", "That phone number doesn't look right.");
        var pin = request.Pin?.Trim() ?? "";
        if (PinPolicy.Problem(pin, PinPolicy.MaxCustomerLength) is { } problem) throw new KioskException(400, "weak-pin", problem);

        lock (_sync)
        {
            RequireDeviceTries(device.Id);
            var now = Now;
            if (!_deviceSignUps.TryGetValue(device.Id, out var signUps)) _deviceSignUps[device.Id] = signUps = [];
            signUps.RemoveAll(at => now - at >= SignUpWindow);
            if (signUps.Count >= MaxDeviceSignUps)
                throw new KioskException(429, "too-many", "Too many tries. Wait a few minutes or ask at the counter.");

            using var ctx = dbFactory.CreateDbContext();
            var (emailKey, phoneKey) = (EmailKey(email), PhoneKey(phone));
            var onFile = ctx.Customers.Where(c => c.Email != null || c.Phone != null).Select(c => new { c.Email, c.Phone }).AsEnumerable()
                .Any(c => (emailKey is not null && EmailKey(c.Email) == emailKey) || (phoneKey is not null && PhoneKey(c.Phone) == phoneKey));
            if (onFile)
            {
                FailedOn(device.Id, now);
                throw new KioskException(409, "on-file",
                    "That email address or phone number is already on file. Sign in with your PIN, or ask at the counter for one.");
            }

            var customer = new Customer { Name = name, Email = email, Phone = phone, Notes = "Signed up at the customer kiosk.", CreatedAt = now };
            using (var tx = ctx.Database.BeginTransaction())
            {
                ctx.Customers.Add(customer);
                ctx.SaveChanges();
                Store(ctx, customer.Id, pin);
                AuditLog.Add(ctx, AuditKinds.KioskSignUp, AuditActor.Of(null, KioskName(device)), $"{name} signed up at a kiosk.",
                    siteId: device.SiteId, customerId: customer.Id, at: now);
                ctx.SaveChanges();
                tx.Commit();
            }
            signUps.Add(now);
            return StartSession(device, customer.Id, now);
        }
    }

    /// <summary>Customers on file can set their PIN with an emailed code: accounts are on and a mail server is set up.</summary>
    public bool PinByEmail => On(settingsService.Get()) && email.Configured;

    /// <summary>Emails a code to the customers with this address, one each, all in one message.</summary>
    public void SendPinCode(KioskDevice device, string? address)
    {
        RequirePinByEmail();
        address = Blank(address);
        if (address is null || !IsEmail(address)) throw new KioskException(400, "bad-email", "That email address doesn't look right.");
        var key = EmailKey(address)!;
        List<(string Name, string Code)> codes = [];
        string? to = null;
        lock (_sync)
        {
            RequireDeviceTries(device.Id);
            var now = Now;
            _codesSent.RemoveAll(s => now - s.At >= CodeWindow);
            if (_codesSent.Count(s => s.Email == key) >= MaxCodesPerAddress || _codesSent.Count(s => s.DeviceId == device.Id) >= MaxCodesPerDevice)
                throw new KioskException(429, "too-many", "Too many tries. Wait a few minutes or ask at the counter.");
            _codesSent.Add((device.Id, key, now));

            using var ctx = dbFactory.CreateDbContext();
            var walkIn = counterSettings.WalkInCustomerId(ctx);
            var customers = ctx.Customers.Where(c => c.Email != null).Select(c => new { c.Id, c.Name, c.Email }).AsEnumerable()
                .Where(c => c.Id != walkIn && EmailKey(c.Email) == key).OrderBy(c => c.Id).Take(MaxCandidates).ToList();
            var pending = new PinCodes(key, [], now + CodeLife);
            foreach (var c in customers)
            {
                string code;
                do code = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
                while (!pending.CustomerByCode.TryAdd(code, c.Id));
                codes.Add((c.Name, code));
                to = c.Email!.Trim();
            }
            _codes[device.Id] = pending;
        }
        if (to is not null) _ = Task.Run(() => MailCodesAsync(to, codes));
    }

    private async Task MailCodesAsync(string to, List<(string Name, string Code)> codes)
    {
        try
        {
            var store = email.Get().FromName;
            var text = new StringBuilder("Someone at our customer kiosk asked to set the PIN for your account.\r\n\r\n");
            if (codes.Count == 1) text.Append("Your code:\r\n\r\n").Append(codes[0].Code).Append("\r\n");
            else
            {
                text.Append("Several accounts use this email address. Enter the code of the one you want:\r\n");
                foreach (var (name, code) in codes) text.Append("\r\n").Append(name).Append(":\r\n").Append(code).Append("\r\n");
            }
            text.Append($"\r\nType it on the kiosk within {CodeLife.TotalMinutes:0} minutes. Don't give it to anyone, staff included.\r\n");
            text.Append("If this wasn't you, ignore this message: your account hasn't changed.\r\n");
            if (store is not null) text.Append("\r\n").Append(store).Append("\r\n");
            await email.SendAsync(to, store is null ? "Your kiosk code" : $"Your {store} kiosk code", text.ToString());
        }
        catch (Exception ex)
        {
            // The customer isn't told: that would say the address is on file. An admin finds it here, or with the test button.
            logger.LogWarning(ex, "A kiosk PIN code couldn't be emailed.");
        }
    }

    /// <summary>Sets the PIN of the customer the code was sent to, and signs them in. Works for a forgotten PIN too: like a
    /// new PIN from staff it unlocks the account and signs it out elsewhere.</summary>
    public KioskCustomerSession SetPinByCode(KioskDevice device, string? code, string? pin)
    {
        RequirePinByEmail();
        pin = pin?.Trim() ?? "";
        if (PinPolicy.Problem(pin, PinPolicy.MaxCustomerLength) is { } problem) throw new KioskException(400, "weak-pin", problem);
        lock (_sync)
        {
            RequireDeviceTries(device.Id);
            var now = Now;
            using var ctx = dbFactory.CreateDbContext();
            Customer? customer = null;
            if (_codes.TryGetValue(device.Id, out var pending) && pending.Expires > now
                && pending.CustomerByCode.TryGetValue((code ?? "").Trim(), out var id))
            {
                customer = ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == id);
                // The address may have been changed since the code went out.
                if (EmailKey(customer?.Email) != pending.EmailKey) customer = null;
            }
            if (customer is null)
            {
                FailedOn(device.Id, now);
                if (pending is not null && (pending.Expires <= now || ++pending.Tries >= MaxCodeTries)) _codes.Remove(device.Id);
                throw new KioskException(400, "bad-code", "That code is wrong or no longer works.");
            }
            CheckNewPin(ctx, customer, pin); // refused: the code still works for another PIN
            Store(ctx, customer.Id, pin);
            AuditLog.Add(ctx, AuditKinds.KioskPin, AuditActor.Of(null, KioskName(device)),
                $"{customer.Name} set their kiosk PIN with an emailed code.", siteId: device.SiteId, customerId: customer.Id, at: now);
            ctx.SaveChanges();
            _codes.Remove(device.Id);
            EndSessionsOf(customer.Id);
            return StartSession(device, customer.Id, now);
        }
    }

    private void RequirePinByEmail()
    {
        if (!PinByEmail) throw new KioskException(409, "pin-by-email-off", "Ask at the counter for a PIN.");
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool IsEmail(string email) =>
        email.Length <= MaxLoginLength && !email.Any(c => char.IsControl(c) || char.IsWhiteSpace(c))
        && email.Split('@') is [{ Length: > 0 }, { Length: > 2 } domain] && domain.IndexOf('.') > 0 && !domain.EndsWith('.');

    private static bool IsPhone(string phone) =>
        phone.Length <= 30 && phone.All(c => char.IsAsciiDigit(c) || " +-().".Contains(c)) && PhoneKey(phone) is not null;

    /// <summary>Signs the customer in on the kiosk, in place of anyone signed in there.</summary>
    private KioskCustomerSession StartSession(KioskDevice device, int customerId, DateTime now)
    {
        foreach (var old in _sessions.Values.Where(s => s.DeviceId == device.Id || Lapsed(s)).ToList())
            _sessions.Remove(old.Token);
        var session = new KioskCustomerSession(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), device.Id, customerId, now);
        _sessions[session.Token] = session;
        return session;
    }

    /// <summary>The session of a request's token on this kiosk, or null when it ended. <paramref name="touch"/> restarts
    /// its idle time.</summary>
    public KioskCustomerSession? Resolve(int deviceId, string? token, bool touch = true)
    {
        if (string.IsNullOrEmpty(token)) return null;
        var on = On(settingsService.Get());
        lock (_sync)
        {
            if (!_sessions.TryGetValue(token, out var session) || session.DeviceId != deviceId) return null;
            using var ctx = dbFactory.CreateDbContext();
            // The PIN row goes with the customer, so a deleted customer is signed out too.
            if (!on || Lapsed(session) || !ctx.CustomerKioskPins.Any(p => p.CustomerId == session.CustomerId))
            {
                _sessions.Remove(token);
                return null;
            }
            if (touch) _sessions[token] = session = session with { LastSeen = Now };
            return session;
        }
    }

    public void SignOut(int deviceId)
    {
        lock (_sync)
            foreach (var s in _sessions.Values.Where(s => s.DeviceId == deviceId).ToList())
                _sessions.Remove(s.Token);
    }

    private bool Lapsed(KioskCustomerSession s) =>
        Now - s.LastSeen > TimeSpan.FromSeconds(settingsService.Get().CustomerTimeoutSeconds) + TimeoutGrace;

    private void EndSessionsOf(int customerId, string? except = null)
    {
        foreach (var s in _sessions.Values.Where(s => s.CustomerId == customerId && s.Token != except).ToList())
            _sessions.Remove(s.Token);
    }

    private void RequireDeviceTries(int deviceId)
    {
        if (!_deviceFailures.TryGetValue(deviceId, out var failures)) return;
        failures.RemoveAll(at => Now - at >= DeviceFailureWindow);
        if (failures.Count >= MaxDeviceFailures)
            throw new KioskException(429, "too-many", "Too many tries. Wait a few minutes or ask at the counter.");
    }

    private void FailedOn(int deviceId, DateTime now)
    {
        if (!_deviceFailures.TryGetValue(deviceId, out var failures)) _deviceFailures[deviceId] = failures = [];
        failures.Add(now);
    }

    /// <summary>One more wrong PIN for each of these; the last allowed one locks the account.</summary>
    private static void CountFailure(OmniCardDbContext ctx, IEnumerable<CustomerKioskPin> rows, KioskDevice device, DateTime now)
    {
        foreach (var row in rows.Where(r => !(r.LockedUntil > now)))
        {
            if (++row.FailedAttempts < PinPolicy.MaxFailedAttempts) continue;
            row.FailedAttempts = 0;
            row.LockedUntil = now + PinPolicy.LockFor;
            var name = ctx.Customers.Where(c => c.Id == row.CustomerId).Select(c => c.Name).First();
            AuditLog.Add(ctx, AuditKinds.KioskPin, AuditActor.Of(null, KioskName(device)),
                $"Kiosk sign-in for {name} locked for {PinPolicy.LockFor.TotalMinutes:0} minutes after {PinPolicy.MaxFailedAttempts} wrong PINs.",
                siteId: device.SiteId, customerId: row.CustomerId, at: now);
        }
        ctx.SaveChanges();
    }

    // ── Who a login names ────────────────────────────────────────────────────────────────────────

    /// <summary>The customers with a PIN whose email or phone this is (a family can share one).</summary>
    private static List<CustomerKioskPin> Candidates(OmniCardDbContext ctx, string? login)
    {
        var key = LoginKey(login);
        if (key is null) return [];
        var ids = (from p in ctx.CustomerKioskPins
                   join c in ctx.Customers on p.CustomerId equals c.Id
                   select new { c.Id, c.Email, c.Phone })
            .AsEnumerable()
            .Where(c => EmailKey(c.Email) == key || PhoneKey(c.Phone) == key)
            .Select(c => c.Id).Order().Take(MaxCandidates).ToList();
        return ctx.CustomerKioskPins.Where(p => ids.Contains(p.CustomerId)).ToList();
    }

    private static string? LoginKey(string? login) => login is null || login.Length > MaxLoginLength ? null
        : login.Contains('@') ? EmailKey(login) : PhoneKey(login);

    private static string? EmailKey(string? email) =>
        email is not null && email.Contains('@') ? email.Trim().ToLowerInvariant() : null;

    /// <summary>A phone number's last ten digits, so "+1 (555) 010-1234" and "5550101234" are the same.</summary>
    private static string? PhoneKey(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsAsciiDigit).ToArray());
        return digits.Length < MinPhoneDigits ? null : digits.Length > 10 ? digits[^10..] : digits;
    }

    // ── PINs ─────────────────────────────────────────────────────────────────────────────────────

    /// <summary>Staff give a customer a PIN (null makes one up) and get it back once, to tell them. Unlocks the account
    /// and signs the customer out everywhere.</summary>
    public string SetPin(int customerId, string? pin, int? userId, string userName)
    {
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var customer = ctx.Customers.AsNoTracking().FirstOrDefault(c => c.Id == customerId)
                           ?? throw new KioskException(404, "not-found", "Customer not found.");
            if (counterSettings.WalkInCustomerId(ctx) == customerId)
                throw new KioskException(400, "walk-in", "The walk-in customer can't have a kiosk PIN.");
            if (EmailKey(customer.Email) is null && PhoneKey(customer.Phone) is null)
                throw new KioskException(400, "no-login", "Add an email address or phone number first: the customer signs in with it.");

            if (string.IsNullOrWhiteSpace(pin))
            {
                do pin = RandomNumberGenerator.GetInt32(1_000_000).ToString("D6");
                while (PinPolicy.Problem(pin, PinPolicy.MaxCustomerLength) is not null || Taken(ctx, customer, pin));
            }
            else
            {
                pin = pin.Trim();
                CheckNewPin(ctx, customer, pin);
            }
            Store(ctx, customerId, pin);
            AuditLog.Add(ctx, AuditKinds.KioskPin, AuditActor.Of(userId, userName), $"Kiosk PIN set for {customer.Name}.",
                customerId: customerId, at: Now);
            ctx.SaveChanges();
            EndSessionsOf(customerId);
            return pin;
        }
    }

    /// <summary>Takes a customer's PIN away: they can't sign in at a kiosk any more.</summary>
    public void ClearPin(int customerId, int? userId, string userName)
    {
        lock (_sync)
        {
            using var ctx = dbFactory.CreateDbContext();
            var name = ctx.Customers.Where(c => c.Id == customerId).Select(c => c.Name).FirstOrDefault()
                       ?? throw new KioskException(404, "not-found", "Customer not found.");
            if (ctx.CustomerKioskPins.FirstOrDefault(p => p.CustomerId == customerId) is not { } row) return;
            ctx.CustomerKioskPins.Remove(row);
            AuditLog.Add(ctx, AuditKinds.KioskPin, AuditActor.Of(userId, userName), $"Kiosk PIN removed for {name}.",
                customerId: customerId, at: Now);
            ctx.SaveChanges();
            EndSessionsOf(customerId);
        }
    }

    /// <summary>The customer picks a new PIN. Wrong current PINs count like failed sign-ins, so an unattended screen can't
    /// be used to guess it.</summary>
    public void ChangePin(KioskDevice device, KioskCustomerSession session, string? current, string? next)
    {
        lock (_sync)
        {
            RequireDeviceTries(device.Id);
            using var ctx = dbFactory.CreateDbContext();
            var now = Now;
            var row = ctx.CustomerKioskPins.FirstOrDefault(p => p.CustomerId == session.CustomerId)
                      ?? throw new KioskException(401, "signed-out", "You've been signed out.");
            if (row.LockedUntil > now || current is not { Length: > 0 and <= 32 } || !PasswordHasher.Verify(current, row.PinHash))
            {
                CountFailure(ctx, [row], device, now);
                FailedOn(device.Id, now);
                if (row.LockedUntil > now) EndSessionsOf(session.CustomerId);
                throw new KioskException(400, "bad-pin", "That isn't your current PIN.");
            }
            var customer = ctx.Customers.AsNoTracking().First(c => c.Id == session.CustomerId);
            CheckNewPin(ctx, customer, next?.Trim() ?? "");
            Store(ctx, session.CustomerId, next!.Trim());
            AuditLog.Add(ctx, AuditKinds.KioskPin, AuditActor.Of(null, KioskName(device)), $"{customer.Name} changed their kiosk PIN.",
                siteId: device.SiteId, customerId: customer.Id, at: now);
            ctx.SaveChanges();
            EndSessionsOf(session.CustomerId, except: session.Token);
        }
    }

    private static void CheckNewPin(OmniCardDbContext ctx, Customer customer, string pin)
    {
        if (PinPolicy.Problem(pin, PinPolicy.MaxCustomerLength) is { } problem) throw new KioskException(400, "weak-pin", problem);
        if (Taken(ctx, customer, pin)) throw new KioskException(409, "weak-pin", "Choose a different PIN.");
    }

    /// <summary>Another customer with the same email or phone has this PIN: signing in couldn't tell them apart.</summary>
    private static bool Taken(OmniCardDbContext ctx, Customer customer, string pin) =>
        Candidates(ctx, customer.Email).Concat(Candidates(ctx, customer.Phone))
            .Where(p => p.CustomerId != customer.Id).DistinctBy(p => p.CustomerId)
            .Any(p => PasswordHasher.Verify(pin, p.PinHash));

    private void Store(OmniCardDbContext ctx, int customerId, string pin)
    {
        var row = ctx.CustomerKioskPins.FirstOrDefault(p => p.CustomerId == customerId);
        if (row is null) ctx.CustomerKioskPins.Add(row = new CustomerKioskPin { CustomerId = customerId });
        row.PinHash = PasswordHasher.Hash(pin);
        row.FailedAttempts = 0;
        row.LockedUntil = null;
        row.SetAt = Now;
    }

    // ── The account ──────────────────────────────────────────────────────────────────────────────

    public KioskCustomerAccountDto Account(int customerId)
    {
        var settings = settingsService.Get();
        using var ctx = dbFactory.CreateDbContext();
        var c = ctx.Customers.AsNoTracking().First(x => x.Id == customerId);
        var open = ctx.CustomerBuyListItems.Count(i => i.CustomerId == customerId
            && (i.Status == CustomerBuyListItemStatus.Active || i.Status == CustomerBuyListItemStatus.PartiallyMatched));
        var onHold = ctx.CustomerBuyListMatches
            .Where(m => m.CustomerId == customerId && (m.Status == CustomerHoldStatus.OnHold || m.Status == CustomerHoldStatus.Contacted))
            .Sum(m => (int?)m.Quantity) ?? 0;
        var r = rewards.Get(customerId);
        var credit = (from e in ctx.StoreCreditEntries.AsNoTracking()
                      where e.CustomerId == customerId
                      join o in ctx.Orders on e.OrderId equals (int?)o.Id into orders
                      from o in orders.DefaultIfEmpty()
                      orderby e.Id descending
                      select new { e.Type, e.Amount, e.BalanceAfter, e.CreatedAt, e.OrderId, OrderNumber = o == null ? null : o.OrderNumber })
            .Take(StoreCreditHistoryLength).ToList();
        return new KioskCustomerAccountDto
        {
            Name = c.Name,
            ContactEmail = MaskEmail(c.Email),
            ContactPhone = MaskPhone(c.Phone),
            Rewards = r.Enabled ? new KioskRewardsDto(r.Level, r.Balance, r.Next) : null,
            StoreCreditBalance = c.StoreCreditBalance,
            StoreCreditHistory = credit.Select(e => new KioskStoreCreditEntryDto(e.Type.ToString(), e.Amount, e.BalanceAfter,
                DateTime.SpecifyKind(e.CreatedAt, DateTimeKind.Utc), e.OrderId is int order ? e.OrderNumber ?? $"#{order}" : null)).ToList(),
            Address = new KioskAddressDto
            {
                AddressLine1 = c.AddressLine1,
                AddressLine2 = c.AddressLine2,
                City = c.City,
                State = c.State,
                PostalCode = c.PostalCode,
                Country = c.Country,
            },
            CanEditAddress = settings.AllowAddressEdit,
            BuyListActive = open,
            BuyListMax = settings.MaxActiveBuyListItems,
            OnHold = onHold,
            TimeoutSeconds = settings.CustomerTimeoutSeconds,
        };
    }

    private static string? MaskEmail(string? email) =>
        email?.Trim() is { Length: > 0 } e && e.IndexOf('@') is > 0 and var at ? $"{e[0]}•••{e[at..]}" : null;

    private static string? MaskPhone(string? phone) =>
        new string((phone ?? "").Where(char.IsAsciiDigit).ToArray()) is { Length: >= 7 } digits ? $"•••{digits[^4..]}" : null;

    public void UpdateAddress(KioskDevice device, int customerId, KioskAddressDto address)
    {
        if (!settingsService.Get().AllowAddressEdit)
            throw new KioskException(403, "address-locked", "Ask at the counter to change your address.");
        var line1 = Line(address.AddressLine1, 120);
        var line2 = Line(address.AddressLine2, 120);
        var city = Line(address.City, 80);
        var state = Line(address.State, 60);
        var postal = Line(address.PostalCode, 20);
        var country = Line(address.Country, 60);
        if (line1 is null && (line2 ?? city ?? state ?? postal ?? country) is not null)
            throw new KioskException(400, "bad-address", "Enter the street address.");

        using var ctx = dbFactory.CreateDbContext();
        var c = ctx.Customers.First(x => x.Id == customerId);
        if ((c.AddressLine1, c.AddressLine2, c.City, c.State, c.PostalCode, c.Country) == (line1, line2, city, state, postal, country)) return;
        (c.AddressLine1, c.AddressLine2, c.City, c.State, c.PostalCode, c.Country) = (line1, line2, city, state, postal, country);
        // That it changed, not to what: the log is read by more people than the customer's record.
        AuditLog.Add(ctx, AuditKinds.KioskAddress, AuditActor.Of(null, KioskName(device)), $"{c.Name} changed their address at a kiosk.",
            siteId: device.SiteId, customerId: customerId, at: Now);
        ctx.SaveChanges();
    }

    private static string? Line(string? value, int max)
    {
        var text = (value ?? "").Trim();
        if (text.Length == 0) return null;
        if (text.Length > max) throw new KioskException(400, "bad-address", $"That address is too long (at most {max} characters a line).");
        if (text.Any(char.IsControl)) throw new KioskException(400, "bad-address", "That address has characters that can't be used.");
        return text;
    }

    // ── The buy list ─────────────────────────────────────────────────────────────────────────────

    public KioskWantDto AddWant(KioskDevice device, int customerId, KioskWantAddRequest request)
    {
        var card = CardOf(device, request);
        using var ctx = dbFactory.CreateDbContext();
        // A kiosk that shows only its own shop asks for cards there; any site will do when it searches them all.
        int? site = device.SearchOtherSites || ctx.Sites.Count() < 2 ? null : device.SiteId;
        return holds.AddOwn(new CustomerBuyListItemCreateRequest
        {
            CustomerId = customerId,
            SiteId = site,
            Game = card.Game,
            GameCardId = card.CardId,
            Name = card.Name,
            SetCode = card.SetCode,
            SetName = card.SetName,
            CollectorNumber = card.Number,
            ImageUri = card.ImageUri,
            MatchSpecificity = request.MatchSpecificity ?? "AnyPrinting",
            Finish = request.Finish ?? "Any",
            MinCondition = request.MinCondition,
            MaxPrice = request.MaxPrice,
            DesiredQuantity = request.DesiredQuantity,
        }, new KioskWant(settingsService.Get().MaxActiveBuyListItems, Note(request.Note)), KioskName(device));
    }

    public KioskWantDto UpdateWant(KioskDevice device, int customerId, int id, KioskWantRequest request) =>
        holds.UpdateOwn(customerId, id, request with { Note = Note(request.Note) }, KioskName(device));

    public void RemoveWant(KioskDevice device, int customerId, int id) => holds.RemoveOwn(customerId, id, KioskName(device));

    private KioskCatalogCardDto CardOf(KioskDevice device, KioskWantAddRequest request)
    {
        if (!string.IsNullOrEmpty(request.Key))
            return kiosk.CatalogCard(device.Id, request.Key) ?? throw new KioskException(404, "gone", "That card isn't here any more.");
        if (Api.Controllers.LocationsController.ParseGame(request.Game) is not { } game)
            throw new KioskException(400, "bad-game", "Pick a game.");
        var m = catalog.Find(game, request.CardId, request.Name) ?? throw new KioskException(404, "unknown-card", "Unknown card.");
        return new KioskCatalogCardDto(DtoMapping.GameId(game), m.GameSpecificId, m.Name, m.SetCode, m.SetName, m.CollectorNumber, m.Rarity, m.ImageUri);
    }

    private static string? Note(string? value)
    {
        var text = new StringBuilder();
        foreach (var c in (value ?? "").Trim()) text.Append(char.IsControl(c) ? ' ' : c);
        if (text.Length > CustomerBuyListItem.MaxNoteLength)
            throw new KioskException(400, "note-too-long", $"Notes can be at most {CustomerBuyListItem.MaxNoteLength} characters.");
        return text.Length == 0 ? null : text.ToString();
    }

    private static string KioskName(KioskDevice device) => $"Kiosk ({device.Name})";
}
