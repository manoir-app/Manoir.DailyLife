using MaNoir.DailyLife.Calendar;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Api.Controllers;

/// <summary>The calendar events of the household.</summary>
[ApiController]
[Route("v1.0/dailylife/events")]
public sealed class CalendarController(CalendarLogic calendar) : ControllerBase
{
    /// <summary>The events of a period, from and to being yyyy-MM-dd and both defaulting to today.</summary>
    [HttpGet]
    public async Task<IActionResult> GetAgenda([FromQuery] string from, [FromQuery] string to, CancellationToken cancellationToken)
        => await Run(async () => Ok(await calendar.GetAgendaAsync(from, to, cancellationToken)));

    [HttpPost]
    public async Task<IActionResult> Create([FromBody] CreateCalendarEventRequest request, CancellationToken cancellationToken)
        => await Run(async () => Ok(await calendar.CreateEventAsync(request, cancellationToken)));

    [HttpPatch("{eventId}")]
    public async Task<IActionResult> Update(string eventId, [FromBody] UpdateCalendarEventRequest request, CancellationToken cancellationToken)
        => await Run(async () => Ok(await calendar.UpdateEventAsync(eventId, request, cancellationToken)));

    [HttpDelete("{eventId}")]
    public async Task<IActionResult> Delete(string eventId, CancellationToken cancellationToken)
        => await Run(async () =>
        {
            await calendar.DeleteEventAsync(eventId, cancellationToken);
            return NoContent();
        });

    private async Task<IActionResult> Run(System.Func<Task<IActionResult>> action)
    {
        try
        {
            return await action();
        }
        catch (TaskNotFoundException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (TaskValidationException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
    }
}
