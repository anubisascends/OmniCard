using OmniCard.Shared.Cards;

namespace OmniCard.Shared.Settings;

/// <summary>
/// Persisted configuration for watched scan folders: one folder per game on the server's disk, where a
/// scanner drops images (one subfolder per batch). A batch's files are left alone in the folder until
/// it starts — when someone presses Run, or (with <see cref="AutoProcess"/>) once they've gone
/// <see cref="QuietPeriodSeconds"/> without changing. Then they're taken in, moved to <c>_processed</c>
/// and matched in the background, and the batch shows up for review on the web Scan page.
/// </summary>
public sealed class ScanFolderSettings
{
    public const int DefaultQuietPeriodSeconds = 90;
    public const int MinQuietPeriodSeconds = 10;
    public const int MaxQuietPeriodSeconds = 3600;
    public const int DefaultRetentionDays = 14;
    public const int MinRetentionDays = 1;
    public const int MaxRetentionDays = 365;
    public const int DefaultMatchWorkers = 2;
    public const int MinMatchWorkers = 1;
    public const int MaxMatchWorkers = 16;

    /// <summary>Master switch for folder watching (default off). Batches already picked up still finish
    /// matching when this is off.</summary>
    public bool Enabled { get; set; }

    /// <summary>Start a batch on its own once its quiet period passes (default on). When off, a batch
    /// waits — its files untouched in the folder — until someone presses Run on the Scan page.</summary>
    public bool AutoProcess { get; set; } = true;

    /// <summary>Seconds a batch's files must go unchanged before it starts on its own. Each batch
    /// counts down separately.</summary>
    public int QuietPeriodSeconds { get; set; } = DefaultQuietPeriodSeconds;

    /// <summary>Delete a batch's original files from <c>_processed</c> once it's committed or discarded
    /// (default off: they're kept).</summary>
    public bool DeleteOriginalsOnClose { get; set; }

    /// <summary>Days a committed/discarded batch's stored images are kept before they're purged.</summary>
    public int RetentionDays { get; set; } = DefaultRetentionDays;

    /// <summary>How many batch images the background matcher works on at once (watched folders, saved
    /// and zip-uploaded batches alike); never more than the server's logical processors. Matching is
    /// CPU-bound (OCR), and each worker adds little memory (~10 MB measured): on a 6-core / 12-thread
    /// Ryzen 5 5600G, 150 scans matched at 43/min with 1 worker, 62 with 2, 115 with 4, 132 with 6.</summary>
    public int MatchWorkers { get; set; } = DefaultMatchWorkers;

    /// <summary>The worker count suggested for a server with <paramref name="processorCount"/> logical
    /// processors: a third of them, between 1 and 4. Past that the gain flattens (the cores are busy) and
    /// SQL Server, web requests and people scanning interactively need the rest.</summary>
    public static int SuggestedMatchWorkers(int processorCount) => Math.Clamp(processorCount / 3, 1, 4);

    public List<ScanFolderConfig> Folders { get; set; } = [];
}

/// <summary>One game's watched folder and the match settings its new batches start with.</summary>
public sealed class ScanFolderConfig
{
    public CardGame Game { get; set; }
    public string Path { get; set; } = "";
    public bool Enabled { get; set; } = true;
    public bool IsFoil { get; set; }
    public string Condition { get; set; } = "NM";
    /// <summary>The cards' language (CardLanguages code), or null for auto-detect.</summary>
    public string? Language { get; set; }
    /// <summary>"Sets (art fallback)" constraint; empty = all sets.</summary>
    public List<string> SetCodes { get; set; } = [];
    /// <summary>Storage location pre-selected when a batch is committed.</summary>
    public int? DefaultContainerId { get; set; }
    /// <summary>The scanner profile of the scanner saving into this folder; null = the default of the
    /// default location's site, else the overall default.</summary>
    public string? ScannerProfileId { get; set; }
}
