using TaskGraber.Application.Services;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Infrastructure.Persistence;
using TaskGraber.Infrastructure.Services;

namespace TaskGraber.Tests;

public class TaskGraberCoreTests
{
    [Fact]
    public async Task ObjectBoxStore_SavesTasks_EnforcesUniqueTaskNumber_AndStoresBinaryImages()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"TaskGraber_TestDb_{Guid.NewGuid():N}", "objectbox-db");
        try
        {
            using var store = new ObjectBoxNoSqlStore(tempDir);

            var task = await store.SaveAsync(new TaskRecord
            {
                TaskNumber = "405",
                ShortDescription = "Fix Sybase 17 query timeout",
                ProblemOrGoalDescription = "Optimize index on invoice header table",
                Status = TaskLifecycleStatus.InProgress,
                Tags = new List<string> { "sybase", "performance" }
            });

            Assert.True(task.Id > 0);
            Assert.True(File.Exists(Path.Combine(tempDir, "objectbox-model.json")));

            // Unikalumo patikra
            await Assert.ThrowsAsync<InvalidOperationException>(() =>
                store.SaveAsync(new TaskRecord
                {
                    TaskNumber = " 405 ",
                    ShortDescription = "Duplicate number"
                }));

            // Binary byte[] paveiksliuko saugojimas
            byte[] fakePng = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x01, 0x02, 0x03 };
            var blob = await store.StoreBinaryAsync(new BinaryAttachmentBlob
            {
                TaskId = task.Id,
                TaskNumber = task.TaskNumber,
                FileName = "screenshot.png",
                IsImage = true,
                IsFromClipboard = true,
                BinaryData = fakePng
            });

            Assert.True(blob.Id > 0);
            Assert.Equal(fakePng.Length, blob.ByteLength);
            Assert.False(string.IsNullOrWhiteSpace(blob.Sha256Hash));

            var loadedBytes = await store.GetRawBinaryPreviewAsync(blob.Id);
            Assert.Equal(fakePng, loadedBytes);
        }
        finally
        {
            if (Directory.Exists(Path.GetDirectoryName(tempDir)!))
            {
                Directory.Delete(Path.GetDirectoryName(tempDir)!, recursive: true);
            }
        }
    }

    [Fact]
    public async Task DiffService_ComputesColoredAddedAndRemovedLines()
    {
        var tempFile = Path.Combine(Path.GetTempPath(), $"diff_test_{Guid.NewGuid():N}.cs");
        try
        {
            var baseline = "public class Demo\n{\n    public int OldVal = 1;\n}";
            var updated = "public class Demo\n{\n    public int NewVal = 2;\n    public string Extra = \"ok\";\n}";
            await File.WriteAllTextAsync(tempFile, updated);

            var diffService = new GitTfsDiffService();
            var diff = await diffService.ComputeDiffAsync(tempFile, baseline, "Snapshot");

            Assert.True(diff.AddedCount >= 2);
            Assert.True(diff.RemovedCount >= 1);
            Assert.Contains("+public int NewVal = 2;", diff.UnifiedDiffText.Replace("    ", ""));
        }
        finally
        {
            if (File.Exists(tempFile)) File.Delete(tempFile);
        }
    }

    [Fact]
    public async Task SqlRunnerAndMarkdownExporter_ProduceStructuredTaskMdFile()
    {
        var rootTemp = Path.Combine(Path.GetTempPath(), $"TaskGraber_MdTest_{Guid.NewGuid():N}");
        var dbDir = Path.Combine(rootTemp, "objectbox-db");
        var mdOutDir = Path.Combine(rootTemp, "md_out");
        var sqlitePath = Path.Combine(rootTemp, "test.sqlite");

        try
        {
            using var store = new ObjectBoxNoSqlStore(dbDir);
            var sqlService = new MultiProviderSqlRunnerService(store);
            var diffService = new GitTfsDiffService();
            var exporter = new MarkdownTaskExporterService(store, store, store, store, diffService);

            // Patikriname Sybase 12 ir 17 ConnectionString generavimą
            var syb12Cs = sqlService.BuildConnectionString(new SqlConnectionProfile
            {
                Provider = SqlDatabaseProviderType.Sybase12,
                ServerHost = "10.0.0.5",
                Port = "2638",
                DatabaseName = "erp_db",
                OdbcDriverOrDsn = "SQL Anywhere 12",
                Username = "dba",
                Password = "sql"
            });
            Assert.Contains("Driver={SQL Anywhere 12}", syb12Cs);
            Assert.Contains("DatabaseName=erp_db", syb12Cs);

            var task = await store.SaveAsync(new TaskRecord
            {
                TaskNumber = "777",
                ShortDescription = "Verify SQL CSV & Markdown Export",
                ProblemOrGoalDescription = "Ensure T-SQL results and binary screenshots export cleanly.",
                ExecutionContextAndFlow = "Tested SQLite query and verified CSV output.",
                FixedSummary = "Implemented multi-provider SQL runner",
                RemainingWorkSummary = "Verify production Sybase 17 DSN"
            });

            var sqlRes = await sqlService.ExecuteQueryAsync(
                new SqlConnectionProfile
                {
                    Provider = SqlDatabaseProviderType.Sqlite,
                    DatabaseName = sqlitePath
                },
                "SELECT 42 AS Answer, 'CodedUniverse' AS Ecosystem;",
                task.Id,
                task.TaskNumber);

            Assert.True(sqlRes.Succeeded);
            Assert.Equal(1, sqlRes.RowCount);
            Assert.Contains("Answer,Ecosystem", sqlRes.CsvContent);
            Assert.Contains("42,CodedUniverse", sqlRes.CsvContent);

            var settings = await store.LoadAsync();
            var (mdPath, mdContent) = await exporter.GenerateAndSaveTaskMarkdownAsync(task, settings, mdOutDir);

            Assert.Equal("Task_Nr777.md", Path.GetFileName(mdPath));
            Assert.True(File.Exists(mdPath));
            Assert.Contains("task_number: \"777\"", mdContent);
            Assert.Contains("SELECT 42 AS Answer", mdContent);
            Assert.Contains("42,CodedUniverse", mdContent);
            Assert.Contains("- [x] Implemented multi-provider SQL runner", mdContent);
            Assert.Contains("- [ ] Verify production Sybase 17 DSN", mdContent);
        }
        finally
        {
            if (Directory.Exists(rootTemp))
            {
                Directory.Delete(rootTemp, recursive: true);
            }
        }
    }
}
