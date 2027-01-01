using MaNoir.DailyLife.Scheduling;
using MaNoir.DailyLife.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Api.Controllers;

/// <summary>The reminders of tasks and events, for the screens and for the house (greeting messages).</summary>
[ApiController]
[Route("v1.0/dailylife/reminders")]
public sealed class RemindersController(ScheduleLogic schedule) : ControllerBase
{
    /// <summary>The reminders due on a day (<c>date</c>, yyyy-MM-dd, default today), optionally of one <c>kind</c> (greeting or todo).</summary>
    [HttpGet]
    public async Task<IActionResult> Get([FromQuery] string date, [FromQuery] string kind, CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await schedule.GetRemindersAsync(date, kind, cancellationToken));
        }
        catch (TaskValidationException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
