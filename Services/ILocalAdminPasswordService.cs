using ADApi.Models;

namespace ADApi.Services;

public interface ILocalAdminPasswordService
{
    Task InitializeAsync(CancellationToken cancellationToken);
    LocalAdminPasswordSettingsResponse GetSettings(CancellationToken cancellationToken);
    LocalAdminPasswordStatusResponse GetStatus(CancellationToken cancellationToken);
    Task<LocalAdminPasswordSettingsResponse> SaveSettingsAsync(
        LocalAdminPasswordSettingsRequest request,
        CancellationToken cancellationToken);
    LocalAdminPasswordSearchResponse Search(
        string query,
        int page,
        int pageSize,
        CancellationToken cancellationToken);
    Task<bool> RefreshAsync(CancellationToken cancellationToken);
    void SetNextScheduledDownload(DateTimeOffset nextDownloadUtc);
}
