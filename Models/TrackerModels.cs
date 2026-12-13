using System.ComponentModel.DataAnnotations;

namespace ADApi.Models;

/// <summary>Fields required to create a tracker item.</summary>
public sealed record CreateTrackerRequest
{
    [Required, StringLength(100)]
    public required string Tn { get; init; }

    [Required, StringLength(150)]
    public required string Username { get; init; }

    [Required, StringLength(200)]
    public required string ProductService { get; init; }

    [Required, RegularExpression("^(Yes|No)$")]
    public string Jobsheet { get; init; } = "Yes";
}

/// <summary>All editable fields of an existing tracker item.</summary>
public sealed record UpdateTrackerRequest
{
    [Required]
    public DateTimeOffset? ExpectedUpdatedAtUtc { get; init; }

    [Required, StringLength(100)]
    public required string Tn { get; init; }

    [Required, StringLength(150)]
    public required string Username { get; init; }

    [Required, StringLength(200)]
    public required string ProductService { get; init; }

    [Required, RegularExpression("^(Yes|No)$")]
    public required string Jobsheet { get; init; }

    [Required, RegularExpression("^(Yes|No|None)$")]
    public string JobsheetApproved { get; init; } = "None";

    [Required, RegularExpression("^(Yes|No|None)$")]
    public string PrRaised { get; init; } = "None";

    [StringLength(100)]
    public string PrFormNumber { get; init; } = string.Empty;

    [Required, RegularExpression("^(Yes|No|None)$")]
    public string PrApproved { get; init; } = "None";

    [StringLength(100)]
    public string PrNumber { get; init; } = string.Empty;

    [StringLength(2000)]
    public string Comment { get; init; } = string.Empty;
}

/// <summary>A tracker item visible to its owner.</summary>
public sealed record TrackerItemResponse(
    string Id,
    string Tn,
    string Username,
    string ProductService,
    string Jobsheet,
    string JobsheetApproved,
    string PrRaised,
    string PrFormNumber,
    string PrApproved,
    string PrNumber,
    string Comment,
    DateTimeOffset CreatedAtUtc,
    DateTimeOffset UpdatedAtUtc,
    DateTimeOffset? CompletedAtUtc);

internal sealed class TrackerStore
{
    public TrackerStore() { }

    public List<TrackerRecord> Items { get; set; } = [];
}

internal sealed class TrackerRecord
{
    public TrackerRecord() { }

    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public required string OwnerId { get; set; }
    public required string Tn { get; set; }
    public required string Username { get; set; }
    public required string ProductService { get; set; }
    public string Jobsheet { get; set; } = "Yes";
    public string JobsheetApproved { get; set; } = "None";
    public string PrRaised { get; set; } = "None";
    public string PrFormNumber { get; set; } = string.Empty;
    public string PrApproved { get; set; } = "None";
    public string PrNumber { get; set; } = string.Empty;
    public string Comment { get; set; } = string.Empty;
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset? CompletedAtUtc { get; set; }
}
