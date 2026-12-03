using TaskGraber.Services;

namespace TaskGraber.Controls;

/// <summary>
/// Profesionalios monochromatinės „Segoe Fluent Icons“ (Windows 11) piktogramos vietoje spalvotų emoji.
/// Lokalizuotuose tekstuose emoji lieka (atgalinis suderinamumas), bet mygtukuose jie automatiškai
/// pakeičiami atitinkama Fluent piktograma, kuri perima mygtuko teksto spalvą.
/// </summary>
public static class SvIcons
{
    public const string FontFamily = "Segoe Fluent Icons";
    public const double DefaultSize = 14;
    private const string IconTextGap = " "; // EN SPACE — vienodas tarpas tarp piktogramos ir teksto

    public const string Add = "";
    public const string Save = "";
    public const string Delete = "";
    public const string Chat = "";
    public const string Document = "";
    public const string Paste = "";
    public const string Copy = "";
    public const string Folder = "";
    public const string View = "";
    public const string Pin = "";
    public const string Play = "";
    public const string Send = "";
    public const string Clear = "";
    public const string Connect = "";
    public const string Chart = "";
    public const string Link = "";
    public const string Refresh = "";
    public const string Bolt = "";
    public const string Package = "";
    public const string Search = "";
    public const string Edit = "";
    public const string Lock = "";
    public const string OpenExternal = "";
    public const string Close = "";
    public const string History = "";
    public const string Database = "";
    public const string Settings = "";
    public const string Code = "";
    public const string TaskList = "";
    public const string Permissions = "";
    public const string Mail = "";
    public const string Accept = "";
    public const string Dashboard = "";
    public const string Info = "";

    private static readonly Dictionary<string, string> EmojiToGlyph = new()
    {
        ["💾"] = Save,
        ["🗑"] = Delete,
        ["🤖"] = Chat,
        ["📄"] = Document,
        ["📂"] = Folder,
        ["👁"] = View,
        ["📌"] = Pin,
        ["▶"] = Play,
        ["➕"] = Add,
        ["+"] = Add,
        ["🧹"] = Clear,
        ["🔌"] = Connect,
        ["📊"] = Chart,
        ["🔗"] = Link,
        ["↺"] = Refresh,
        ["🔄"] = Refresh,
        ["⚡"] = Bolt,
        ["📦"] = Package,
        ["🔍"] = Search,
        ["🔎"] = Search,
        ["📝"] = Edit,
        ["🔐"] = Lock,
        ["🚀"] = OpenExternal,
        ["✕"] = Close,
        ["⚖"] = Permissions,
        ["✉"] = Mail,
        ["✓"] = Accept,
        ["✔"] = Accept
    };

    /// <summary>
    /// Išskiria pradinį emoji/simbolį iš teksto („💾 Išsaugoti“ → (Save, "Išsaugoti")).
    /// Grąžina <c>null</c> glyph, jei atitikmens nėra.
    /// </summary>
    public static (string? Glyph, string Text) Split(string? text)
    {
        var value = (text ?? string.Empty).Trim();
        if (value.Length == 0) return (null, string.Empty);

        var parts = value.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var token = parts[0].Replace("️", string.Empty);
        if (!EmojiToGlyph.TryGetValue(token, out var glyph))
        {
            return (null, value);
        }

        var rest = parts.Length > 1 ? parts[1].Trim() : string.Empty;
        return (glyph, rest);
    }

    /// <summary>Kaip <see cref="Split"/>, bet 📋 atskiria pagal veiksmą: kopijavimas → Copy, kitaip → Paste.</summary>
    public static (string? Glyph, string Text) SplitWithClipboard(string? text)
    {
        var value = (text ?? string.Empty).Trim();
        if (value.StartsWith("📋", StringComparison.Ordinal))
        {
            var rest = value[2..].Trim();
            bool isCopy = rest.StartsWith("Kopij", StringComparison.OrdinalIgnoreCase) ||
                          rest.StartsWith("Copy", StringComparison.OrdinalIgnoreCase);
            return (isCopy ? Copy : Paste, rest);
        }
        return Split(value);
    }

    /// <summary>
    /// Prijungia mygtuką prie automatinio emoji → Fluent piktogramos keitimo: veikia ir vėliau keičiant
    /// <see cref="Button.Text"/> (pvz. perjungus kalbą) bei <see cref="Button.TextColor"/> (temą).
    /// </summary>
    public static void Attach(Button button)
    {
        bool updating = false;

        void Refresh()
        {
            if (updating) return;
            updating = true;
            try
            {
                // Piktograma įterpiama į patį tekstą (Private Use Area simbolis). Windows lygmenyje mygtuko šriftui
                // pridedamas atsarginis „Segoe Fluent Icons“ (MauiProgram), todėl piktograma perima teksto spalvą ir dydį.
                var (glyph, text) = SplitWithClipboard(button.Text);
                if (glyph is not null)
                {
                    button.Text = string.IsNullOrEmpty(text) ? glyph : $"{glyph}{IconTextGap}{text}";
                }
            }
            finally
            {
                updating = false;
            }
        }

        button.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(Button.Text))
            {
                Refresh();
            }
        };
        Refresh();
    }
}
