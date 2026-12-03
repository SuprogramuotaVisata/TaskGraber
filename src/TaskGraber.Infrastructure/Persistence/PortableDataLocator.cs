namespace TaskGraber.Infrastructure.Persistence;

/// <summary>
/// Portatyvus režimas: jei šalia <c>TaskGraber.exe</c> yra aplankas <c>data</c>, visi duomenys (duomenų bazė,
/// Markdown eksportai) saugomi jame, o ne %LOCALAPPDATA%. Taip programą su duomenimis galima nešiotis
/// USB atmintuke ar laikyti bet kuriame aplanke be diegimo.
/// </summary>
public static class PortableDataLocator
{
    public const string PortableFolderName = "data";

    /// <summary>
    /// Grąžina portatyvaus duomenų aplanko kelią arba <c>null</c>, jei režimas neįjungtas.
    /// Naudojamas <see cref="Environment.ProcessPath"/>, nes single-file exe <see cref="AppContext.BaseDirectory"/>
    /// gali rodyti į išskleidimo (%TEMP%) katalogą.
    /// </summary>
    public static string? Detect() => DetectIn(GetExecutableDirectory());

    public static string? DetectIn(string? executableDirectory)
    {
        if (string.IsNullOrWhiteSpace(executableDirectory))
        {
            return null;
        }

        var candidate = Path.Combine(executableDirectory, PortableFolderName);
        return Directory.Exists(candidate) ? candidate : null;
    }

    public static bool IsPortable => Detect() is not null;

    private static string? GetExecutableDirectory()
    {
        var processPath = Environment.ProcessPath;
        return string.IsNullOrWhiteSpace(processPath) ? null : Path.GetDirectoryName(processPath);
    }
}
