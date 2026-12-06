using System.IO.Compression;
using System.Text;
using Microsoft.Extensions.Logging.Abstractions;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Cards;
using OmniCard.Shared.Scanning;
using OmniCard.Web.Services.ScanBatches;
using Xunit;

namespace OmniCard.Tests.Web.ScanBatches;

public sealed class ScanZipUploadServiceTests : IDisposable
{
    private const int Alice = 1;
    private const int Bob = 2;

    private readonly ScanBatchFixture _f = new();
    private readonly ScanZipUploadService _uploads;

    public ScanZipUploadServiceTests()
    {
        _uploads = new ScanZipUploadService(_f.Factory, _f.Storage, _f.Paths, _f.Clock, NullLogger<ScanZipUploadService>.Instance);
    }

    public void Dispose() => _f.Dispose();

    /// <summary>A zip of the given entries; each file holds its own path (so every image is distinct)
    /// unless <paramref name="contents"/> says otherwise.</summary>
    private static byte[] Zip(IEnumerable<string> paths, Func<string, byte[]>? contents = null)
    {
        using var ms = new MemoryStream();
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var path in paths)
            {
                var entry = zip.CreateEntry(path, CompressionLevel.NoCompression);
                if (path.EndsWith('/')) continue;
                using var s = entry.Open();
                s.Write(contents?.Invoke(path) ?? Encoding.UTF8.GetBytes(path));
            }
        }
        return ms.ToArray();
    }

    private ScanZipUploadDto Start(byte[] zip, string fileName = "Shop scans.zip", string? name = null, int user = Alice) =>
        _uploads.Start(CardGame.Mtg, new ScanZipUploadStartRequest
        {
            Game = "Mtg", FileName = fileName, Name = name, Size = zip.Length, IsFoil = true, Condition = "LP",
            Language = "ja", SetCodes = ["neo", " NEO ", "one"], DefaultContainerId = 7, ScannerProfileId = "rs40",
        }, user, user == Alice ? "alice" : "bob");

    private Task<long> Send(string id, byte[] zip, long offset, int count, int user = Alice) =>
        _uploads.AppendAsync(id, user, offset, new MemoryStream(zip, (int)offset, count), CancellationToken.None);

    /// <summary>Start, send in pieces, finish and wait for the unpacking.</summary>
    private async Task<ScanZipUploadDto> Upload(byte[] zip, string fileName = "Shop scans.zip", string? name = null)
    {
        var started = Start(zip, fileName, name);
        var piece = Math.Max(1, zip.Length / 3);
        for (var offset = 0; offset < zip.Length; offset += piece)
            await Send(started.Id, zip, offset, Math.Min(piece, zip.Length - offset));
        _uploads.Finish(started.Id, Alice);
        await _uploads.WhenIdleAsync();
        return _uploads.Get(started.Id, Alice);
    }

    private List<ScanBatch> Batches()
    {
        using var db = _f.Db();
        return db.ScanBatches.OrderBy(b => b.Id).ToList();
    }

    private List<ScanBatchItem> Items(int batchId)
    {
        using var db = _f.Db();
        return db.ScanBatchItems.Where(i => i.ScanBatchId == batchId).OrderBy(i => i.Sequence).ToList();
    }

    [Fact]
    public void Start_RefusesOverTheLimit_NonZips_AndWhenTheDiskIsShort()
    {
        var tooBig = Assert.Throws<ScanBatchException>(() => _uploads.Start(CardGame.Mtg,
            new ScanZipUploadStartRequest { Game = "Mtg", FileName = "big.zip", Size = ScanZipUploadService.MaxZipBytes + 1 },
            Alice, "alice"));
        Assert.Equal(ScanBatchErrorKind.BadRequest, tooBig.Kind);
        Assert.Contains("4 GB", tooBig.Message);

        var notZip = Assert.Throws<ScanBatchException>(() => _uploads.Start(CardGame.Mtg,
            new ScanZipUploadStartRequest { Game = "Mtg", FileName = "scans.rar", Size = 10 }, Alice, "alice"));
        Assert.Equal(ScanBatchErrorKind.BadRequest, notZip.Kind);

        _uploads.FreeSpaceOverride = () => 100;
        var full = Assert.Throws<ScanBatchException>(() => Start(Zip(["a.jpg"])));
        Assert.Equal(ScanBatchErrorKind.Conflict, full.Kind);
        Assert.Contains("disk space", full.Message);
    }

    [Theory]
    [InlineData(null, "Shop scans.zip", "Shop scans")]
    [InlineData("  ", "C:\\fakepath\\Box 12.ZIP", "Box 12")]
    [InlineData(" Saturday ", "x.zip", "Saturday")]
    public void BatchName_IsTheGivenName_ElseTheZipsName(string? name, string fileName, string expected) =>
        Assert.Equal(expected, ScanZipUploadService.BatchName(name, fileName));

    [Fact]
    public async Task Pieces_FollowOn_ResendsOverwrite_AndAGapIsRefusedWithWhatsThere()
    {
        var zip = Zip(["a.jpg", "b.jpg"]);
        var id = Start(zip).Id;

        Assert.Equal(10, await Send(id, zip, 0, 10));
        // The answer to the next piece was lost; the browser sends it again.
        Assert.Equal(20, await Send(id, zip, 10, 10));
        Assert.Equal(20, await Send(id, zip, 10, 10));
        // A piece past the end: the browser is told where to carry on from.
        var gap = await Assert.ThrowsAsync<ScanZipOffsetException>(() => Send(id, zip, 30, 10));
        Assert.Equal(20, gap.Received);
        Assert.Equal(20, _uploads.Get(id, Alice).Received);

        // Finishing early says how much is missing.
        Assert.Equal(20, Assert.Throws<ScanZipOffsetException>(() => _uploads.Finish(id, Alice)).Received);

        await Send(id, zip, 20, zip.Length - 20);
        _uploads.Finish(id, Alice);
        await _uploads.WhenIdleAsync();
        Assert.Equal("Done", _uploads.Get(id, Alice).State);
    }

    [Fact]
    public async Task Pieces_RefuseAFileThatIsntAZip_OrMoreThanTheSize()
    {
        var notZip = Encoding.UTF8.GetBytes("GIF89a this is not a zip at all");
        var id = Start(notZip, "fake.zip").Id;
        var ex = await Assert.ThrowsAsync<ScanBatchException>(() => Send(id, notZip, 0, notZip.Length));
        Assert.Contains("isn't a zip", ex.Message);

        var zip = Zip(["a.jpg"]);
        var id2 = Start(zip).Id;
        var bigger = zip.Concat(new byte[50]).ToArray();
        var over = await Assert.ThrowsAsync<ScanBatchException>(() => Send(id2, bigger, 0, bigger.Length));
        Assert.Contains("More was sent", over.Message);
    }

    [Fact]
    public async Task OnlyTheUploaderCanSendFinishOrSeeIt()
    {
        var zip = Zip(["a.jpg"]);
        var id = Start(zip).Id;

        Assert.Equal(ScanBatchErrorKind.Forbidden,
            (await Assert.ThrowsAsync<ScanBatchException>(() => Send(id, zip, 0, zip.Length, Bob))).Kind);
        Assert.Equal(ScanBatchErrorKind.Forbidden, Assert.Throws<ScanBatchException>(() => _uploads.Get(id, Bob)).Kind);
        Assert.Equal(ScanBatchErrorKind.Forbidden, Assert.Throws<ScanBatchException>(() => _uploads.Cancel(id, Bob)).Kind);
        Assert.Empty(_uploads.List(Bob));
        Assert.Single(_uploads.List(Alice));
        Assert.Equal(ScanBatchErrorKind.NotFound, Assert.Throws<ScanBatchException>(() => _uploads.Get("../../etc", Alice)).Kind);
    }

    [Fact]
    public async Task Unpack_MakesABatchPerTopLevelFolder_LooksThroughAWrapper_AndSkipsJunk()
    {
        var zip = Zip([
            "Shop scans/",
            "Shop scans/loose-2.jpg",
            "Shop scans/loose-1.JPG",
            "Shop scans/Box 1/b.png",
            "Shop scans/Box 1/a.jpg",
            "Shop scans/Box 1/deeper/c.tif",
            "Shop scans/Box 2/x.jpeg",
            "Shop scans/Box 2/notes.txt",
            "Shop scans/Box 2/Thumbs.db",
            "Shop scans/Box 2/._x.jpeg",
            "__MACOSX/Shop scans/._loose-1.JPG",
            "Shop scans/_processed/old.jpg",
        ]);

        var result = await Upload(zip);

        Assert.Equal("Done", result.State);
        Assert.Equal(3, result.Batches);
        Assert.Equal(6, result.Images);
        Assert.Equal(0, result.Duplicates);
        Assert.Equal(1, result.Skipped);
        Assert.Equal(["Shop scans/Box 2/notes.txt"], result.SkippedFiles);

        var batches = Batches();
        Assert.Equal(["Shop scans", "Shop scans / Box 1", "Shop scans / Box 2"], batches.Select(b => b.Name));
        Assert.All(batches, b =>
        {
            Assert.Equal(ScanBatchStatus.Matching, b.Status);
            Assert.Null(b.ClaimedByUserId);
            Assert.Equal(CardGame.Mtg, b.Game);
            Assert.True(b.IsFoil);
            Assert.Equal("LP", b.Condition);
            Assert.Equal("ja", b.Language);
            Assert.Equal("neo,one", b.SetCodes);
            Assert.Equal(7, b.DefaultContainerId);
            Assert.Equal("rs40", b.ScannerProfileId);
        });

        Assert.Equal(["loose-1.JPG", "loose-2.jpg"], Items(batches[0].Id).Select(i => i.OriginalFileName));
        var box1 = Items(batches[1].Id);
        Assert.Equal(["a.jpg", "b.png", "c.tif"], box1.Select(i => i.OriginalFileName));
        Assert.Equal([1, 2, 3], box1.Select(i => i.Sequence));
        Assert.All(box1, i =>
        {
            Assert.Equal(ScanBatchItemStatus.Pending, i.Status);
            Assert.Equal("LP", i.Condition);
            var stored = _f.Storage.ItemPath(batches[1].Id, i.StoredFileName);
            Assert.True(File.Exists(stored));
            Assert.EndsWith(Path.GetExtension(i.OriginalFileName).ToLowerInvariant(), i.StoredFileName);
        });
        Assert.Equal("Shop scans/Box 1/deeper/c.tif",
            Encoding.UTF8.GetString(File.ReadAllBytes(_f.Storage.ItemPath(batches[1].Id, box1[2].StoredFileName))));

        // The zip itself is gone; the record stays a day to report what came of it.
        Assert.False(File.Exists(Path.Combine(_uploads.Root, result.Id, "upload.zip")));
    }

    [Fact]
    public async Task Unpack_SetsAsideExactCopies_InTheZipAndOfEarlierBatches()
    {
        var zip = Zip(["a.jpg", "b.jpg", "copy-of-a.jpg"], p => Encoding.UTF8.GetBytes(p == "copy-of-a.jpg" ? "a.jpg" : p));

        var first = await Upload(zip);
        Assert.Equal(3, first.Images);
        Assert.Equal(1, first.Duplicates);
        var batch = Assert.Single(Batches());
        Assert.Equal(ScanBatchStatus.Matching, batch.Status);
        Assert.Equal(ScanBatchItemState.Duplicate, Items(batch.Id).Single(i => i.OriginalFileName == "copy-of-a.jpg").State);

        // The same zip again: nothing new, so its batch closes straight away (listed a day, as a folder's).
        var again = await Upload(zip);
        Assert.Equal(3, again.Duplicates);
        var second = Batches().Last();
        Assert.Equal("Shop scans (2)", second.Name);
        Assert.Equal(ScanBatchStatus.Discarded, second.Status);
        Assert.NotNull(second.ClosedUtc);
    }

    [Fact]
    public async Task Unpack_SkipsImagesOverTheSizeLimit()
    {
        var zip = Zip(["small.jpg", "huge.jpg"], p => p == "huge.jpg"
            ? new byte[OmniCard.Web.Api.Controllers.CardScanController.MaxFileSize + 1]
            : Encoding.UTF8.GetBytes(p));

        var result = await Upload(zip);

        Assert.Equal(1, result.Images);
        Assert.Equal(["huge.jpg (over 30 MB)"], result.SkippedFiles);
    }

    [Fact]
    public async Task Unpack_FailsWithoutBatches_ForABrokenZip_OrOneWithNoImages()
    {
        var broken = Zip(["a.jpg"]);
        Array.Clear(broken, 20, broken.Length - 20); // keeps the "PK" header, ruins the rest
        var bad = await Upload(broken, "broken.zip");
        Assert.Equal("Failed", bad.State);
        Assert.Contains("readable zip", bad.Error);

        var noImages = await Upload(Zip(["readme.txt", "list.csv"]), "docs.zip");
        Assert.Equal("Failed", noImages.State);
        Assert.Contains("no JPEG, PNG or TIFF", noImages.Error);
        Assert.Empty(Batches());
    }

    [Fact]
    public async Task ResumeInterrupted_KeepsReleasedBatches_AndRedoesTheHalfMadeOne()
    {
        var zip = Zip(["Box 1/a.jpg", "Box 1/b.jpg", "Box 2/c.jpg", "Box 2/d.jpg"]);
        var result = await Upload(zip);
        var released = Batches();
        Assert.Equal(2, released.Count);

        // Rewind to "the server stopped while Box 2 was being filled": its batch is half made and the
        // record says Unpacking, with the zip still there.
        var dir = Path.Combine(_uploads.Root, result.Id);
        File.WriteAllBytes(Path.Combine(dir, "upload.zip"), zip);
        var recordPath = Path.Combine(dir, "upload.json");
        var json = File.ReadAllText(recordPath)
            .Replace("\"state\": \"Done\"", "\"state\": \"Unpacking\"");
        var box2 = released[1];
        json = System.Text.RegularExpressions.Regex.Replace(json,
            $"(\"batchId\": {box2.Id},\\s*\"done\": )true", "$1false");
        File.WriteAllText(recordPath, json);
        using (var db = _f.Db())
        {
            db.ScanBatchItems.Remove(db.ScanBatchItems.Single(i => i.OriginalFileName == "d.jpg"));
            db.ScanBatches.Single(b => b.Id == box2.Id).Status = ScanBatchStatus.Uploading;
            db.SaveChanges();
        }

        _uploads.ResumeInterrupted();
        await _uploads.WhenIdleAsync();

        var after = Batches();
        Assert.Equal(2, after.Count);
        Assert.Equal(released[0].Id, after[0].Id); // Box 1 kept as it was
        Assert.NotEqual(box2.Id, after[1].Id);     // Box 2 redone from scratch
        Assert.Equal("Shop scans / Box 2", after[1].Name);
        Assert.Equal(["c.jpg", "d.jpg"], Items(after[1].Id).Select(i => i.OriginalFileName));
        Assert.All(Items(after[1].Id), i => Assert.Equal(ScanBatchItemState.Open, i.State));
        var resumed = _uploads.Get(result.Id, Alice);
        Assert.Equal("Done", resumed.State);
        Assert.Equal(4, resumed.Images); // the redone folder isn't counted twice
    }

    [Fact]
    public void Cancel_ThrowsAwayAnUploadStillArriving()
    {
        var id = Start(Zip(["a.jpg"])).Id;
        _uploads.Cancel(id, Alice);
        Assert.False(Directory.Exists(Path.Combine(_uploads.Root, id)));
        Assert.Empty(_uploads.List(Alice));
    }

    [Fact]
    public async Task PurgeExpired_DropsUploadsThatStoppedArriving_AfterADay()
    {
        var zip = Zip(["a.jpg"]);
        var id = Start(zip).Id;
        await Send(id, zip, 0, 5);

        _f.Clock.Advance(TimeSpan.FromHours(23));
        Assert.Equal(0, _uploads.PurgeExpired());
        _f.Clock.Advance(TimeSpan.FromHours(2));
        Assert.Equal(1, _uploads.PurgeExpired());
        Assert.False(Directory.Exists(Path.Combine(_uploads.Root, id)));
    }
}
