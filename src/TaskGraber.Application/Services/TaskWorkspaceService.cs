using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;

namespace TaskGraber.Application.Services;

public record HistoryAnalyticsSummary(
    int TotalTasks,
    int ActiveTasks,
    int ResolvedTasks,
    int TotalModifiedFiles,
    int TotalBinaryAttachments,
    int TotalImagesCount);

public sealed class TaskWorkspaceService
{
    private readonly ITaskRepository _taskRepo;
    private readonly IBinaryAttachmentRepository _blobRepo;
    private readonly ISqlExecutionRepository _sqlRepo;
    private readonly IAiChatRepository _chatRepo;
    private readonly ITaskHistoryRepository _historyRepo;
    private readonly IDiffService _diffService;

    public TaskWorkspaceService(
        ITaskRepository taskRepo,
        IBinaryAttachmentRepository blobRepo,
        ISqlExecutionRepository sqlRepo,
        IAiChatRepository chatRepo,
        ITaskHistoryRepository historyRepo,
        IDiffService diffService)
    {
        _taskRepo = taskRepo;
        _blobRepo = blobRepo;
        _sqlRepo = sqlRepo;
        _chatRepo = chatRepo;
        _historyRepo = historyRepo;
        _diffService = diffService;
    }

    public async Task<TaskModifiedFileEntry> CreateModifiedFileEntryAsync(
        string filePath,
        string? customProjectName = null,
        CancellationToken ct = default)
    {
        var fullPath = Path.GetFullPath(filePath.Trim());
        var projectName = string.IsNullOrWhiteSpace(customProjectName)
            ? _diffService.DetectProjectNameFromPath(fullPath)
            : customProjectName.Trim();

        var (baseline, source) = await _diffService.CaptureInitialBaselineAsync(fullPath, ct);
        var diff = await _diffService.ComputeDiffAsync(fullPath, baseline, source, ct);

        return new TaskModifiedFileEntry
        {
            EntryId = Guid.NewGuid(),
            ProjectName = projectName,
            FileName = Path.GetFileName(fullPath),
            FilePath = fullPath,
            BaselineContent = baseline,
            BaselineSource = source,
            AddedLines = diff.AddedCount,
            RemovedLines = diff.RemovedCount,
            TrackedAtUtc = DateTime.UtcNow
        };
    }

    public async Task<TaskAttachmentMetadata> StoreFileAttachmentAsync(
        long taskId,
        string taskNumber,
        string filePath,
        CancellationToken ct = default)
    {
        var bytes = await File.ReadAllBytesAsync(filePath, ct);
        var fileName = Path.GetFileName(filePath);
        var ext = Path.GetExtension(fileName).ToLowerInvariant();
        bool isImg = ext is ".png" or ".jpg" or ".jpeg" or ".bmp" or ".gif" or ".webp";

        var stored = await _blobRepo.StoreBinaryAsync(new BinaryAttachmentBlob
        {
            TaskId = taskId,
            TaskNumber = taskNumber,
            FileName = fileName,
            OriginalFilePath = filePath,
            IsImage = isImg,
            IsFromClipboard = false,
            BinaryData = bytes
        }, ct);

        return MapMetadata(stored);
    }

    public async Task<TaskAttachmentMetadata> StoreClipboardImageBytesAsync(
        long taskId,
        string taskNumber,
        byte[] imageBytes,
        string? customName = null,
        CancellationToken ct = default)
    {
        var name = string.IsNullOrWhiteSpace(customName)
            ? $"clipboard_{DateTime.Now:yyyyMMdd_HHmmss}.png"
            : customName;

        var stored = await _blobRepo.StoreBinaryAsync(new BinaryAttachmentBlob
        {
            TaskId = taskId,
            TaskNumber = taskNumber,
            FileName = name,
            OriginalFilePath = "[Clipboard Buffer]",
            MimeType = "image/png",
            IsImage = true,
            IsFromClipboard = true,
            BinaryData = imageBytes
        }, ct);

        return MapMetadata(stored);
    }

    public async Task<(HistoryAnalyticsSummary Analytics, IReadOnlyList<TaskRecord> MatchedTasks)> SearchHistoryAsync(
        HistorySearchFilter filter,
        CancellationToken ct = default)
    {
        var allTasks = await _taskRepo.GetAllAsync(ct);

        var analytics = new HistoryAnalyticsSummary(
            TotalTasks: allTasks.Count,
            ActiveTasks: allTasks.Count(t => t.Status is TaskLifecycleStatus.New or TaskLifecycleStatus.InProgress or TaskLifecycleStatus.Testing),
            ResolvedTasks: allTasks.Count(t => t.Status == TaskLifecycleStatus.Resolved),
            TotalModifiedFiles: allTasks.Sum(t => t.ModifiedFiles.Count),
            TotalBinaryAttachments: allTasks.Sum(t => t.Attachments.Count),
            TotalImagesCount: allTasks.Sum(t => t.Attachments.Count(a => a.IsImage)));

        var q = (filter.QueryText ?? string.Empty).Trim();
        var filtered = new List<TaskRecord>();

        foreach (var t in allTasks)
        {
            if (filter.Status.HasValue && t.Status != filter.Status.Value)
                continue;
            if (filter.OnlyWithImages && !t.Attachments.Any(a => a.IsImage))
                continue;
            if (filter.OnlyWithSqlTests && t.SqlExecutionIds.Count == 0)
                continue;
            if (filter.FromDateUtc.HasValue && t.UpdatedAtUtc < filter.FromDateUtc.Value)
                continue;
            if (filter.ToDateUtc.HasValue && t.UpdatedAtUtc > filter.ToDateUtc.Value)
                continue;

            if (!string.IsNullOrWhiteSpace(q))
            {
                bool hit =
                    MatchesQuickSearch(t, q) ||
                    t.TaskNumber.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    t.ShortDescription.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    t.ProblemOrGoalDescription.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    t.ExecutionContextAndFlow.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    t.FixedSummary.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    t.RemainingWorkSummary.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                    t.Tags.Any(tag => tag.Contains(q, StringComparison.OrdinalIgnoreCase)) ||
                    t.ModifiedFiles.Any(mf =>
                        mf.ProjectName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        mf.FileName.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        mf.FilePath.Contains(q, StringComparison.OrdinalIgnoreCase)) ||
                    t.Attachments.Any(att => att.FileName.Contains(q, StringComparison.OrdinalIgnoreCase));

                if (!hit && t.Id > 0)
                {
                    var chats = await _chatRepo.GetMessagesForTaskAsync(t.Id, ct);
                    hit = chats.Any(c => c.Content.Contains(q, StringComparison.OrdinalIgnoreCase));
                }

                if (!hit && t.Id > 0)
                {
                    var sqls = await _sqlRepo.GetForTaskAsync(t.Id, ct);
                    hit = sqls.Any(s =>
                        s.SqlScript.Contains(q, StringComparison.OrdinalIgnoreCase) ||
                        s.CsvResult.Contains(q, StringComparison.OrdinalIgnoreCase));
                }

                if (!hit)
                    continue;
            }

            filtered.Add(t);
        }

        return (analytics, filtered);
    }

    /// <summary>
    /// Greita paieška atmintyje (be DB užklausų ir be DI): numeris, aprašymai, žymos, failai, changeset,
    /// kontrolinis sąrašas ir žurnalas. Keli žodžiai — visi turi rastis (AND).
    /// </summary>
    public static bool MatchesQuickSearch(TaskRecord t, string? query)
    {
        var terms = (query ?? string.Empty).Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (terms.Length == 0) return true;

        return terms.All(term =>
        {
            bool Has(string? s) => s?.Contains(term, StringComparison.OrdinalIgnoreCase) == true;
            var cs = term.TrimStart('C', 'c');
            return Has(t.TaskNumber) || Has(t.ShortDescription) || Has(t.ProblemOrGoalDescription) ||
                   Has(t.ExecutionContextAndFlow) || Has(t.FixedSummary) || Has(t.RemainingWorkSummary) ||
                   t.Tags.Any(Has) ||
                   t.ModifiedFiles.Any(f => Has(f.FilePath) || Has(f.ProjectName) ||
                                            (cs.Length > 0 && string.Equals(f.TfsChangeset, cs, StringComparison.OrdinalIgnoreCase))) ||
                   t.WorkItems.Any(w => Has(w.Text)) ||
                   t.Journal.Any(j => Has(j.Text)) ||
                   t.Attachments.Any(a => Has(a.FileName));
        });
    }

    private static TaskAttachmentMetadata MapMetadata(BinaryAttachmentBlob blob) => new()
    {
        BlobId = blob.Id,
        BlobUuid = blob.BlobUuid,
        FileName = blob.FileName,
        OriginalFilePath = blob.OriginalFilePath,
        MimeType = blob.MimeType,
        IsImage = blob.IsImage,
        IsFromClipboard = blob.IsFromClipboard,
        ByteLength = blob.ByteLength,
        Sha256Hash = blob.Sha256Hash,
        StoredAtUtc = blob.StoredAtUtc
    };
}
