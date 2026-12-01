using TaskGraber.Domain.Entities;
using TaskGraber.Infrastructure.Persistence;
using TaskGraber.Infrastructure.Services;

namespace TaskGraber.Tests;

/// <summary>
/// Regresija: „Document size exceed 16683050 limit“ – dvejetainiai failai (pvz. .jpg)
/// „Koreguojamų failų“ sąraše neturi būti saugomi kaip tekstinis bazinis turinys.
/// </summary>
public class BinaryModifiedFileTests
{
    [Fact]
    public async Task CaptureBaseline_ForBinaryFile_ReturnsEmptyContent()
    {
        var dir = Path.Combine(Path.GetTempPath(), $"TaskGraber_Bin_{Guid.NewGuid():N}");
        Directory.CreateDirectory(dir);
        try
        {
            var jpg = Path.Combine(dir, "photo.jpg");
            await File.WriteAllBytesAsync(jpg, new byte[] { 0xFF, 0xD8, 0xFF, 0x00, 0x10, 0x4A });
            var noExtBinary = Path.Combine(dir, "blob.dat");
            await File.WriteAllBytesAsync(noExtBinary, new byte[] { 0x41, 0x00, 0x42 });

            var svc = new GitTfsDiffService();

            var (content, source) = await svc.CaptureInitialBaselineAsync(jpg);
            Assert.Equal(string.Empty, content);
            Assert.Equal(TextFileInspector.BinaryBaselineSource, source);

            var (content2, source2) = await svc.CaptureInitialBaselineAsync(noExtBinary);
            Assert.Equal(string.Empty, content2);
            Assert.Equal(TextFileInspector.BinaryBaselineSource, source2);

            var diff = await svc.ComputeDiffAsync(jpg, null, null);
            Assert.Equal(0, diff.AddedCount);
            Assert.Equal(0, diff.RemovedCount);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public async Task SaveTask_WithHugeBaselineContent_DoesNotExceedDocumentLimit()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"TaskGraber_TestDb_{Guid.NewGuid():N}", "objectbox-db");
        try
        {
            using var store = new ObjectBoxNoSqlStore(tempDir);
            var task = new TaskRecord { TaskNumber = "85572", ShortDescription = "UI dizainas" };
            for (int i = 0; i < 7; i++)
            {
                task.ModifiedFiles.Add(new TaskModifiedFileEntry
                {
                    FileName = $"img{i}.jpg",
                    FilePath = $@"C:\Pictures\img{i}.jpg",
                    BaselineContent = new string('\0', 10) + new string('x', 3_000_000)
                });
            }

            var saved = await store.SaveAsync(task);

            Assert.True(saved.Id > 0);
            var loaded = await store.GetByIdAsync(saved.Id);
            Assert.NotNull(loaded);
            Assert.All(loaded!.ModifiedFiles, f => Assert.True(string.IsNullOrEmpty(f.BaselineContent)));
        }
        finally
        {
            var root = Path.GetDirectoryName(tempDir)!;
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
            catch (IOException) { /* LiteDB žurnalo failas gali būti trumpam užrakintas */ }
        }
    }
}
