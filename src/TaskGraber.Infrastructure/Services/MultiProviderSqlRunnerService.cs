using System.Data;
using System.Data.Common;
using System.Data.Odbc;
using System.Diagnostics;
using System.Text;
using AdoNetCore.AseClient;
using Microsoft.Data.SqlClient;
using Microsoft.Data.Sqlite;
using Npgsql;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;

namespace TaskGraber.Infrastructure.Services;

/// <summary>
/// Daugiaprovaideris testinių T-SQL ir SQL užklausų vykdymo variklis:
/// Default: Sybase 12 / Sybase 17 (SQL Anywhere ODBC ir SAP ASE TDS), Microsoft SQL Server, PostgreSQL, SQLite.
/// </summary>
public sealed class MultiProviderSqlRunnerService : ISqlTestRunnerService
{
    private readonly ISqlExecutionRepository _sqlRepository;

    public MultiProviderSqlRunnerService(ISqlExecutionRepository sqlRepository)
    {
        _sqlRepository = sqlRepository;
    }

    public string BuildConnectionString(SqlConnectionProfile profile)
    {
        if (!string.IsNullOrWhiteSpace(profile.CustomConnectionString))
        {
            return profile.CustomConnectionString.Trim();
        }

        return profile.Provider switch
        {
            SqlDatabaseProviderType.Sybase12 or SqlDatabaseProviderType.Sybase17 => BuildSybaseConnectionString(profile),
            SqlDatabaseProviderType.MicrosoftSql => BuildMsSqlConnectionString(profile),
            SqlDatabaseProviderType.Postgres => BuildPostgresConnectionString(profile),
            SqlDatabaseProviderType.Sqlite => BuildSqliteConnectionString(profile),
            _ => BuildSybaseConnectionString(profile)
        };
    }

    public async Task<(bool ok, string message)> TestConnectionAsync(SqlConnectionProfile profile, CancellationToken ct = default)
    {
        try
        {
            await using var conn = CreateDbConnection(profile);
            await conn.OpenAsync(ct);
            await using var cmd = conn.CreateCommand();
            cmd.CommandText = "SELECT 1";
            cmd.CommandTimeout = 10;
            var scalar = await cmd.ExecuteScalarAsync(ct);
            return (true, $"Prisijungta sėkmingai ({profile.Provider}, ServerVersion: {conn.ServerVersion}, SELECT 1 -> {scalar}).");
        }
        catch (Exception ex)
        {
            return (false, $"Prisijungimo klaida ({profile.Provider}): {ex.Message}");
        }
    }

    public async Task<SqlQueryExecutionResult> ExecuteQueryAsync(
        SqlConnectionProfile profile,
        string sqlScript,
        long? taskId,
        string taskNumber,
        CancellationToken ct = default)
    {
        var trimmedSql = (sqlScript ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(trimmedSql))
        {
            var emptyRec = new SqlTestExecutionRecord
            {
                TaskId = taskId,
                TaskNumber = taskNumber,
                Provider = profile.Provider,
                SqlScript = string.Empty,
                Succeeded = false,
                ErrorMessage = "T-SQL užklausa yra tuščia."
            };
            return new SqlQueryExecutionResult(false, emptyRec.ErrorMessage, 0, 0, 0, string.Empty, Array.Empty<string>(), Array.Empty<IReadOnlyList<string>>(), emptyRec);
        }

        var sw = Stopwatch.StartNew();
        try
        {
            if (profile.Provider == SqlDatabaseProviderType.Sqlite)
            {
                EnsureSqliteDemoFileDirectory(profile);
            }

            await using var conn = CreateDbConnection(profile);
            await conn.OpenAsync(ct);

            await using var cmd = conn.CreateCommand();
            cmd.CommandText = trimmedSql;
            cmd.CommandTimeout = 45;

            var columns = new List<string>();
            var rows = new List<IReadOnlyList<string>>();
            int affectedRows;

            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                affectedRows = reader.RecordsAffected;
                for (int i = 0; i < reader.FieldCount; i++)
                {
                    var colName = reader.GetName(i);
                    columns.Add(string.IsNullOrWhiteSpace(colName) ? $"Col_{i + 1}" : colName);
                }

                while (await reader.ReadAsync(ct))
                {
                    var rowValues = new string[reader.FieldCount];
                    for (int i = 0; i < reader.FieldCount; i++)
                    {
                        rowValues[i] = reader.IsDBNull(i)
                            ? "NULL"
                            : Convert.ToString(reader.GetValue(i)) ?? string.Empty;
                    }
                    rows.Add(rowValues);
                }
            }

            sw.Stop();
            var csv = FormatAsCsv(columns, rows);

            var persisted = await _sqlRepository.SaveExecutionAsync(new SqlTestExecutionRecord
            {
                TaskId = taskId,
                TaskNumber = taskNumber,
                Provider = profile.Provider,
                ConnectionSummary = $"{profile.ServerHost}/{profile.DatabaseName}",
                SqlScript = trimmedSql,
                CsvResult = csv,
                RowCount = rows.Count,
                ColumnCount = columns.Count,
                DurationMs = sw.ElapsedMilliseconds,
                Succeeded = true,
                ExecutedAtUtc = DateTime.UtcNow
            }, ct);

            var msg = columns.Count > 0
                ? $"Užklausa įvykdyta per {sw.ElapsedMilliseconds} ms • Grąžinta eilučių: {rows.Count}"
                : $"Komanda įvykdyta per {sw.ElapsedMilliseconds} ms • Paveikta įrašų: {Math.Max(0, affectedRows)}";

            return new SqlQueryExecutionResult(
                true,
                msg,
                sw.ElapsedMilliseconds,
                rows.Count,
                affectedRows,
                csv,
                columns,
                rows,
                persisted);
        }
        catch (Exception ex)
        {
            sw.Stop();
            var failedRecord = await _sqlRepository.SaveExecutionAsync(new SqlTestExecutionRecord
            {
                TaskId = taskId,
                TaskNumber = taskNumber,
                Provider = profile.Provider,
                ConnectionSummary = $"{profile.ServerHost}/{profile.DatabaseName}",
                SqlScript = trimmedSql,
                CsvResult = string.Empty,
                RowCount = 0,
                ColumnCount = 0,
                DurationMs = sw.ElapsedMilliseconds,
                Succeeded = false,
                ErrorMessage = ex.Message,
                ExecutedAtUtc = DateTime.UtcNow
            }, ct);

            return new SqlQueryExecutionResult(
                false,
                $"SQL vykdymo klaida ({profile.Provider}): {ex.Message}",
                sw.ElapsedMilliseconds,
                0,
                0,
                string.Empty,
                Array.Empty<string>(),
                Array.Empty<IReadOnlyList<string>>(),
                failedRecord);
        }
    }

    private DbConnection CreateDbConnection(SqlConnectionProfile profile)
    {
        var connString = BuildConnectionString(profile);
        return profile.Provider switch
        {
            SqlDatabaseProviderType.Sybase12 or SqlDatabaseProviderType.Sybase17 =>
                profile.UseSybaseAseTdsMode
                    ? new AseConnection(connString)
                    : new OdbcConnection(connString),
            SqlDatabaseProviderType.MicrosoftSql => new SqlConnection(connString),
            SqlDatabaseProviderType.Postgres => new NpgsqlConnection(connString),
            SqlDatabaseProviderType.Sqlite => new SqliteConnection(connString),
            _ => new OdbcConnection(connString)
        };
    }

    private static string BuildSybaseConnectionString(SqlConnectionProfile p)
    {
        var defaultDriver = p.Provider == SqlDatabaseProviderType.Sybase17 ? "SQL Anywhere 17" : "SQL Anywhere 12";
        var driverOrDsn = string.IsNullOrWhiteSpace(p.OdbcDriverOrDsn) ? defaultDriver : p.OdbcDriverOrDsn.Trim();

        if (p.UseSybaseAseTdsMode)
        {
            var port = string.IsNullOrWhiteSpace(p.Port) ? "5000" : p.Port.Trim();
            return $"Data Source={p.ServerHost},{port};Database={p.DatabaseName};Uid={p.Username};Pwd={p.Password};{p.ExtraParameters}".TrimEnd(';');
        }

        // Jei vartotojas nurodė DSN=..., naudojame DSN, kitaip SQL Anywhere 12/17 ODBC Driver formatą
        if (driverOrDsn.StartsWith("DSN=", StringComparison.OrdinalIgnoreCase))
        {
            return $"{driverOrDsn};Uid={p.Username};Pwd={p.Password};{p.ExtraParameters}".TrimEnd(';');
        }

        var sb = new StringBuilder();
        sb.Append($"Driver={{{driverOrDsn}}};");
        if (!string.IsNullOrWhiteSpace(p.ServerHost))
        {
            var hostWithPort = string.IsNullOrWhiteSpace(p.Port)
                ? p.ServerHost.Trim()
                : $"{p.ServerHost.Trim()}:{p.Port.Trim()}";
            sb.Append($"Host={hostWithPort};");
        }
        if (!string.IsNullOrWhiteSpace(p.DatabaseName))
        {
            sb.Append($"DatabaseName={p.DatabaseName.Trim()};");
        }
        if (!string.IsNullOrWhiteSpace(p.Username))
        {
            sb.Append($"Uid={p.Username.Trim()};");
        }
        if (!string.IsNullOrWhiteSpace(p.Password))
        {
            sb.Append($"Pwd={p.Password};");
        }
        if (!string.IsNullOrWhiteSpace(p.ExtraParameters))
        {
            sb.Append(p.ExtraParameters.Trim());
        }
        return sb.ToString();
    }

    private static string BuildMsSqlConnectionString(SqlConnectionProfile p)
    {
        var builder = new SqlConnectionStringBuilder
        {
            DataSource = string.IsNullOrWhiteSpace(p.Port) ? p.ServerHost : $"{p.ServerHost},{p.Port}",
            InitialCatalog = p.DatabaseName,
            TrustServerCertificate = true,
            ConnectTimeout = 12
        };

        if (p.UseIntegratedSecurity || string.IsNullOrWhiteSpace(p.Username))
        {
            builder.IntegratedSecurity = true;
        }
        else
        {
            builder.UserID = p.Username;
            builder.Password = p.Password;
        }

        var cs = builder.ConnectionString;
        return string.IsNullOrWhiteSpace(p.ExtraParameters) ? cs : $"{cs};{p.ExtraParameters}";
    }

    private static string BuildPostgresConnectionString(SqlConnectionProfile p)
    {
        int port = int.TryParse(p.Port, out int parsedPort) ? parsedPort : 5432;
        var builder = new NpgsqlConnectionStringBuilder
        {
            Host = p.ServerHost,
            Port = port,
            Database = p.DatabaseName,
            Username = p.Username,
            Password = p.Password,
            Timeout = 12
        };
        var cs = builder.ConnectionString;
        return string.IsNullOrWhiteSpace(p.ExtraParameters) ? cs : $"{cs};{p.ExtraParameters}";
    }

    private static string BuildSqliteConnectionString(SqlConnectionProfile p)
    {
        var dbPath = string.IsNullOrWhiteSpace(p.DatabaseName)
            ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SuprogramuotaVisata", "TaskGraber", "sandbox_test.sqlite")
            : p.DatabaseName.Trim();
        return $"Data Source={dbPath};Pooling=False;";
    }

    private static void EnsureSqliteDemoFileDirectory(SqlConnectionProfile p)
    {
        if (!string.IsNullOrWhiteSpace(p.DatabaseName))
        {
            var dir = Path.GetDirectoryName(p.DatabaseName);
            if (!string.IsNullOrWhiteSpace(dir))
            {
                Directory.CreateDirectory(dir);
            }
        }
    }

    private static string FormatAsCsv(IReadOnlyList<string> columns, IReadOnlyList<IReadOnlyList<string>> rows)
    {
        if (columns.Count == 0)
        {
            return string.Empty;
        }

        var sb = new StringBuilder();
        sb.AppendLine(string.Join(",", columns.Select(EscapeCsvField)));
        foreach (var row in rows)
        {
            sb.AppendLine(string.Join(",", row.Select(EscapeCsvField)));
        }
        return sb.ToString().TrimEnd();
    }

    private static string EscapeCsvField(string? value)
    {
        var s = value ?? string.Empty;
        if (s.Contains(',') || s.Contains('"') || s.Contains('\n') || s.Contains('\r'))
        {
            return $"\"{s.Replace("\"", "\"\"")}\"";
        }
        return s;
    }
}
