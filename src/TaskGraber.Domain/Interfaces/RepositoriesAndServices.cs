using System.Data;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;

namespace TaskGraber.Domain.Interfaces;

public record DiffLineItem(
    int? OldLineNumber,
    int? NewLineNumber,
    DiffLineKind Kind,
    string Prefix,
    string Text);

public record FileDiffResult(
    string FilePath,
    string BaselineLabel,
    string CurrentLabel,
    int AddedCount,
    int RemovedCount,
    string UnifiedDiffText,
    IReadOnlyList<DiffLineItem> Lines);

public record SqlQueryExecutionResult(
    bool Succeeded,
    string Message,
    long DurationMs,
    int RowCount,
    int AffectedRows,
    string CsvContent,
    IReadOnlyList<string> Columns,
    IReadOnlyList<IReadOnlyList<string>> Rows,
    SqlTestExecutionRecord PersistedRecord);

public record ObjectBoxCollectionStats(
    string BoxName,
    string EntityType,
    int Count,
    long ApproxPayloadBytes);

public record ObjectBoxRecordPreview(
    string BoxName,
    long EntityId,
    string PrimaryTitle,
    string SecondarySummary,
    bool HasBinaryPayload,
    bool IsImageBinary,
    long BinaryBytes,
    string JsonDocument,
    DateTime TimestampUtc);

public record ObjectBoxDatabaseSummary(
    string DatabaseDirectory,
    string DatabaseFilePath,
    long FileSizeBytes,
    DateTime LastModifiedUtc,
    IReadOnlyList<ObjectBoxCollectionStats> Boxes);

public record HistorySearchFilter(
    string QueryText = "",
    TaskLifecycleStatus? Status = null,
    DateTime? FromDateUtc = null,
    DateTime? ToDateUtc = null,
    bool OnlyWithImages = false,
    bool OnlyWithSqlTests = false);

public interface ITaskRepository
{
    Task<IReadOnlyList<TaskRecord>> GetAllAsync(CancellationToken ct = default);
    Task<TaskRecord?> GetByIdAsync(long id, CancellationToken ct = default);
    Task<TaskRecord?> GetByTaskNumberAsync(string taskNumber, CancellationToken ct = default);
    Task<TaskRecord> SaveAsync(TaskRecord task, CancellationToken ct = default);
    Task DeleteAsync(long id, CancellationToken ct = default);
    Task<string> SuggestNextTaskNumberAsync(CancellationToken ct = default);
}

public interface IBinaryAttachmentRepository
{
    Task<BinaryAttachmentBlob> StoreBinaryAsync(BinaryAttachmentBlob blob, CancellationToken ct = default);
    Task<BinaryAttachmentBlob?> GetBlobByIdAsync(long blobId, CancellationToken ct = default);
    Task<IReadOnlyList<BinaryAttachmentBlob>> GetBlobsForTaskAsync(long taskId, CancellationToken ct = default);
    Task DeleteBlobAsync(long blobId, CancellationToken ct = default);
    Task<string> MaterializeBlobToTempOrExportAsync(long blobId, string? targetDirectory = null, CancellationToken ct = default);
}

public interface IAiChatRepository
{
    Task<IReadOnlyList<AiChatMessageRecord>> GetMessagesForTaskAsync(long taskId, CancellationToken ct = default);
    Task<AiChatMessageRecord> AppendMessageAsync(AiChatMessageRecord message, CancellationToken ct = default);
    Task ClearMessagesForTaskAsync(long taskId, CancellationToken ct = default);
}

public interface ISqlExecutionRepository
{
    Task<SqlTestExecutionRecord> SaveExecutionAsync(SqlTestExecutionRecord record, CancellationToken ct = default);
    Task<IReadOnlyList<SqlTestExecutionRecord>> GetForTaskAsync(long taskId, CancellationToken ct = default);
    Task<IReadOnlyList<SqlTestExecutionRecord>> GetRecentAsync(int limit = 50, CancellationToken ct = default);
}

public interface ITaskHistoryRepository
{
    Task AppendEventAsync(TaskHistoryEventRecord entry, CancellationToken ct = default);
    Task<IReadOnlyList<TaskHistoryEventRecord>> GetForTaskAsync(long taskId, CancellationToken ct = default);
    Task<IReadOnlyList<TaskHistoryEventRecord>> GetRecentAsync(int limit = 200, CancellationToken ct = default);
}

public interface ISettingsRepository
{
    Task<AppSettingsRecord> LoadAsync(CancellationToken ct = default);
    Task SaveAsync(AppSettingsRecord settings, CancellationToken ct = default);
}

public interface IObjectBoxDatabaseInspector
{
    Task<ObjectBoxDatabaseSummary> GetSummaryAsync(CancellationToken ct = default);
    Task<IReadOnlyList<ObjectBoxRecordPreview>> BrowseBoxAsync(string boxName, string search = "", int limit = 200, CancellationToken ct = default);
    Task<byte[]?> GetRawBinaryPreviewAsync(long blobId, CancellationToken ct = default);
    Task DeleteRecordAsync(string boxName, long entityId, CancellationToken ct = default);
    Task CompactDatabaseAsync(CancellationToken ct = default);
    Task<string> BackupDatabaseAsync(string destinationFolder, CancellationToken ct = default);
}

public interface IDiffService
{
    Task<(string baselineContent, string sourceName)> CaptureInitialBaselineAsync(string filePath, CancellationToken ct = default);
    Task<FileDiffResult> ComputeDiffAsync(string filePath, string? savedBaselineContent, string? savedBaselineSource, CancellationToken ct = default);
    string DetectProjectNameFromPath(string filePath);
}

public interface ISqlTestRunnerService
{
    string BuildConnectionString(SqlConnectionProfile profile);
    Task<(bool ok, string message)> TestConnectionAsync(SqlConnectionProfile profile, CancellationToken ct = default);
    Task<SqlQueryExecutionResult> ExecuteQueryAsync(
        SqlConnectionProfile profile,
        string sqlScript,
        long? taskId,
        string taskNumber,
        CancellationToken ct = default);
}

public interface IAiAgentClientService
{
    Task<(bool ok, string statusMessage, IReadOnlyList<string> detectedCliAgents)> ProbeEnvironmentAndTestAsync(
        AppSettingsRecord settings,
        CancellationToken ct = default);

    Task<(bool ok, string replyText, string providerUsed, string modelUsed)> SendChatMessageAsync(
        AppSettingsRecord settings,
        TaskRecord? activeTaskContext,
        IReadOnlyList<AiChatMessageRecord> conversationHistory,
        string userPrompt,
        CancellationToken ct = default);
}

public interface IMarkdownTaskExporter
{
    Task<(string markdownFilePath, string markdownContent)> GenerateAndSaveTaskMarkdownAsync(
        TaskRecord task,
        AppSettingsRecord settings,
        string? outputDirectoryOverride = null,
        CancellationToken ct = default);
}
