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
public sealed class CalendarController(CalendarLogic calendar, EventLifecycleLogic lifecycle) : ControllerBase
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

    /// <summary>Starts an event now: its scenario runs and the presence of its participants follows. <c>users</c> limits the presence update (comma separated).</summary>
    [HttpPost("{eventId}/start")]
    public async Task<IActionResult> Start(string eventId, [FromQuery] string users, CancellationToken cancellationToken)
        => await Run(async () => Ok(await lifecycle.StartAsync(eventId, SplitUsers(users), cancellationToken)));

    /// <summary>Ends an event now.</summary>
    [HttpPost("{eventId}/end")]
    public async Task<IActionResult> End(string eventId, CancellationToken cancellationToken)
        => await Run(async () => Ok(await lifecycle.EndAsync(eventId, cancellationToken)));

    private static string[] SplitUsers(string users)
        => string.IsNullOrWhiteSpace(users) ? null : users.Split([',', ';', '|'], System.StringSplitOptions.RemoveEmptyEntries | System.StringSplitOptions.TrimEntries);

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
