using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services.Inventory;

namespace OmniCard.Web.Api.Controllers;

/// <summary>Store departments (Settings ▸ Departments). Anyone signed in reads them (product editors and reports
/// pick from them); changing them is admin-only, like the counter's tax settings, since a department's rate
/// decides the tax on every sale.</summary>
[ApiController]
[ApiAuth]
[Route("api/departments")]
public sealed class DepartmentsController(DepartmentService departments) : ControllerBase
{
    [HttpGet]
    public ActionResult<IReadOnlyList<DepartmentDto>> List([FromQuery] bool includeArchived = true) =>
        Ok(departments.List(includeArchived));

    [HttpPost]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<DepartmentDto> Create([FromBody] DepartmentSaveRequest request) =>
        Run(() => Ok(departments.Create(request)));

    [HttpPut("{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<DepartmentDto> Update(int id, [FromBody] DepartmentSaveRequest request) =>
        Run(() => Ok(departments.Update(id, request)));

    [HttpPost("{id:int}/archive")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<DepartmentDto> Archive(int id) => Run(() => Ok(departments.SetActive(id, active: false)));

    [HttpPost("{id:int}/restore")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<DepartmentDto> Restore(int id) => Run(() => Ok(departments.SetActive(id, active: true)));

    [HttpDelete("{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult Delete(int id) => Run(() =>
    {
        departments.Delete(id);
        return NoContent();
    });

    [HttpPut("order")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<IReadOnlyList<DepartmentDto>> Reorder([FromBody] DepartmentReorderRequest request) =>
        Ok(departments.Reorder(request.Ids ?? []));

    private ActionResult Run(Func<ActionResult> action)
    {
        try
        {
            return action();
        }
        catch (DepartmentException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
