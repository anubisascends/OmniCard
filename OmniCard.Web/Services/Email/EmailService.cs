using System.Net;
using System.Net.Mail;
using System.Text;
using System.Text.Json;
using OmniCard.Shared.Settings;

namespace OmniCard.Web.Services.Email;

/// <summary>The store's outgoing mail server (<c>email-settings.json</c>). The password isn't here: it is in the encrypted
/// <see cref="ICredentialStore"/> under <see cref="SmtpEmailService.PasswordKey"/>.</summary>
public sealed class EmailSettings
{
    /// <summary>The SMTP server; empty = OmniCard sends no email.</summary>
    public string? Host { get; set; }
    public int Port { get; set; } = 587;
    /// <summary>STARTTLS. Off only for a relay on the store's own network.</summary>
    public bool UseTls { get; set; } = true;
    public string? Username { get; set; }
    public string? FromAddress { get; set; }
    /// <summary>The store's name, as customers see it.</summary>
    public string? FromName { get; set; }

    public bool IsComplete => !string.IsNullOrEmpty(Host) && !string.IsNullOrEmpty(FromAddress);
}

public interface IEmailService
{
    /// <summary>A mail server is set up. Doesn't say it works.</summary>
    bool Configured { get; }
    EmailSettings Get();
    /// <summary>Sends plain text; throws when the mail server refuses it or doesn't answer.</summary>
    Task SendAsync(string to, string subject, string text, CancellationToken ct = default);
}

public sealed class SmtpEmailService(IDataPathService dataPath, ICredentialStore credentials) : IEmailService
{
    public const string PasswordKey = "OmniCard_Smtp_Password";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(20);
    private static readonly JsonSerializerOptions JsonOptions = new() { WriteIndented = true };

    private readonly string _filePath = Path.Combine(dataPath.DataDirectory, "email-settings.json");
    private readonly object _lock = new();

    public bool Configured => Get().IsComplete;
    public bool HasPassword => credentials.Exists(PasswordKey);

    public EmailSettings Get()
    {
        lock (_lock)
        {
            try
            {
                return File.Exists(_filePath) ? JsonSerializer.Deserialize<EmailSettings>(File.ReadAllText(_filePath)) ?? new() : new();
            }
            catch (JsonException)
            {
                return new();
            }
        }
    }

    /// <summary>Saves the settings. <paramref name="password"/>: null keeps the saved one, empty removes it. The saved one
    /// is dropped when the server or user name changes, so it is never sent to a server it wasn't entered for.</summary>
    public void Save(EmailSettings settings, string? password)
    {
        lock (_lock)
        {
            var old = Get();
            var sameServer = string.Equals(old.Host, settings.Host, StringComparison.OrdinalIgnoreCase)
                             && old.Port == settings.Port && old.UseTls == settings.UseTls && old.Username == settings.Username;
            if (password is { Length: > 0 }) credentials.Set(PasswordKey, password);
            else if (password is not null || !sameServer) credentials.Delete(PasswordKey);
            File.WriteAllText(_filePath, JsonSerializer.Serialize(settings, JsonOptions));
        }
    }

    public async Task SendAsync(string to, string subject, string text, CancellationToken ct = default)
    {
        var s = Get();
        if (!s.IsComplete) throw new InvalidOperationException("No mail server is set up.");
        using var message = new MailMessage(new MailAddress(s.FromAddress!, s.FromName ?? "", Encoding.UTF8), new MailAddress(to))
        {
            Subject = subject,
            SubjectEncoding = Encoding.UTF8,
            Body = text,
            BodyEncoding = Encoding.UTF8,
            // Not QuotedPrintable: .NET encodes the line breaks too, which mail programs may show as one long line.
            BodyTransferEncoding = System.Net.Mime.TransferEncoding.Base64,
        };
        using var client = new SmtpClient(s.Host!, s.Port) { EnableSsl = s.UseTls };
        if (!string.IsNullOrEmpty(s.Username)) client.Credentials = new NetworkCredential(s.Username, credentials.Get(PasswordKey) ?? "");
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(Timeout);
        try
        {
            await client.SendMailAsync(message, limit.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TimeoutException("The mail server didn't answer in time.");
        }
    }
}
