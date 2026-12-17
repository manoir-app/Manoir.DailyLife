using MaNoir.DailyLife.Contracts.Models;
using Microsoft.AspNetCore.Mvc;

namespace MaNoir.DailyLife.Api.Controllers;

[ApiController]
[Route("v1.0/dailylife/today")]
public sealed class TodayController : ControllerBase
{
    [HttpGet]
    public ActionResult<TodaySummary> Get()
    {
        return Ok(new TodayLogic().GetSummary());
    }
}
