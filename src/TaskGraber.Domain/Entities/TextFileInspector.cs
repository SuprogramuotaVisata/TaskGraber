namespace TaskGraber.Domain.Entities;

/// <summary>
/// Nustato, ar failo turinys tinka tekstiniam (+++ / ---) diff palyginimui ir saugojimui kaip bazinis snapshot'as.
/// Dvejetainiai (paveiksliukai, archyvai ir pan.) bei per dideli failai į užduoties dokumentą nesaugomi,
/// nes LiteDB vieno dokumento riba yra ~16 MB.
/// </summary>
public static class TextFileInspector
{
    /// <summary>Maksimalus vieno failo bazinio turinio dydis simboliais, saugomas užduoties dokumente.</summary>
    public const int MaxBaselineChars = 1_000_000;

    /// <summary>Maksimalus failo dydis baitais, kurį dar bandome skaityti kaip tekstą.</summary>
    public const long MaxTextFileBytes = 4L * 1024 * 1024;

    public const string BinaryBaselineSource = "Binary (diff nepalaikomas)";
    public const string OversizedBaselineSource = "Per didelis (diff nepalaikomas)";

    private const int SniffBytes = 8192;

    private static readonly HashSet<string> KnownBinaryExtensions = new(StringComparer.OrdinalIgnoreCase)
    {
        ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".webp", ".ico", ".tif", ".tiff", ".heic", ".svgz",
        ".pdf", ".zip", ".7z", ".rar", ".gz", ".tar", ".nupkg",
        ".exe", ".dll", ".pdb", ".so", ".dylib", ".bin", ".obj", ".lib",
        ".mp3", ".mp4", ".wav", ".avi", ".mov", ".mkv",
        ".doc", ".docx", ".xls", ".xlsx", ".ppt", ".pptx",
        ".mdb", ".db", ".sqlite", ".ttf", ".otf", ".woff", ".woff2"
    };

    /// <summary>
    /// Grąžina <c>null</c>, jei failas tinka tekstiniam diff; kitaip — priežasties žymą (BaselineSource).
    /// </summary>
    public static string? GetUnsupportedReason(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return null;
        }

        if (KnownBinaryExtensions.Contains(Path.GetExtension(filePath)))
        {
            return BinaryBaselineSource;
        }

        var info = new FileInfo(filePath);
        if (info.Length > MaxTextFileBytes)
        {
            return OversizedBaselineSource;
        }

        try
        {
            using var fs = new FileStream(filePath, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            var buffer = new byte[SniffBytes];
            int read = fs.Read(buffer, 0, buffer.Length);
            return Array.IndexOf(buffer, (byte)0, 0, read) >= 0 ? BinaryBaselineSource : null;
        }
        catch
        {
            return null;
        }
    }

    public static bool IsSupportedTextFile(string filePath) => GetUnsupportedReason(filePath) is null;

    /// <summary>
    /// Grąžina <c>null</c>, jei tekstas tinka saugoti; kitaip — priežasties žymą.
    /// </summary>
    public static string? GetUnsupportedContentReason(string? content)
    {
        if (string.IsNullOrEmpty(content))
        {
            return null;
        }

        if (content.Length > MaxBaselineChars)
        {
            return OversizedBaselineSource;
        }

        return content.AsSpan(0, Math.Min(content.Length, SniffBytes)).IndexOf('\0') >= 0
            ? BinaryBaselineSource
            : null;
    }
}
