using System.ComponentModel.DataAnnotations;

namespace ADApi.Models;

/// <summary>Configuration for the shared Local Admin Password dataset.</summary>
public sealed record LocalAdminPasswordSettingsRequest
{
    /// <summary>Absolute HTTP or HTTPS URL for the source ZIP archive.</summary>
    [Required, MaxLength(2048)]
    public required string SourceZipUrl { get; init; }

    /// <summary>Base URL used to construct safe links from CSV identifiers.</summary>
    [Required, MaxLength(2048)]
    public required string DestinationBaseUrl { get; init; }
}

/// <summary>Configured source and destination URLs for the dataset.</summary>
public sealed record LocalAdminPasswordSettingsResponse(
    string SourceZipUrl,
    string DestinationBaseUrl);

/// <summary>A CSV row returned by a Local Admin Password search.</summary>
public sealed record LocalAdminPasswordSearchRecord(
    string Identifier,
    string SearchValue,
    string OpenUrl);

/// <summary>A paginated collection of matching CSV rows.</summary>
public sealed record LocalAdminPasswordSearchResponse(
    IReadOnlyList<LocalAdminPasswordSearchRecord> Records,
    int TotalMatches,
    int Page,
    int PageSize,
    int TotalPages);

/// <summary>Shared dataset health, refresh, and schedule information.</summary>
public sealed record LocalAdminPasswordStatusResponse(
    string DatasetStatus,
    DateTimeOffset? LastSuccessfulDownloadUtc,
    DateTimeOffset? LastAttemptedDownloadUtc,
    DateTimeOffset? NextScheduledDownloadUtc,
    int TotalRecords,
    bool RefreshInProgress,
    string? ProcessingStatus,
    string? LastError,
    string SourceZipUrl,
    string DestinationBaseUrl);
