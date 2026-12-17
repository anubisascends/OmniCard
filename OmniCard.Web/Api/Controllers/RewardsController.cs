using Microsoft.AspNetCore.Mvc;
using OmniCard.Api.Contracts;
using OmniCard.Web.Api.Infrastructure;
using OmniCard.Web.Services;
using OmniCard.Web.Services.Rewards;

namespace OmniCard.Web.Api.Controllers;

/// <summary>The customer reward program (Settings ▸ Reward program): its rates, what each department earns and the
/// levels. Only admins see and change them; anyone signed in may ask whether the program is on. Customers' points are
/// under <c>/api/customers/{id}/rewards</c>.</summary>
[ApiController]
[ApiAuth]
[ServerEditionOnly]
[Route("api/rewards")]
public sealed class RewardsController(RewardProgramService program, RewardService rewards) : ControllerBase
{
    [HttpGet("status")]
    [CounterSurface]
    public ActionResult<RewardStatusDto> Status()
    {
        var settings = program.Get();
        return new RewardStatusDto(settings.Enabled, settings.Enabled && settings.AllowRedemption);
    }

    [HttpGet]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<RewardProgramDto> Get() => program.Program();

    [HttpPut]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<RewardProgramDto> Save([FromBody] RewardProgramSaveRequest request) => Run(() => Ok(program.Update(request)));

    [HttpPost("levels")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<RewardLevelDto> CreateLevel([FromBody] RewardLevelSaveRequest request) => Run(() => Ok(program.CreateLevel(request)));

    [HttpPut("levels/{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<RewardLevelDto> UpdateLevel(int id, [FromBody] RewardLevelSaveRequest request) => Run(() => Ok(program.UpdateLevel(id, request)));

    [HttpPut("levels/order")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult<IReadOnlyList<RewardLevelDto>> Reorder([FromBody] RewardLevelReorderRequest request) =>
        Ok(program.ReorderLevels(request.Ids ?? []));

    /// <summary>Deletes a level; its customers move to the highest other level they qualify for.</summary>
    [HttpDelete("levels/{id:int}")]
    [ApiAuth(RequireAdmin = true)]
    public ActionResult DeleteLevel(int id) => Run(() =>
    {
        rewards.DeleteLevel(id);
        return NoContent();
    });

    private ActionResult Run(Func<ActionResult> action)
    {
        try
        {
            return action();
        }
        catch (RewardException ex)
        {
            return StatusCode(ex.StatusCode, new { error = ex.Message });
        }
    }
}
