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
using OmniCard.Web.Services.Rewards;
using OmniCard.Web.Services.Sales;
using OmniCard.Web.Services.Staff;

namespace OmniCard.Web.Services.Kiosk;

/// <summary>A customer signed in at a kiosk. Made only by <see cref="KioskCustomerService"/>; every account request takes
/// its customer from here, never from the request.</summary>
public sealed record KioskCustomerSession(string Token, int DeviceId, int CustomerId, DateTime LastSeen);

/// <summary>
/// Customers' accounts at the kiosk: the PIN they sign in with, who is signed in on which device, and what they may see
/// and change (rewards, address, buy list).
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
/// </summary>
public sealed class KioskCustomerService(
    IDbContextFactory<OmniCardDbContext> dbFactory,
    IKioskSettingsService settingsService,
    CustomerHoldService holds,
    RewardService rewards,
    CounterSettingsService counterSettings,
    KioskService kiosk,
    KioskCatalog catalog,
    TimeProvider time)
{
    public const int MaxDeviceFailures = 10;
    public static readonly TimeSpan DeviceFailureWindow = TimeSpan.FromMinutes(5);

    /// <summary>The kiosk signs the customer out itself; the server waits this much longer, for one whose page is gone.</summary>
    public static readonly TimeSpan TimeoutGrace = TimeSpan.FromSeconds(30);

    private const string SignInFailed = "Invalid credentials or PIN.";
    private const int MaxCandidates = 10;
    private const int MinPhoneDigits = 7;

    // Checked when nobody has the login, so that answer takes as long as a wrong PIN.
    private static readonly string DummyHash = PasswordHasher.Hash("no such customer");

    private readonly object _sync = new();
    private readonly Dictionary<string, KioskCustomerSession> _sessions = [];
    private readonly Dictionary<int, List<DateTime>> _deviceFailures = [];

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

            foreach (var old in _sessions.Values.Where(s => s.DeviceId == device.Id || Lapsed(s)).ToList())
                _sessions.Remove(old.Token);
            var session = new KioskCustomerSession(Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), device.Id, row.CustomerId, now);
            _sessions[session.Token] = session;
            return session;
        }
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

    private static string? LoginKey(string? login) => login is null || login.Length > 256 ? null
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
        return new KioskCustomerAccountDto
        {
            Name = c.Name,
            Rewards = r.Enabled ? new KioskRewardsDto(r.Level, r.Balance, r.Next) : null,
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
