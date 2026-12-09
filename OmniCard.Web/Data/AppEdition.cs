namespace OmniCard.Web.Data;

/// <summary>Which OmniCard this process is: the multi-user server (SQL Server) or the single-user
/// desktop app (SQLite files in the data directory). Plan: docs/superpowers/plans/2026-12-09-personal-edition.md.</summary>
public enum Edition
{
    /// <summary>OmniCard Server: SQL Server, users, sites, IIS / Windows service.</summary>
    Server,

    /// <summary>OmniCard Personal: one user on one PC, SQLite.</summary>
    Personal,
}

/// <summary>The running edition, from the <c>Edition</c> setting (<c>--edition personal</c>). Server
/// when unset.</summary>
public sealed record AppEdition(Edition Edition)
{
    public const string ConfigKey = "Edition";

    public bool IsPersonal => Edition == Edition.Personal;

    /// <summary>Reads the edition from configuration; an unknown value is an error rather than a silent
    /// fall-back to Server, which would point a Personal install at SQL Server.</summary>
    public static AppEdition From(IConfiguration configuration)
    {
        var value = configuration[ConfigKey];
        if (string.IsNullOrWhiteSpace(value))
            return new AppEdition(Edition.Server);
        if (Enum.TryParse<Edition>(value.Trim(), ignoreCase: true, out var edition) && Enum.IsDefined(edition))
            return new AppEdition(edition);
        throw new InvalidOperationException(
            $"Unknown {ConfigKey} '{value}'. Use '{Edition.Server}' or '{Edition.Personal}'.");
    }

    /// <summary>Folder under the user's local app data that holds the edition's settings and, for
    /// Personal, its data. Personal never shares Server's folder, so a PC that runs both keeps them apart.</summary>
    public string LocalAppDataFolder => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        IsPersonal ? "OmniCard Personal" : "OmniCard");
}
