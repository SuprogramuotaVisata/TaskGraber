using System.Security.Cryptography;
using System.Text.Json;
using LiteDB;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Interfaces;

namespace TaskGraber.Infrastructure.Persistence;

/// <summary>
/// „objectbox-db“ NoSQL duomenų saugykla su pilnu binary (byte[]) vaizdinių ir failų palaikymu.
/// Saugoma vartotojo arba nustatymuose nurodytame kataloge „objectbox-db“.
/// </summary>
public sealed class ObjectBoxNoSqlStore :
    ITaskRepository,
    IBinaryAttachmentRepository,
    IAiChatRepository,
    ISqlExecutionRepository,
    ITaskHistoryRepository,
    ISettingsRepository,
    IObjectBoxDatabaseInspector,
    IDisposable
{
    public const string BoxTasks = "tasks_box";
    public const string BoxBinaryBlobs = "binary_blobs_box";
    public const string BoxAiChats = "ai_chats_box";
    public const string BoxSqlRuns = "sql_runs_box";
    public const string BoxHistory = "history_events_box";
    public const string BoxSettings = "settings_box";

    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _bootstrapSettingsPath;
    private readonly string? _portableDataRoot;
    private string _activeDbDirectory;
    private readonly string _dbFileName = "data.mdb";
    // Aiškiai nurodytas katalogas (testai) — nustatymų išsaugojimas niekada neperkelia DB ir nerašo bootstrap_path.txt
    private readonly bool _pinnedDirectory;
    private LiteDatabase? _db;

    private static readonly JsonSerializerOptions PrettyJson = new()
    {
        WriteIndented = true
    };

    /// <param name="customDbDirectory">Aiškiai nurodytas DB katalogas (testams).</param>
    /// <param name="portableDataRoot">
    /// <c>Data</c> aplankas šalia exe (<see cref="PortableDataLocator.Detect"/>). Jį nurodžius DB visada
    /// saugoma <c>Data\TaskGraber.mdb</c>, nustatymuose išsaugotas absoliutus kelias ignoruojamas (keičiasi disko raidė).
    /// Pirmą kartą esama senoji DB (<c>objectbox-db\data.mdb</c>) nukopijuojama į naująją vietą.
    /// </param>
    public ObjectBoxNoSqlStore(string? customDbDirectory = null, string? portableDataRoot = null)
    {
        _portableDataRoot = string.IsNullOrWhiteSpace(portableDataRoot) ? null : Path.GetFullPath(portableDataRoot);

        var baseLocalDir = _portableDataRoot ?? PortableDataLocator.LegacyLocalRoot;
        Directory.CreateDirectory(baseLocalDir);

        _bootstrapSettingsPath = Path.Combine(baseLocalDir, "bootstrap_path.txt");

        if (_portableDataRoot is not null)
        {
            _activeDbDirectory = _portableDataRoot;
            _dbFileName = PortableDataLocator.DatabaseFileName;
            MigrateLegacyDatabase(_portableDataRoot, DatabaseFilePath);
        }
        else if (!string.IsNullOrWhiteSpace(customDbDirectory))
        {
            _activeDbDirectory = customDbDirectory;
            _pinnedDirectory = true;
        }
        else if (File.Exists(_bootstrapSettingsPath))
        {
            var savedDir = File.ReadAllText(_bootstrapSettingsPath).Trim();
            _activeDbDirectory = string.IsNullOrWhiteSpace(savedDir)
                ? Path.Combine(baseLocalDir, "objectbox-db")
                : savedDir;
        }
        else
        {
            _activeDbDirectory = Path.Combine(baseLocalDir, "objectbox-db");
        }

        EnsureDatabaseInitialized(_activeDbDirectory);
    }

    public string DatabaseDirectory => _activeDbDirectory;
    public bool IsPortable => _portableDataRoot is not null;
    public string DatabaseFilePath => Path.Combine(_activeDbDirectory, _dbFileName);

    /// <summary>
    /// Jei <c>TaskGraber.mdb</c> dar nėra, nukopijuoja seniausiai naudotą DB į naują vietą (originalas paliekamas).
    /// Paieškos tvarka: <c>Data\objectbox-db</c> (senas portatyvus), vartotojo nurodytas katalogas (bootstrap_path.txt),
    /// <c>%LOCALAPPDATA%\SuprogramuotaVisata\TaskGraber\objectbox-db</c>.
    /// </summary>
    private static void MigrateLegacyDatabase(string dataRoot, string targetFile)
    {
        if (File.Exists(targetFile))
        {
            return;
        }

        var candidates = new List<string> { Path.Combine(dataRoot, "objectbox-db", "data.mdb") };
        var bootstrap = Path.Combine(PortableDataLocator.LegacyLocalRoot, "bootstrap_path.txt");
        try
        {
            if (File.Exists(bootstrap))
            {
                var saved = File.ReadAllText(bootstrap).Trim();
                if (!string.IsNullOrWhiteSpace(saved))
                {
                    candidates.Add(Path.Combine(saved, "data.mdb"));
                }
            }
        }
        catch (IOException)
        {
        }
        candidates.Add(Path.Combine(PortableDataLocator.LegacyLocalRoot, "objectbox-db", "data.mdb"));

        foreach (var source in candidates)
        {
            if (!File.Exists(source))
            {
                continue;
            }

            try
            {
                // Įrašome žurnalą (data-log.mdb) į pagrindinį failą, kad kopija būtų pilna
                using (var legacy = new LiteDatabase(new ConnectionString { Filename = source, Connection = ConnectionType.Direct }, CreateMapper()))
                {
                    legacy.Checkpoint();
                }
                File.Copy(source, targetFile, overwrite: false);
                return;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or LiteException)
            {
                // Užrakinta ar sugadinta — bandome kitą kandidatą; nepavykus sukuriama nauja DB
                try { if (File.Exists(targetFile)) File.Delete(targetFile); } catch (IOException) { }
            }
        }
    }

    private void EnsureDatabaseInitialized(string targetDir)
    {
        Directory.CreateDirectory(targetDir);
        _activeDbDirectory = targetDir;

        var modelMetaPath = Path.Combine(targetDir, "objectbox-model.json");
        if (_portableDataRoot is null && !File.Exists(modelMetaPath))
        {
            var schemaDescriptor = new
            {
                storeFormat = "objectbox-db-nosql",
                engine = "Embedded BSON/NoSQL Binary Box Store",
                version = 1,
                boxes = new[] { BoxTasks, BoxBinaryBlobs, BoxAiChats, BoxSqlRuns, BoxHistory, BoxSettings },
                binaryStorage = "Inline byte[] blobs with SHA-256 integrity"
            };
            File.WriteAllText(modelMetaPath, System.Text.Json.JsonSerializer.Serialize(schemaDescriptor, PrettyJson));
        }

        _db?.Dispose();
        var connStr = new ConnectionString
        {
            Filename = DatabaseFilePath,
            Connection = ConnectionType.Direct
        };
        _db = new LiteDatabase(connStr, CreateMapper());

        _db.GetCollection<TaskRecord>(BoxTasks).EnsureIndex(x => x.TaskNumber, unique: true);
        _db.GetCollection<TaskRecord>(BoxTasks).EnsureIndex(x => x.UpdatedAtUtc);
        _db.GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs).EnsureIndex(x => x.TaskId);
        _db.GetCollection<AiChatMessageRecord>(BoxAiChats).EnsureIndex(x => x.TaskId);
        _db.GetCollection<SqlTestExecutionRecord>(BoxSqlRuns).EnsureIndex(x => x.TaskId);
        _db.GetCollection<TaskHistoryEventRecord>(BoxHistory).EnsureIndex(x => x.TaskId);
        _db.GetCollection<TaskHistoryEventRecord>(BoxHistory).EnsureIndex(x => x.OccurredAtUtc);

        RepairLegacyNullStrings(_db);
    }

    /// <summary>
    /// Atskiras (ne globalus) žemėlapis: tuščios eilutės lieka tuščiomis (ne null), o tekstas neapkarpomas —
    /// kitaip dingsta baziniai failų turinio tarpai / eilučių pabaigos ir sugenda diff.
    /// </summary>
    private static BsonMapper CreateMapper() => new()
    {
        EmptyStringToNull = false,
        TrimWhitespace = false
    };

    private const string MetaCollection = "_meta";
    private const string NullStringRepairKey = "null-string-repair-v1";

    /// <summary>
    /// Vienkartinis pataisymas senoms DB: null → "" visose privalomose eilutėse (žr. <see cref="NullStringSanitizer"/>).
    /// </summary>
    private static void RepairLegacyNullStrings(LiteDatabase db)
    {
        var meta = db.GetCollection(MetaCollection);
        if (meta.FindById(NullStringRepairKey) is not null)
        {
            return;
        }

        RepairCollection<TaskRecord>(db, BoxTasks);
        RepairCollection<BinaryAttachmentBlob>(db, BoxBinaryBlobs);
        RepairCollection<AiChatMessageRecord>(db, BoxAiChats);
        RepairCollection<SqlTestExecutionRecord>(db, BoxSqlRuns);
        RepairCollection<TaskHistoryEventRecord>(db, BoxHistory);
        RepairCollection<AppSettingsRecord>(db, BoxSettings);

        meta.Upsert(new BsonDocument
        {
            ["_id"] = NullStringRepairKey,
            ["appliedAtUtc"] = DateTime.UtcNow
        });
    }

    private static void RepairCollection<T>(LiteDatabase db, string name)
    {
        var col = db.GetCollection<T>(name);
        var changed = col.FindAll().Where(doc => NullStringSanitizer.Sanitize(doc)).ToList();
        if (changed.Count > 0)
        {
            col.Update(changed);
        }
    }

    private LiteDatabase GetDb() =>
        _db ?? throw new ObjectDisposedException(nameof(ObjectBoxNoSqlStore));

    // ======================== ITaskRepository ========================

    public async Task<IReadOnlyList<TaskRecord>> GetAllAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<TaskRecord>(BoxTasks)
                .FindAll()
                .OrderByDescending(t => t.UpdatedAtUtc)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<TaskRecord?> GetByIdAsync(long id, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<TaskRecord>(BoxTasks).FindById(id);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<TaskRecord?> GetByTaskNumberAsync(string taskNumber, CancellationToken ct = default)
    {
        var normalized = (taskNumber ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(normalized))
        {
            return null;
        }

        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<TaskRecord>(BoxTasks)
                .Find(t => t.TaskNumber.Equals(normalized, StringComparison.OrdinalIgnoreCase))
                .FirstOrDefault();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<TaskRecord> SaveAsync(TaskRecord task, CancellationToken ct = default)
    {
        task.NormalizeAndValidate();

        await _gate.WaitAsync(ct);
        try
        {
            var col = GetDb().GetCollection<TaskRecord>(BoxTasks);
            var duplicate = col.FindAll()
                .FirstOrDefault(t =>
                    t.Id != task.Id &&
                    string.Equals(t.TaskNumber, task.TaskNumber, StringComparison.OrdinalIgnoreCase));

            if (duplicate is not null)
            {
                throw new InvalidOperationException(
                    $"Užduotis su numeriu '{task.TaskNumber}' jau egzistuoja (ID: {duplicate.Id}). Numeris privalo būti unikalus.");
            }

            bool isNew = task.Id <= 0;
            if (isNew)
            {
                task.CreatedAtUtc = DateTime.UtcNow;
                task.UpdatedAtUtc = DateTime.UtcNow;
                var bsonId = col.Insert(task);
                task.Id = bsonId.AsInt64;
            }
            else
            {
                task.UpdatedAtUtc = DateTime.UtcNow;
                col.Upsert(task);
            }

            // Sinchronizuojame TaskId visuose susietuose binary blob'uose
            if (task.Attachments.Count > 0)
            {
                var blobCol = GetDb().GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs);
                foreach (var att in task.Attachments)
                {
                    var blob = blobCol.FindById(att.BlobId);
                    if (blob is not null && (blob.TaskId != task.Id || blob.TaskNumber != task.TaskNumber))
                    {
                        blob.TaskId = task.Id;
                        blob.TaskNumber = task.TaskNumber;
                        blobCol.Update(blob);
                    }
                }
            }

            var histCol = GetDb().GetCollection<TaskHistoryEventRecord>(BoxHistory);
            histCol.Insert(new TaskHistoryEventRecord
            {
                TaskId = task.Id,
                TaskNumber = task.TaskNumber,
                EventType = isNew ? "TASK_CREATED" : "TASK_UPDATED",
                Description = $"{(isNew ? "Sukurta" : "Atnaujinta")} užduotis [{task.TaskNumber}]: {task.ShortDescription}",
                OccurredAtUtc = DateTime.UtcNow
            });

            GetDb().Checkpoint();
            return task;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = GetDb();
            var task = db.GetCollection<TaskRecord>(BoxTasks).FindById(id);
            db.GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs).DeleteMany(b => b.TaskId == id);
            db.GetCollection<AiChatMessageRecord>(BoxAiChats).DeleteMany(c => c.TaskId == id);
            db.GetCollection<TaskRecord>(BoxTasks).Delete(id);

            if (task is not null)
            {
                db.GetCollection<TaskHistoryEventRecord>(BoxHistory).Insert(new TaskHistoryEventRecord
                {
                    TaskId = id,
                    TaskNumber = task.TaskNumber,
                    EventType = "TASK_DELETED",
                    Description = $"Pašalinta užduotis [{task.TaskNumber}]",
                    OccurredAtUtc = DateTime.UtcNow
                });
            }

            db.Checkpoint();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> SuggestNextTaskNumberAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var tasks = GetDb().GetCollection<TaskRecord>(BoxTasks).FindAll().ToList();
            int maxNum = 1000;
            foreach (var t in tasks)
            {
                var digits = new string(t.TaskNumber.Where(char.IsDigit).ToArray());
                if (int.TryParse(digits, out int parsed) && parsed > maxNum)
                {
                    maxNum = parsed;
                }
            }
            return (maxNum + 1).ToString();
        }
        finally
        {
            _gate.Release();
        }
    }

    // ======================== IBinaryAttachmentRepository ========================

    public async Task<BinaryAttachmentBlob> StoreBinaryAsync(BinaryAttachmentBlob blob, CancellationToken ct = default)
    {
        if (blob.BinaryData is null || blob.BinaryData.Length == 0)
        {
            throw new ArgumentException("BinaryData cannot be empty.");
        }

        blob.ByteLength = blob.BinaryData.Length;
        blob.Sha256Hash = Convert.ToHexString(SHA256.HashData(blob.BinaryData));
        blob.MimeType = GuessMimeType(blob.FileName, blob.IsImage);
        blob.IsImage = blob.IsImage || blob.MimeType.StartsWith("image/", StringComparison.OrdinalIgnoreCase);
        blob.StoredAtUtc = DateTime.UtcNow;

        await _gate.WaitAsync(ct);
        try
        {
            var col = GetDb().GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs);
            var id = col.Insert(blob);
            blob.Id = id.AsInt64;

            GetDb().GetCollection<TaskHistoryEventRecord>(BoxHistory).Insert(new TaskHistoryEventRecord
            {
                TaskId = blob.TaskId,
                TaskNumber = blob.TaskNumber,
                EventType = blob.IsFromClipboard ? "CLIPBOARD_IMAGE_STORED" : "FILE_BINARY_ATTACHED",
                Description = $"Į objectbox-db binary įrašyta: {blob.FileName} ({blob.ByteLength:N0} B)",
                RelatedFilePath = blob.OriginalFilePath,
                RelatedBlobId = blob.Id,
                OccurredAtUtc = DateTime.UtcNow
            });

            GetDb().Checkpoint();
            return blob;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<BinaryAttachmentBlob?> GetBlobByIdAsync(long blobId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs).FindById(blobId);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<BinaryAttachmentBlob>> GetBlobsForTaskAsync(long taskId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs)
                .Find(b => b.TaskId == taskId)
                .OrderByDescending(b => b.StoredAtUtc)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task DeleteBlobAsync(long blobId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            GetDb().GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs).Delete(blobId);
            GetDb().Checkpoint();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> MaterializeBlobToTempOrExportAsync(long blobId, string? targetDirectory = null, CancellationToken ct = default)
    {
        var blob = await GetBlobByIdAsync(blobId, ct)
            ?? throw new FileNotFoundException($"Binary objektas #{blobId} nerastas objectbox-db saugykloje.");

        var outDir = string.IsNullOrWhiteSpace(targetDirectory)
            ? Path.Combine(Path.GetTempPath(), "TaskGraber_Preview")
            : targetDirectory;
        Directory.CreateDirectory(outDir);

        var safeName = new string(blob.FileName.Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c).ToArray());
        if (string.IsNullOrWhiteSpace(safeName))
        {
            safeName = $"blob_{blob.Id}.bin";
        }

        var fullPath = Path.Combine(outDir, $"{blob.Id}_{safeName}");
        await File.WriteAllBytesAsync(fullPath, blob.BinaryData, ct);
        return fullPath;
    }

    // ======================== IAiChatRepository ========================

    public async Task<IReadOnlyList<AiChatMessageRecord>> GetMessagesForTaskAsync(long taskId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<AiChatMessageRecord>(BoxAiChats)
                .Find(m => m.TaskId == taskId)
                .OrderBy(m => m.CreatedAtUtc)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<AiChatMessageRecord> AppendMessageAsync(AiChatMessageRecord message, CancellationToken ct = default)
    {
        message.CreatedAtUtc = DateTime.UtcNow;
        await _gate.WaitAsync(ct);
        try
        {
            var col = GetDb().GetCollection<AiChatMessageRecord>(BoxAiChats);
            var id = col.Insert(message);
            message.Id = id.AsInt64;
            GetDb().Checkpoint();
            return message;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task ClearMessagesForTaskAsync(long taskId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            GetDb().GetCollection<AiChatMessageRecord>(BoxAiChats).DeleteMany(m => m.TaskId == taskId);
            GetDb().Checkpoint();
        }
        finally
        {
            _gate.Release();
        }
    }

    // ======================== ISqlExecutionRepository ========================

    public async Task<SqlTestExecutionRecord> SaveExecutionAsync(SqlTestExecutionRecord record, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var col = GetDb().GetCollection<SqlTestExecutionRecord>(BoxSqlRuns);
            if (record.Id <= 0)
            {
                var id = col.Insert(record);
                record.Id = id.AsInt64;
            }
            else
            {
                col.Upsert(record);
            }

            if (record.TaskId is > 0)
            {
                GetDb().GetCollection<TaskHistoryEventRecord>(BoxHistory).Insert(new TaskHistoryEventRecord
                {
                    TaskId = record.TaskId.Value,
                    TaskNumber = record.TaskNumber,
                    EventType = "SQL_TEST_EXECUTED",
                    Description = $"T-SQL ({record.Provider}): {(record.Succeeded ? $"OK, {record.RowCount} eil." : $"Klaida: {record.ErrorMessage}")}",
                    OccurredAtUtc = DateTime.UtcNow
                });
            }

            GetDb().Checkpoint();
            return record;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<SqlTestExecutionRecord>> GetForTaskAsync(long taskId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<SqlTestExecutionRecord>(BoxSqlRuns)
                .Find(x => x.TaskId == taskId)
                .OrderByDescending(x => x.ExecutedAtUtc)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<SqlTestExecutionRecord>> GetRecentAsync(int limit = 50, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<SqlTestExecutionRecord>(BoxSqlRuns)
                .FindAll()
                .OrderByDescending(x => x.ExecutedAtUtc)
                .Take(limit)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    // ======================== ITaskHistoryRepository ========================

    public async Task AppendEventAsync(TaskHistoryEventRecord entry, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            GetDb().GetCollection<TaskHistoryEventRecord>(BoxHistory).Insert(entry);
            GetDb().Checkpoint();
        }
        finally
        {
            _gate.Release();
        }
    }

    async Task<IReadOnlyList<TaskHistoryEventRecord>> ITaskHistoryRepository.GetForTaskAsync(long taskId, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<TaskHistoryEventRecord>(BoxHistory)
                .Find(h => h.TaskId == taskId)
                .OrderByDescending(h => h.OccurredAtUtc)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    async Task<IReadOnlyList<TaskHistoryEventRecord>> ITaskHistoryRepository.GetRecentAsync(int limit, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            return GetDb().GetCollection<TaskHistoryEventRecord>(BoxHistory)
                .FindAll()
                .OrderByDescending(h => h.OccurredAtUtc)
                .Take(limit)
                .ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    // ======================== ISettingsRepository ========================

    public async Task<AppSettingsRecord> LoadAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var col = GetDb().GetCollection<AppSettingsRecord>(BoxSettings);
            var settings = col.FindById(1);
            if (settings is null)
            {
                settings = new AppSettingsRecord
                {
                    Id = 1,
                    ObjectBoxDbDirectory = _activeDbDirectory
                };
                col.Upsert(settings);
                GetDb().Checkpoint();
            }

            if (settings.SqlProfiles is null || settings.SqlProfiles.Count == 0)
            {
                settings.SqlProfiles = AppSettingsRecord.CreateDefaultSqlProfiles();
            }

            if (_portableDataRoot is not null)
            {
                ApplyPortablePaths(settings);
            }

            return settings;
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppSettingsRecord settings, CancellationToken ct = default)
    {
        settings.Id = 1;
        await _gate.WaitAsync(ct);
        try
        {
            // Portatyviame režime DB vieta fiksuota šalia exe — perkėlimas į kitą katalogą neleidžiamas
            if (_portableDataRoot is not null)
            {
                ApplyPortablePaths(settings);
            }
            else if (_pinnedDirectory)
            {
                settings.ObjectBoxDbDirectory = _activeDbDirectory;
            }
            else if (!string.IsNullOrWhiteSpace(settings.ObjectBoxDbDirectory) &&
                !string.Equals(
                    Path.GetFullPath(settings.ObjectBoxDbDirectory),
                    Path.GetFullPath(_activeDbDirectory),
                    StringComparison.OrdinalIgnoreCase))
            {
                File.WriteAllText(_bootstrapSettingsPath, settings.ObjectBoxDbDirectory.Trim());
                EnsureDatabaseInitialized(settings.ObjectBoxDbDirectory.Trim());
            }

            GetDb().GetCollection<AppSettingsRecord>(BoxSettings).Upsert(settings);
            GetDb().Checkpoint();
        }
        finally
        {
            _gate.Release();
        }
    }

    // ======================== IObjectBoxDatabaseInspector ========================

    public async Task<ObjectBoxDatabaseSummary> GetSummaryAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = GetDb();
            db.Checkpoint();
            var fi = new FileInfo(DatabaseFilePath);

            var tasks = db.GetCollection<TaskRecord>(BoxTasks).FindAll().ToList();
            var blobs = db.GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs).FindAll().ToList();
            var chats = db.GetCollection<AiChatMessageRecord>(BoxAiChats).FindAll().ToList();
            var sqls = db.GetCollection<SqlTestExecutionRecord>(BoxSqlRuns).FindAll().ToList();
            var hist = db.GetCollection<TaskHistoryEventRecord>(BoxHistory).FindAll().ToList();
            var cfg = db.GetCollection<AppSettingsRecord>(BoxSettings).Count();

            var stats = new List<ObjectBoxCollectionStats>
            {
                new(BoxTasks, nameof(TaskRecord), tasks.Count, tasks.Sum(t => (long)(t.ShortDescription.Length + t.ProblemOrGoalDescription.Length + t.ExecutionContextAndFlow.Length) * 2)),
                new(BoxBinaryBlobs, nameof(BinaryAttachmentBlob), blobs.Count, blobs.Sum(b => b.ByteLength)),
                new(BoxAiChats, nameof(AiChatMessageRecord), chats.Count, chats.Sum(c => (long)c.Content.Length * 2)),
                new(BoxSqlRuns, nameof(SqlTestExecutionRecord), sqls.Count, sqls.Sum(s => (long)(s.SqlScript.Length + s.CsvResult.Length) * 2)),
                new(BoxHistory, nameof(TaskHistoryEventRecord), hist.Count, hist.Sum(h => (long)h.Description.Length * 2)),
                new(BoxSettings, nameof(AppSettingsRecord), cfg, 2048)
            };

            return new ObjectBoxDatabaseSummary(
                _activeDbDirectory,
                DatabaseFilePath,
                fi.Exists ? fi.Length : 0,
                fi.Exists ? fi.LastWriteTimeUtc : DateTime.UtcNow,
                stats);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<IReadOnlyList<ObjectBoxRecordPreview>> BrowseBoxAsync(
        string boxName,
        string search = "",
        int limit = 200,
        CancellationToken ct = default)
    {
        var q = (search ?? string.Empty).Trim();
        await _gate.WaitAsync(ct);
        try
        {
            var db = GetDb();
            var results = new List<ObjectBoxRecordPreview>();

            switch (boxName)
            {
                case BoxTasks:
                    foreach (var t in db.GetCollection<TaskRecord>(BoxTasks).FindAll().OrderByDescending(x => x.UpdatedAtUtc))
                    {
                        var json = System.Text.Json.JsonSerializer.Serialize(t, PrettyJson);
                        if (!Matches(q, t.TaskNumber, t.ShortDescription, json)) continue;
                        results.Add(new ObjectBoxRecordPreview(
                            BoxTasks,
                            t.Id,
                            $"Task #{t.TaskNumber} — {t.ShortDescription}",
                            $"Status: {t.Status} | Files: {t.ModifiedFiles.Count} | Blobs: {t.Attachments.Count}",
                            false,
                            false,
                            0,
                            json,
                            t.UpdatedAtUtc));
                    }
                    break;

                case BoxBinaryBlobs:
                    foreach (var b in db.GetCollection<BinaryAttachmentBlob>(BoxBinaryBlobs).FindAll().OrderByDescending(x => x.StoredAtUtc))
                    {
                        if (!Matches(q, b.FileName, b.TaskNumber, b.MimeType, b.Sha256Hash)) continue;
                        var metaOnly = new
                        {
                            b.Id,
                            b.BlobUuid,
                            b.TaskId,
                            b.TaskNumber,
                            b.FileName,
                            b.OriginalFilePath,
                            b.MimeType,
                            b.IsImage,
                            b.IsFromClipboard,
                            b.ByteLength,
                            b.Sha256Hash,
                            BinaryHexHeader = Convert.ToHexString(b.BinaryData.Take(24).ToArray()),
                            b.StoredAtUtc
                        };
                        results.Add(new ObjectBoxRecordPreview(
                            BoxBinaryBlobs,
                            b.Id,
                            $"[BLOB #{b.Id}] {b.FileName}",
                            $"Task #{b.TaskNumber} | {b.MimeType} | {b.ByteLength:N0} bytes | SHA256: {b.Sha256Hash[..Math.Min(12, b.Sha256Hash.Length)]}...",
                            true,
                            b.IsImage,
                            b.ByteLength,
                            System.Text.Json.JsonSerializer.Serialize(metaOnly, PrettyJson),
                            b.StoredAtUtc));
                    }
                    break;

                case BoxAiChats:
                    foreach (var c in db.GetCollection<AiChatMessageRecord>(BoxAiChats).FindAll().OrderByDescending(x => x.CreatedAtUtc))
                    {
                        var json = System.Text.Json.JsonSerializer.Serialize(c, PrettyJson);
                        if (!Matches(q, c.TaskNumber, c.Content, c.ProviderName)) continue;
                        results.Add(new ObjectBoxRecordPreview(
                            BoxAiChats,
                            c.Id,
                            $"[{c.Role.ToUpperInvariant()}] Task #{c.TaskNumber} ({c.ProviderName})",
                            c.Content.Length > 120 ? c.Content[..120] + "..." : c.Content,
                            false,
                            false,
                            0,
                            json,
                            c.CreatedAtUtc));
                    }
                    break;

                case BoxSqlRuns:
                    foreach (var s in db.GetCollection<SqlTestExecutionRecord>(BoxSqlRuns).FindAll().OrderByDescending(x => x.ExecutedAtUtc))
                    {
                        var json = System.Text.Json.JsonSerializer.Serialize(s, PrettyJson);
                        if (!Matches(q, s.TaskNumber, s.SqlScript, s.Provider.ToString())) continue;
                        results.Add(new ObjectBoxRecordPreview(
                            BoxSqlRuns,
                            s.Id,
                            $"[{s.Provider}] Task #{s.TaskNumber} ({s.RowCount} rows, {s.DurationMs} ms)",
                            s.SqlScript.Length > 120 ? s.SqlScript[..120] + "..." : s.SqlScript,
                            false,
                            false,
                            0,
                            json,
                            s.ExecutedAtUtc));
                    }
                    break;

                case BoxHistory:
                    foreach (var h in db.GetCollection<TaskHistoryEventRecord>(BoxHistory).FindAll().OrderByDescending(x => x.OccurredAtUtc))
                    {
                        var json = System.Text.Json.JsonSerializer.Serialize(h, PrettyJson);
                        if (!Matches(q, h.TaskNumber, h.EventType, h.Description)) continue;
                        results.Add(new ObjectBoxRecordPreview(
                            BoxHistory,
                            h.Id,
                            $"[{h.EventType}] Task #{h.TaskNumber}",
                            h.Description,
                            false,
                            false,
                            0,
                            json,
                            h.OccurredAtUtc));
                    }
                    break;

                case BoxSettings:
                    foreach (var cfg in db.GetCollection<AppSettingsRecord>(BoxSettings).FindAll())
                    {
                        var sanitized = new
                        {
                            cfg.Id,
                            cfg.Theme,
                            cfg.Language,
                            cfg.DefaultGroupViewMode,
                            cfg.ActiveAiProvider,
                            cfg.ActiveAiAuthMode,
                            cfg.MicrosoftAccountEmail,
                            cfg.DefaultSqlProvider,
                            cfg.ObjectBoxDbDirectory,
                            cfg.MarkdownExportDirectory
                        };
                        results.Add(new ObjectBoxRecordPreview(
                            BoxSettings,
                            cfg.Id,
                            "Global Settings (objectbox-db #1)",
                            $"Theme: {cfg.Theme} | Lang: {cfg.Language} | AI: {cfg.ActiveAiProvider} | SQL: {cfg.DefaultSqlProvider}",
                            false,
                            false,
                            0,
                            System.Text.Json.JsonSerializer.Serialize(sanitized, PrettyJson),
                            DateTime.UtcNow));
                    }
                    break;
            }

            return results.Take(limit).ToList();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<byte[]?> GetRawBinaryPreviewAsync(long blobId, CancellationToken ct = default)
    {
        var blob = await GetBlobByIdAsync(blobId, ct);
        return blob?.BinaryData;
    }

    public async Task DeleteRecordAsync(string boxName, long entityId, CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            var db = GetDb();
            db.GetCollection(boxName).Delete(entityId);
            db.Checkpoint();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task CompactDatabaseAsync(CancellationToken ct = default)
    {
        await _gate.WaitAsync(ct);
        try
        {
            GetDb().Checkpoint();
            GetDb().Rebuild();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task<string> BackupDatabaseAsync(string destinationFolder, CancellationToken ct = default)
    {
        Directory.CreateDirectory(destinationFolder);
        var backupFile = Path.Combine(destinationFolder, $"objectbox-db-backup-{DateTime.Now:yyyyMMdd-HHmmss}.mdb");

        await _gate.WaitAsync(ct);
        try
        {
            GetDb().Checkpoint();
            File.Copy(DatabaseFilePath, backupFile, overwrite: true);
            return backupFile;
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>
    /// Portatyviame režime DB kelias visada lygus faktiniam (šalia exe), o Markdown eksporto katalogas perkeliamas
    /// į <c>Data\MarkdownExports</c>, jei išsaugotas kelias nepasiekiamas (pvz. pasikeitė USB disko raidė ar kitas kompiuteris).
    /// </summary>
    private void ApplyPortablePaths(AppSettingsRecord settings)
    {
        settings.ObjectBoxDbDirectory = _activeDbDirectory;

        var exportDir = settings.MarkdownExportDirectory;
        var root = string.IsNullOrWhiteSpace(exportDir) ? null : Path.GetPathRoot(exportDir);
        bool reachable = !string.IsNullOrWhiteSpace(root) && Directory.Exists(root);
        bool isNonPortableDefault = string.Equals(
            exportDir, new AppSettingsRecord().MarkdownExportDirectory, StringComparison.OrdinalIgnoreCase);

        if (!reachable || isNonPortableDefault)
        {
            settings.MarkdownExportDirectory = Path.Combine(_portableDataRoot!, "MarkdownExports");
        }
    }

    private static bool Matches(string query, params string?[] fields)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return true;
        }
        return fields.Any(f => !string.IsNullOrWhiteSpace(f) && f.Contains(query, StringComparison.OrdinalIgnoreCase));
    }

    private static string GuessMimeType(string fileName, bool forceImage)
    {
        var ext = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        return ext switch
        {
            ".png" => "image/png",
            ".jpg" or ".jpeg" => "image/jpeg",
            ".bmp" => "image/bmp",
            ".gif" => "image/gif",
            ".webp" => "image/webp",
            ".pdf" => "application/pdf",
            ".md" => "text/markdown",
            ".sql" => "application/sql",
            ".csv" => "text/csv",
            ".txt" or ".log" or ".cs" or ".xml" or ".json" => "text/plain",
            _ => forceImage ? "image/png" : "application/octet-stream"
        };
    }

    public void Dispose()
    {
        _db?.Dispose();
        _gate.Dispose();
    }
}
