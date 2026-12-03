using TaskGraber.Domain.Enums;

namespace TaskGraber.Domain.Entities;

/// <summary>
/// Atviras darbas arba testas, kurį reikia atlikti prieš užbaigiant užduotį (kontrolinio sąrašo eilutė).
/// </summary>
public class TaskWorkItem
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Text { get => _text; set => _text = value ?? string.Empty; }
    private string _text = string.Empty;
    public TaskWorkItemKind Kind { get; set; } = TaskWorkItemKind.Todo;
    public bool IsDone { get; set; }
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime? DoneAtUtc { get; set; }

    public void SetDone(bool done)
    {
        IsDone = done;
        DoneAtUtc = done ? DateTime.UtcNow : null;
    }
}

/// <summary>
/// Sesijos žurnalo įrašas: kas išsiaiškinta, kas išspręsta, testų rezultatai (pvz. įklijuota Claude santrauka).
/// </summary>
public class TaskJournalEntry
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TaskJournalKind Kind { get; set; } = TaskJournalKind.Note;
    public string Text { get => _text; set => _text = value ?? string.Empty; }
    private string _text = string.Empty;
    public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Pirma netuščia eilutė — rodoma sąrašuose ir darbalaukyje.</summary>
    public string Headline =>
        (Text ?? string.Empty)
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .FirstOrDefault() ?? string.Empty;
}

/// <summary>
/// Užduoties užbaigimo kontrolė: ar liko atvirų darbų / testų ir ar visi pakeisti failai įkelti į TFS.
/// </summary>
public sealed record TaskCompletionReport(
    int OpenTodos,
    int OpenTests,
    int DoneItems,
    int FilesModified,
    int FilesReadyForCheckIn,
    int FilesCheckedIn,
    int FilesExcluded)
{
    public int TotalItems => OpenTodos + OpenTests + DoneItems;

    /// <summary>Failai, kurie dar neįkelti ir nepažymėti „Neįkelti“.</summary>
    public int FilesPendingTfs => FilesModified + FilesReadyForCheckIn;

    public bool HasOpenItems => OpenTodos + OpenTests > 0;

    public bool IsReadyToResolve => !HasOpenItems && FilesPendingTfs == 0;
}
