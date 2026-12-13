using System.Globalization;
using ADApi.Models;
using Microsoft.Data.Sqlite;

namespace ADApi.Services;

public sealed class LocalAdminPasswordSettingsStore(IWebHostEnvironment environment)
{
    private readonly string _databasePath = Path.Combine(
        environment.ContentRootPath,
        "App_Data",
        "local-admin-password",
        "settings.db");

    public async Task InitializeAsync(CancellationToken cancellationToken)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_databasePath)!);
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            CREATE TABLE IF NOT EXISTS LocalAdminPasswordSettings (
                Id INTEGER NOT NULL PRIMARY KEY CHECK (Id = 1),
                SourceZipUrl TEXT NOT NULL DEFAULT '',
                DestinationBaseUrl TEXT NOT NULL DEFAULT '',
                DatasetStatus TEXT NOT NULL DEFAULT 'UNAVAILABLE',
                LastSuccessfulDownloadUtc TEXT NULL,
                LastAttemptedDownloadUtc TEXT NULL,
                LastError TEXT NULL,
                TotalRecords INTEGER NOT NULL DEFAULT 0
            );
            INSERT OR IGNORE INTO LocalAdminPasswordSettings (Id) VALUES (1);
            """;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task<StoredLocalAdminPasswordState> GetAsync(CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            SELECT SourceZipUrl, DestinationBaseUrl, DatasetStatus,
                   LastSuccessfulDownloadUtc, LastAttemptedDownloadUtc, LastError, TotalRecords
            FROM LocalAdminPasswordSettings WHERE Id = 1;
            """;
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        if (!await reader.ReadAsync(cancellationToken))
            throw new InvalidOperationException("Local Admin Password settings were not initialized.");

        return new StoredLocalAdminPasswordState(
            reader.GetString(0),
            reader.GetString(1),
            reader.GetString(2),
            ReadDate(reader, 3),
            ReadDate(reader, 4),
            reader.IsDBNull(5) ? null : reader.GetString(5),
            reader.GetInt32(6));
    }

    public async Task SaveConfigurationAsync(
        string sourceZipUrl,
        string destinationBaseUrl,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE LocalAdminPasswordSettings
            SET SourceZipUrl = $source, DestinationBaseUrl = $destination
            WHERE Id = 1;
            """;
        command.Parameters.AddWithValue("$source", sourceZipUrl);
        command.Parameters.AddWithValue("$destination", destinationBaseUrl);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    public async Task SaveStatusAsync(
        string datasetStatus,
        DateTimeOffset? lastSuccessfulDownloadUtc,
        DateTimeOffset? lastAttemptedDownloadUtc,
        string? lastError,
        int totalRecords,
        CancellationToken cancellationToken)
    {
        await using var connection = await OpenConnectionAsync(cancellationToken);
        await using var command = connection.CreateCommand();
        command.CommandText = """
            UPDATE LocalAdminPasswordSettings
            SET DatasetStatus = $status,
                LastSuccessfulDownloadUtc = $lastSuccess,
                LastAttemptedDownloadUtc = $lastAttempt,
                LastError = $error,
                TotalRecords = $records
            WHERE Id = 1;
            """;
        command.Parameters.AddWithValue("$status", datasetStatus);
        command.Parameters.AddWithValue(
            "$lastSuccess",
            (object?)FormatDate(lastSuccessfulDownloadUtc) ?? DBNull.Value);
        command.Parameters.AddWithValue(
            "$lastAttempt",
            (object?)FormatDate(lastAttemptedDownloadUtc) ?? DBNull.Value);
        command.Parameters.AddWithValue("$error", (object?)lastError ?? DBNull.Value);
        command.Parameters.AddWithValue("$records", totalRecords);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private async Task<SqliteConnection> OpenConnectionAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(
            new SqliteConnectionStringBuilder { DataSource = _databasePath }.ToString());
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    private static string? FormatDate(DateTimeOffset? value) =>
        value?.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static DateTimeOffset? ReadDate(SqliteDataReader reader, int ordinal) =>
        reader.IsDBNull(ordinal)
            ? null
            : DateTimeOffset.Parse(reader.GetString(ordinal), CultureInfo.InvariantCulture);
}

public sealed record StoredLocalAdminPasswordState(
    string SourceZipUrl,
    string DestinationBaseUrl,
    string DatasetStatus,
    DateTimeOffset? LastSuccessfulDownloadUtc,
    DateTimeOffset? LastAttemptedDownloadUtc,
    string? LastError,
    int TotalRecords);
