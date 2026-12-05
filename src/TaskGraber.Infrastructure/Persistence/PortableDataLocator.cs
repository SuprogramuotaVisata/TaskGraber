namespace TaskGraber.Infrastructure.Persistence;

/// <summary>
/// Duomenų vieta: šalia paleisto <c>TaskGraber.exe</c> visada sukuriamas aplankas <c>Data</c>, o jame —
/// duomenų bazė <c>TaskGraber.mdb</c> ir Markdown eksportai. Taip programą su duomenimis galima nešiotis
/// USB atmintuke ar laikyti bet kuriame aplanke be diegimo.
/// Jei šalia exe rašyti negalima (pvz. <c>Program Files</c>), naudojamas
/// <c>%LOCALAPPDATA%\SuprogramuotaVisata\TaskGraber\Data</c>.
/// </summary>
public static class PortableDataLocator
{
    public const string PortableFolderName = "Data";
    public const string DatabaseFileName = "TaskGraber.mdb";

    private static readonly Lazy<string> Cached = new(() => ResolveIn(GetExecutableDirectory()));

    /// <summary>Senoji (iki portatyvaus režimo) duomenų vieta vartotojo profilyje.</summary>
    public static string LegacyLocalRoot => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "SuprogramuotaVisata",
        "TaskGraber");

    /// <summary>
    /// Grąžina <c>Data</c> aplanko kelią šalia exe (sukuria, jei jo nėra).
    /// Naudojamas <see cref="Environment.ProcessPath"/>, nes single-file exe <see cref="AppContext.BaseDirectory"/>
    /// gali rodyti į išskleidimo (%TEMP%) katalogą.
    /// </summary>
    public static string Detect() => Cached.Value;

    /// <summary><c>true</c>, kai duomenys saugomi šalia exe, o ne atsarginėje vietoje vartotojo profilyje.</summary>
    public static bool IsPortable => !Detect().StartsWith(LegacyLocalRoot, StringComparison.OrdinalIgnoreCase);

    public static string ResolveIn(string? executableDirectory)
    {
        if (!string.IsNullOrWhiteSpace(executableDirectory))
        {
            var candidate = Path.Combine(executableDirectory, PortableFolderName);
            if (TryEnsureWritable(candidate))
            {
                return candidate;
            }
        }

        var fallback = Path.Combine(LegacyLocalRoot, PortableFolderName);
        Directory.CreateDirectory(fallback);
        return fallback;
    }

    private static bool TryEnsureWritable(string dir)
    {
        try
        {
            Directory.CreateDirectory(dir);
            var probe = Path.Combine(dir, $".write-test-{Guid.NewGuid():N}");
            File.WriteAllText(probe, string.Empty);
            File.Delete(probe);
            return true;
        }
        catch (Exception ex) when (ex is UnauthorizedAccessException or IOException)
        {
            return false;
        }
    }

    private static string? GetExecutableDirectory()
    {
        var processPath = Environment.ProcessPath;
        return string.IsNullOrWhiteSpace(processPath) ? null : Path.GetDirectoryName(processPath);
    }
}
