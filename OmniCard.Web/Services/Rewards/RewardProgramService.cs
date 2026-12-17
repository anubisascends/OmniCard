using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Data;
using OmniCard.Shared.Rewards;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services.Rewards;

/// <summary>A reward program change that can't be made; <see cref="StatusCode"/> is the HTTP answer.</summary>
public sealed class RewardException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>
/// Settings ▸ Reward program: the program's switches and rates (<see cref="RewardSettings"/>, kept in
/// <c>reward-settings.json</c>), what each department earns and the levels. The points themselves are
/// <see cref="RewardService"/>'s, which also deletes levels (their customers move).
/// </summary>
public sealed partial class RewardProgramService(IDbContextFactory<OmniCardDbContext> dbFactory, IDataPathService dataPath, TimeProvider? clock = null)
{
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath = Path.Combine(dataPath.DataDirectory, "reward-settings.json");
    private readonly object _lock = new();
    private DateTime Now => (clock ?? TimeProvider.System).GetUtcNow().UtcDateTime;

    // ── Settings ─────────────────────────────────────────────────────────────────────────────────────

    public RewardSettings Get()
    {
        lock (_lock)
        {
            RewardSettings settings;
            try
            {
                settings = File.Exists(_filePath)
                    ? JsonSerializer.Deserialize<RewardSettings>(File.ReadAllText(_filePath), JsonOptions) ?? new()
                    : new RewardSettings();
            }
            catch (JsonException)
            {
                settings = new RewardSettings();
            }
            Normalize(settings);
            return settings;
        }
    }

    public void Save(RewardSettings settings)
    {
        Normalize(settings);
        lock (_lock)
            File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, JsonOptions));
    }

    private static void Normalize(RewardSettings s)
    {
        s.DefaultDollarsPerPoint = Math.Round(Math.Clamp(s.DefaultDollarsPerPoint, 0m, RewardSettings.MaxDollarsPerPoint), 4);
        s.PointsPerDollar = Math.Round(Math.Clamp(s.PointsPerDollar, 1m, RewardSettings.MaxPointsPerDollar), 4);
        s.MinimumRedemptionPoints = Math.Clamp(s.MinimumRedemptionPoints, 0, RewardSettings.MaxMinimumPoints);
    }

    /// <summary>Everything the settings page shows: the settings, every active department's rule (archived ones only
    /// when they have a rule) and the levels with how many customers are on each.</summary>
    public RewardProgramDto Program()
    {
        var s = Get();
        using var ctx = dbFactory.CreateDbContext();
        var rules = ctx.RewardDepartmentRules.AsNoTracking().ToDictionary(r => r.DepartmentId);
        var departments = ctx.Departments.AsNoTracking().OrderBy(d => d.SortOrder).ThenBy(d => d.Id).ToList()
            .Where(d => d.IsActive || rules.ContainsKey(d.Id))
            .Select(d => new RewardDepartmentRuleDto(d.Id, d.Name, d.IsActive,
                rules.GetValueOrDefault(d.Id)?.DollarsPerPoint, rules.GetValueOrDefault(d.Id)?.IsEligible ?? true))
            .ToList();
        return new RewardProgramDto(s.Enabled, s.DefaultDollarsPerPoint, s.AllowRedemption, s.PointsPerDollar,
            s.MinimumRedemptionPoints, s.AllowNegativeBalance, departments, Levels(ctx));
    }

    /// <summary>Saves the settings and the department rules. A department back on the default rate loses its rule.</summary>
    public RewardProgramDto Update(RewardProgramSaveRequest request)
    {
        if (request.DefaultDollarsPerPoint is < 0 or > RewardSettings.MaxDollarsPerPoint)
            throw new RewardException(400, "Dollars per point is 0 (earns nothing) or more.");
        if (request.PointsPerDollar is < 1 or > RewardSettings.MaxPointsPerDollar)
            throw new RewardException(400, "At least 1 point makes $1.00 of credit.");
        if (request.MinimumRedemptionPoints is < 0 or > RewardSettings.MaxMinimumPoints)
            throw new RewardException(400, "The smallest redemption can't be negative.");
        var departments = (request.Departments ?? [])
            .Select(d => d with { DollarsPerPoint = d.DollarsPerPoint is decimal r ? Math.Round(r, 4) : null }).ToList();
        if (departments.Any(d => d.DollarsPerPoint is <= 0 or > RewardSettings.MaxDollarsPerPoint))
            throw new RewardException(400, "A department's dollars per point is more than 0. Turn the department off if it earns nothing.");
        if (departments.Select(d => d.DepartmentId).Distinct().Count() != departments.Count)
            throw new RewardException(400, "A department has one rule.");

        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var known = ctx.Departments.AsNoTracking().Select(d => d.Id).ToHashSet();
            if (departments.Any(d => !known.Contains(d.DepartmentId)))
                throw new RewardException(404, "That department no longer exists.");
            var rules = ctx.RewardDepartmentRules.ToDictionary(r => r.DepartmentId);
            foreach (var d in departments)
            {
                var rule = rules.GetValueOrDefault(d.DepartmentId);
                if (d.DollarsPerPoint is null && d.IsEligible)
                {
                    if (rule is not null) ctx.RewardDepartmentRules.Remove(rule);
                    continue;
                }
                if (rule is null)
                    ctx.RewardDepartmentRules.Add(rule = new RewardDepartmentRule { DepartmentId = d.DepartmentId });
                rule.DollarsPerPoint = d.DollarsPerPoint;
                rule.IsEligible = d.IsEligible;
            }
            ctx.SaveChanges();
            Save(new RewardSettings
            {
                Enabled = request.Enabled,
                DefaultDollarsPerPoint = request.DefaultDollarsPerPoint,
                AllowRedemption = request.AllowRedemption,
                PointsPerDollar = request.PointsPerDollar,
                MinimumRedemptionPoints = request.MinimumRedemptionPoints,
                AllowNegativeBalance = request.AllowNegativeBalance,
            });
        }
        return Program();
    }

    // ── Levels ───────────────────────────────────────────────────────────────────────────────────────

    /// <summary>The levels, lowest first.</summary>
    public IReadOnlyList<RewardLevelDto> Levels()
    {
        using var ctx = dbFactory.CreateDbContext();
        return Levels(ctx);
    }

    private static IReadOnlyList<RewardLevelDto> Levels(OmniCardDbContext ctx)
    {
        var customers = ctx.Customers.AsNoTracking().Where(c => c.RewardLevelId != null)
            .GroupBy(c => c.RewardLevelId!.Value).Select(g => new { g.Key, Count = g.Count() }).ToDictionary(g => g.Key, g => g.Count);
        return ctx.RewardLevels.AsNoTracking().OrderBy(l => l.SortOrder).ThenBy(l => l.Id).AsEnumerable()
            .Select(l => new RewardLevelDto(l.Id, l.Name, l.SortOrder, l.BadgeColor, l.QualificationType.ToString(),
                l.QualificationThreshold, l.QualificationDays, l.PointMultiplier, l.LevelUpBonusPoints, l.PerOrderBonusPoints,
                customers.GetValueOrDefault(l.Id)))
            .ToList();
    }

    /// <summary>Adds a level above the others.</summary>
    public RewardLevelDto CreateLevel(RewardLevelSaveRequest request)
    {
        var level = new RewardLevel();
        Apply(level, request);
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            EnsureNameFree(ctx, level.Name, exceptId: null);
            level.SortOrder = (ctx.RewardLevels.Max(l => (int?)l.SortOrder) ?? -1) + 1;
            level.CreatedAt = level.UpdatedAt = Now;
            ctx.RewardLevels.Add(level);
            ctx.SaveChanges();
            return Levels(ctx).First(l => l.Id == level.Id);
        }
    }

    /// <summary>Changes a level. Customers keep the level they have; the new rules count from their next sale.</summary>
    public RewardLevelDto UpdateLevel(int id, RewardLevelSaveRequest request)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var level = ctx.RewardLevels.FirstOrDefault(l => l.Id == id) ?? throw new RewardException(404, "That level no longer exists.");
            Apply(level, request);
            EnsureNameFree(ctx, level.Name, exceptId: id);
            level.UpdatedAt = Now;
            ctx.SaveChanges();
            return Levels(ctx).First(l => l.Id == id);
        }
    }

    /// <summary>Puts the levels in the order given, lowest first (ids left out keep their place after them).</summary>
    public IReadOnlyList<RewardLevelDto> ReorderLevels(IReadOnlyList<int> ids)
    {
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var position = ids.Distinct().Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
            var ordered = ctx.RewardLevels.ToList()
                .OrderBy(l => position.TryGetValue(l.Id, out var p) ? p : int.MaxValue).ThenBy(l => l.SortOrder).ThenBy(l => l.Id).ToList();
            for (var i = 0; i < ordered.Count; i++)
                ordered[i].SortOrder = i;
            ctx.SaveChanges();
            return Levels(ctx);
        }
    }

    private static void Apply(RewardLevel level, RewardLevelSaveRequest r)
    {
        var name = (r.Name ?? "").Trim();
        if (name.Length == 0) throw new RewardException(400, "A level needs a name.");
        if (name.Length > RewardLevel.MaxNameLength) throw new RewardException(400, $"A level's name is at most {RewardLevel.MaxNameLength} characters.");
        var color = string.IsNullOrWhiteSpace(r.BadgeColor) ? null : r.BadgeColor.Trim().ToLowerInvariant();
        if (color is not null && !HexColor().IsMatch(color)) throw new RewardException(400, "A badge colour looks like #c0c0c0.");
        if (!Enum.TryParse<RewardQualification>(r.QualificationType, ignoreCase: true, out var type) || !Enum.IsDefined(type))
            throw new RewardException(400, $"Unknown way to reach a level '{r.QualificationType}'.");
        if (r.QualificationThreshold is < 0 or > RewardLevel.MaxThreshold) throw new RewardException(400, "What a level takes to reach can't be negative.");
        if (r.PointMultiplier is < 0 or > RewardLevel.MaxMultiplier) throw new RewardException(400, $"A multiplier is between 0 and {RewardLevel.MaxMultiplier:0}.");
        if (r.LevelUpBonusPoints is < 0 or > RewardLevel.MaxBonusPoints || r.PerOrderBonusPoints is < 0 or > RewardLevel.MaxBonusPoints)
            throw new RewardException(400, $"Bonus points are between 0 and {RewardLevel.MaxBonusPoints}.");
        var rolling = type is RewardQualification.RollingPoints or RewardQualification.RollingSpend;
        if (rolling && r.QualificationDays is not (>= 1 and <= RewardLevel.MaxDays))
            throw new RewardException(400, $"Give the number of days to look back (1 to {RewardLevel.MaxDays}).");

        level.Name = name;
        level.BadgeColor = color;
        level.QualificationType = type;
        level.QualificationThreshold = Math.Round(r.QualificationThreshold, level.IsSpend ? 2 : 0, MidpointRounding.AwayFromZero);
        level.QualificationDays = rolling ? r.QualificationDays : null;
        level.PointMultiplier = Math.Round(r.PointMultiplier, 4, MidpointRounding.AwayFromZero);
        level.LevelUpBonusPoints = r.LevelUpBonusPoints;
        level.PerOrderBonusPoints = r.PerOrderBonusPoints;
    }

    private static void EnsureNameFree(OmniCardDbContext ctx, string name, int? exceptId)
    {
        var clash = ctx.RewardLevels.AsNoTracking().Where(l => l.Id != exceptId).Select(l => l.Name).ToList()
            .FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase));
        if (clash is not null) throw new RewardException(409, $"There is already a level called {clash}.");
    }

    [GeneratedRegex("^#[0-9a-f]{6}$")]
    private static partial Regex HexColor();
}
