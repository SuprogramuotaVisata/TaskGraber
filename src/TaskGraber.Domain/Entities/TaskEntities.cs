using TaskGraber.Domain.Enums;

namespace TaskGraber.Domain.Entities;

/// <summary>
/// Pagrindinis užduoties agregato šakninis objektas (DDD Aggregate Root), saugomas „objectbox-db“ NoSQL saugykloje.
/// </summary>
public class TaskRecord
{
    public long Id { get; set; }
    public Guid Uuid { get; set; } = Guid.NewGuid();
    public string TaskNumber { get; set; } = string.Empty;
    public string ShortDescription { get; set; } = string.Empty;
    public string ProblemOrGoalDescription { get; set; } = string.Empty;
    public string ExecutionContextAndFlow { get; set; } = string.Empty;
    public string FixedSummary { get; set; } = string.Empty;
    public string RemainingWorkSummary { get; set; } = string.Empty;
    public TaskLifecycleStatus Status { get; set; } = TaskLifecycleStatus.New;
    public TaskPriority Priority { get; set; } = TaskPriority.Medium;
    public List<string> Tags { get; set; } = new();
    public List<TaskModifiedFileEntry> ModifiedFiles { get; set; } = new();
    public List<TaskAttachmentMetadata> Attachments { get; set; } = new();
    public List<long> SqlExecutionIds { get; set; } = new();
    public List<TaskWorkItem> WorkItems { get; set; } = new();
    public List<TaskJournalEntry> Journal { get; set; } = new();

    /// <summary>Užduoties darbo aplankas diske (Task_&lt;Nr&gt; su Testai, Screen ir aprašymo .md).</summary>
    public string TaskFolderPath { get => _taskFolderPath; set => _taskFolderPath = value ?? string.Empty; }
    private string _taskFolderPath = string.Empty;

    public string? LastGeneratedMarkdownPath { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;

    public void NormalizeAndValidate()
    {
        TaskNumber = (TaskNumber ?? string.Empty).Trim();
        ShortDescription = (ShortDescription ?? string.Empty).Trim();
        ProblemOrGoalDescription = (ProblemOrGoalDescription ?? string.Empty).Trim();
        ExecutionContextAndFlow = (ExecutionContextAndFlow ?? string.Empty).Trim();
        FixedSummary = (FixedSummary ?? string.Empty).Trim();
        RemainingWorkSummary = (RemainingWorkSummary ?? string.Empty).Trim();

        if (string.IsNullOrWhiteSpace(TaskNumber))
        {
            throw new ArgumentException("Task number is required / Užduoties numeris yra privalomas.");
        }

        if (string.IsNullOrWhiteSpace(ShortDescription))
        {
            throw new ArgumentException("Task description is required / Užduoties aprašymas yra privalomas.");
        }

        Tags = Tags
            .Where(t => !string.IsNullOrWhiteSpace(t))
            .Select(t => t.Trim().TrimStart('#'))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Apsauga nuo LiteDB ~16 MB dokumento ribos: dvejetainis ar per didelis bazinis turinys nesaugomas.
        foreach (var file in ModifiedFiles)
        {
            var reason = TextFileInspector.GetUnsupportedContentReason(file.BaselineContent);
            if (reason is not null)
            {
                file.BaselineContent = string.Empty;
                file.BaselineSource = reason;
                file.AddedLines = 0;
                file.RemovedLines = 0;
            }
        }

        // LiteDB grąžina null vietoje tuščių sąrašų / eilučių senuose įrašuose
        WorkItems ??= new();
        Journal ??= new();
        TaskFolderPath = (TaskFolderPath ?? string.Empty).Trim();
        WorkItems.RemoveAll(w => string.IsNullOrWhiteSpace(w.Text));
        Journal.RemoveAll(j => string.IsNullOrWhiteSpace(j.Text));
        foreach (var w in WorkItems) w.Text = w.Text.Trim();
        foreach (var file in ModifiedFiles) file.TfsChangeset = (file.TfsChangeset ?? string.Empty).Trim();

        UpdatedAtUtc = DateTime.UtcNow;
    }

    public string GetSafeMarkdownFileName()
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleanNumber = new string(TaskNumber.Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        return $"Task_Nr{cleanNumber}.md";
    }

    /// <summary>Darbo aplanko pavadinimas pagal esamą skill-ą: Task_&lt;Nr&gt;.</summary>
    public string GetTaskFolderName()
    {
        var invalid = Path.GetInvalidFileNameChars();
        var cleanNumber = new string(TaskNumber.Trim().Select(ch => invalid.Contains(ch) ? '_' : ch).ToArray());
        return $"Task_{cleanNumber}";
    }

    public TaskCompletionReport GetCompletionReport()
    {
        var items = WorkItems ?? new();
        return new TaskCompletionReport(
            OpenTodos: items.Count(w => !w.IsDone && w.Kind == TaskWorkItemKind.Todo),
            OpenTests: items.Count(w => !w.IsDone && w.Kind == TaskWorkItemKind.Test),
            DoneItems: items.Count(w => w.IsDone),
            FilesModified: ModifiedFiles.Count(f => f.TfsStatus == TfsCheckInStatus.Modified),
            FilesReadyForCheckIn: ModifiedFiles.Count(f => f.TfsStatus == TfsCheckInStatus.ReadyForCheckIn),
            FilesCheckedIn: ModifiedFiles.Count(f => f.TfsStatus == TfsCheckInStatus.CheckedIn),
            FilesExcluded: ModifiedFiles.Count(f => f.TfsStatus == TfsCheckInStatus.Excluded));
    }

    /// <summary>
    /// Failai, kuriuos reikia prikabinti prie kito TFS check-in: pirmiausia „Paruošta įkėlimui“,
    /// o jei tokių nėra — visi dar neįkelti („Pakeista“).
    /// </summary>
    public IReadOnlyList<TaskModifiedFileEntry> GetFilesForNextCheckIn()
    {
        var ready = ModifiedFiles.Where(f => f.TfsStatus == TfsCheckInStatus.ReadyForCheckIn).ToList();
        return ready.Count > 0
            ? ready
            : ModifiedFiles.Where(f => f.TfsStatus == TfsCheckInStatus.Modified).ToList();
    }

    /// <summary>Pažymi failus įkeltais su nurodytu changeset numeriu ir įrašo tai į žurnalą.</summary>
    public int MarkCheckedIn(IEnumerable<TaskModifiedFileEntry> files, string changeset)
    {
        var list = files.ToList();
        var cs = (changeset ?? string.Empty).Trim().TrimStart('C', 'c');
        foreach (var f in list)
        {
            f.SetTfsStatus(TfsCheckInStatus.CheckedIn, cs);
        }

        if (list.Count > 0)
        {
            Journal.Add(new TaskJournalEntry
            {
                Kind = TaskJournalKind.Solved,
                Text = string.IsNullOrEmpty(cs)
                    ? $"TFS check-in: {string.Join(", ", list.Select(f => f.FileName))}"
                    : $"TFS check-in C{cs}: {string.Join(", ", list.Select(f => f.FileName))}"
            });
        }

        return list.Count;
    }
}

public class TaskModifiedFileEntry
{
    public Guid EntryId { get; set; } = Guid.NewGuid();
    public string ProjectName { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string FilePath { get; set; } = string.Empty;
    public string BaselineContent { get; set; } = string.Empty;
    public string BaselineSource { get; set; } = "Snapshot";
    public int AddedLines { get; set; }
    public int RemovedLines { get; set; }
    public DateTime TrackedAtUtc { get; set; } = DateTime.UtcNow;

    public TfsCheckInStatus TfsStatus { get; set; } = TfsCheckInStatus.Modified;

    /// <summary>TFVC changeset numeris (be „C“ priešdėlio), įrašomas pažymėjus failą įkeltu.</summary>
    public string TfsChangeset { get => _tfsChangeset; set => _tfsChangeset = value ?? string.Empty; }
    private string _tfsChangeset = string.Empty;

    public DateTime? TfsStatusChangedAtUtc { get; set; }

    public void SetTfsStatus(TfsCheckInStatus status, string? changeset = null)
    {
        TfsStatus = status;
        TfsChangeset = status == TfsCheckInStatus.CheckedIn ? (changeset ?? TfsChangeset ?? string.Empty).Trim() : string.Empty;
        TfsStatusChangedAtUtc = DateTime.UtcNow;
    }

    public string DirectoryPath =>
        string.IsNullOrWhiteSpace(FilePath)
            ? string.Empty
            : (Path.GetDirectoryName(FilePath) ?? string.Empty);

    public string DiffSummaryBadge => $"+{AddedLines} / -{RemovedLines}";
}

public class TaskAttachmentMetadata
{
    public long BlobId { get; set; }
    public Guid BlobUuid { get; set; } = Guid.NewGuid();
    public string FileName { get; set; } = string.Empty;
    public string OriginalFilePath { get; set; } = string.Empty;
    public string MimeType { get; set; } = "application/octet-stream";
    public bool IsImage { get; set; }
    public bool IsFromClipboard { get; set; }
    public long ByteLength { get; set; }
    public string Sha256Hash { get; set; } = string.Empty;
    public DateTime StoredAtUtc { get; set; } = DateTime.UtcNow;

    public string FormattedSize => ByteLength switch
    {
        < 1024 => $"{ByteLength} B",
        < 1024 * 1024 => $"{ByteLength / 1024.0:F1} KB",
        _ => $"{ByteLength / (1024.0 * 1024.0):F2} MB"
    };
}

/// <summary>
/// Binary objektas, saugomas tiesiai „objectbox-db“ NoSQL bazėje (paveiksliukai ir failai binary byte[] formatu).
/// </summary>
public class BinaryAttachmentBlob
{
    public long Id { get; set; }
    public Guid BlobUuid { get; set; } = Guid.NewGuid();
    public long TaskId { get; set; }
    public string TaskNumber { get; set; } = string.Empty;
    public string FileName { get; set; } = string.Empty;
    public string OriginalFilePath { get; set; } = string.Empty;
    public string MimeType { get; set; } = "application/octet-stream";
    public bool IsImage { get; set; }
    public bool IsFromClipboard { get; set; }
    public long ByteLength { get; set; }
    public string Sha256Hash { get; set; } = string.Empty;
    public byte[] BinaryData { get; set; } = Array.Empty<byte>();
    public DateTime StoredAtUtc { get; set; } = DateTime.UtcNow;
}

public class AiChatMessageRecord
{
    public long Id { get; set; }
    public long TaskId { get; set; }
    public string TaskNumber { get; set; } = string.Empty;
    public string Role { get; set; } = "user"; // "user" | "assistant"
    public string ProviderName { get; set; } = "Claude";
    public string ModelName { get; set; } = string.Empty;
    public string Content { get; set; } = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    public bool IsUser => string.Equals(Role, "user", StringComparison.OrdinalIgnoreCase);
}

public class SqlTestExecutionRecord
{
    public long Id { get; set; }
    public long? TaskId { get; set; }
    public string TaskNumber { get; set; } = string.Empty;
    public SqlDatabaseProviderType Provider { get; set; } = SqlDatabaseProviderType.Sybase12;
    public string ConnectionSummary { get; set; } = string.Empty;
    public string SqlScript { get; set; } = string.Empty;
    public string CsvResult { get; set; } = string.Empty;
    public int RowCount { get; set; }
    public int ColumnCount { get; set; }
    public long DurationMs { get; set; }
    public bool Succeeded { get; set; }
    public string? ErrorMessage { get; set; }
    public List<long> RelatedImageBlobIds { get; set; } = new();
    public DateTime ExecutedAtUtc { get; set; } = DateTime.UtcNow;
}

public class TaskHistoryEventRecord
{
    public long Id { get; set; }
    public long TaskId { get; set; }
    public string TaskNumber { get; set; } = string.Empty;
    public string EventType { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string? RelatedFilePath { get; set; }
    public long? RelatedBlobId { get; set; }
    public DateTime OccurredAtUtc { get; set; } = DateTime.UtcNow;
}
