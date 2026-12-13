namespace ADApi.Models;

public sealed class LocalAdminPasswordOptions
{
    public long MaximumZipBytes { get; set; } = 100L * 1024 * 1024;
    public long MaximumCsvBytes { get; set; } = 500L * 1024 * 1024;
    public int DownloadTimeoutSeconds { get; set; } = 180;
}
