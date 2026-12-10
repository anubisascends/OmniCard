namespace OmniCard.Data.Transfer;

/// <summary>
/// A transfer file (<c>.omnicard</c>): everything OmniCard Personal holds, packed to move onto OmniCard
/// Server. It is a zip of
/// <list type="bullet">
/// <item><c>manifest.json</c> (<see cref="TransferManifest"/>): format, versions, row counts, and the
/// size + SHA-256 of every other entry;</item>
/// <item><c>db/omnicard.db</c>: a consistent snapshot of the store (<c>VACUUM INTO</c>);</item>
/// <item><c>corrections/&lt;suffix&gt;.json</c>: each game's match corrections (the catalogs themselves are
/// downloaded again on the server);</item>
/// <item><c>settings/&lt;file&gt;.json</c>: the settings files <see cref="DataDirectoryFiles"/> marks to carry;</item>
/// <item><c>files/&lt;folder&gt;/…</c>: the data directory's folders of pictures (<see cref="DataDirectoryFiles.CarriedFolders"/>).</item>
/// </list>
/// Written by <see cref="TransferPackageWriter"/>, read by <see cref="TransferPackageReader"/>, applied by
/// <see cref="TransferImporter"/>.
/// </summary>
public static class TransferPackage
{
    public const string Extension = ".omnicard";

    /// <summary>Bumped when the layout changes in a way an older server can't read.</summary>
    public const int FormatVersion = 1;

    public const string ManifestEntry = "manifest.json";
    public const string StoreEntry = "db/" + SqliteStore.StoreFileName;
    public const string CorrectionsFolder = "corrections/";
    public const string SettingsFolder = "settings/";
    public const string FilesFolder = "files/";

    /// <summary>The corrections entry of one game's catalog (suffix as in <see cref="Catalogs.CatalogDatabases"/>).</summary>
    public static string CorrectionsEntry(string suffix) => $"{CorrectionsFolder}{suffix.ToLowerInvariant()}.json";
}

/// <summary>What a transfer file says about itself.</summary>
/// <param name="Format">Layout version (<see cref="TransferPackage.FormatVersion"/>).</param>
/// <param name="AppVersion">The OmniCard that wrote it.</param>
/// <param name="Migration">The last store migration applied to the snapshot.</param>
/// <param name="CreatedUtc">When it was written.</param>
/// <param name="MachineName">The PC it came from.</param>
/// <param name="SourceDataDirectory">The data folder it came from (stored paths under it are moved to the
/// server's).</param>
/// <param name="Tables">Rows per store table.</param>
/// <param name="Corrections">Match corrections per game catalog suffix.</param>
/// <param name="Entries">Every other entry with its size and SHA-256.</param>
public sealed record TransferManifest(
    int Format,
    string AppVersion,
    string? Migration,
    DateTime CreatedUtc,
    string MachineName,
    string SourceDataDirectory,
    IReadOnlyDictionary<string, long> Tables,
    IReadOnlyDictionary<string, int> Corrections,
    IReadOnlyList<TransferEntry> Entries);

/// <summary>One entry of a transfer file: its name in the zip, its size and its SHA-256 (hex).</summary>
public sealed record TransferEntry(string Name, long Size, string Sha256);

/// <summary>Something wrong with a transfer file or with where it's going; the message is meant for the
/// person importing it.</summary>
public sealed class TransferException(string message, Exception? inner = null) : Exception(message, inner);
