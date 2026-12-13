using ADApi.Models;
using ADApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.Sqlite;

namespace ADApi.Controllers;

[ApiController]
[Route("api/local-admin-password")]
[Authorize(Policy = "Component:LocalAdminPassword")]
public sealed class LocalAdminPasswordController(
    ILocalAdminPasswordService service,
    ILogger<LocalAdminPasswordController> logger) : ControllerBase
{
    /// <summary>Returns the current source and destination URL configuration.</summary>
    [HttpGet("settings")]
    [ProducesResponseType<LocalAdminPasswordSettingsResponse>(StatusCodes.Status200OK)]
    public ActionResult<LocalAdminPasswordSettingsResponse> GetSettings(
        CancellationToken cancellationToken) =>
        Ok(service.GetSettings(cancellationToken));

    /// <summary>Saves validated source and destination URLs for future refreshes.</summary>
    [HttpPut("settings")]
    [ProducesResponseType<LocalAdminPasswordSettingsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<LocalAdminPasswordSettingsResponse>> SaveSettings(
        [FromBody] LocalAdminPasswordSettingsRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            return Ok(await service.SaveSettingsAsync(request, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid dataset configuration",
                Detail = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
        catch (SqliteException exception)
        {
            logger.LogError(exception, "Unable to save Local Admin Password configuration.");
            return StatusCode(StatusCodes.Status500InternalServerError, new ProblemDetails
            {
                Title = "Configuration could not be saved",
                Detail = "The saved configuration is temporarily unavailable.",
                Status = StatusCodes.Status500InternalServerError
            });
        }
    }

    /// <summary>Returns shared dataset status and scheduled refresh information.</summary>
    [HttpGet("status")]
    [ProducesResponseType<LocalAdminPasswordStatusResponse>(StatusCodes.Status200OK)]
    public ActionResult<LocalAdminPasswordStatusResponse> GetStatus(
        CancellationToken cancellationToken) =>
        Ok(service.GetStatus(cancellationToken));

    /// <summary>Searches column 2 of the cached CSV and returns a page of matching rows.</summary>
    [HttpGet("search")]
    [ProducesResponseType<LocalAdminPasswordSearchResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status400BadRequest)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status503ServiceUnavailable)]
    public ActionResult<LocalAdminPasswordSearchResponse> Search(
        [FromQuery] string q,
        CancellationToken cancellationToken,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25)
    {
        try
        {
            return Ok(service.Search(q, page, pageSize, cancellationToken));
        }
        catch (ArgumentException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid search request",
                Detail = exception.Message,
                Status = StatusCodes.Status400BadRequest
            });
        }
        catch (InvalidOperationException exception)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new ProblemDetails
            {
                Title = "Dataset unavailable",
                Detail = exception.Message,
                Status = StatusCodes.Status503ServiceUnavailable
            });
        }
    }

    /// <summary>Starts a shared dataset refresh and reports its result.</summary>
    [HttpPost("refresh")]
    [ProducesResponseType<LocalAdminPasswordStatusResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status409Conflict)]
    [ProducesResponseType<LocalAdminPasswordStatusResponse>(StatusCodes.Status502BadGateway)]
    [ProducesResponseType<ProblemDetails>(StatusCodes.Status500InternalServerError)]
    public async Task<ActionResult<LocalAdminPasswordStatusResponse>> Refresh(
        CancellationToken cancellationToken)
    {
        try
        {
            if (!await service.RefreshAsync(cancellationToken))
                return Conflict(new ProblemDetails
                {
                    Title = "Refresh already running",
                    Detail = "A dataset refresh is already running.",
                    Status = StatusCodes.Status409Conflict
                });

            var status = service.GetStatus(cancellationToken);
            return status.DatasetStatus == "LATEST"
                ? Ok(status)
                : StatusCode(StatusCodes.Status502BadGateway, status);
        }
        catch (SqliteException exception)
        {
            logger.LogError(exception, "Local Admin Password refresh status could not be saved.");
            return StatusCode(StatusCodes.Status500InternalServerError, new ProblemDetails
            {
                Title = "Refresh status could not be saved",
                Detail = "The dataset refresh status is temporarily unavailable.",
                Status = StatusCodes.Status500InternalServerError
            });
        }
    }
}
