using LiteDB;
using TaskGraber.Domain.Entities;
using TaskGraber.Infrastructure.Persistence;

namespace TaskGraber.Tests;

public class PortableModeTests
{
    [Fact]
    public void ResolveIn_CreatesDataFolderNextToExe()
    {
        var exeDir = CreateTempDir();
        try
        {
            var expected = Path.Combine(exeDir, PortableDataLocator.PortableFolderName);
            Assert.False(Directory.Exists(expected));

            Assert.Equal(expected, PortableDataLocator.ResolveIn(exeDir));
            Assert.True(Directory.Exists(expected));
        }
        finally
        {
            TryDelete(exeDir);
        }
    }

    [Fact]
    public async Task PortableStore_KeepsTaskGraberMdbInDataFolder_AndIgnoresStaleAbsolutePaths()
    {
        var exeDir = CreateTempDir();
        var dataRoot = PortableDataLocator.ResolveIn(exeDir);
        var expectedFile = Path.Combine(dataRoot, PortableDataLocator.DatabaseFileName);
        try
        {
            using (var store = new ObjectBoxNoSqlStore(portableDataRoot: dataRoot))
            {
                Assert.True(store.IsPortable);
                Assert.Equal(dataRoot, store.DatabaseDirectory);
                Assert.Equal(expectedFile, store.DatabaseFilePath);

                var settings = await store.LoadAsync();
                Assert.Equal(dataRoot, settings.ObjectBoxDbDirectory);
                Assert.Equal(Path.Combine(dataRoot, "MarkdownExports"), settings.MarkdownExportDirectory);

                // Kitame kompiuteryje / su kita disko raide išsaugoti keliai neturi perkelti DB
                await store.SaveAsync(new AppSettingsRecord
                {
                    ObjectBoxDbDirectory = @"Q:\Old\objectbox-db",
                    MarkdownExportDirectory = @"Q:\Old\Exports"
                });
                Assert.Equal(dataRoot, store.DatabaseDirectory);
            }

            using var reopened = new ObjectBoxNoSqlStore(portableDataRoot: dataRoot);
            var loaded = await reopened.LoadAsync();
            Assert.Equal(dataRoot, loaded.ObjectBoxDbDirectory);
            Assert.Equal(Path.Combine(dataRoot, "MarkdownExports"), loaded.MarkdownExportDirectory);
            Assert.True(File.Exists(expectedFile));
            Assert.False(Directory.Exists(Path.Combine(dataRoot, "objectbox-db")));
        }
        finally
        {
            TryDelete(exeDir);
        }
    }

    [Fact]
    public async Task PortableStore_CopiesLegacyObjectboxDbOnFirstRun()
    {
        var exeDir = CreateTempDir();
        var dataRoot = PortableDataLocator.ResolveIn(exeDir);
        var legacyDir = Directory.CreateDirectory(Path.Combine(dataRoot, "objectbox-db")).FullName;
        try
        {
            using (var legacy = new ObjectBoxNoSqlStore(legacyDir))
            {
                var s = await legacy.LoadAsync();
                s.MicrosoftAccountEmail = "legacy@example.com";
                await legacy.SaveAsync(s);
            }

            using var store = new ObjectBoxNoSqlStore(portableDataRoot: dataRoot);
            var loaded = await store.LoadAsync();
            Assert.Equal("legacy@example.com", loaded.MicrosoftAccountEmail);
            Assert.True(File.Exists(Path.Combine(dataRoot, PortableDataLocator.DatabaseFileName)));
            Assert.True(File.Exists(Path.Combine(legacyDir, "data.mdb"))); // originalas paliekamas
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
