namespace OmniCard.Api.Contracts;

/// <summary>The store's outgoing mail server. The password is never sent back, only whether one is saved.</summary>
public sealed record EmailSettingsDto(string? Host, int Port, bool UseTls, string? Username, string? FromAddress, string? FromName,
    bool HasPassword, bool Configured);

/// <summary><see cref="Password"/>: null keeps the saved one, empty removes it.</summary>
public sealed record EmailSettingsRequest(string? Host, int Port, bool UseTls, string? Username, string? FromAddress, string? FromName,
    string? Password);

public sealed record EmailTestRequest(string? To);

public sealed record EmailTestResultDto(bool Sent, string? Error);
