using System.Text;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;

namespace TaskGraber.Application.Services;

/// <summary>
/// Struktūrizuoto „Task_Nr&lt;Tasko numeris&gt;.md“ dokumento generatorius,
/// optimizuotas tiek žmogaus skaitymui, tiek DI agentų (Claude, Gemini, Antigravity) kontekstui.
/// </summary>
public sealed class MarkdownTaskExporterService : IMarkdownTaskExporter
{
    private readonly IBinaryAttachmentRepository _blobRepo;
    private readonly IAiChatRepository _chatRepo;
    private readonly ISqlExecutionRepository _sqlRepo;
    private readonly ITaskHistoryRepository _historyRepo;
    private readonly IDiffService _diffService;

    public MarkdownTaskExporterService(
        IBinaryAttachmentRepository blobRepo,
        IAiChatRepository chatRepo,
        ISqlExecutionRepository sqlRepo,
        ITaskHistoryRepository historyRepo,
        IDiffService diffService)
    {
        _blobRepo = blobRepo;
        _chatRepo = chatRepo;
        _sqlRepo = sqlRepo;
        _historyRepo = historyRepo;
        _diffService = diffService;
    }

    public async Task<(string markdownFilePath, string markdownContent)> GenerateAndSaveTaskMarkdownAsync(
        TaskRecord task,
        AppSettingsRecord settings,
        string? outputDirectoryOverride = null,
        CancellationToken ct = default)
    {
        task.NormalizeAndValidate();

        var outDir = string.IsNullOrWhiteSpace(outputDirectoryOverride)
            ? settings.MarkdownExportDirectory
            : outputDirectoryOverride;

        if (string.IsNullOrWhiteSpace(outDir))
        {
            outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TaskGraber", "MarkdownExports");
        }

        Directory.CreateDirectory(outDir);
        var mdFileName = task.GetSafeMarkdownFileName();
        var mdFullPath = Path.Combine(outDir, mdFileName);
        var assetsSubFolderName = $"{Path.GetFileNameWithoutExtension(mdFileName)}_assets";
        var assetsFullDir = Path.Combine(outDir, assetsSubFolderName);

        var chats = task.Id > 0
            ? await _chatRepo.GetMessagesForTaskAsync(task.Id, ct)
            : Array.Empty<AiChatMessageRecord>();

        var sqlRuns = task.Id > 0
            ? await _sqlRepo.GetForTaskAsync(task.Id, ct)
            : Array.Empty<SqlTestExecutionRecord>();

        bool en = settings.Language == AppLanguage.EN;
        var sb = new StringBuilder();

        // 0. AI-Agent Friendly YAML Frontmatter
        sb.AppendLine("---");
        sb.AppendLine($"task_number: \"{EscapeYaml(task.TaskNumber)}\"");
        sb.AppendLine($"title: \"{EscapeYaml(task.ShortDescription)}\"");
        sb.AppendLine($"status: \"{task.Status}\"");
        sb.AppendLine($"priority: \"{task.Priority}\"");
        sb.AppendLine($"tags: [{string.Join(", ", task.Tags.Select(t => $"\"{EscapeYaml(t)}\""))}]");
        sb.AppendLine($"projects: [{string.Join(", ", task.ModifiedFiles.Select(f => f.ProjectName).Where(p => !string.IsNullOrWhiteSpace(p)).Distinct().Select(p => $"\"{EscapeYaml(p)}\""))}]");
        sb.AppendLine($"updated_utc: \"{DateTime.UtcNow:O}\"");
        sb.AppendLine($"generator: \"TaskGraber (Suprogramuota Visata)\"");
        sb.AppendLine("---");
        sb.AppendLine();

        // 1. Užduoties numeris ir trumpas aprašymas
        sb.AppendLine($"# Task Nr. {task.TaskNumber} — {task.ShortDescription}");
        sb.AppendLine();
        sb.AppendLine(en
            ? $"- **Task Number:** `{task.TaskNumber}`"
            : $"- **Užduoties numeris:** `{task.TaskNumber}`");
        sb.AppendLine(en
            ? $"- **Status / Priority:** `{task.Status}` / `{task.Priority}`"
            : $"- **Būsena / Prioritetas:** `{task.Status}` / `{task.Priority}`");
        if (task.Tags.Count > 0)
        {
            sb.AppendLine(en
                ? $"- **Tags:** {string.Join(" ", task.Tags.Select(t => $"`#{t}`"))}"
                : $"- **Žymos:** {string.Join(" ", task.Tags.Select(t => $"`#{t}`"))}");
        }
        sb.AppendLine(en
            ? $"- **Short Summary:** {task.ShortDescription}"
            : $"- **Trumpas aprašymas:** {task.ShortDescription}");
        sb.AppendLine();

        // 2. Problemos arba tikslo aprašymas
        sb.AppendLine(en ? "## 1. Problem / Goal Description" : "## 1. Problemos arba užduoties tikslo aprašymas");
        sb.AppendLine();
        sb.AppendLine(StructureTextBlock(task.ProblemOrGoalDescription, en ? "_Not specified._" : "_Nenurodyta._"));
        sb.AppendLine();

        // 3. Su tasku susiję projektai ir failai + Diff suvestinė
        sb.AppendLine(en ? "## 2. Related Projects & Modified Files" : "## 2. Su užduotimi susiję projektai ir koreguojami failai");
        sb.AppendLine();
        if (task.ModifiedFiles.Count == 0)
        {
            sb.AppendLine(en ? "_No modified files registered._" : "_Koreguojamų failų neužregistruota._");
        }
        else
        {
            sb.AppendLine(en
                ? "| Project | File Name | File Path | Baseline | Changes (+/-) | TFS |"
                : "| Projektas | Failo pavadinimas | Failo kelias | Bazinis šaltinis | Pokyčiai (+/-) | TFS |");
            sb.AppendLine("| :--- | :--- | :--- | :--- | :--- | :--- |");
            foreach (var mf in task.ModifiedFiles)
            {
                int added = mf.AddedLines;
                int removed = mf.RemovedLines;
                if (File.Exists(mf.FilePath))
                {
                    var liveDiff = await _diffService.ComputeDiffAsync(mf.FilePath, mf.BaselineContent, mf.BaselineSource, ct);
                    added = liveDiff.AddedCount;
                    removed = liveDiff.RemovedCount;
                }
                var tfs = mf.TfsStatus == TfsCheckInStatus.CheckedIn && !string.IsNullOrEmpty(mf.TfsChangeset)
                    ? $"{mf.TfsStatus} C{mf.TfsChangeset}"
                    : mf.TfsStatus.ToString();
                sb.AppendLine($"| `{mf.ProjectName}` | `{mf.FileName}` | `{mf.FilePath}` | {mf.BaselineSource} | `+{added} / -{removed}` | {tfs} |");
            }
        }
        sb.AppendLine();

        // 4. Tasko vykdymo kontekstas, aprašymas ir sprendimų eiga + DI pokalbio santrauka
        sb.AppendLine(en ? "## 3. Execution Context & Solution Progress" : "## 3. Užduoties vykdymo kontekstas ir sprendimų vykdymo eiga");
        sb.AppendLine();
        sb.AppendLine(StructureTextBlock(task.ExecutionContextAndFlow, en ? "_No execution notes recorded yet._" : "_Vykdymo eigos įrašų dar nėra._"));
        sb.AppendLine();

        if (chats.Count > 0)
        {
            sb.AppendLine(en ? "### AI Agent Consultation Context" : "### DI Agento konsultacijų ir konteksto išrašas");
            sb.AppendLine();
            foreach (var msg in chats)
            {
                var speaker = msg.IsUser
                    ? (en ? "User" : "Autorius")
                    : $"AI Agent ({msg.ProviderName} • {msg.ModelName})";
                sb.AppendLine($"#### [{msg.CreatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm}] {speaker}");
                sb.AppendLine();
                sb.AppendLine(msg.Content.Trim());
                sb.AppendLine();
            }
        }

        // 5. Testų failų T-SQL skriptai, CSV rezultatai ir keliai į susijusius screenus / priedus
        sb.AppendLine(en
            ? "## 4. T-SQL Test Scripts, CSV Results & Linked Screenshots / Files"
            : "## 4. Testų T-SQL skriptai, CSV rezultatai ir keliai į ekrano nuotraukas / failus");
        sb.AppendLine();

        if (sqlRuns.Count > 0)
        {
            int idx = 1;
            foreach (var sql in sqlRuns)
            {
                sb.AppendLine($"### 4.{idx}. SQL Test ({sql.Provider} • {sql.ExecutedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm:ss} • {sql.DurationMs} ms)");
                sb.AppendLine();
                sb.AppendLine("```sql");
                sb.AppendLine(sql.SqlScript.Trim());
                sb.AppendLine("```");
                sb.AppendLine();

                if (!string.IsNullOrWhiteSpace(sql.CsvResult))
                {
                    sb.AppendLine(en ? "**CSV Output:**" : "**CSV rezultatas:**");
                    sb.AppendLine("```csv");
                    sb.AppendLine(sql.CsvResult.Trim());
                    sb.AppendLine("```");
                }
                else if (!string.IsNullOrWhiteSpace(sql.ErrorMessage))
                {
                    sb.AppendLine($"> **Error / Klaida:** `{sql.ErrorMessage}`");
                }
                sb.AppendLine();
                idx++;
            }
        }
        else
        {
            sb.AppendLine(en ? "_No T-SQL test scripts linked to this task._" : "_Su šia užduotimi susietų T-SQL testų nėra._");
            sb.AppendLine();
        }

        if (task.Attachments.Count > 0)
        {
            Directory.CreateDirectory(assetsFullDir);
            sb.AppendLine(en ? "### Linked Screenshots & Binary Attachments (`objectbox-db`)" : "### Susieti ekranvaizdžiai (Screenshots) ir prijungti failai (`objectbox-db`)");
            sb.AppendLine();

            foreach (var att in task.Attachments)
            {
                string exportedPath = att.OriginalFilePath;
                if (att.BlobId > 0)
                {
                    try
                    {
                        exportedPath = await _blobRepo.MaterializeBlobToTempOrExportAsync(att.BlobId, assetsFullDir, ct);
                    }
                    catch
                    {
                    }
                }

                var relAssetPath = File.Exists(exportedPath)
                    ? Path.GetRelativePath(outDir, exportedPath).Replace('\\', '/')
                    : exportedPath;

                var srcTag = att.IsFromClipboard ? "Clipboard Image" : "Attached File";
                sb.AppendLine($"- **{att.FileName}** ({att.FormattedSize}, `{srcTag}`) — Path: `{exportedPath}`");
                if (att.IsImage && !string.IsNullOrWhiteSpace(relAssetPath))
                {
                    sb.AppendLine($"  ![{att.FileName}]({relAssetPath})");
                }
            }
            sb.AppendLine();
        }

        // 6. Kas buvo fiksuota ir ką liko išspręsti
        sb.AppendLine(en ? "## 5. Fixed Items & Remaining Work" : "## 5. Kas buvo fiksuota ir ką liko išspręsti");
        sb.AppendLine();
        sb.AppendLine(en ? "### Completed / Fixed" : "### Kas buvo fiksuota / išspręsta");
        sb.AppendLine();
        sb.AppendLine(FormatChecklistBlock(task.FixedSummary, checkedItems: true, en ? "_Nothing marked as fixed yet._" : "_Dar neužfiksuota._"));
        sb.AppendLine();

        sb.AppendLine(en ? "### Remaining to Solve (TODO)" : "### Ką liko išspręsti");
        sb.AppendLine();
        sb.AppendLine(FormatChecklistBlock(task.RemainingWorkSummary, checkedItems: false, en ? "_No remaining open items._" : "_Likusių neišspręstų punktų nėra._"));
        sb.AppendLine();

        if (task.WorkItems.Count > 0)
        {
            sb.AppendLine(en ? "### Checklist (work items & tests)" : "### Kontrolinis sąrašas (darbai ir testai)");
            sb.AppendLine();
            foreach (var w in task.WorkItems.OrderBy(w => w.IsDone))
            {
                var kind = w.Kind == TaskWorkItemKind.Test ? (en ? "**Test:** " : "**Testas:** ") : string.Empty;
                sb.AppendLine($"- [{(w.IsDone ? "x" : " ")}] {kind}{w.Text}");
            }
            sb.AppendLine();
        }

        if (task.Journal.Count > 0)
        {
            sb.AppendLine(en ? "## 6. Session Journal" : "## 6. Sesijų žurnalas");
            sb.AppendLine();
            foreach (var j in task.Journal.OrderBy(j => j.CreatedAtUtc))
            {
                sb.AppendLine($"#### {j.CreatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm} • {j.Kind}");
                sb.AppendLine(j.Text.Trim());
                sb.AppendLine();
            }
        }

        var finalMarkdown = sb.ToString();
        await File.WriteAllTextAsync(mdFullPath, finalMarkdown, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false), ct);

        if (task.Id > 0)
        {
            await _historyRepo.AppendEventAsync(new TaskHistoryEventRecord
            {
                TaskId = task.Id,
                TaskNumber = task.TaskNumber,
                EventType = "MARKDOWN_GENERATED",
                Description = $"Sugeneruotas struktūrizuotas MD failas: {mdFileName}",
                RelatedFilePath = mdFullPath,
                OccurredAtUtc = DateTime.UtcNow
            }, ct);
        }

        return (mdFullPath, finalMarkdown);
    }

    private static string StructureTextBlock(string raw, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        var lines = raw.Replace("\r\n", "\n").Split('\n');
        var sb = new StringBuilder();
        foreach (var line in lines)
        {
            sb.AppendLine(line.TrimEnd());
        }
        return sb.ToString().Trim();
    }

    private static string FormatChecklistBlock(string raw, bool checkedItems, string fallback)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return fallback;
        }

        var marker = checkedItems ? "- [x] " : "- [ ] ";
        var lines = raw.Replace("\r\n", "\n")
            .Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        var sb = new StringBuilder();
        foreach (var line in lines)
        {
            if (line.StartsWith("- [", StringComparison.Ordinal))
            {
                sb.AppendLine(line);
            }
            else
            {
                var clean = line.TrimStart('-', '*', '•', ' ');
                sb.AppendLine($"{marker}{clean}");
            }
        }
        return sb.ToString().Trim();
    }

    private static string EscapeYaml(string value) =>
        (value ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"");
}
