namespace TaskGraber.Domain.Legal;

/// <summary>
/// Produkto „Apie programą“ (Info) duomenys pagal „Suprogramuota Visata“ standartą (Mark it / Got it / Voice it).
/// Versija čia NERAŠOMA — vienintelis jos šaltinis yra TaskGraber.csproj <c>ApplicationDisplayVersion</c> /
/// <c>ApplicationVersion</c>, nuskaitomas vykdymo metu (MAUI <c>AppInfo</c>).
/// </summary>
public static class ProductInfo
{
    public const string ProductName = "TaskGraber";
    public const string Author = "Dimitrijus Maslovas";
    public const string CopyrightYear = "2026";
    public const string PrivacyPolicyUrl = "https://www.coded-universe.com/privacy/taskgraber";

    public static string GetSlogan(bool en) => en
        ? "Task, change and decision control"
        : "Užduočių, pokyčių ir sprendimų kontrolė";

    public static string GetCopyright(bool en) => en
        ? $"© {CopyrightYear} Suprogramuota visata (Coded Universe). All rights reserved."
        : $"© {CopyrightYear} Suprogramuota visata. Visos teisės saugomos.";

    public static string GetAiNote(bool en) => en
        ? "✦ Built using AI technologies"
        : "✦ Programa sukurta naudojant AI technologijas";

    /// <summary>
    /// Trečiųjų šalių bibliotekos ir jų licencijos. Atnaujinti kartu su PackageReference pakeitimais.
    /// </summary>
    public static IReadOnlyList<(string Component, string License)> OpenSourceComponents { get; } = new[]
    {
        (".NET 10 Runtime & .NET MAUI", "MIT"),
        ("CommunityToolkit.Mvvm", "MIT"),
        ("LiteDB", "MIT"),
        ("DiffPlex", "Apache-2.0"),
        ("Microsoft.Data.SqlClient", "MIT"),
        ("Microsoft.Data.Sqlite", "MIT"),
        ("System.Data.Odbc", "MIT"),
        ("Npgsql", "PostgreSQL License"),
        ("AdoNetCore.AseClient", "Apache-2.0"),
        ("Segoe Fluent Icons (Windows 11 sistemos šriftas, neplatinamas)", "Microsoft Windows")
    };
}
