namespace TaskGraber.Domain.Enums;

public enum TaskLifecycleStatus
{
    New = 0,
    InProgress = 1,
    Testing = 2,
    Resolved = 3,
    Archived = 4
}

/// <summary>
/// Pakeisto failo kelias į TFS (TFVC): Pakeista → Paruošta įkėlimui → Įkelta (su changeset), arba Neįkelti.
/// </summary>
public enum TfsCheckInStatus
{
    Modified = 0,
    ReadyForCheckIn = 1,
    CheckedIn = 2,
    Excluded = 3
}

public enum TaskWorkItemKind
{
    Todo = 0,
    Test = 1
}

public enum TaskJournalKind
{
    Note = 0,
    Solved = 1,
    TestResult = 2,
    Decision = 3
}

public enum TaskPriority
{
    Low = 0,
    Medium = 1,
    High = 2,
    Critical = 3
}

/// <summary>
/// Failų pasirinkimo šablonai pagal užduoties reikalavimus:
/// 1. "*.*"
/// 2. "*.md"
/// 3. "*.jpg,png,bmp,gif"
/// 4. "*.pdf"
/// </summary>
public enum AttachmentFilterPreset
{
    AllFiles = 1,
    MarkdownFiles = 2,
    ImageFiles = 3,
    PdfFiles = 4
}

/// <summary>
/// Testinių T-SQL užklausų vykdymo duomenų bazių provaideriai (Default: Sybase 12 arba 17).
/// </summary>
public enum SqlDatabaseProviderType
{
    Sybase12 = 0,
    Sybase17 = 1,
    MicrosoftSql = 2,
    Postgres = 3,
    Sqlite = 4
}

/// <summary>
/// DI Agento provaideriai (Default: Claude su Microsoft el. pašto paskyra / vietiniu CLI arba API raktu).
/// </summary>
public enum AiProviderType
{
    ClaudeAnthropic = 0,
    GoogleGemini = 1,
    OpenAi = 2,
    AzureMicrosoftAi = 3,
    XaiGrok = 4,
    DeepSeek = 5,
    LocalOllama = 6
}

public enum AiAuthMode
{
    MicrosoftEmailAccount = 0,
    InstalledCliAgent = 1,
    ApiKey = 2
}

public enum AppThemePreference
{
    Dark = 0,
    Light = 1
}

public enum AppLanguage
{
    LT = 0,
    EN = 1
}

public enum GroupViewMode
{
    Cards = 0,
    Table = 1
}

/// <summary>
/// Kelių padėčių turinio atvaizdavimo tankis (kaip „Got it“, „Mark it“ ir Windows Explorer):
/// 0 = Santrauka (dalinė 1 eilutės peržiūra),
/// 1 = Sąrašas (kompaktiškos eilutės / lentelė),
/// 2 = Vidutinės (kompaktiškos plytelės),
/// 3 = Didelės (pilnos kortelės su vaizdo / teksto ištrauka).
/// </summary>
public enum ContentDensityLevel
{
    Summary = 0,
    CompactList = 1,
    MediumTiles = 2,
    LargePreview = 3
}

public enum DiffLineKind
{
    FileHeader = 0,
    HunkHeader = 1,
    Added = 2,
    Removed = 3,
    Unchanged = 4
}
