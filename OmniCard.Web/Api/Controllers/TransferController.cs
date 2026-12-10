using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Transfer;

namespace OmniCard.Web.Api.Controllers;

/// <summary>
/// OmniCard Personal's Settings ▸ Move to OmniCard Server: <c>POST</c> starts writing a transfer file in
/// the background, <c>GET</c> says how far it got and lists the files written, which can be downloaded or
/// deleted. The tray's "Create transfer file" uses the same endpoints.
/// </summary>
[PersonalEditionOnly]
[ApiAuth(RequireAdmin = true)]
[Route("api/transfer/export")]
public sealed class TransferExportController(TransferExportService exports) : ApiControllerBase
{
    [HttpGet]
    public TransferExportStatusDto Status() => exports.Status();

    [HttpPost]
    public TransferExportStatusDto Start() => exports.Start();

    [HttpGet("{name}/download")]
    public IActionResult Download(string name) =>
        exports.PathOf(name) is { } path
            ? PhysicalFile(path, "application/octet-stream", name)
            : NotFound(new { error = "No such transfer file." });

    [HttpDelete("{name}")]
    public IActionResult Delete(string name) =>
        exports.Delete(name) ? NoContent() : NotFound(new { error = "No such transfer file." });
}

/// <summary>
/// OmniCard Server's Settings ▸ Import from OmniCard Personal (admins). <c>GET</c> says whether this server
/// can take a transfer file (only one with no collection yet) and shows the latest import; <c>POST</c>
/// opens an upload → <c>PUT {id}?offset=</c> sends each piece (raw bytes, at most
/// <see cref="TransferImportService.ChunkSize"/>; 409 with <c>received</c> when it doesn't follow on) →
/// <c>POST {id}/finish</c> imports it in the background; <c>GET {id}</c> follows it.
/// </summary>
[ServerEditionOnly]
[ApiAuth(RequireAdmin = true)]
[Route("api/transfer/import")]
public sealed class TransferImportController(TransferImportService imports) : ApiControllerBase
{
    [HttpGet]
    public TransferImportStatusDto Status() => imports.Status();

    [HttpPost]
    public ActionResult<TransferImportDto> Start([FromBody] TransferImportStartRequest request)
    {
        if (AppAuthGate.CurrentUserId(HttpContext) is not { } userId)
            return Unauthorized();
        return Run(() => imports.Start(request, userId));
    }

    [HttpGet("{id}")]
    public ActionResult<TransferImportDto> Get(string id) => Run(() => imports.Get(id));

    [HttpPut("{id}")]
    [RequestSizeLimit(TransferImportService.ChunkSize + 64 * 1024)]
    public async Task<IActionResult> Append(string id, [FromQuery] long offset, CancellationToken ct)
    {
        try
        {
            return Ok(new { received = await imports.AppendAsync(id, offset, Request.Body, ct) });
        }
        catch (TransferOffsetException ex)
        {
            return Conflict(new { error = ex.Message, received = ex.Received });
        }
        catch (TransferImportException ex)
        {
            return StatusCode(ex.Status, new { error = ex.Message });
        }
    }

    [HttpPost("{id}/finish")]
    public ActionResult<TransferImportDto> Finish(string id)
    {
        try
        {
            return imports.Finish(id);
        }
        catch (TransferOffsetException ex)
        {
            return Conflict(new { error = ex.Message, received = ex.Received });
        }
        catch (TransferImportException ex)
        {
            return StatusCode(ex.Status, new { error = ex.Message });
        }
    }

    [HttpDelete("{id}")]
    public IActionResult Cancel(string id)
    {
        try
        {
            return imports.Cancel(id) ? NoContent() : NotFound(new { error = "Import not found." });
        }
        catch (TransferImportException ex)
        {
            return StatusCode(ex.Status, new { error = ex.Message });
        }
    }

    private ActionResult<TransferImportDto> Run(Func<TransferImportDto> action)
    {
        try
        {
            return action();
        }
        catch (TransferImportException ex)
        {
            return StatusCode(ex.Status, new { error = ex.Message });
        }
    }
}
