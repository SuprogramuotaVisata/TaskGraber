using TaskGraber.Domain.Entities;
using TaskGraber.Infrastructure.Persistence;

namespace TaskGraber.Tests;

public class PortableModeTests
{
    [Fact]
    public void DetectIn_ReturnsDataFolder_OnlyWhenItExists()
    {
        var exeDir = CreateTempDir();
        try
        {
            Assert.Null(PortableDataLocator.DetectIn(exeDir));
            Assert.Null(PortableDataLocator.DetectIn(null));

            var data = Directory.CreateDirectory(Path.Combine(exeDir, PortableDataLocator.PortableFolderName)).FullName;
            Assert.Equal(data, PortableDataLocator.DetectIn(exeDir));
        }
        finally
        {
            TryDelete(exeDir);
        }
    }

    [Fact]
    public async Task PortableStore_KeepsDatabaseNextToExe_AndIgnoresStaleAbsolutePaths()
    {
        var exeDir = CreateTempDir();
        var dataRoot = Directory.CreateDirectory(Path.Combine(exeDir, PortableDataLocator.PortableFolderName)).FullName;
        var expectedDb = Path.Combine(dataRoot, "objectbox-db");
        try
        {
            using (var store = new ObjectBoxNoSqlStore(portableDataRoot: dataRoot))
            {
                Assert.True(store.IsPortable);
                Assert.Equal(expectedDb, store.DatabaseDirectory);

                var settings = await store.LoadAsync();
                Assert.Equal(expectedDb, settings.ObjectBoxDbDirectory);
                Assert.Equal(Path.Combine(dataRoot, "MarkdownExports"), settings.MarkdownExportDirectory);

                // Kitame kompiuteryje / su kita disko raide išsaugoti keliai neturi perkelti DB
                settings.ObjectBoxDbDirectory = @"Q:\Old\objectbox-db";
                settings.MarkdownExportDirectory = @"Q:\Old\Exports";
                await store.SaveAsync(new AppSettingsRecord
                {
                    ObjectBoxDbDirectory = settings.ObjectBoxDbDirectory,
                    MarkdownExportDirectory = settings.MarkdownExportDirectory
                });
                Assert.Equal(expectedDb, store.DatabaseDirectory);
            }

            using var reopened = new ObjectBoxNoSqlStore(portableDataRoot: dataRoot);
            var loaded = await reopened.LoadAsync();
            Assert.Equal(expectedDb, loaded.ObjectBoxDbDirectory);
            Assert.Equal(Path.Combine(dataRoot, "MarkdownExports"), loaded.MarkdownExportDirectory);
            Assert.True(File.Exists(Path.Combine(expectedDb, "data.mdb")));
        }
        finally
        {
            TryDelete(exeDir);
        }
    }

    private static string CreateTempDir() =>
        Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), $"TaskGraber_Portable_{Guid.NewGuid():N}")).FullName;

    private static void TryDelete(string dir)
    {
        try { if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true); }
        catch (IOException) { /* LiteDB žurnalo failas gali būti trumpam užrakintas */ }
    }
}
