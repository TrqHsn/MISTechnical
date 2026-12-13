using System.Security.Claims;
using ADApi.Models;
using ADApi.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace ADApi.Controllers;

[ApiController]
[Route("api/tracker")]
[Authorize(Policy = "Component:Forms")]
public sealed class TrackerController(
    ITrackerService trackerService,
    ILogger<TrackerController> logger) : ControllerBase
{
    [HttpGet]
    public async Task<ActionResult<IReadOnlyList<TrackerItemResponse>>> GetAll(CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        if (ownerId is null)
            return Unauthorized();

        try
        {
            return Ok(await trackerService.GetAllAsync(ownerId, cancellationToken));
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Unable to load tracker items");
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "Unable to load tracker items." });
        }
    }

    [HttpGet("{id}")]
    public async Task<ActionResult<TrackerItemResponse>> GetById(string id, CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        if (ownerId is null)
            return Unauthorized();

        try
        {
            var item = await trackerService.GetByIdAsync(ownerId, id, cancellationToken);
            return item is null ? NotFound() : Ok(item);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Unable to load tracker item {TrackerId}", id);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "Unable to load tracker item." });
        }
    }

    [HttpPost]
    public async Task<ActionResult<TrackerItemResponse>> Create(
        [FromBody] CreateTrackerRequest request,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        if (ownerId is null)
            return Unauthorized();

        try
        {
            var item = await trackerService.CreateAsync(ownerId, request, cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = item.Id }, item);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Unable to create tracker item");
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "Unable to create tracker item." });
        }
    }

    [HttpPut("{id}")]
    public async Task<ActionResult<TrackerItemResponse>> Update(
        string id,
        [FromBody] UpdateTrackerRequest request,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        if (ownerId is null)
            return Unauthorized();

        try
        {
            var result = await trackerService.UpdateAsync(ownerId, id, request, cancellationToken);
            if (result.Conflict)
                return Conflict(new { error = "This tracker record has changed. Reload it before saving again." });
            return result.Item is null ? NotFound() : Ok(result.Item);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Unable to update tracker item {TrackerId}", id);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "Unable to update tracker item." });
        }
    }

    [HttpPost("{id}/complete")]
    public Task<ActionResult<TrackerItemResponse>> Complete(string id, CancellationToken cancellationToken) =>
        SetCompletedAsync(id, completed: true, cancellationToken);

    [HttpPost("{id}/reopen")]
    public Task<ActionResult<TrackerItemResponse>> Reopen(string id, CancellationToken cancellationToken) =>
        SetCompletedAsync(id, completed: false, cancellationToken);

    [HttpDelete("{id}")]
    public async Task<IActionResult> DeleteCompleted(string id, CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        if (ownerId is null)
            return Unauthorized();

        try
        {
            return await trackerService.DeleteCompletedAsync(ownerId, id, cancellationToken)
                ? NoContent()
                : NotFound();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Unable to delete completed tracker item {TrackerId}", id);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "Unable to delete completed tracker item." });
        }
    }

    private async Task<ActionResult<TrackerItemResponse>> SetCompletedAsync(
        string id,
        bool completed,
        CancellationToken cancellationToken)
    {
        var ownerId = GetOwnerId();
        if (ownerId is null)
            return Unauthorized();

        try
        {
            var item = await trackerService.SetCompletedAsync(ownerId, id, completed, cancellationToken);
            return item is null ? NotFound() : Ok(item);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogError(exception, "Unable to change completion state for tracker item {TrackerId}", id);
            return StatusCode(StatusCodes.Status500InternalServerError, new { error = "Unable to update tracker item." });
        }
    }

    private string? GetOwnerId() =>
        User.FindFirstValue("sub") ?? User.FindFirstValue(ClaimTypes.NameIdentifier);
}
