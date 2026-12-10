using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OmniCard.Data.Catalogs;
using OmniCard.Shared.Matching;

namespace OmniCard.Data.Transfer;

/// <summary>Where a transfer file being written has got to: a step and how far through all of it (0..1).</summary>
public sealed record TransferProgress(string Step, double Fraction);

/// <summary>
/// Writes OmniCard Personal's data directory into a transfer file (<see cref="TransferPackage"/>). Safe while
/// the app runs: the store is snapshotted with <c>VACUUM INTO</c> and pictures are only read.
/// </summary>
public static class TransferPackageWriter
{
    internal static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>Writes the transfer file of <paramref name="dataDirectory"/> to <paramref name="output"/>
    /// (through a temporary file, so a half-written one never has the real name).</summary>
    public static TransferManifest Write(string dataDirectory, string output, string appVersion,
        Action<TransferProgress>? progress = null, CancellationToken ct = default)
    {
        dataDirectory = Path.GetFullPath(dataDirectory);
        var storePath = SqliteStore.StorePath(dataDirectory);
        if (!File.Exists(storePath))
            throw new TransferException("There is no collection to move yet.");

        var outputFolder = Path.GetDirectoryName(Path.GetFullPath(output))!;
        Directory.CreateDirectory(outputFolder);
        var work = Path.Combine(outputFolder, $".work-{Guid.NewGuid():N}");
        Directory.CreateDirectory(work);
        var temp = output + ".tmp";
        try
        {
            progress?.Invoke(new TransferProgress("database", 0));
            var snapshot = Path.Combine(work, SqliteStore.StoreFileName);
            SqliteSnapshot.Create(storePath, snapshot);
            var tables = SqliteSnapshot.RowCounts(snapshot);
            var migration = SqliteSnapshot.LastMigration(snapshot);

            var pictures = DataDirectoryFiles.CarriedFolders
                .Select(folder => Path.Combine(dataDirectory, folder))
                .Where(Directory.Exists)
                .SelectMany(folder => Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories))
                .Where(file => !Path.GetFileName(file).StartsWith('.'))
                .ToList();
            var totalBytes = new FileInfo(snapshot).Length + pictures.Sum(f => new FileInfo(f).Length);
            long doneBytes = 0;
            void Advance(string step, long bytes)
            {
                doneBytes += bytes;
                progress?.Invoke(new TransferProgress(step, totalBytes == 0 ? 1 : Math.Min(1, (double)doneBytes / totalBytes)));
            }

            var entries = new List<TransferEntry>();
            var corrections = new Dictionary<string, int>(StringComparer.Ordinal);
            if (File.Exists(temp))
                File.Delete(temp);
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Create))
            {
                using (var db = File.OpenRead(snapshot))
                    entries.Add(AddEntry(zip, TransferPackage.StoreEntry, db, CompressionLevel.Optimal, ct));
                Advance("database", new FileInfo(snapshot).Length);

                foreach (var catalog in CatalogDatabases.All)
                {
                    var rows = ReadCorrections(dataDirectory, catalog);
                    if (rows.Count == 0)
                        continue;
                    corrections[catalog.Suffix] = rows.Count;
                    using var json = new MemoryStream(JsonSerializer.SerializeToUtf8Bytes(rows, Json));
                    entries.Add(AddEntry(zip, TransferPackage.CorrectionsEntry(catalog.Suffix), json, CompressionLevel.Optimal, ct));
                }

                foreach (var file in Directory.EnumerateFiles(dataDirectory, "*.json"))
                {
                    var name = Path.GetFileName(file);
                    if (DataDirectoryFiles.RuleFor(name) != TransferRule.Carry)
                        continue;
                    using var stream = File.OpenRead(file);
                    entries.Add(AddEntry(zip, TransferPackage.SettingsFolder + name, stream, CompressionLevel.Optimal, ct));
                }

                foreach (var file in pictures)
                {
                    ct.ThrowIfCancellationRequested();
                    var relative = Path.GetRelativePath(dataDirectory, file).Replace('\\', '/');
                    long length;
                    using (var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    {
                        length = stream.Length;
                        // Pictures are already compressed; packing them again only costs time.
                        entries.Add(AddEntry(zip, TransferPackage.FilesFolder + relative, stream, CompressionLevel.NoCompression, ct));
                    }
                    Advance("files", length);
                }

                var manifest = new TransferManifest(TransferPackage.FormatVersion, appVersion, migration, DateTime.UtcNow,
                    Environment.MachineName, dataDirectory, tables, corrections, entries);
                var manifestEntry = zip.CreateEntry(TransferPackage.ManifestEntry, CompressionLevel.Optimal);
                using (var stream = manifestEntry.Open())
                    JsonSerializer.Serialize(stream, manifest, Json);
                zip.Dispose();
                File.Move(temp, output, overwrite: true);
                progress?.Invoke(new TransferProgress("done", 1));
                return manifest;
            }
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
            try { Directory.Delete(work, recursive: true); } catch (IOException) { /* best effort */ }
        }
    }

    private static TransferEntry AddEntry(ZipArchive zip, string name, Stream source, CompressionLevel level, CancellationToken ct)
    {
        var entry = zip.CreateEntry(name, level);
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        long size = 0;
        using (var target = entry.Open())
        {
            var buffer = new byte[1 << 16];
            int read;
            while ((read = source.Read(buffer)) > 0)
            {
                ct.ThrowIfCancellationRequested();
                hash.AppendData(buffer, 0, read);
                target.Write(buffer, 0, read);
                size += read;
            }
        }
        return new TransferEntry(name, size, Convert.ToHexString(hash.GetHashAndReset()));
    }

    private static List<HashCorrection> ReadCorrections(string dataDirectory, CatalogDatabase catalog)
    {
        var path = SqliteStore.CatalogPath(dataDirectory, catalog.Suffix);
        if (!File.Exists(path))
            return [];
        try
        {
            using var ctx = CatalogDatabases.CreateContext(catalog,
                b => SqliteStore.ConfigureCatalog(b, SqliteSnapshot.Unpooled(path, readOnly: true)));
            return ctx.Set<HashCorrection>().AsNoTracking().OrderBy(h => h.Id).ToList();
        }
        catch (Exception ex) when (ex is SqliteException or InvalidOperationException)
        {
            return []; // a catalog that was never set up has no corrections table
        }
    }
}
