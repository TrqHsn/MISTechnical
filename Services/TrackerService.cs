using System.Text.Json;
using ADApi.Models;

namespace ADApi.Services;

public sealed class TrackerService : ITrackerService
{
    private static readonly SemaphoreSlim StoreLock = new(1, 1);
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    private readonly string _filePath;

    public TrackerService(IWebHostEnvironment environment)
    {
        _filePath = Path.Combine(environment.ContentRootPath, "App_Data", "tracker", "records.json");
    }

    public async Task<IReadOnlyList<TrackerItemResponse>> GetAllAsync(
        string ownerId,
        CancellationToken cancellationToken)
    {
        await StoreLock.WaitAsync(cancellationToken);
        try
        {
            var store = await ReadStoreAsync(cancellationToken);
            return store.Items
                .Where(item => item.OwnerId == ownerId)
                .OrderByDescending(item => item.CreatedAtUtc)
                .Select(ToResponse)
                .ToArray();
        }
        finally
        {
            StoreLock.Release();
        }
    }

    public async Task<TrackerItemResponse> CreateAsync(
        string ownerId,
        CreateTrackerRequest request,
        CancellationToken cancellationToken)
    {
        await StoreLock.WaitAsync(cancellationToken);
        try
        {
            var store = await ReadStoreAsync(cancellationToken);
            var now = DateTimeOffset.UtcNow;
            var item = new TrackerRecord
            {
                OwnerId = ownerId,
                Tn = request.Tn.Trim(),
                Username = request.Username.Trim(),
                ProductService = request.ProductService.Trim(),
                Jobsheet = request.Jobsheet,
                CreatedAtUtc = now,
                UpdatedAtUtc = now
            };
            store.Items.Add(item);
            await WriteStoreAsync(store, cancellationToken);
            return ToResponse(item);
        }
        finally
        {
            StoreLock.Release();
        }
    }

    public async Task<TrackerItemResponse?> GetByIdAsync(
        string ownerId,
        string id,
        CancellationToken cancellationToken)
    {
        await StoreLock.WaitAsync(cancellationToken);
        try
        {
            var store = await ReadStoreAsync(cancellationToken);
            var item = store.Items.FirstOrDefault(record => record.Id == id && record.OwnerId == ownerId);
            return item is null ? null : ToResponse(item);
        }
        finally
        {
            StoreLock.Release();
        }
    }

    public async Task<TrackerUpdateResult> UpdateAsync(
        string ownerId,
        string id,
        UpdateTrackerRequest request,
        CancellationToken cancellationToken)
    {
        await StoreLock.WaitAsync(cancellationToken);
        try
        {
            var store = await ReadStoreAsync(cancellationToken);
            var item = store.Items.FirstOrDefault(record => record.Id == id && record.OwnerId == ownerId);
            if (item is null)
                return new TrackerUpdateResult(null, Conflict: false);
            if (request.ExpectedUpdatedAtUtc != item.UpdatedAtUtc)
                return new TrackerUpdateResult(null, Conflict: true);

            item.Tn = request.Tn.Trim();
            item.Username = request.Username.Trim();
            item.ProductService = request.ProductService.Trim();
            item.Jobsheet = request.Jobsheet;
            item.JobsheetApproved = request.JobsheetApproved;
            item.PrRaised = request.PrRaised;
            item.PrFormNumber = request.PrRaised == "Yes" ? TrimOrEmpty(request.PrFormNumber) : string.Empty;
            item.PrApproved = request.PrApproved;
            item.PrNumber = request.PrApproved == "Yes" ? TrimOrEmpty(request.PrNumber) : string.Empty;
            item.Comment = TrimOrEmpty(request.Comment);
            Touch(item);

            await WriteStoreAsync(store, cancellationToken);
            return new TrackerUpdateResult(ToResponse(item), Conflict: false);
        }
        finally
        {
            StoreLock.Release();
        }
    }

    public async Task<TrackerItemResponse?> SetCompletedAsync(
        string ownerId,
        string id,
        bool completed,
        CancellationToken cancellationToken)
    {
        await StoreLock.WaitAsync(cancellationToken);
        try
        {
            var store = await ReadStoreAsync(cancellationToken);
            var item = store.Items.FirstOrDefault(record => record.Id == id && record.OwnerId == ownerId);
            if (item is null)
                return null;

            item.CompletedAtUtc = completed ? DateTimeOffset.UtcNow : null;
            Touch(item);
            await WriteStoreAsync(store, cancellationToken);
            return ToResponse(item);
        }
        finally
        {
            StoreLock.Release();
        }
    }

    public async Task<bool> DeleteCompletedAsync(
        string ownerId,
        string id,
        CancellationToken cancellationToken)
    {
        await StoreLock.WaitAsync(cancellationToken);
        try
        {
            var store = await ReadStoreAsync(cancellationToken);
            var index = store.Items.FindIndex(item =>
                item.Id == id && item.OwnerId == ownerId && item.CompletedAtUtc is not null);
            if (index < 0)
                return false;

            store.Items.RemoveAt(index);
            await WriteStoreAsync(store, cancellationToken);
            return true;
        }
        finally
        {
            StoreLock.Release();
        }
    }

    private async Task<TrackerStore> ReadStoreAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
            return new TrackerStore();

        await using var stream = new FileStream(
            _filePath, FileMode.Open, FileAccess.Read, FileShare.Read, 81920, FileOptions.Asynchronous);
        return await JsonSerializer.DeserializeAsync<TrackerStore>(stream, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("Tracker storage contains no valid data.");
    }

    private async Task WriteStoreAsync(TrackerStore store, CancellationToken cancellationToken)
    {
        var directory = Path.GetDirectoryName(_filePath)
            ?? throw new InvalidOperationException("Tracker storage directory is unavailable.");
        Directory.CreateDirectory(directory);
        var temporaryPath = $"{_filePath}.{Guid.NewGuid():N}.tmp";
        try
        {
            await using (var stream = new FileStream(
                temporaryPath, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, FileOptions.Asynchronous))
            {
                await JsonSerializer.SerializeAsync(stream, store, JsonOptions, cancellationToken);
                await stream.FlushAsync(cancellationToken);
                stream.Flush(flushToDisk: true);
            }

            File.Move(temporaryPath, _filePath, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
                File.Delete(temporaryPath);
        }
    }

    private static TrackerItemResponse ToResponse(TrackerRecord item) => new(
        item.Id,
        item.Tn,
        item.Username,
        item.ProductService,
        item.Jobsheet,
        item.JobsheetApproved,
        item.PrRaised,
        item.PrFormNumber,
        item.PrApproved,
        item.PrNumber,
        item.Comment,
        item.CreatedAtUtc,
        item.UpdatedAtUtc,
        item.CompletedAtUtc);

    private static string TrimOrEmpty(string? value) => value?.Trim() ?? string.Empty;

    private static void Touch(TrackerRecord item)
    {
        var now = DateTimeOffset.UtcNow;
        item.UpdatedAtUtc = now > item.UpdatedAtUtc ? now : item.UpdatedAtUtc.AddTicks(1);
    }
}
