namespace OmniCard.Data.Transfer;

/// <summary>What happens to a data-directory settings file when a collection moves to another OmniCard.</summary>
public enum TransferRule
{
    /// <summary>Carried, and written on the server unless it already has its own.</summary>
    Carry,
    /// <summary>About this machine (folder paths, run state): stays behind.</summary>
    MachineLocal,
    /// <summary>Never carried: configuration or secrets of this install.</summary>
    Never,
}

/// <summary>
/// Every settings file OmniCard keeps in its data directory, with its <see cref="TransferRule"/>. A new
/// settings file must be added here (<c>DataDirectoryFilesTests</c> checks the code against this list).
/// Files not listed are never carried.
/// </summary>
public static class DataDirectoryFiles
{
    public static readonly IReadOnlyDictionary<string, TransferRule> Settings =
        new Dictionary<string, TransferRule>(StringComparer.OrdinalIgnoreCase)
        {
            ["buy-list-settings.json"] = TransferRule.Carry,
            ["bulk-pricing.json"] = TransferRule.Carry,
            ["catalog-languages.json"] = TransferRule.Carry,
            ["catalog-languages-discovered.json"] = TransferRule.Carry,
            ["collection-presets.json"] = TransferRule.Carry,
            ["counter-settings.json"] = TransferRule.Carry,
            ["customer-hold-settings.json"] = TransferRule.Carry,
            ["ebay-selling.json"] = TransferRule.Carry,
            ["event-settings.json"] = TransferRule.Carry,
            ["intake-settings.json"] = TransferRule.Carry,
            ["kiosk-settings.json"] = TransferRule.Carry,
            ["order-import-templates.json"] = TransferRule.Carry,
            ["pricing-settings.json"] = TransferRule.Carry,
            ["reward-settings.json"] = TransferRule.Carry,
            ["sales-settings.json"] = TransferRule.Carry,
            ["scan-badge-settings.json"] = TransferRule.Carry,
            ["scanner-calibration.json"] = TransferRule.Carry,
            ["scanner-profiles.json"] = TransferRule.Carry,
            ["scanner-settings.json"] = TransferRule.Carry,
            ["set-code-overrides.json"] = TransferRule.Carry,
            ["slab-settings.json"] = TransferRule.Carry,
            // Watched folders are paths on this PC; the schedule is the server admin's to set.
            ["scan-folder-settings.json"] = TransferRule.MachineLocal,
            ["catalog-schedule.json"] = TransferRule.MachineLocal,
            ["catalog-schedule-state.json"] = TransferRule.MachineLocal,
            // The eBay sync's run state is this server's (the server connects eBay again).
            ["ebay-sync-state.json"] = TransferRule.MachineLocal,
            // This install's own configuration (connection strings, edition, port) and restore state.
            ["appsettings.json"] = TransferRule.Never,
            ["launcher.json"] = TransferRule.Never,
            ["datapath.json"] = TransferRule.Never,
            ["restore-pending.json"] = TransferRule.Never,
            // The mail server's password can't be carried, so neither is the rest.
            ["email-settings.json"] = TransferRule.Never,
            // eBay notifications are tied to this install's public address and verification token.
            ["ebay-sync-settings.json"] = TransferRule.Never,
            // Google Calendar's sign-in stays in this install's credential store, so the connection does too.
            ["google-calendar.json"] = TransferRule.Never,
        };

    /// <summary>Folders of pictures carried as they are: scan images (lots point at <c>scans/…</c>), scan
    /// batches' images, trade photos and the receipt logo. Cached card art (<c>card-images/</c>) is
    /// downloaded again by the server instead; <c>dataprotection-keys/</c> is never carried (eBay must be
    /// connected again on the server).</summary>
    public static readonly IReadOnlyList<string> CarriedFolders = ["scans", "scan-batches", "trades", "branding"];

    /// <summary>The rule for <paramref name="fileName"/>; files not listed are never carried.</summary>
    public static TransferRule RuleFor(string fileName) =>
        Settings.TryGetValue(fileName, out var rule) ? rule : TransferRule.Never;
}
