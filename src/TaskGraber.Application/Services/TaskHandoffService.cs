using System.Text;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;

namespace TaskGraber.Application.Services;

/// <summary>Task_&lt;Nr&gt; aplanko turinio suvestinė.</summary>
public sealed record TaskFolderScan(
    string FolderPath,
    bool Exists,
    int TestFiles,
    int ScreenFiles,
    int DiffFiles,
    string? DescriptionMarkdownPath);

/// <summary>
/// Tekstai, kurie keliauja per Windows buferį: kompaktiškas užduoties kontekstas Claude pokalbiui
/// ir TFS check-in failų sąrašas. Grynos funkcijos — be UI ir saugyklos priklausomybių.
/// </summary>
public static class TaskHandoffService
{
    public const string TestsFolderName = "Testai";
    public const string ScreensFolderName = "Screen";

    private static readonly string[] DiffExtensions = { ".diff", ".patch" };

    /// <summary>
    /// Trumpas, tokenus taupantis užduoties kontekstas Claude pokalbio pradžiai arba tęsiniui:
    /// būsena, kas liko, paskutiniai žurnalo įrašai ir failų TFS būsena. Pilni aprašymai ir diff nekopijuojami.
    /// </summary>
    public static string BuildClaudeContext(TaskRecord task, bool en, int journalTail = 6)
    {
        var report = task.GetCompletionReport();
        var sb = new StringBuilder();

        sb.AppendLine($"# Task {task.TaskNumber}: {task.ShortDescription}");
        sb.AppendLine(en
            ? $"Status: {task.Status} | Priority: {task.Priority} | Updated: {task.UpdatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}"
            : $"Būsena: {task.Status} | Prioritetas: {task.Priority} | Atnaujinta: {task.UpdatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}");
        if (!string.IsNullOrWhiteSpace(task.TaskFolderPath))
        {
            sb.AppendLine(en ? $"Folder: {task.TaskFolderPath}" : $"Aplankas: {task.TaskFolderPath}");
        }

        if (!string.IsNullOrWhiteSpace(task.ProblemOrGoalDescription))
        {
            sb.AppendLine();
            sb.AppendLine(en ? "## Problem / goal" : "## Problema / tikslas");
            sb.AppendLine(Truncate(task.ProblemOrGoalDescription.Trim(), 1200));
        }

        var open = task.WorkItems.Where(w => !w.IsDone).ToList();
        var done = task.WorkItems.Where(w => w.IsDone).OrderByDescending(w => w.DoneAtUtc).ToList();
        if (open.Count > 0 || done.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(en ? "## Checklist" : "## Kontrolinis sąrašas");
            foreach (var w in open)
            {
                sb.AppendLine($"- [ ] {KindTag(w.Kind, en)}{w.Text}");
            }
            foreach (var w in done.Take(8))
            {
                sb.AppendLine($"- [x] {KindTag(w.Kind, en)}{w.Text}");
            }
            if (done.Count > 8)
            {
                sb.AppendLine(en ? $"- … {done.Count - 8} more done" : $"- … dar {done.Count - 8} atlikti");
            }
        }

        var journal = task.Journal.OrderByDescending(j => j.CreatedAtUtc).Take(journalTail).Reverse().ToList();
        if (journal.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(en ? "## Recent progress" : "## Paskutinė eiga");
            foreach (var j in journal)
            {
                sb.AppendLine($"- {j.CreatedAtUtc.ToLocalTime():MM-dd HH:mm} [{j.Kind}] {Truncate(OneLine(j.Text), 300)}");
            }
        }

        if (task.ModifiedFiles.Count > 0)
        {
            sb.AppendLine();
            sb.AppendLine(en
                ? $"## Changed files ({report.FilesPendingTfs} pending TFS, {report.FilesCheckedIn} checked in)"
                : $"## Pakeisti failai ({report.FilesPendingTfs} laukia TFS, {report.FilesCheckedIn} įkelta)");
            foreach (var f in task.ModifiedFiles)
            {
                var cs = f.TfsStatus == TfsCheckInStatus.CheckedIn && !string.IsNullOrEmpty(f.TfsChangeset) ? $" C{f.TfsChangeset}" : string.Empty;
                sb.AppendLine($"- {f.FilePath} ({f.DiffSummaryBadge}) — {f.TfsStatus}{cs}");
            }
        }

        if (!string.IsNullOrWhiteSpace(task.RemainingWorkSummary))
        {
            sb.AppendLine();
            sb.AppendLine(en ? "## Remaining (notes)" : "## Liko (pastabos)");
            sb.AppendLine(Truncate(task.RemainingWorkSummary.Trim(), 800));
        }

        return sb.ToString().TrimEnd() + Environment.NewLine;
    }

    /// <summary>Failų sąrašas TFS Pending Changes / check-in: komentaras ir pilni keliai po vieną eilutėje.</summary>
    public static string BuildTfsCheckInList(TaskRecord task, IReadOnlyList<TaskModifiedFileEntry> files)
    {
        var sb = new StringBuilder();
        sb.AppendLine(BuildCheckInComment(task));
        sb.AppendLine();
        foreach (var f in files)
        {
            sb.AppendLine(f.FilePath);
        }
        return sb.ToString();
    }

    /// <summary>Paruošta „tf checkin“ komanda (Developer Command Prompt), jei norima įkelti iš komandinės eilutės.</summary>
    public static string BuildTfCheckinCommand(TaskRecord task, IReadOnlyList<TaskModifiedFileEntry> files)
    {
        var comment = BuildCheckInComment(task).Replace("\"", "'");
        var paths = string.Join(" ", files.Select(f => $"\"{f.FilePath}\""));
        return $"tf checkin /comment:\"{comment}\" {paths}";
    }

    public static string BuildCheckInComment(TaskRecord task) =>
        $"Task {task.TaskNumber}: {OneLine(task.ShortDescription)}".Trim();

    public static string ResolveTaskFolder(TaskRecord task, AppSettingsRecord settings) =>
        !string.IsNullOrWhiteSpace(task.TaskFolderPath)
            ? task.TaskFolderPath
            : Path.Combine(settings.GetEffectiveTasksRoot(), task.GetTaskFolderName());

    /// <summary>
    /// Sukuria Task_&lt;Nr&gt; struktūrą kaip esamas skill-as (Testai, Screen, Task_&lt;Nr&gt;.md).
    /// Esami failai neperrašomi.
    /// </summary>
    public static string EnsureTaskFolder(TaskRecord task, AppSettingsRecord settings)
    {
        var folder = ResolveTaskFolder(task, settings);
        Directory.CreateDirectory(Path.Combine(folder, TestsFolderName));
        Directory.CreateDirectory(Path.Combine(folder, ScreensFolderName));

        var md = Path.Combine(folder, task.GetTaskFolderName() + ".md");
        if (!File.Exists(md))
        {
            File.WriteAllText(md, $"# {task.GetTaskFolderName()}: {task.ShortDescription}{Environment.NewLine}{Environment.NewLine}{task.ProblemOrGoalDescription}{Environment.NewLine}", new UTF8Encoding(false));
        }

        return folder;
    }

    public static TaskFolderScan ScanTaskFolder(string folder, string taskFolderName)
    {
        if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
        {
            return new TaskFolderScan(folder, false, 0, 0, 0, null);
        }

        int CountFiles(string sub)
        {
            var dir = Path.Combine(folder, sub);
            return Directory.Exists(dir) ? Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories).Count() : 0;
        }

        var diffs = Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Count(p => DiffExtensions.Contains(Path.GetExtension(p), StringComparer.OrdinalIgnoreCase));

        var md = Path.Combine(folder, taskFolderName + ".md");
        if (!File.Exists(md))
        {
            md = Directory.EnumerateFiles(folder, "*.md", SearchOption.TopDirectoryOnly).FirstOrDefault() ?? string.Empty;
        }

        return new TaskFolderScan(folder, true, CountFiles(TestsFolderName), CountFiles(ScreensFolderName), diffs,
            string.IsNullOrEmpty(md) ? null : md);
    }

    private static string KindTag(TaskWorkItemKind kind, bool en) =>
        kind == TaskWorkItemKind.Test ? (en ? "Test: " : "Testas: ") : string.Empty;

    private static string OneLine(string? text) =>
        string.Join(" ", (text ?? string.Empty).Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    private static string Truncate(string text, int max) =>
        text.Length <= max ? text : text[..max].TrimEnd() + " …";
}
