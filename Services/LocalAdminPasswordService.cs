using System.Globalization;
using System.IO.Compression;
using System.Net;
using System.Text;
using System.Text.Json;
using CsvHelper;
using CsvHelper.Configuration;
using ADApi.Models;
using Microsoft.Extensions.Options;

namespace ADApi.Services;

public sealed class LocalAdminPasswordService(
    IHttpClientFactory httpClientFactory,
    IWebHostEnvironment environment,
    LocalAdminPasswordSettingsStore settingsStore,
    IOptions<LocalAdminPasswordOptions> options,
    ILogger<LocalAdminPasswordService> logger) : ILocalAdminPasswordService
{
    private readonly string _dataDirectory = Path.Combine(
        environment.ContentRootPath,
        "App_Data",
        "local-admin-password");
    private readonly string _cacheDirectory = Path.Combine(
        environment.ContentRootPath,
        "App_Data",
        "local-admin-password",
        "cache");
    private readonly LocalAdminPasswordOptions _options = options.Value;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly object _stateLock = new();
    private LocalAdminPasswordSearchRecord[] _records = [];
    private LocalAdminPasswordSettingsResponse _configuration = new("", "");
    private string _datasetStatus = "UNAVAILABLE";
    private DateTimeOffset? _lastSuccessfulDownloadUtc;
    private DateTimeOffset? _lastAttemptedDownloadUtc;
    private DateTimeOffset? _nextScheduledDownloadUtc;
    private string? _lastError;
    private bool _refreshInProgress;
    private volatile bool _hasDataset;
    private int _totalRecords;
    private string? _processingStatus;
    private bool _initialized;

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        if (_initialized)
            return;
        if (_options.MaximumZipBytes <= 0
            || _options.MaximumCsvBytes <= 0
            || _options.DownloadTimeoutSeconds <= 0)
        {
            throw new InvalidOperationException("Local Admin Password download limits must be positive values.");
        }

        Directory.CreateDirectory(_dataDirectory);
        Directory.CreateDirectory(_cacheDirectory);
        await settingsStore.InitializeAsync(cancellationToken);
        var storedState = await settingsStore.GetAsync(cancellationToken);
        _configuration = new(
            storedState.SourceZipUrl,
            storedState.DestinationBaseUrl);
        _datasetStatus = storedState.DatasetStatus;
        _lastSuccessfulDownloadUtc = storedState.LastSuccessfulDownloadUtc;
        _lastAttemptedDownloadUtc = storedState.LastAttemptedDownloadUtc;
        _lastError = storedState.LastError;
        _totalRecords = storedState.TotalRecords;

        var activePointer = Path.Combine(_cacheDirectory, "active");
        if (File.Exists(activePointer))
        {
            try
            {
                var generation = (await File.ReadAllTextAsync(activePointer, cancellationToken)).Trim();
                if (!Guid.TryParse(generation, out _))
                    throw new InvalidDataException("Cached dataset pointer is invalid.");

                var csvPath = Path.Combine(_cacheDirectory, generation, "data.csv");
                var cachedRecords = await ParseCsvAsync(csvPath, cancellationToken);
                Interlocked.Exchange(ref _records, BuildSearchRecords(cachedRecords));
                _hasDataset = true;
                _totalRecords = cachedRecords.Count;
                var metadataPath = Path.Combine(_cacheDirectory, generation, "metadata.json");
                if (File.Exists(metadataPath))
                {
                    try
                    {
                        var metadata = JsonSerializer.Deserialize<CacheMetadata>(
                            await File.ReadAllTextAsync(metadataPath, cancellationToken));
                        _lastSuccessfulDownloadUtc ??= metadata?.CompletedAtUtc;
                    }
                    catch (Exception exception) when (
                        exception is IOException or UnauthorizedAccessException or JsonException)
                    {
                        logger.LogWarning(exception, "Cached dataset metadata could not be read.");
                    }
                }
                if (_datasetStatus == "UNAVAILABLE")
                    _datasetStatus = "LATEST";
            }
            catch (Exception exception) when (
                exception is IOException
                or InvalidDataException
                or CsvHelperException
                or DecoderFallbackException
                or UnauthorizedAccessException)
            {
                logger.LogError(exception, "Unable to load the cached Local Admin Password dataset.");
                _datasetStatus = "UNAVAILABLE";
                _hasDataset = false;
                _totalRecords = 0;
                _lastError = "The cached dataset could not be loaded.";
                Interlocked.Exchange(ref _records, []);
            }
        }
        else
        {
            _datasetStatus = "UNAVAILABLE";
            _hasDataset = false;
            _totalRecords = 0;
        }

        _initialized = true;
    }

    public LocalAdminPasswordSettingsResponse GetSettings(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return Volatile.Read(ref _configuration);
    }

    public LocalAdminPasswordStatusResponse GetStatus(CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        lock (_stateLock)
        {
            var configuration = Volatile.Read(ref _configuration);
            return new LocalAdminPasswordStatusResponse(
                _datasetStatus,
                _lastSuccessfulDownloadUtc,
                _lastAttemptedDownloadUtc,
                _nextScheduledDownloadUtc,
                _totalRecords,
                _refreshInProgress,
                _processingStatus,
                _lastError,
                configuration.SourceZipUrl,
                configuration.DestinationBaseUrl);
        }
    }

    public async Task<LocalAdminPasswordSettingsResponse> SaveSettingsAsync(
        LocalAdminPasswordSettingsRequest request,
        CancellationToken cancellationToken)
    {
        var sourceZipUrl = ValidateHttpUrl(
            request.SourceZipUrl,
            "Source ZIP URL",
            allowQuery: true,
            allowFragment: false);
        var destinationBaseUrl = ValidateHttpUrl(
            request.DestinationBaseUrl,
            "Destination base URL",
            allowQuery: true,
            allowFragment: true);
        await settingsStore.SaveConfigurationAsync(
            sourceZipUrl,
            destinationBaseUrl,
            cancellationToken);

        var configuration = new LocalAdminPasswordSettingsResponse(sourceZipUrl, destinationBaseUrl);
        Interlocked.Exchange(ref _configuration, configuration);
        return configuration;
    }

    public LocalAdminPasswordSearchResponse Search(
        string query,
        int page,
        int pageSize,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var normalizedQuery = query.Trim();
        if (normalizedQuery.Length == 0)
            throw new ArgumentException("Enter a search term.", nameof(query));
        if (page < 1)
            throw new ArgumentOutOfRangeException(nameof(page), "Page must be greater than zero.");
        if (pageSize is not (25 or 50 or 100))
            throw new ArgumentOutOfRangeException(nameof(pageSize), "Page size must be 25, 50, or 100.");

        var configuration = Volatile.Read(ref _configuration);
        if (!Uri.TryCreate(configuration.DestinationBaseUrl, UriKind.Absolute, out var destinationBase))
            throw new InvalidOperationException("Configure a valid destination base URL before searching.");

        var activeRecords = Volatile.Read(ref _records);
        if (!_hasDataset && GetStatus(cancellationToken).DatasetStatus == "UNAVAILABLE")
            throw new InvalidOperationException("No usable dataset is available yet. Configure a source ZIP URL and download the latest file.");

        var matches = new List<LocalAdminPasswordSearchRecord>();
        foreach (var record in activeRecords)
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (record.SearchValue.Contains(normalizedQuery, StringComparison.OrdinalIgnoreCase))
                matches.Add(record);
        }
        var records = matches.ToArray();
        var skip = (long)(page - 1) * pageSize;
        var pageRecords = records
            .Skip(skip >= records.Length ? records.Length : (int)skip)
            .Take(pageSize)
            .Select(record => record with { OpenUrl = BuildSafeDestinationUrl(destinationBase, record.Identifier) })
            .ToArray();

        return new LocalAdminPasswordSearchResponse(
            pageRecords,
            records.Length,
            page,
            pageSize,
            (int)Math.Ceiling(records.Length / (double)pageSize));
    }

    public async Task<bool> RefreshAsync(CancellationToken cancellationToken)
    {
        if (!await _refreshLock.WaitAsync(0, cancellationToken))
            return false;

        string? temporaryDirectory = null;
        string? pendingGenerationDirectory = null;
        try
        {
            var attemptedAt = DateTimeOffset.UtcNow;
            lock (_stateLock)
            {
                _refreshInProgress = true;
                _processingStatus = "Downloading and processing the ZIP file...";
                _lastAttemptedDownloadUtc = attemptedAt;
                _lastError = null;
                if (!_hasDataset)
                    _datasetStatus = "UNAVAILABLE";
            }
            await PersistStatusAsync(cancellationToken);

            var configuration = Volatile.Read(ref _configuration);
            if (!Uri.TryCreate(configuration.SourceZipUrl, UriKind.Absolute, out var sourceUri))
                throw new RefreshFailureException("Configure a valid source ZIP URL before downloading.");

            temporaryDirectory = Path.Combine(_cacheDirectory, $"staging-{Guid.NewGuid():N}");
            Directory.CreateDirectory(temporaryDirectory);
            var zipPath = Path.Combine(temporaryDirectory, "source.zip");
            var csvPath = Path.Combine(temporaryDirectory, "data.csv");
            await DownloadZipAsync(sourceUri, zipPath, cancellationToken);

            List<ParsedCsvRecord> parsedRecords;
            await using (var zipStream = File.OpenRead(zipPath))
            using (var archive = new ZipArchive(zipStream, ZipArchiveMode.Read, leaveOpen: false))
            {
                var csvEntries = archive.Entries
                    .Where(entry => entry.Name.EndsWith(".csv", StringComparison.OrdinalIgnoreCase))
                    .ToArray();
                if (csvEntries.Length != 1)
                    throw new RefreshFailureException("The ZIP must contain exactly one CSV file.");
                if (csvEntries[0].Length > _options.MaximumCsvBytes)
                    throw new RefreshFailureException("The CSV file exceeds the configured processing limit.");

                await using var entryStream = csvEntries[0].Open();
                await using (var output = new FileStream(
                    csvPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    useAsync: true))
                {
                    await CopyBoundedAsync(entryStream, output, _options.MaximumCsvBytes, cancellationToken);
                }
                parsedRecords = await ParseCsvAsync(csvPath, cancellationToken);
            }

            var completedAt = DateTimeOffset.UtcNow;
            var generation = Guid.NewGuid().ToString("N");
            var generationDirectory = Path.Combine(_cacheDirectory, generation);
            pendingGenerationDirectory = generationDirectory;
            Directory.CreateDirectory(generationDirectory);
            File.Copy(zipPath, Path.Combine(generationDirectory, "source.zip"));
            File.Copy(csvPath, Path.Combine(generationDirectory, "data.csv"));
            await File.WriteAllTextAsync(
                Path.Combine(generationDirectory, "metadata.json"),
                JsonSerializer.Serialize(new CacheMetadata(completedAt)),
                cancellationToken);

            var pointerTemp = Path.Combine(_cacheDirectory, $"active-{Guid.NewGuid():N}.tmp");
            await File.WriteAllTextAsync(pointerTemp, generation, cancellationToken);
            File.Move(pointerTemp, Path.Combine(_cacheDirectory, "active"), overwrite: true);
            pendingGenerationDirectory = null;

            var searchRecords = BuildSearchRecords(parsedRecords);
            Interlocked.Exchange(ref _records, searchRecords);
            _hasDataset = true;
            lock (_stateLock)
            {
                _datasetStatus = "LATEST";
                _lastSuccessfulDownloadUtc = completedAt;
                _totalRecords = parsedRecords.Count;
                _lastError = null;
                _processingStatus = null;
            }
            await PersistStatusAsync(cancellationToken);
            CleanupOldGenerations(generation);
            logger.LogInformation(
                "Local Admin Password dataset refreshed with {RecordCount} records.",
                parsedRecords.Count);
            return true;
        }
        catch (Exception exception) when (
            exception is HttpRequestException
            or IOException
            or InvalidDataException
            or CsvHelperException
            or DecoderFallbackException
            or UnauthorizedAccessException
            or RefreshFailureException
            or TaskCanceledException)
        {
            var safeMessage = exception is RefreshFailureException
                ? exception.Message
                : "The download or CSV processing failed. The last valid dataset is still in use.";
            logger.LogWarning(exception, "Local Admin Password dataset refresh failed.");
            lock (_stateLock)
            {
                _datasetStatus = _hasDataset ? "CACHED" : "UNAVAILABLE";
                _lastError = safeMessage;
                _processingStatus = null;
            }
            await PersistStatusAsync(CancellationToken.None);
            return false;
        }
        finally
        {
            lock (_stateLock)
            {
                _refreshInProgress = false;
                _processingStatus = null;
            }
            if (temporaryDirectory is not null)
                TryDeleteDirectory(temporaryDirectory, "temporary refresh files");
            if (pendingGenerationDirectory is not null)
                TryDeleteDirectory(pendingGenerationDirectory, "uncommitted cache generation");
            _refreshLock.Release();
        }
    }

    public void SetNextScheduledDownload(DateTimeOffset nextDownloadUtc)
    {
        lock (_stateLock)
            _nextScheduledDownloadUtc = nextDownloadUtc;
    }

    private async Task DownloadZipAsync(
        Uri sourceUri,
        string destinationPath,
        CancellationToken cancellationToken)
    {
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(_options.DownloadTimeoutSeconds));
        using var client = httpClientFactory.CreateClient("LocalAdminPassword");
        using var response = await client.GetAsync(
            sourceUri,
            HttpCompletionOption.ResponseHeadersRead,
            timeout.Token);
        if (response.StatusCode != HttpStatusCode.OK)
            throw new RefreshFailureException($"The source ZIP returned HTTP {(int)response.StatusCode}.");
        if (response.Content.Headers.ContentLength is long contentLength
            && contentLength > _options.MaximumZipBytes)
            throw new RefreshFailureException("The ZIP file exceeds the configured download limit.");

        await using var input = await response.Content.ReadAsStreamAsync(timeout.Token);
        await using var output = new FileStream(
            destinationPath,
            FileMode.CreateNew,
            FileAccess.Write,
            FileShare.None,
            81920,
            useAsync: true);
        await CopyBoundedAsync(input, output, _options.MaximumZipBytes, timeout.Token);
    }

    private static async Task CopyBoundedAsync(
        Stream source,
        Stream destination,
        long maximumBytes,
        CancellationToken cancellationToken)
    {
        var buffer = new byte[81920];
        long totalBytes = 0;
        int bytesRead;
        while ((bytesRead = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            totalBytes += bytesRead;
            if (totalBytes > maximumBytes)
                throw new RefreshFailureException("The downloaded file exceeds its configured size limit.");
            await destination.WriteAsync(buffer.AsMemory(0, bytesRead), cancellationToken);
        }
    }

    private static async Task<List<ParsedCsvRecord>> ParseCsvAsync(
        string csvPath,
        CancellationToken cancellationToken)
    {
        await using var stream = new FileStream(
            csvPath,
            FileMode.Open,
            FileAccess.Read,
            FileShare.Read,
            81920,
            useAsync: true);
        using var textReader = new StreamReader(
            stream,
            new UTF8Encoding(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true),
            detectEncodingFromByteOrderMarks: true,
            leaveOpen: true);
        var csvConfiguration = new CsvConfiguration(CultureInfo.InvariantCulture)
        {
            BadDataFound = _ => throw new InvalidDataException("CSV contains malformed quoted data."),
            HeaderValidated = null,
            MissingFieldFound = null
        };
        using var csv = new CsvReader(textReader, csvConfiguration);
        var records = new List<ParsedCsvRecord>();
        if (!await csv.ReadAsync())
            throw new RefreshFailureException("The CSV file is empty.");
        csv.ReadHeader();
        if (csv.HeaderRecord is not { Length: >= 2 })
            throw new RefreshFailureException("The CSV must include at least two columns.");

        while (await csv.ReadAsync())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (csv.Parser.Count < 2)
                continue;
            var identifier = csv.GetField(0);
            var searchValue = csv.GetField(1);
            if (identifier is null || searchValue is null)
                continue;
            records.Add(new ParsedCsvRecord(identifier, searchValue));
        }

        return records;
    }

    private static LocalAdminPasswordSearchRecord[] BuildSearchRecords(
        IReadOnlyList<ParsedCsvRecord> records) =>
        records.Select(record => new LocalAdminPasswordSearchRecord(
            record.Identifier,
            record.SearchValue,
            string.Empty)).ToArray();

    private async Task PersistStatusAsync(CancellationToken cancellationToken)
    {
        string datasetStatus;
        DateTimeOffset? lastSuccess;
        DateTimeOffset? lastAttempt;
        string? lastError;
        int totalRecords;
        lock (_stateLock)
        {
            datasetStatus = _datasetStatus;
            lastSuccess = _lastSuccessfulDownloadUtc;
            lastAttempt = _lastAttemptedDownloadUtc;
            lastError = _lastError;
            totalRecords = _totalRecords;
        }
        await settingsStore.SaveStatusAsync(
            datasetStatus,
            lastSuccess,
            lastAttempt,
            lastError,
            totalRecords,
            cancellationToken);
    }

    private void CleanupOldGenerations(string activeGeneration)
    {
        try
        {
            foreach (var directory in Directory.EnumerateDirectories(_cacheDirectory))
            {
                var generation = Path.GetFileName(directory);
                if (!Guid.TryParse(generation, out _) || generation == activeGeneration)
                    continue;

                TryDeleteDirectory(directory, $"superseded cache generation {generation}");
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Unable to enumerate superseded Local Admin Password cache generations.");
        }
    }

    private void TryDeleteDirectory(string directory, string description)
    {
        if (!Directory.Exists(directory))
            return;

        try
        {
            Directory.Delete(directory, recursive: true);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(exception, "Unable to remove Local Admin Password {Description}.", description);
        }
    }

    private static string ValidateHttpUrl(
        string value,
        string name,
        bool allowQuery,
        bool allowFragment)
    {
        var trimmed = value.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri)
            || (uri.Scheme != Uri.UriSchemeHttp && uri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(uri.Host)
            || !string.IsNullOrEmpty(uri.UserInfo)
            || !allowQuery && !string.IsNullOrEmpty(uri.Query)
            || !allowFragment && !string.IsNullOrEmpty(uri.Fragment))
        {
            throw new ArgumentException($"{name} must be a valid HTTP or HTTPS URL.");
        }
        return uri.AbsoluteUri;
    }

    private static string BuildSafeDestinationUrl(Uri destinationBase, string identifier)
    {
        var escapedIdentifier = Uri.EscapeDataString(identifier);
        var baseUrl = destinationBase.AbsoluteUri;
        var fragmentIndex = baseUrl.IndexOf('#');
        string targetUrl;
        if (fragmentIndex >= 0 && fragmentIndex < baseUrl.Length - 1)
        {
            var fragmentRoute = baseUrl[(fragmentIndex + 1)..].TrimEnd('/');
            targetUrl = $"{baseUrl[..(fragmentIndex + 1)]}{fragmentRoute}/{escapedIdentifier}";
        }
        else
        {
            var path = destinationBase.GetLeftPart(UriPartial.Path).TrimEnd('/');
            targetUrl = $"{path}/{escapedIdentifier}{destinationBase.Query}";
        }

        var result = new Uri(targetUrl, UriKind.Absolute);
        if (!string.Equals(result.Scheme, destinationBase.Scheme, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(result.Authority, destinationBase.Authority, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("The destination URL could not be safely constructed.");
        }
        return result.AbsoluteUri;
    }

    private sealed record ParsedCsvRecord(string Identifier, string SearchValue);
    private sealed record CacheMetadata(DateTimeOffset CompletedAtUtc);

    private sealed class RefreshFailureException(string message) : Exception(message);
}
