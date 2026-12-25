using System.Net.Mail;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.Email;

namespace OmniCard.Web.Api.Controllers;

/// <summary>The outgoing mail server (admin only), used for the codes customers set their kiosk PIN with. The password goes
/// in and never comes back.</summary>
[ServerEditionOnly]
[ApiController]
[ApiAuth(RequireAdmin = true)]
[Route("api/email-settings")]
public sealed class EmailSettingsController(SmtpEmailService email) : ControllerBase
{
    [HttpGet]
    public ActionResult<EmailSettingsDto> Get() => ToDto();

    [HttpPut]
    public ActionResult<EmailSettingsDto> Put([FromBody] EmailSettingsRequest request)
    {
        var host = Blank(request.Host);
        var from = Blank(request.FromAddress);
        if (host is not null && Uri.CheckHostName(host) == UriHostNameType.Unknown)
            return BadRequest(new { error = "Enter the mail server's name only, like smtp.example.com." });
        if (host is not null && request.Port is < 1 or > 65535) return BadRequest(new { error = "The port is 1 to 65535." });
        if (host is not null && (from is null || !MailAddress.TryCreate(from, out var parsed) || parsed.Address != from))
            return BadRequest(new { error = "Enter the email address the store sends from." });
        email.Save(new EmailSettings
        {
            Host = host,
            Port = request.Port,
            UseTls = request.UseTls,
            Username = Blank(request.Username),
            FromAddress = from,
            FromName = Blank(request.FromName),
        }, request.Password);
        return ToDto();
    }

    /// <summary>Sends a test message with the saved settings. A refusal is an answer, not an error.</summary>
    [HttpPost("test")]
    public async Task<ActionResult<EmailTestResultDto>> Test([FromBody] EmailTestRequest request, CancellationToken ct)
    {
        if (!MailAddress.TryCreate(request.To, out _)) return BadRequest(new { error = "Enter an email address to send the test to." });
        if (!email.Configured) return BadRequest(new { error = "Save the mail server first." });
        try
        {
            await email.SendAsync(request.To!, "OmniCard test message", "OmniCard can send email. Nothing else to do.", ct);
            return new EmailTestResultDto(true, null);
        }
        catch (Exception ex) when (ex is SmtpException or TimeoutException or InvalidOperationException or FormatException)
        {
            return new EmailTestResultDto(false, ex.InnerException is { } inner ? $"{ex.Message} {inner.Message}" : ex.Message);
        }
    }

    private static string? Blank(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private EmailSettingsDto ToDto()
    {
        var s = email.Get();
        return new EmailSettingsDto(s.Host, s.Port, s.UseTls, s.Username, s.FromAddress, s.FromName, email.HasPassword, s.IsComplete);
    }
}
