using System.IO.Compression;
using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.Backup;

namespace OmniCard.Web.Api.Controllers;

/// <summary>OmniCard Personal's backups (Settings ▸ Backup): list, make one now, download, delete, bring
/// one in from another PC, and restore (the app restarts to do it).</summary>
[PersonalEditionOnly]
[ApiAuth(RequireAdmin = true)]
public sealed class BackupsController(PersonalBackupService backups, IHostApplicationLifetime lifetime,
    ILogger<BackupsController> logger) : ApiControllerBase
{
    /// <summary>Largest backup accepted by <see cref="Upload"/>.</summary>
    public const long MaxUploadBytes = 2L * 1024 * 1024 * 1024;

    [HttpGet]
    public BackupListDto List() =>
        new(backups.List().Select(ToDto).ToList(), backups.LastDaily(), backups.Folder);

    [HttpPost]
    public BackupDto Create() => ToDto(backups.Create(BackupKind.Manual));

    [HttpGet("{name}/download")]
    public IActionResult Download(string name) =>
        backups.PathOf(name) is { } path
            ? PhysicalFile(path, "application/zip", name)
            : NotFound(new { error = "No such backup." });

    [HttpDelete("{name}")]
    public IActionResult Delete(string name) =>
        backups.Delete(name) ? NoContent() : NotFound(new { error = "No such backup." });

    /// <summary>Adds a backup made elsewhere (another PC) to the list, as a manual backup made now.</summary>
    [HttpPost("upload")]
    [RequestSizeLimit(MaxUploadBytes)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadBytes)]
    public async Task<IActionResult> Upload(IFormFile file, CancellationToken ct)
    {
        if (file is null || file.Length == 0)
            return BadRequest(new { error = "No file uploaded." });
        var temp = Path.Combine(backups.Folder, $".upload-{Guid.NewGuid():N}.zip");
        Directory.CreateDirectory(backups.Folder);
        try
        {
            await using (var stream = System.IO.File.Create(temp))
                await file.CopyToAsync(stream, ct);
            try
            {
                using var zip = ZipFile.OpenRead(temp);
                if (zip.GetEntry("manifest.json") is null)
                    return BadRequest(new { error = "That file isn't an OmniCard backup." });
            }
            catch (InvalidDataException)
            {
                return BadRequest(new { error = "That file isn't an OmniCard backup." });
            }
            return Ok(ToDto(backups.Adopt(temp)));
        }
        finally
        {
            if (System.IO.File.Exists(temp))
                System.IO.File.Delete(temp);
        }
    }

    /// <summary>Restores <paramref name="name"/>: OmniCard stops and, started again (the Personal app does
    /// that by itself), restores it before opening anything. The current data is backed up first.</summary>
    [HttpPost("{name}/restore")]
    public IActionResult Restore(string name)
    {
        if (!backups.RequestRestore(name))
            return NotFound(new { error = "No such backup." });
        logger.LogWarning("Restart requested to restore backup {Backup}", name);
        HttpContext.Response.OnCompleted(() =>
        {
            Environment.ExitCode = PersonalBackupService.RestartExitCode;
            lifetime.StopApplication();
            return Task.CompletedTask;
        });
        return Accepted(new { restarting = true });
    }

    private static BackupDto ToDto(BackupInfo b) => new(b.Name, b.CreatedUtc, b.SizeBytes, b.Kind.ToString());
}
