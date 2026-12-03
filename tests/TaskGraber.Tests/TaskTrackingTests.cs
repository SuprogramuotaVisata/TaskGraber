using TaskGraber.Application.Services;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Infrastructure.Persistence;

namespace TaskGraber.Tests;

public class TaskTrackingTests
{
    private static TaskRecord SampleTask() => new()
    {
        TaskNumber = "4521",
        ShortDescription = "Sąskaitų perskaičiavimas",
        ModifiedFiles =
        {
            new TaskModifiedFileEntry { FileName = "A.cs", FilePath = @"C:\Src\A.cs" },
            new TaskModifiedFileEntry { FileName = "B.sql", FilePath = @"C:\Src\B.sql" },
            new TaskModifiedFileEntry { FileName = "C.cs", FilePath = @"C:\Src\C.cs", TfsStatus = TfsCheckInStatus.Excluded }
        },
        WorkItems =
        {
            new TaskWorkItem { Text = "Patikrinti sumas", Kind = TaskWorkItemKind.Test },
            new TaskWorkItem { Text = "Atnaujinti SP", Kind = TaskWorkItemKind.Todo }
        }
    };

    [Fact]
    public void CompletionReport_BlocksResolve_UntilItemsDoneAndFilesCheckedIn()
    {
        var task = SampleTask();
        var report = task.GetCompletionReport();
        Assert.Equal(1, report.OpenTests);
        Assert.Equal(1, report.OpenTodos);
        Assert.Equal(2, report.FilesPendingTfs); // Excluded nesiskaičiuoja
        Assert.False(report.IsReadyToResolve);

        foreach (var w in task.WorkItems) w.SetDone(true);
        task.MarkCheckedIn(task.GetFilesForNextCheckIn(), "C1234");

        report = task.GetCompletionReport();
        Assert.True(report.IsReadyToResolve);
        Assert.Equal(2, report.FilesCheckedIn);
    }

    [Fact]
    public void FilesForNextCheckIn_PrefersReadyFiles_AndChangesetIsNormalized()
    {
        var task = SampleTask();
        task.ModifiedFiles[1].SetTfsStatus(TfsCheckInStatus.ReadyForCheckIn);

        var next = task.GetFilesForNextCheckIn();
        Assert.Single(next);
        Assert.Equal("B.sql", next[0].FileName);

        task.MarkCheckedIn(next, " C98765 ");
        Assert.Equal("98765", task.ModifiedFiles[1].TfsChangeset);
        Assert.Equal(TfsCheckInStatus.CheckedIn, task.ModifiedFiles[1].TfsStatus);
        Assert.Contains(task.Journal, j => j.Kind == TaskJournalKind.Solved && j.Text.Contains("C98765"));

        // Toliau siūlomi likę „Pakeista“ failai
        Assert.Equal("A.cs", Assert.Single(task.GetFilesForNextCheckIn()).FileName);
    }

    [Fact]
    public void ClaudeContext_AndTfsList_ContainOpenItemsAndPaths()
    {
        var task = SampleTask();
        task.Journal.Add(new TaskJournalEntry { Kind = TaskJournalKind.Solved, Text = "Rasta klaida SP\nantra eilutė" });

        var ctx = TaskHandoffService.BuildClaudeContext(task, en: false);
        Assert.Contains("# Task 4521", ctx);
        Assert.Contains("- [ ] Testas: Patikrinti sumas", ctx);
        Assert.Contains("Rasta klaida SP antra eilutė", ctx);
        Assert.Contains(@"C:\Src\B.sql", ctx);

        var list = TaskHandoffService.BuildTfsCheckInList(task, task.GetFilesForNextCheckIn());
        Assert.StartsWith("Task 4521: Sąskaitų perskaičiavimas", list);
        Assert.Contains(@"C:\Src\A.cs", list);
        Assert.DoesNotContain(@"C:\Src\C.cs", list);

        var cmd = TaskHandoffService.BuildTfCheckinCommand(task, task.GetFilesForNextCheckIn());
        Assert.StartsWith("tf checkin /comment:\"Task 4521", cmd);
    }

    [Fact]
    public void QuickSearch_MatchesChangesetJournalAndAllTerms()
    {
        var task = SampleTask();
        task.MarkCheckedIn(new[] { task.ModifiedFiles[0] }, "555");

        Assert.True(TaskWorkspaceService.MatchesQuickSearch(task, "C555"));
        Assert.True(TaskWorkspaceService.MatchesQuickSearch(task, "sumas 4521"));
        Assert.True(TaskWorkspaceService.MatchesQuickSearch(task, "B.sql"));
        Assert.False(TaskWorkspaceService.MatchesQuickSearch(task, "sumas neegzistuoja"));
        Assert.True(TaskWorkspaceService.MatchesQuickSearch(task, "  "));
    }

    [Fact]
    public void EnsureTaskFolder_CreatesSkillStructure_WithoutOverwritingDescription()
    {
        var root = Path.Combine(Path.GetTempPath(), "tg-tasks-" + Guid.NewGuid().ToString("N"));
        try
        {
            var settings = new AppSettingsRecord { TasksRootDirectory = root };
            var task = SampleTask();

            var folder = TaskHandoffService.EnsureTaskFolder(task, settings);
            Assert.Equal(Path.Combine(root, "Task_4521"), folder);
            Assert.True(Directory.Exists(Path.Combine(folder, "Testai")));
            Assert.True(Directory.Exists(Path.Combine(folder, "Screen")));

            var md = Path.Combine(folder, "Task_4521.md");
            File.WriteAllText(md, "rankinis aprašymas");
            File.WriteAllText(Path.Combine(folder, "Testai", "out.csv"), "x");
            File.WriteAllText(Path.Combine(folder, "pakeitimai.diff"), "+a");
            TaskHandoffService.EnsureTaskFolder(task, settings);
            Assert.Equal("rankinis aprašymas", File.ReadAllText(md));

            var scan = TaskHandoffService.ScanTaskFolder(folder, task.GetTaskFolderName());
            Assert.True(scan.Exists);
            Assert.Equal(1, scan.TestFiles);
            Assert.Equal(1, scan.DiffFiles);
            Assert.Equal(md, scan.DescriptionMarkdownPath);
        }
        finally
        {
            try { Directory.Delete(root, recursive: true); } catch { }
        }
    }

    [Fact]
    public async Task Store_RoundTripsTrackingFields()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tg-db-" + Guid.NewGuid().ToString("N"));
        try
        {
            long id;
            using (var store = new ObjectBoxNoSqlStore(dir))
            {
                var task = SampleTask();
                task.TaskFolderPath = @"D:\Tasks\Task_4521";
                task.WorkItems[0].SetDone(true);
                task.MarkCheckedIn(new[] { task.ModifiedFiles[0] }, "777");
                id = (await store.SaveAsync(task)).Id;
            }

            using var reopened = new ObjectBoxNoSqlStore(dir);
            var loaded = await reopened.GetByIdAsync(id);
            Assert.NotNull(loaded);
            Assert.Equal(@"D:\Tasks\Task_4521", loaded!.TaskFolderPath);
            Assert.Equal(2, loaded.WorkItems.Count);
            Assert.True(loaded.WorkItems.Single(w => w.Kind == TaskWorkItemKind.Test).IsDone);
            Assert.Single(loaded.Journal);
            Assert.Equal("777", loaded.ModifiedFiles[0].TfsChangeset);
            Assert.Equal(TfsCheckInStatus.CheckedIn, loaded.ModifiedFiles[0].TfsStatus);
            Assert.Equal(string.Empty, loaded.ModifiedFiles[1].TfsChangeset); // LiteDB tuščią eilutę grąžina kaip null
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
