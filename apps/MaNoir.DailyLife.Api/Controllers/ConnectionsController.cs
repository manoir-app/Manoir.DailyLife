using MaNoir.DailyLife.Connectors;
using MaNoir.DailyLife.Contracts.Models;
using MaNoir.DailyLife.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace MaNoir.DailyLife.Api.Controllers;

/// <summary>The external sources (Home Assistant, Azure DevOps) of the signed-in user, and their synchronisation.</summary>
[ApiController]
[Route("v1.0/dailylife/connections")]
public sealed class ConnectionsController(ConnectorService connectors, ICurrentUser currentUser) : ControllerBase
{
    /// <summary>The state of every source, connected or not.</summary>
    [HttpGet]
    public async Task<IActionResult> GetStatuses(CancellationToken cancellationToken)
        => await Run(async () => Ok(await connectors.GetStatusesAsync(currentUser.UserId, cancellationToken)));

    /// <summary>Forgets a source and removes the lists and tasks imported from it.</summary>
    [HttpDelete("{type}")]
    public async Task<IActionResult> Disconnect(string type, CancellationToken cancellationToken)
        => await Run(async () =>
        {
            await connectors.DisconnectAsync(currentUser.UserId, type, cancellationToken);
            return NoContent();
        });

    /// <summary>Synchronises the sources of the caller now and returns their state.</summary>
    [HttpPost("sync")]
    public async Task<IActionResult> Sync(CancellationToken cancellationToken)
        => await Run(async () =>
        {
            await connectors.GetStatusesAsync(currentUser.UserId, cancellationToken);
            await connectors.SyncAllAsync(currentUser.UserId, cancellationToken);
            return Ok(await connectors.GetStatusesAsync(currentUser.UserId, cancellationToken));
        });

    [HttpGet("home_assistant/config")]
    public async Task<IActionResult> GetHomeAssistant(CancellationToken cancellationToken)
        => await Run(async () => Ok(await connectors.GetHomeAssistantAsync(currentUser.UserId, cancellationToken)));

    /// <summary>Saves the settings, checks the token, creates or removes the lists and synchronises.</summary>
    [HttpPut("home_assistant/config")]
    public async Task<IActionResult> SaveHomeAssistant([FromBody] HomeAssistantConfig config, CancellationToken cancellationToken)
        => await Run(async () =>
        {
            await connectors.SaveHomeAssistantAsync(currentUser.UserId, config, cancellationToken);
            return Ok(await connectors.GetHomeAssistantAsync(currentUser.UserId, cancellationToken));
        });

    [HttpGet("azure_devops/config")]
    public async Task<IActionResult> GetDevOps(CancellationToken cancellationToken)
        => await Run(async () => Ok(await connectors.GetDevOpsAsync(currentUser.UserId, cancellationToken)));

    /// <summary>The projects of the organisation, once the organisation and the PAT are saved. <c>q</c> filters them by name.</summary>
    [HttpGet("azure_devops/projects")]
    public async Task<IActionResult> GetDevOpsProjects([FromQuery(Name = "q")] string query, CancellationToken cancellationToken)
        => await Run(async () => Ok(await connectors.GetDevOpsProjectsAsync(currentUser.UserId, query, cancellationToken)));

    [HttpPut("azure_devops/config")]
    public async Task<IActionResult> SaveDevOps([FromBody] DevOpsConfig config, CancellationToken cancellationToken)
        => await Run(async () =>
        {
            await connectors.SaveDevOpsAsync(currentUser.UserId, config, cancellationToken);
            return Ok(await connectors.GetDevOpsAsync(currentUser.UserId, cancellationToken));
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
