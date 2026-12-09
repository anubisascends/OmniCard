using OmniCard.Imaging.Grading;
using OmniCard.Shared.Cards;
using OmniCard.Tests.Services.Matching;

namespace OmniCard.Tests.Services.Grading;

/// <summary>
/// The condition grader on synthetic scans (<see cref="SyntheticScans"/>): a clean MTG back drawn as the
/// Ricoh writes cards, with wear painted on in millimetres, so each test states the damage it means. The
/// thresholds are placeholders until the labeled samples tune them, so these tests pin behaviour (what is
/// found, where, which way it moves the estimate), not exact boundaries. Pixel-heavy, so outside the
/// coverage pass like the other imaging tests.
/// </summary>
[Trait("Category", ParallelImages.SlowCategory)]
public class ConditionGraderTests
{
    private static readonly byte[] Back = SyntheticScans.MtgBack();

    private static ConditionEstimate Grade(byte[] front, double dpi = 300, byte[]? back = null, bool foil = false,
        GradingSource source = GradingSource.Flatbed, bool withReference = true) =>
        ConditionGrader.Grade(new GradingInput(front, CardGame.Mtg, source, foil, back,
            withReference ? Back : null, Back, dpi));

    private static int Index(string? condition) => ConditionScale.IndexOf(condition);

    [Fact]
    public void PristineCard_WithItsBack_IsNearMint_WithHighConfidence()
    {
        var e = Grade(SyntheticScans.Scan(), back: SyntheticScans.Scan());

        Assert.Equal("NM", e.Condition);
        Assert.Equal(ConfidenceLevel.High, e.ConfidenceLevel);
        Assert.All(new[] { GradeAxis.Corners, GradeAxis.Edges, GradeAxis.Surface }, a => Assert.True(e.Axis(a).Measured, a.ToString()));
        Assert.DoesNotContain(GradingLimitation.NoBack, e.Limitations);
    }

    [Fact]
    public void WithoutABack_TheEstimateIsLessCertain()
    {
        var withBack = Grade(SyntheticScans.Scan(), back: SyntheticScans.Scan());
        var frontOnly = Grade(SyntheticScans.Scan());

        Assert.Equal("NM", frontOnly.Condition);
        Assert.Contains(GradingLimitation.NoBack, frontOnly.Limitations);
        Assert.True(frontOnly.Confidence < withBack.Confidence);
    }

    [Theory]
    [InlineData(300)]
    [InlineData(600)]
    public void Resolution_DoesNotChangeTheReading(double dpi)
    {
        var clean = Grade(SyntheticScans.Scan(dpi: dpi), dpi);
        var worn = Grade(SyntheticScans.Scan(dpi: dpi, wear: new SyntheticWear { Whitening = [("bottom", 15, 40, 0.3)] }), dpi);

        Assert.Equal("NM", clean.Condition);
        Assert.Equal("LP", worn.Axis(GradeAxis.Edges).Condition);
    }

    [Fact]
    public void WhitenedEdge_IsCounted_AndPinpointed()
    {
        var e = Grade(SyntheticScans.Scan(wear: new SyntheticWear { Whitening = [("bottom", 15, 40, 0.3)] }));

        Assert.True(Index(e.Axis(GradeAxis.Edges).Condition) >= 1, "a 25 mm whitened stretch is more than near mint");
        var defect = Assert.Single(e.Defects, d => d.Axis == GradeAxis.Edges);
        Assert.Equal("bottom", defect.Where);
        Assert.InRange(defect.Size, 23, 27);
        Assert.Equal(GradedFace.Front, defect.Face);
    }

    [Fact]
    public void WhiteningAllRound_IsWorseThanOnOneEdge()
    {
        var one = Grade(SyntheticScans.Scan(wear: new SyntheticWear { Whitening = [("bottom", 15, 40, 0.3)] }));
        var all = Grade(SyntheticScans.Scan(wear: new SyntheticWear
        {
            Whitening = [("bottom", 5, 58, 0.4), ("top", 5, 58, 0.4), ("left", 5, 83, 0.4), ("right", 5, 83, 0.4)],
        }));

        Assert.True(all.Axis(GradeAxis.Edges).Wear > one.Axis(GradeAxis.Edges).Wear);
        Assert.True(Index(all.Condition) >= Index("MP"));
    }

    [Fact]
    public void RoundedOffCorner_IsFoundAtThatCorner()
    {
        var e = Grade(SyntheticScans.Scan(wear: new SyntheticWear { CornerRadiiMm = [5, 2.81, 2.81, 2.81] }));

        Assert.True(Index(e.Axis(GradeAxis.Corners).Condition) >= 1);
        var worst = e.Defects.Where(d => d.Axis == GradeAxis.Corners).MaxBy(d => d.Size)!;
        Assert.Equal("top-left", worst.Where);
        Assert.DoesNotContain(e.Defects, d => d.Axis == GradeAxis.Corners && d.Where != "top-left" && d.Size >= 0.5);
    }

    [Fact]
    public void EveryCornerRounded_IsWorseThanOne()
    {
        var one = Grade(SyntheticScans.Scan(wear: new SyntheticWear { CornerRadiiMm = [5, 2.81, 2.81, 2.81] }));
        var all = Grade(SyntheticScans.Scan(wear: new SyntheticWear { CornerRadiiMm = [4, 4, 4, 4] }));

        Assert.True(all.Axis(GradeAxis.Corners).Wear > one.Axis(GradeAxis.Corners).Wear);
        Assert.Equal(4, all.Defects.Count(d => d.Axis == GradeAxis.Corners));
    }

    [Fact]
    public void Scratch_IsASurfaceMark_WhereItWasDrawn()
    {
        // From (20, 30) to (45, 55) mm on the card; the card starts 1.2 mm into the 300 dpi image.
        var e = Grade(SyntheticScans.Scan(wear: new SyntheticWear { Scratches = [(20, 30, 45, 55, 0.25)] }));

        Assert.True(Index(e.Axis(GradeAxis.Surface).Condition) >= Index("MP"));
        double px = 300 / 25.4, origin = 1.2 * px;
        var marks = e.Defects.Where(d => d.Axis == GradeAxis.Surface && d.Size >= 1).ToList();
        Assert.NotEmpty(marks);
        Assert.All(marks, m =>
        {
            Assert.InRange(m.X + m.Width / 2.0, origin + 19 * px, origin + 46 * px);
            Assert.InRange(m.Y + m.Height / 2.0, origin + 29 * px, origin + 56 * px);
        });
    }

    [Fact]
    public void Foil_CountsSurfaceMarksForLess()
    {
        var wear = new SyntheticWear { Scratches = [(20, 30, 45, 55, 0.25)] };
        var plain = Grade(SyntheticScans.Scan(wear: wear));
        var foil = Grade(SyntheticScans.Scan(wear: wear), foil: true);

        Assert.Contains(GradingLimitation.Foil, foil.Limitations);
        Assert.True(foil.Axis(GradeAxis.Surface).Wear < plain.Axis(GradeAxis.Surface).Wear);
        Assert.True(foil.Confidence < plain.Confidence);
    }

    [Fact]
    public void WearOnTheBack_Counts()
    {
        var back = SyntheticScans.Scan(wear: new SyntheticWear { Whitening = [("bottom", 5, 58, 0.4), ("left", 5, 83, 0.4)] });
        var e = Grade(SyntheticScans.Scan(), back: back);

        Assert.True(Index(e.Axis(GradeAxis.Edges).Condition) >= Index("MP"));
        Assert.All(e.Defects.Where(d => d.Axis == GradeAxis.Edges), d => Assert.Equal(GradedFace.Back, d.Face));
    }

    [Fact]
    public void Centering_IsMeasured_ButNeverLowersTheCondition()
    {
        // 4.5 mm left, 3 mm right → 60/40; 3 mm top and bottom → 50/50.
        var e = Grade(SyntheticScans.Scan(SyntheticScans.BorderedFace(4.5, 3, 3, 3)), withReference: false);

        Assert.NotNull(e.FrontCentering);
        Assert.InRange(e.FrontCentering!.LeftRight, 58.5, 61.5);
        Assert.InRange(e.FrontCentering.TopBottom, 48.5, 51.5);
        Assert.True(e.Axis(GradeAxis.Centering).Measured);
        Assert.Null(e.Axis(GradeAxis.Centering).Condition);
        Assert.Equal("NM", e.Condition);
    }

    [Fact]
    public void EdgeFlushWithTheImage_IsSkippedNotGuessed()
    {
        var e = Grade(SyntheticScans.Scan(flushTop: true));

        Assert.Contains(GradingLimitation.EdgeAtImageBorder, e.Limitations);
        Assert.DoesNotContain(e.Defects, d => d.Where.StartsWith("top", StringComparison.Ordinal));
        Assert.True(e.Axis(GradeAxis.Edges).Measured);
        Assert.Equal("NM", e.Axis(GradeAxis.Edges).Condition);
    }

    [Fact]
    public void UpsideDownScan_StillLinesUpWithItsReference()
    {
        var e = Grade(SyntheticScans.Scan(rotate180: true));

        Assert.True(e.Axis(GradeAxis.Surface).Measured);
        Assert.True(Index(e.Axis(GradeAxis.Surface).Condition) <= Index("LP"));
    }

    [Fact]
    public void CameraCapture_IsNeverTrustedHighly()
    {
        var e = Grade(SyntheticScans.Scan(), back: SyntheticScans.Scan(), source: GradingSource.Camera);

        Assert.Contains(GradingLimitation.Camera, e.Limitations);
        Assert.True(e.Confidence <= 0.4);
        Assert.Equal(ConfidenceLevel.Low, e.ConfidenceLevel);
    }

    [Fact]
    public void ScanCutInsideTheCard_GradesItsSurfaceOnly()
    {
        var clean = Grade(SyntheticScans.CropInside(SyntheticScans.Scan(), 300, 1.2, 1.5), source: GradingSource.FlatbedCropped);
        var scratched = Grade(SyntheticScans.CropInside(
            SyntheticScans.Scan(wear: new SyntheticWear { Scratches = [(20, 30, 45, 55, 0.25)] }), 300, 1.2, 1.5),
            source: GradingSource.FlatbedCropped);

        Assert.Contains(GradingLimitation.CroppedEdges, clean.Limitations);
        Assert.DoesNotContain(GradingLimitation.OutlineNotFound, clean.Limitations);
        Assert.False(clean.Axis(GradeAxis.Corners).Measured);
        Assert.False(clean.Axis(GradeAxis.Edges).Measured);
        Assert.Equal("NM", clean.Condition);
        Assert.Equal(ConfidenceLevel.Low, clean.ConfidenceLevel);
        Assert.True(Index(scratched.Condition) >= Index("LP"));
    }

    [Fact]
    public void NoCardInTheImage_GivesNoEstimate()
    {
        var blank = OmniCard.Tests.Fakes.TestImages.Png(780, 1080, new SkiaSharp.SKColor(238, 238, 238));
        var e = Grade(blank);

        Assert.Null(e.Condition);
        Assert.Equal(0, e.Confidence);
        Assert.Contains(GradingLimitation.OutlineNotFound, e.Limitations);
    }

    [Fact]
    public void Score_RunsFromPristineToZero_ThroughTheBoundaries()
    {
        double[] bounds = [1, 2, 3, 4];
        Assert.Equal(100, ConditionGrader.Score(0, bounds));
        for (int i = 0; i < bounds.Length; i++)
            Assert.Equal(GradingThresholds.ScoreAtBounds[i], ConditionGrader.Score(bounds[i], bounds), 6);
        Assert.Equal(0, ConditionGrader.Score(8, bounds));
        var scores = Enumerable.Range(0, 90).Select(i => ConditionGrader.Score(i / 10.0, bounds)).ToList();
        Assert.True(scores.Zip(scores.Skip(1)).All(p => p.First >= p.Second));
    }
}
