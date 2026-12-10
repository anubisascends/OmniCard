using System.IO.Compression;
using System.Security.Cryptography;
using System.Text.Json;
using OmniCard.Shared.Matching;

namespace OmniCard.Data.Transfer;

/// <summary>
/// Reads a transfer file (<see cref="TransferPackage"/>). <see cref="Open"/> checks it is one, that this
/// OmniCard can read its format, and that every entry its manifest lists is there with the right size;
/// each entry's SHA-256 is checked as it's read. Only entries the manifest lists are ever read, and a
/// picture's name is checked to stay inside its folder before anything is written.
/// </summary>
public sealed class TransferPackageReader : IDisposable
{
    private readonly ZipArchive _zip;
    private readonly Dictionary<string, TransferEntry> _entries;

    public TransferManifest Manifest { get; }

    private TransferPackageReader(ZipArchive zip, TransferManifest manifest)
    {
        _zip = zip;
        Manifest = manifest;
        _entries = manifest.Entries.ToDictionary(e => e.Name, StringComparer.Ordinal);
    }

    public static TransferPackageReader Open(string path)
    {
        ZipArchive zip;
        try
        {
            zip = ZipFile.OpenRead(path);
        }
        catch (InvalidDataException ex)
        {
            throw new TransferException("That file isn't an OmniCard transfer file (it isn't a zip).", ex);
        }
        try
        {
            var manifestEntry = zip.GetEntry(TransferPackage.ManifestEntry)
                ?? throw new TransferException("That file isn't an OmniCard transfer file (it has no manifest).");
            TransferManifest? manifest;
            try
            {
                using var stream = manifestEntry.Open();
                manifest = JsonSerializer.Deserialize<TransferManifest>(stream, TransferPackageWriter.Json);
            }
            catch (JsonException ex)
            {
                throw new TransferException("The transfer file's manifest can't be read.", ex);
            }
            if (manifest is null)
                throw new TransferException("The transfer file's manifest can't be read.");
            if (manifest.Format > TransferPackage.FormatVersion)
                throw new TransferException(
                    $"This transfer file was made by a newer OmniCard ({manifest.AppVersion}). Update OmniCard Server first.");
            if (!manifest.Entries.Any(e => e.Name == TransferPackage.StoreEntry))
                throw new TransferException("The transfer file holds no collection database.");
            foreach (var entry in manifest.Entries)
            {
                var zipEntry = zip.GetEntry(entry.Name)
                    ?? throw new TransferException($"The transfer file is incomplete: {entry.Name} is missing.");
                if (zipEntry.Length != entry.Size)
                    throw new TransferException($"The transfer file is damaged: {entry.Name} has the wrong size.");
            }
            return new TransferPackageReader(zip, manifest);
        }
        catch
        {
            zip.Dispose();
            throw;
        }
    }

    /// <summary>The pictures it carries (entries under <c>files/</c>).</summary>
    public IEnumerable<TransferEntry> Files =>
        Manifest.Entries.Where(e => e.Name.StartsWith(TransferPackage.FilesFolder, StringComparison.Ordinal));

    /// <summary>The settings files it carries, by file name.</summary>
    public IEnumerable<string> SettingsFiles =>
        Manifest.Entries.Where(e => e.Name.StartsWith(TransferPackage.SettingsFolder, StringComparison.Ordinal))
            .Select(e => e.Name[TransferPackage.SettingsFolder.Length..])
            .Where(name => name.Length > 0 && !name.Contains('/') && !name.Contains('\\'));

    /// <summary>Writes the store snapshot to <paramref name="target"/>.</summary>
    public void ExtractStore(string target) => Extract(TransferPackage.StoreEntry, target);

    /// <summary>The match corrections carried for one catalog (suffix as in
    /// <see cref="Catalogs.CatalogDatabases"/>), or none.</summary>
    public List<HashCorrection> ReadCorrections(string suffix)
    {
        var name = TransferPackage.CorrectionsEntry(suffix);
        if (!_entries.ContainsKey(name))
            return [];
        var bytes = ReadAll(name);
        return JsonSerializer.Deserialize<List<HashCorrection>>(bytes, TransferPackageWriter.Json) ?? [];
    }

    /// <summary>One carried settings file's content.</summary>
    public byte[] ReadSettings(string fileName) => ReadAll(TransferPackage.SettingsFolder + fileName);

    /// <summary>
    /// Copies one picture under <paramref name="dataDirectory"/> at the same place it had in the source data
    /// folder. A file already there is kept (returns false). Refuses a name that isn't inside one of
    /// <see cref="DataDirectoryFiles.CarriedFolders"/>.
    /// </summary>
    public bool CopyFile(TransferEntry entry, string dataDirectory)
    {
        var target = TargetPath(entry.Name, dataDirectory);
        if (File.Exists(target))
            return false;
        Directory.CreateDirectory(Path.GetDirectoryName(target)!);
        Extract(entry.Name, target);
        return true;
    }

    /// <summary>Where a picture entry goes under <paramref name="dataDirectory"/>.</summary>
    public static string TargetPath(string entryName, string dataDirectory)
    {
        if (!entryName.StartsWith(TransferPackage.FilesFolder, StringComparison.Ordinal))
            throw new TransferException($"'{entryName}' isn't a picture of the transfer file.");
        var relative = entryName[TransferPackage.FilesFolder.Length..];
        var parts = relative.Split('/');
        if (parts.Length < 2
            || !DataDirectoryFiles.CarriedFolders.Contains(parts[0], StringComparer.OrdinalIgnoreCase)
            || parts.Any(p => p.Length == 0 || p == "." || p == ".." || p.Contains('\\') || p.Contains(':')))
            throw new TransferException($"The transfer file names a picture outside its folders: '{entryName}'.");
        var root = Path.GetFullPath(dataDirectory);
        var target = Path.GetFullPath(Path.Combine([root, .. parts]));
        if (!target.StartsWith(root.TrimEnd(Path.DirectorySeparatorChar) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
            throw new TransferException($"The transfer file names a picture outside its folders: '{entryName}'.");
        return target;
    }

    private void Extract(string name, string target)
    {
        var expected = Expected(name);
        var temp = target + ".part";
        try
        {
            using (var source = _zip.GetEntry(name)!.Open())
            using (var output = File.Create(temp))
                Verify(name, expected, source, output);
            File.Move(temp, target, overwrite: true);
        }
        finally
        {
            if (File.Exists(temp))
                File.Delete(temp);
        }
    }

    private byte[] ReadAll(string name)
    {
        var expected = Expected(name);
        using var source = _zip.GetEntry(name)!.Open();
        using var buffer = new MemoryStream();
        Verify(name, expected, source, buffer);
        return buffer.ToArray();
    }

    private TransferEntry Expected(string name) =>
        _entries.TryGetValue(name, out var entry)
            ? entry
            : throw new TransferException($"The transfer file's manifest doesn't list {name}.");

    private static void Verify(string name, TransferEntry expected, Stream source, Stream output)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        var buffer = new byte[1 << 16];
        long size = 0;
        int read;
        while ((read = source.Read(buffer)) > 0)
        {
            hash.AppendData(buffer, 0, read);
            output.Write(buffer, 0, read);
            size += read;
        }
        if (size != expected.Size || !Convert.ToHexString(hash.GetHashAndReset()).Equals(expected.Sha256, StringComparison.OrdinalIgnoreCase))
            throw new TransferException($"The transfer file is damaged: {name} doesn't match its checksum. Make a new transfer file.");
    }

    public void Dispose() => _zip.Dispose();
}
