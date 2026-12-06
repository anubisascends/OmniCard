using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Shared.Security;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.ScanBatches;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// Scan ▸ Upload zip: a zip of scan images becomes background scan batches (one per top-level folder),
/// as if it had been dropped in a watched folder. <c>POST</c> opens an upload → <c>PUT {id}?offset=</c>
/// sends each piece (raw bytes, at most <see cref="ScanZipUploadService.ChunkSize"/>) → <c>POST
/// {id}/finish</c> unpacks it in the background; <c>GET {id}</c> says how far it got (to resume, or to
/// see what came of it). Needs <see cref="Permissions.ScanUpload"/>. The batches aren't site-scoped
/// until commit, like every other batch.
/// </summary>
[ApiController]
[ApiAuth]
[Route("api/scan/batches/zip")]
[RequirePermission(Permissions.ScanUpload)]
public sealed class ScanZipUploadsController(ScanZipUploadService uploads) : ControllerBase
{
    private int UserId => AppAuthGate.CurrentUserId(HttpContext) ?? 0;

    [HttpGet("limits")]
    public ActionResult<ScanZipUploadLimitsDto> Limits() =>
        new ScanZipUploadLimitsDto(ScanZipUploadService.MaxZipBytes, ScanZipUploadService.ChunkSize, CardScanController.MaxFileSize);

    /// <summary>The caller's unfinished and recently finished uploads.</summary>
    [HttpGet]
    public ActionResult<IReadOnlyList<ScanZipUploadDto>> List() => Ok(uploads.List(UserId));

    [HttpPost]
    public ActionResult<ScanZipUploadDto> Start([FromBody] ScanZipUploadStartRequest request)
    {
        if (AppAuthGate.CurrentUserId(HttpContext) is not { } userId)
            return Unauthorized();
        if (LocationsController.ParseGame(request.Game) is not { } game)
            return BadRequest(new { error = $"Unknown game '{request.Game}'" });
        var name = AppAuthGate.CurrentUsername(HttpContext) ?? $"User {userId}";
        return Run(() => uploads.Start(game, request, userId, name));
    }

    [HttpGet("{id}")]
    public ActionResult<ScanZipUploadDto> Get(string id) => Run(() => uploads.Get(id, UserId));

    /// <summary>One piece of the zip, as the raw request body, starting at <paramref name="offset"/>.
    /// 409 with <c>received</c> when it doesn't follow on from what the server has.</summary>
    [HttpPut("{id}")]
    [RequestSizeLimit(ScanZipUploadService.ChunkSize + 64 * 1024)]
    public async Task<IActionResult> Append(string id, [FromQuery] long offset, CancellationToken ct)
    {
        try
        {
            var received = await uploads.AppendAsync(id, UserId, offset, Request.Body, ct);
            return Ok(new { received });
        }
        catch (ScanZipOffsetException ex)
        {
            return Conflict(new { error = ex.Message, received = ex.Received });
        }
        catch (ScanBatchException ex)
        {
            return ToResult(ex);
        }
    }

    /// <summary>All of it has arrived: unpack it into batches in the background.</summary>
    [HttpPost("{id}/finish")]
    public ActionResult<ScanZipUploadDto> Finish(string id)
    {
        try
        {
            return uploads.Finish(id, UserId);
        }
        catch (ScanZipOffsetException ex)
        {
            return Conflict(new { error = ex.Message, received = ex.Received });
        }
        catch (ScanBatchException ex)
        {
            return ToResult(ex);
        }
    }

    /// <summary>Throw away an upload still arriving (or the record of a finished one).</summary>
    [HttpDelete("{id}")]
    public IActionResult Cancel(string id)
    {
        try
        {
            uploads.Cancel(id, UserId);
            return NoContent();
        }
        catch (ScanBatchException ex)
        {
            return ToResult(ex);
        }
    }

    private ActionResult Run<T>(Func<T> action)
    {
        try
        {
            return Ok(action());
        }
        catch (ScanBatchException ex)
        {
            return ToResult(ex);
        }
    }

    private ActionResult ToResult(ScanBatchException ex) => ex.Kind switch
    {
        ScanBatchErrorKind.NotFound => NotFound(new { error = ex.Message }),
        ScanBatchErrorKind.Forbidden => StatusCode(StatusCodes.Status403Forbidden, new { error = ex.Message }),
        ScanBatchErrorKind.BadRequest => BadRequest(new { error = ex.Message }),
        _ => Conflict(new { error = ex.Message }),
    };
}
