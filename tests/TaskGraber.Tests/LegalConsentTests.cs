using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Legal;
using TaskGraber.Infrastructure.Persistence;

namespace TaskGraber.Tests;

public class LegalConsentTests
{
    [Fact]
    public void NewSettings_RequireEula_AndAiConsentForCloudProviders()
    {
        var s = new AppSettingsRecord();

        Assert.False(s.IsEulaAccepted());
        Assert.True(s.RequiresAiDataConsent());

        s.ActiveAiProvider = AiProviderType.LocalOllama;
        Assert.False(s.RequiresAiDataConsent());
    }

    [Fact]
    public void AcceptEula_StoresCurrentVersion_AndOldRevisionIsNotAccepted()
    {
        var s = new AppSettingsRecord { AcceptedEulaVersion = "2025.01" };
        Assert.False(s.IsEulaAccepted());

        s.AcceptEula();

        Assert.True(s.IsEulaAccepted());
        Assert.Equal(LegalTerms.CurrentEulaVersion, s.AcceptedEulaVersion);
        Assert.NotNull(s.EulaAcceptedAtUtc);
    }

    [Fact]
    public void ConsentTimestamp_ChangesOnlyWhenValueChanges()
    {
        var s = new AppSettingsRecord();
        s.SetAiDataSharingConsent(true);
        var first = s.AiDataSharingConsentAtUtc;

        s.SetAiDataSharingConsent(true);
        Assert.Equal(first, s.AiDataSharingConsentAtUtc);

        s.SetAiDataSharingConsent(false);
        Assert.False(s.AiDataSharingConsent);
        Assert.True(s.AiDataSharingConsentAtUtc >= first);
    }

    [Fact]
    public async Task Consents_PersistInStore()
    {
        var tempDir = Path.Combine(Path.GetTempPath(), $"TaskGraber_TestDb_{Guid.NewGuid():N}", "objectbox-db");
        try
        {
            using (var store = new ObjectBoxNoSqlStore(tempDir))
            {
                var s = await store.LoadAsync();
                s.AcceptEula();
                s.SetAiDataSharingConsent(true);
                s.SetSqlRiskAcknowledged(true);
                await store.SaveAsync(s);
            }

            using var reopened = new ObjectBoxNoSqlStore(tempDir);
            var loaded = await reopened.LoadAsync();
            Assert.True(loaded.IsEulaAccepted());
            Assert.True(loaded.AiDataSharingConsent);
            Assert.True(loaded.SqlRiskAcknowledged);
            Assert.NotNull(loaded.SqlRiskAcknowledgedAtUtc);
        }
        finally
        {
            var root = Path.GetDirectoryName(tempDir)!;
            try { if (Directory.Exists(root)) Directory.Delete(root, recursive: true); }
            catch (IOException) { /* LiteDB žurnalo failas gali būti trumpam užrakintas */ }
        }
    }

    [Fact]
    public void EulaText_HasNineSections_InBothLanguages()
    {
        foreach (var en in new[] { false, true })
        {
            var text = LegalTerms.GetFullEulaText(en);
            for (int i = 1; i <= 9; i++)
            {
                Assert.Contains($"\n{i}. ", text);
            }
            Assert.Contains(LegalTerms.CurrentEulaVersion, text);
        }
    }
}
