using OmniCard.Shared.Cards;

namespace OmniCard.Imaging.Grading;

/// <summary>
/// Every number the grader judges by, in one place so tuning on the labeled samples
/// (<c>OmniCard.Tests/TestData/ConditionGrading</c>) touches nothing else. Measurements are in millimetres
/// so 300 and 600 dpi scans are judged alike. <b>Bump <see cref="ConditionGrader.Version"/> when changing
/// any of these.</b> The starting values follow the published raw-condition guides (TCGplayer: Near Mint
/// "minimal wear", Lightly Played "minor border or corner wear, slight scuffs", Moderately Played "border
/// wear, corner wear, scratching", Heavily Played "major" of the same) and are placeholders until tuned.
/// </summary>
public static class GradingThresholds
{
    // ---- Outline ---------------------------------------------------------------------------------------
    /// <summary>Colour distance (sum of channel differences) that marks a step from background into card.</summary>
    public const int OutlineStep = 60;
    /// <summary>Weakest edge gradient (luminance) the light-card fallback accepts.</summary>
    public const int OutlineWeakStep = 8;
    /// <summary>How far the found card may differ from the game's card size and still count as the card.</summary>
    public const double OutlineSizeTolerance = 0.04;
    /// <summary>Share of a side's points that must sit on its fitted line for the side to be read for wear.</summary>
    public const double MinInlierShare = 0.7;
    /// <summary>An edge line needs at least this share of the best-supported line's points to be chosen as
    /// the outermost (true) edge.</summary>
    public const double MinEdgeSupport = 0.35;
    /// <summary>The deepest a found edge point may sit inside the line and still count as wear rather than a
    /// misfit.</summary>
    public const double MaxEdgeWearMm = 1.5;
    /// <summary>Below this share on any side the outline as a whole is rejected.</summary>
    public const double MinOutlineInlierShare = 0.5;
    /// <summary>Length kept clear of each corner when fitting a side's line or reading its edge.</summary>
    public const double CornerZoneMm = 4.5;

    // ---- Edges -----------------------------------------------------------------------------------------
    /// <summary>How deep from the edge whitening is looked for.</summary>
    public const double EdgeBandMm = 0.7;
    /// <summary>The border colour each edge pixel is compared with is read this deep (start, end).</summary>
    public const double EdgeReferenceFromMm = 1.0, EdgeReferenceToMm = 1.5;
    /// <summary>Shortest stretch of worn edge counted (shorter is scanner noise).</summary>
    public const double MinRunMm = 0.3;
    /// <summary>A pixel this much lighter (luminance) than the border's own colour counts as whitened.</summary>
    public const int WhiteningLift = 45;
    /// <summary>Whitened stock is at least this light (luminance) …</summary>
    public const int WhiteningMinLuma = 130;
    /// <summary>… and at most this colourful (max − min channel): bright printed art is saturated.</summary>
    public const int WhiteningMaxChroma = 55;
    /// <summary>Borders lighter than this hide whitening.</summary>
    public const int LightBorderLuma = 170;
    /// <summary>A border spread wider than this (luminance standard deviation) is art, not a plain border.</summary>
    public const double BorderUniformity = 22;
    /// <summary>Whitened depth at one point along the edge for it to count as worn.</summary>
    public const double WornDepthMm = 0.08;
    /// <summary>The edge sitting this far in from its straight line is missing material (a nick / chip).</summary>
    public const double NickDepthMm = 0.25;
    /// <summary>Edge wear = share of the measured perimeter that is worn + this per nick.</summary>
    public const double NickWeight = 0.02;
    /// <summary>Edge wear boundaries NM|LP, LP|MP, MP|HP, HP|DMG (share of the perimeter).</summary>
    public static readonly double[] EdgeBounds = [0.03, 0.12, 0.30, 0.60];

    // ---- Corners ---------------------------------------------------------------------------------------
    /// <summary>A new card's corner radius per game, as the scanner sees it: the median radius fitted to the
    /// readable corners of the Ricoh fronts in <c>TestData/ScannerMargins</c> (2026-12-08). Games without
    /// samples there use 2.8 mm until the labeled condition samples cover them.</summary>
    public static double CornerRadiusMm(CardGame game) => game switch
    {
        CardGame.Mtg => 2.81,
        CardGame.Lorcana => 2.90,
        CardGame.FinalFantasy => 2.69,
        CardGame.Riftbound => 3.08,
        CardGame.Cyberpunk => 3.21,
        CardGame.YuGiOh => 2.5,
        _ => 2.8,
    };
    /// <summary>Whitening around a corner's arc counts this much (mm-equivalent) at 100% of the arc.</summary>
    public const double CornerWhiteningWeight = 0.8;
    /// <summary>Corner wear (sum over the four corners: extra rounding in mm + weighted whitening) boundaries.</summary>
    public static readonly double[] CornerBounds = [0.35, 1.0, 2.2, 4.0];

    // ---- Surface ---------------------------------------------------------------------------------------
    /// <summary>Grid the surface is compared on (pixels per millimetre).</summary>
    public const double SurfaceGridPxPerMm = 6;
    /// <summary>Strip along the edges left to the edge/corner checks.</summary>
    public const double SurfaceInsetMm = 2.0;
    /// <summary>Square at each corner left out of the surface comparison (catalog images cut their corners out).</summary>
    public const double SurfaceCornerZoneMm = 4.0;
    /// <summary>Below this correlation with the scan, the reference isn't this card (or framed too differently).</summary>
    public const double ReferenceMinCorrelation = 0.75;
    /// <summary>Smallest difference (luminance) that can be a mark, whatever the noise.</summary>
    public const double SurfaceMinDiff = 28;
    /// <summary>Near the reference's own edges (within 2 grid px) this × its gradient is forgiven: a fraction of
    /// a millimetre of misregistration leaves a difference along every printed line.</summary>
    public const double SurfaceEdgeAllowance = 0.8;
    /// <summary>Smallest mark counted.</summary>
    public const double SurfaceMinAreaMm2 = 0.3;
    /// <summary>Surface wear = mark area (mm²) + this × the longest mark's length (mm): scratches and creases
    /// are long and thin, so area alone undercounts them.</summary>
    public const double SurfaceLengthWeight = 0.4;
    /// <summary>A foil's surface wear is multiplied by this (holo shift reads as marks).</summary>
    public const double FoilSurfaceWeight = 0.4;
    /// <summary>Surface wear boundaries.</summary>
    public static readonly double[] SurfaceBounds = [2.5, 8, 25, 60];

    // ---- Centering (informational) ---------------------------------------------------------------------
    /// <summary>Thinnest and widest border (share of the card dimension) taken as a real border.</summary>
    public const double MinBorderMm = 0.6, MaxBorderShare = 0.2;

    // ---- Back recognition ------------------------------------------------------------------------------
    /// <summary>Lowest thumbnail correlation with the game's card back for an image to be a back.</summary>
    public const double BackMinCorrelation = 0.72;
    /// <summary>Highest mean colour difference (per channel, 0–255) for an image to be a back.</summary>
    public const double BackMaxColourDiff = 38;

    // ---- Combining -------------------------------------------------------------------------------------
    /// <summary>A score per axis: 100 at no wear, these at each boundary, 0 at twice the last.</summary>
    public static readonly double[] ScoreAtBounds = [85, 65, 45, 25];
}
