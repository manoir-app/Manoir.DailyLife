using MaNoir.DailyLife.Connectors;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Api.Controllers;

/// <summary>The lists and tasks of the household.</summary>
[ApiController]
[Route("v1.0/dailylife")]
public sealed class TasksController(TasksLogic tasks) : ControllerBase
{
    [HttpGet("tasks/overview")]
    public Task<TasksOverview> GetOverview(CancellationToken cancellationToken)
        => tasks.GetOverviewAsync(cancellationToken);

    [HttpGet("lists")]
    public Task<List<TaskListSummary>> GetLists([FromQuery] string category, CancellationToken cancellationToken)
        => tasks.GetListsAsync(category, cancellationToken);

    [HttpPost("lists")]
    public async Task<IActionResult> CreateList([FromBody] CreateTaskListRequest request, CancellationToken cancellationToken)
        => await Run(async () => Ok(await tasks.CreateListAsync(request, cancellationToken)));

    [HttpPatch("lists/{listId}")]
    public async Task<IActionResult> UpdateList(string listId, [FromBody] UpdateTaskListRequest request, CancellationToken cancellationToken)
        => await Run(async () => Ok(await tasks.UpdateListAsync(listId, request, cancellationToken)));

    [HttpDelete("lists/{listId}")]
    public async Task<IActionResult> DeleteList(string listId, CancellationToken cancellationToken)
        => await Run(async () =>
        {
            await tasks.DeleteListAsync(listId, cancellationToken);
            return NoContent();
        });

    /// <summary>The tasks, filtered. <c>status</c> is open (default), completed or all.</summary>
    [HttpGet("tasks")]
    public Task<List<TaskView>> GetTasks(
        [FromQuery] string listId,
        [FromQuery] string category,
        [FromQuery] string status,
        [FromQuery(Name = "q")] string search,
        CancellationToken cancellationToken)
        => tasks.GetTasksAsync(listId, category, status ?? TaskStatuses.Open, search, cancellationToken);

    [HttpPost("lists/{listId}/tasks")]
    public async Task<IActionResult> CreateTask(string listId, [FromBody] CreateTaskRequest request, CancellationToken cancellationToken)
        => await Run(async () => Ok(await tasks.CreateTaskAsync(listId, request, cancellationToken)));

    [HttpPatch("tasks/{taskId}")]
    public async Task<IActionResult> UpdateTask(string taskId, [FromBody] UpdateTaskRequest request, CancellationToken cancellationToken)
        => await Run(async () => Ok(await tasks.UpdateTaskAsync(taskId, request, cancellationToken)));

    [HttpDelete("tasks/{taskId}")]
    public async Task<IActionResult> DeleteTask(string taskId, CancellationToken cancellationToken)
        => await Run(async () =>
        {
            await tasks.DeleteTaskAsync(taskId, cancellationToken);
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
        catch (ConnectorException ex)
        {
            return Problem(ex.Message, statusCode: StatusCodes.Status502BadGateway);
        }
    }
}
