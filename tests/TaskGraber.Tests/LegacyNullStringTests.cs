using LiteDB;
using TaskGraber.Domain.Entities;
using TaskGraber.Infrastructure.Persistence;

namespace TaskGraber.Tests;

/// <summary>
/// Senos DB (LiteDB EmptyStringToNull = true) įrašai su null eilutėmis neturi laužyti „Duomenų bazės“ lango
/// ir kitų skaitytojų.
/// </summary>
public class LegacyNullStringTests
{
    [Fact]
    public async Task LegacyDocumentsWithNullStrings_AreRepaired_AndSummaryDoesNotThrow()
    {
        var dir = Path.Combine(Path.GetTempPath(), "tg-legacy-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(dir);
        try
        {
            // Senoji elgsena: numatytasis žemėlapis tuščias eilutes įrašo kaip null
            using (var legacy = new LiteDatabase(new ConnectionString { Filename = Path.Combine(dir, "data.mdb") }, new BsonMapper()))
            {
                legacy.GetCollection<TaskRecord>(ObjectBoxNoSqlStore.BoxTasks).Insert(new TaskRecord
                {
                    TaskNumber = "1001",
                    ShortDescription = "Senas įrašas",
                    ProblemOrGoalDescription = string.Empty,
                    ExecutionContextAndFlow = string.Empty,
                    ModifiedFiles = { new TaskModifiedFileEntry { FileName = "A.cs", FilePath = @"C:\A.cs", ProjectName = string.Empty } }
                });
                var raw = legacy.GetCollection(ObjectBoxNoSqlStore.BoxTasks).FindAll().Single();
                Assert.True(raw["ProblemOrGoalDescription"].IsNull || !raw.ContainsKey("ProblemOrGoalDescription"));
            }

            using var store = new ObjectBoxNoSqlStore(dir);
            var summary = await store.GetSummaryAsync(); // anksčiau: NullReferenceException
            Assert.Contains(summary.Boxes, b => b.Count == 1);

            var task = Assert.Single(await store.GetAllAsync());
            Assert.Equal(string.Empty, task.ProblemOrGoalDescription);
            Assert.Equal(string.Empty, task.ModifiedFiles[0].ProjectName);
            Assert.Null(task.LastGeneratedMarkdownPath); // string? lieka null

            // Nauji įrašai: tuščia eilutė lieka tuščia, tarpai / eilučių pabaigos neapkarpomi
            task.ExecutionContextAndFlow = string.Empty;
            task.ModifiedFiles[0].BaselineContent = "line1\r\nline2\r\n";
            await store.SaveAsync(task);
            var reloaded = await store.GetByIdAsync(task.Id);
            Assert.Equal(string.Empty, reloaded!.ExecutionContextAndFlow);
            Assert.Equal("line1\r\nline2\r\n", reloaded.ModifiedFiles[0].BaselineContent);
        }
        finally
        {
            try { Directory.Delete(dir, recursive: true); } catch { }
        }
    }
}
