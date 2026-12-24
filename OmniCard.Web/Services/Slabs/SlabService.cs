using Microsoft.EntityFrameworkCore;
using OmniCard.Api.Contracts;
using OmniCard.Collection.Slabs;
using OmniCard.Data;
using OmniCard.Shared.Inventory;
using OmniCard.Shared.Sites;
using OmniCard.Shared.Slabs;
using OmniCard.Web.Api.Controllers;
using OmniCard.Web.Services.TagRules;

namespace OmniCard.Web.Services.Slabs;

public sealed class SlabException(int statusCode, string message) : Exception(message)
{
    public int StatusCode { get; } = statusCode;
}

/// <summary>Puts graded cards in the collection. A slab's lot holds one copy, and a certificate is in the collection once.
/// Details the company verified come from the kept answer, never from the browser. A singleton, so its lock covers the
/// "already here?" check.</summary>
public sealed class SlabService(
    IDbContextFactory<OmniCardDbContext> dbFactory, SlabVerificationService verification, ScanCommitService commits,
    TagRuleService tagRules, CustomerHolds.CustomerHoldService? holds = null)
{
    private readonly object _lock = new();

    /// <summary>Adds one slab to a location and returns its lot. Like scans it claims a Buy List copy when
    /// <see cref="AddSlabRequest.ApplyBuyList"/> is on (for entries that take slabs), and like every card coming in it is
    /// held for a customer whose request takes slabs.</summary>
    /// <exception cref="SlabException">Something is missing or the certificate is already in the collection.</exception>
    /// <exception cref="Shared.Storage.LocationRuleException">The location doesn't take this card.</exception>
    public AddSlabResultDto Add(AddSlabRequest request, SiteAccess? access = null, Func<int, bool>? canWriteLocation = null)
    {
        var slab = Read(request);
        if (LocationsController.ParseGame(request.Game) is null) throw new SlabException(400, "Choose the card's game.");
        var name = request.Name.Trim();
        if (name.Length == 0) throw new SlabException(400, "The card needs a name.");

        // No catalog card: an id of its own, so two unlinked slabs aren't taken for one printing.
        var cardId = string.IsNullOrWhiteSpace(request.GameCardId)
            ? $"{SlabRules.UnlinkedIdPrefix}{slab.GradingCompany!.Value.ToString().ToLowerInvariant()}:{slab.CertNumber ?? Guid.NewGuid().ToString("N")}"
            : request.GameCardId.Trim();
        var item = new ScanCommitItem
        {
            Game = request.Game, GameCardId = cardId, Name = name, SetCode = request.SetCode?.Trim() ?? "",
            SetName = request.SetName?.Trim() ?? "", CollectorNumber = request.CollectorNumber?.Trim() ?? "",
            Rarity = request.Rarity?.Trim() ?? "", ImageUri = request.ImageUri, Language = request.Language, IsFoil = request.IsFoil,
            FoilType = request.FoilType, PurchasePrice = request.PurchasePrice, Note = request.Note, Quantity = 1,
        };

        ScanCommitOutcome outcome;
        lock (_lock)
        {
            using (var ctx = dbFactory.CreateDbContext()) CheckNew(ctx, slab, lotId: null);
            outcome = request.ApplyBuyList
                ? commits.CommitWithBuyList(request.ContainerId, [item], canWriteLocation, request.Lane, slab)
                : new ScanCommitOutcome(commits.Commit(request.ContainerId, [item], request.Lane, slab), null);
        }
        tagRules.ApplyToNewLots(outcome.LotIds);
        return new AddSlabResultDto(outcome.LotIds[0], outcome.BuyList, holds?.MatchNewLots(outcome.LotIds, access) ?? []);
    }

    /// <summary>Marks a copy already in the collection as a slab, or changes its details.</summary>
    public void Set(int lotId, SlabInputDto input)
    {
        var slab = Read(input);
        lock (_lock)
        {
            using var ctx = dbFactory.CreateDbContext();
            var lot = Load(ctx, lotId);
            if (lot.Quantity > 1)
                throw new SlabException(409, "This is a stack of copies. Split it first, then grade the single copy.");
            CheckNew(ctx, slab, lotId);
            lot.Slab = slab;
            ctx.SaveChanges();
        }
    }

    /// <summary>The copy is a raw card again (taken out of its holder, or marked by mistake).</summary>
    public void Remove(int lotId)
    {
        using var ctx = dbFactory.CreateDbContext();
        Load(ctx, lotId).Slab = null;
        ctx.SaveChanges();
    }

    /// <summary>Whether a copy other than <paramref name="exceptLotId"/> has this slab's certificate.</summary>
    internal static bool CertHeld(OmniCardDbContext ctx, ISlabbed slab, int? exceptLotId = null) =>
        slab.CertNumber is { } cert
        && ctx.Lots.Any(l => l.GradingCompany == slab.GradingCompany && l.CertNumber == cert && l.Id != exceptLotId && !l.IsTraded);

    private static InventoryLot Load(OmniCardDbContext ctx, int lotId) =>
        ctx.Lots.FirstOrDefault(l => l.Id == lotId && l.Product.Category == ProductCategory.Single)
        ?? throw new SlabException(404, "Card not found.");

    private static void CheckNew(OmniCardDbContext ctx, SlabInfo slab, int? lotId)
    {
        if (CertHeld(ctx, slab, lotId))
            throw new SlabException(409, $"{slab.SlabLabel()} is already in the collection.");
    }

    /// <summary>The details to save: what the company said about the certificate, else what was typed.</summary>
    private SlabInfo Read(SlabInputDto input)
    {
        if (GradingCompanies.Parse(input.Company) is not { } company) throw new SlabException(400, "Choose the grading company.");
        string? cert = null;
        if (!string.IsNullOrWhiteSpace(input.CertNumber))
            cert = SlabCertParser.Parse(company, input.CertNumber)
                   ?? throw new SlabException(400, $"\"{input.CertNumber.Trim()}\" isn't a {GradingCompanies.Label(company)} certification number.");

        if (cert is not null && verification.Cached(company, cert) is { Grade: not null } verified)
            return new SlabInfo
            {
                GradingCompany = company, CertNumber = cert, Grade = Cut(verified.Grade, SlabInfo.MaxGradeLength),
                GradeValue = SlabExtensions.ParseGradeValue(verified.Grade),
                GradeDescription = Cut(verified.GradeDescription, SlabInfo.MaxDescriptionLength),
                AutographGrade = Cut(verified.AutographGrade, SlabInfo.MaxAutographLength), SlabSpecId = verified.SpecId,
                TotalPopulation = verified.TotalPopulation, PopulationHigher = verified.PopulationHigher,
                SlabVerifiedAt = verified.VerifiedAt, MetadataJson = SlabVerificationService.WriteResult(verified),
            };

        var grade = input.Grade?.Trim();
        if (string.IsNullOrEmpty(grade)) throw new SlabException(400, "Enter the grade.");
        if (grade.Length > SlabInfo.MaxGradeLength) throw new SlabException(400, $"The grade is at most {SlabInfo.MaxGradeLength} characters.");
        if (double.TryParse(grade, System.Globalization.CultureInfo.InvariantCulture, out var n) && n is < 1 or > 10)
            throw new SlabException(400, "Grades run from 1 to 10.");
        return new SlabInfo { GradingCompany = company, CertNumber = cert, Grade = grade, GradeValue = SlabExtensions.ParseGradeValue(grade) };
    }

    private static string? Cut(string? text, int max) => text is null || text.Length <= max ? text : text[..max].TrimEnd();
}
