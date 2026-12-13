using ADApi.Models;

namespace ADApi.Services;

public sealed record TrackerUpdateResult(TrackerItemResponse? Item, bool Conflict);

public interface ITrackerService
{
    Task<IReadOnlyList<TrackerItemResponse>> GetAllAsync(string ownerId, CancellationToken cancellationToken);
    Task<TrackerItemResponse> CreateAsync(string ownerId, CreateTrackerRequest request, CancellationToken cancellationToken);
    Task<TrackerItemResponse?> GetByIdAsync(string ownerId, string id, CancellationToken cancellationToken);
    Task<TrackerUpdateResult> UpdateAsync(string ownerId, string id, UpdateTrackerRequest request, CancellationToken cancellationToken);
    Task<TrackerItemResponse?> SetCompletedAsync(string ownerId, string id, bool completed, CancellationToken cancellationToken);
    Task<bool> DeleteCompletedAsync(string ownerId, string id, CancellationToken cancellationToken);
}
