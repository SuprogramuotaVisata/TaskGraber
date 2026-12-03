using TaskGraber.Domain.Enums;

namespace TaskGraber.Domain.Entities;

public class SqlConnectionProfile
{
    public SqlDatabaseProviderType Provider { get; set; } = SqlDatabaseProviderType.Sybase12;
    public string ServerHost { get; set; } = "localhost";
    public string Port { get; set; } = "2638";
    public string DatabaseName { get; set; } = "demo_db";
    public string OdbcDriverOrDsn { get; set; } = "SQL Anywhere 12";
    public string Username { get; set; } = string.Empty;
    public string Password { get; set; } = string.Empty;
    public bool UseSybaseAseTdsMode { get; set; } = false;
    public bool UseIntegratedSecurity { get; set; } = false;
    public string ExtraParameters { get; set; } = string.Empty;
    public string CustomConnectionString { get; set; } = string.Empty;
}

public class AppSettingsRecord
{
    public long Id { get; set; } = 1;
    public AppThemePreference Theme { get; set; } = AppThemePreference.Dark;
    public AppLanguage Language { get; set; } = AppLanguage.LT;
    public GroupViewMode DefaultGroupViewMode { get; set; } = GroupViewMode.Cards;
    public bool TouchFriendlyMode { get; set; } = false;

    // Licencija ir sutikimai (EULA v2026.11 + TaskGraber papildomi sutikimai)
    public string AcceptedEulaVersion { get; set; } = string.Empty;
    public DateTime? EulaAcceptedAtUtc { get; set; }
    public bool AiDataSharingConsent { get; set; }
    public DateTime? AiDataSharingConsentAtUtc { get; set; }
    public bool SqlRiskAcknowledged { get; set; }
    public DateTime? SqlRiskAcknowledgedAtUtc { get; set; }

    public bool IsEulaAccepted() =>
        string.Equals(AcceptedEulaVersion, Legal.LegalTerms.CurrentEulaVersion, StringComparison.Ordinal);

    public void AcceptEula()
    {
        AcceptedEulaVersion = Legal.LegalTerms.CurrentEulaVersion;
        EulaAcceptedAtUtc = DateTime.UtcNow;
    }

    public void SetAiDataSharingConsent(bool granted)
    {
        if (AiDataSharingConsent == granted) return;
        AiDataSharingConsent = granted;
        AiDataSharingConsentAtUtc = DateTime.UtcNow;
    }

    public void SetSqlRiskAcknowledged(bool acknowledged)
    {
        if (SqlRiskAcknowledged == acknowledged) return;
        SqlRiskAcknowledged = acknowledged;
        SqlRiskAcknowledgedAtUtc = DateTime.UtcNow;
    }

    /// <summary>Ar siunčiant duomenis DI tiekėjui reikalingas sutikimas (vietiniam Ollama — ne).</summary>
    public bool RequiresAiDataConsent() =>
        ActiveAiProvider != AiProviderType.LocalOllama && !AiDataSharingConsent;

    public string MarkdownExportDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TaskGraber", "MarkdownExports");

    /// <summary>
    /// Šakninis užduočių aplankas, kuriame skill-as kuria Task_&lt;Nr&gt; (Testai, Screen, Task_&lt;Nr&gt;.md).
    /// Tuščia — naudojamas Dokumentai\TaskGraber\Tasks.
    /// </summary>
    public string TasksRootDirectory { get; set; } = string.Empty;

    public string GetEffectiveTasksRoot() =>
        string.IsNullOrWhiteSpace(TasksRootDirectory)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TaskGraber", "Tasks")
            : TasksRootDirectory.Trim();

    public string ObjectBoxDbDirectory { get; set; } =
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuprogramuotaVisata", "TaskGraber", "objectbox-db");

    // DI Agento nustatymai (Default: Claude su Microsoft el. pašto paskyra / vietiniu CLI arba API raktu)
    public AiProviderType ActiveAiProvider { get; set; } = AiProviderType.ClaudeAnthropic;
    public AiAuthMode ActiveAiAuthMode { get; set; } = AiAuthMode.MicrosoftEmailAccount;
    public string MicrosoftAccountEmail { get; set; } = string.Empty;
    public string InstalledCliCommand { get; set; } = "claude";
    public string ClaudeModel { get; set; } = "claude-sonnet-4-5";
    public string ClaudeApiKey { get; set; } = string.Empty;

    public string GeminiModel { get; set; } = "gemini-2.5-flash";
    public string GeminiApiKey { get; set; } = string.Empty;

    public string OpenAiModel { get; set; } = "gpt-4o";
    public string OpenAiApiKey { get; set; } = string.Empty;

    public string AzureEndpoint { get; set; } = string.Empty;
    public string AzureModelDeployment { get; set; } = "gpt-4o";
    public string AzureApiKey { get; set; } = string.Empty;

    public string GrokModel { get; set; } = "grok-2-latest";
    public string GrokApiKey { get; set; } = string.Empty;

    public string DeepSeekModel { get; set; } = "deepseek-chat";
    public string DeepSeekApiKey { get; set; } = string.Empty;

    public string OllamaEndpoint { get; set; } = "http://127.0.0.1:11434/v1/chat/completions";
    public string OllamaModel { get; set; } = "qwen2.5-coder:latest";

    public bool AiStructureMarkdownBeforeSave { get; set; } = true;

    // SQL duomenų bazės nustatymai (Default: Sybase 12 arba 17)
    public SqlDatabaseProviderType DefaultSqlProvider { get; set; } = SqlDatabaseProviderType.Sybase12;
    public List<SqlConnectionProfile> SqlProfiles { get; set; } = CreateDefaultSqlProfiles();

    public static List<SqlConnectionProfile> CreateDefaultSqlProfiles() => new()
    {
        new SqlConnectionProfile
        {
            Provider = SqlDatabaseProviderType.Sybase12,
            ServerHost = "localhost",
            Port = "2638",
            DatabaseName = "app_db",
            OdbcDriverOrDsn = "SQL Anywhere 12"
        },
        new SqlConnectionProfile
        {
            Provider = SqlDatabaseProviderType.Sybase17,
            ServerHost = "localhost",
            Port = "2638",
            DatabaseName = "app_db",
            OdbcDriverOrDsn = "SQL Anywhere 17"
        },
        new SqlConnectionProfile
        {
            Provider = SqlDatabaseProviderType.MicrosoftSql,
            ServerHost = "localhost",
            Port = "1433",
            DatabaseName = "master",
            UseIntegratedSecurity = true
        },
        new SqlConnectionProfile
        {
            Provider = SqlDatabaseProviderType.Postgres,
            ServerHost = "localhost",
            Port = "5432",
            DatabaseName = "postgres",
            Username = "postgres"
        },
        new SqlConnectionProfile
        {
            Provider = SqlDatabaseProviderType.Sqlite,
            DatabaseName = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "SuprogramuotaVisata",
                "TaskGraber",
                "sandbox_test.sqlite")
        }
    };

    public SqlConnectionProfile GetOrCreateSqlProfile(SqlDatabaseProviderType provider)
    {
        var existing = SqlProfiles.FirstOrDefault(p => p.Provider == provider);
        if (existing is not null)
        {
            return existing;
        }

        var fallback = CreateDefaultSqlProfiles().First(p => p.Provider == provider);
        SqlProfiles.Add(fallback);
        return fallback;
    }
}
