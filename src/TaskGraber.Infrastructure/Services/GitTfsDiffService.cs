using System.Diagnostics;
using System.Text;
using DiffPlex;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;

namespace TaskGraber.Infrastructure.Services;

/// <summary>
/// Git / TFS stiliaus spalvotų +++ / --- diff pokyčių skaičiavimo paslauga.
/// Automatiškai bando gauti ankstesnę failo versiją iš Git HEAD arba TFS, o jei projektas neversijuojamas — naudoja išsaugotą bazinį snapshot'ą.
/// </summary>
public sealed class GitTfsDiffService : IDiffService
{
    private readonly Differ _differ = new();

    public string DetectProjectNameFromPath(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return "UnknownProject";
        }

        try
        {
            var dir = Directory.Exists(filePath)
                ? new DirectoryInfo(filePath)
                : new FileInfo(filePath).Directory;

            while (dir is not null)
            {
                var projFiles = dir.GetFiles("*.csproj")
                    .Concat(dir.GetFiles("*.fsproj"))
                    .Concat(dir.GetFiles("*.vbproj"))
                    .Concat(dir.GetFiles("*.sqlproj"))
                    .ToArray();

                if (projFiles.Length > 0)
                {
                    return Path.GetFileNameWithoutExtension(projFiles[0].Name);
                }

                if (File.Exists(Path.Combine(dir.FullName, "package.json")) ||
                    File.Exists(Path.Combine(dir.FullName, "build.gradle.kts")) ||
                    File.Exists(Path.Combine(dir.FullName, "pom.xml")) ||
                    dir.GetFiles("*.sln").Length > 0)
                {
                    return dir.Name;
                }

                dir = dir.Parent;
            }

            return Path.GetFileName(Path.GetDirectoryName(filePath)) ?? "Workspace";
        }
        catch
        {
            return "Workspace";
        }
    }

    public async Task<(string baselineContent, string sourceName)> CaptureInitialBaselineAsync(
        string filePath,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(filePath) || !File.Exists(filePath))
        {
            return (string.Empty, "Empty");
        }

        // Dvejetainių (pvz. .jpg) ir per didelių failų turinys nesaugomas kaip tekstas –
        // kitaip užduoties dokumentas viršija LiteDB ~16 MB ribą („Document size exceed ... limit“).
        var unsupported = TextFileInspector.GetUnsupportedReason(filePath);
        if (unsupported is not null)
        {
            return (string.Empty, unsupported);
        }

        var gitBaseline = await TryReadGitHeadContentAsync(filePath, ct);
        if (gitBaseline is not null)
        {
            return (gitBaseline, "Git HEAD");
        }

        var current = await File.ReadAllTextAsync(filePath, ct);
        return (current, $"Snapshot ({DateTime.Now:yyyy-MM-dd HH:mm})");
    }

    public async Task<FileDiffResult> ComputeDiffAsync(
        string filePath,
        string? savedBaselineContent,
        string? savedBaselineSource,
        CancellationToken ct = default)
    {
        var unsupported = TextFileInspector.GetUnsupportedReason(filePath);
        if (unsupported is not null)
        {
            var name = Path.GetFileName(filePath);
            var message = $"@@ {unsupported}: {name} @@";
            return new FileDiffResult(
                filePath,
                $"{unsupported} (a/{name})",
                $"Working Copy (b/{name})",
                0,
                0,
                message,
                new List<DiffLineItem> { new(null, null, DiffLineKind.HunkHeader, "@@", message) });
        }

        string currentText = File.Exists(filePath)
            ? await File.ReadAllTextAsync(filePath, ct)
            : string.Empty;

        string baselineText;
        string baselineLabel;

        // Jei failas yra Git saugykloje ir bazinis snapshotas nebuvo priverstinai perrašytas ranka, pirmiausia tikriname Git HEAD
        var gitHead = await TryReadGitHeadContentAsync(filePath, ct);
        if (gitHead is not null && (string.IsNullOrEmpty(savedBaselineSource) || savedBaselineSource.StartsWith("Git", StringComparison.OrdinalIgnoreCase)))
        {
            baselineText = gitHead;
            baselineLabel = "Git HEAD (a/" + Path.GetFileName(filePath) + ")";
        }
        else
        {
            baselineText = savedBaselineContent ?? string.Empty;
            baselineLabel = string.IsNullOrWhiteSpace(savedBaselineSource)
                ? "Baseline Snapshot (a/" + Path.GetFileName(filePath) + ")"
                : $"{savedBaselineSource} (a/{Path.GetFileName(filePath)})";
        }

        var currentLabel = $"Working Copy (b/{Path.GetFileName(filePath)})";
        var inlineBuilder = new InlineDiffBuilder(_differ);
        var diffModel = inlineBuilder.BuildDiffModel(baselineText, currentText, ignoreWhitespace: false);

        var lines = new List<DiffLineItem>
        {
            new(null, null, DiffLineKind.FileHeader, "---", $"--- {baselineLabel}"),
            new(null, null, DiffLineKind.FileHeader, "+++", $"+++ {currentLabel}")
        };

        var unifiedSb = new StringBuilder();
        unifiedSb.AppendLine($"--- {baselineLabel}");
        unifiedSb.AppendLine($"+++ {currentLabel}");

        int oldLine = 0;
        int newLine = 0;
        int added = 0;
        int removed = 0;

        // Sugrupuojame su konteksto eilutėmis (kaip Git / TFS peržiūrose, arba pilną rodinį su aiškiomis @@ antraštėmis)
        var rawItems = new List<(DiffPiece Piece, int? OldNo, int? NewNo)>();
        foreach (var piece in diffModel.Lines)
        {
            switch (piece.Type)
            {
                case ChangeType.Inserted:
                    newLine++;
                    added++;
                    rawItems.Add((piece, null, newLine));
                    break;
                case ChangeType.Deleted:
                    oldLine++;
                    removed++;
                    rawItems.Add((piece, oldLine, null));
                    break;
                case ChangeType.Modified:
                    newLine++;
                    added++;
                    rawItems.Add((piece, null, newLine));
                    break;
                default:
                    oldLine++;
                    newLine++;
                    rawItems.Add((piece, oldLine, newLine));
                    break;
            }
        }

        if (added == 0 && removed == 0)
        {
            lines.Add(new DiffLineItem(null, null, DiffLineKind.HunkHeader, "@@", "@@ Nėra pokyčių / No differences vs baseline @@"));
            unifiedSb.AppendLine("@@ No differences vs baseline @@");
            foreach (var item in rawItems.Take(200))
            {
                lines.Add(new DiffLineItem(item.OldNo, item.NewNo, DiffLineKind.Unchanged, " ", item.Piece.Text ?? string.Empty));
            }
        }
        else
        {
            const int contextRadius = 4;
            var changedIndices = rawItems
                .Select((item, idx) => (item, idx))
                .Where(x => x.item.Piece.Type != ChangeType.Unchanged)
                .Select(x => x.idx)
                .ToList();

            var includeMask = new bool[rawItems.Count];
            foreach (int cIdx in changedIndices)
            {
                int from = Math.Max(0, cIdx - contextRadius);
                int to = Math.Min(rawItems.Count - 1, cIdx + contextRadius);
                for (int i = from; i <= to; i++)
                {
                    includeMask[i] = true;
                }
            }

            bool inHunk = false;
            for (int i = 0; i < rawItems.Count; i++)
            {
                if (!includeMask[i])
                {
                    inHunk = false;
                    continue;
                }

                if (!inHunk)
                {
                    inHunk = true;
                    int startOld = rawItems[i].OldNo ?? (i > 0 ? (rawItems[i - 1].OldNo ?? 1) : 1);
                    int startNew = rawItems[i].NewNo ?? (i > 0 ? (rawItems[i - 1].NewNo ?? 1) : 1);
                    var hunkHeader = $"@@ -{startOld} +{startNew} @@";
                    lines.Add(new DiffLineItem(null, null, DiffLineKind.HunkHeader, "@@", hunkHeader));
                    unifiedSb.AppendLine(hunkHeader);
                }

                var (piece, oNo, nNo) = rawItems[i];
                var text = piece.Text ?? string.Empty;
                switch (piece.Type)
                {
                    case ChangeType.Inserted:
                    case ChangeType.Modified:
                        lines.Add(new DiffLineItem(null, nNo, DiffLineKind.Added, "+", text));
                        unifiedSb.AppendLine($"+{text}");
                        break;
                    case ChangeType.Deleted:
                        lines.Add(new DiffLineItem(oNo, null, DiffLineKind.Removed, "-", text));
                        unifiedSb.AppendLine($"-{text}");
                        break;
                    default:
                        lines.Add(new DiffLineItem(oNo, nNo, DiffLineKind.Unchanged, " ", text));
                        unifiedSb.AppendLine($" {text}");
                        break;
                }
            }
        }

        return new FileDiffResult(
            filePath,
            baselineLabel,
            currentLabel,
            added,
            removed,
            unifiedSb.ToString(),
            lines);
    }

    private static async Task<string?> TryReadGitHeadContentAsync(string filePath, CancellationToken ct)
    {
        try
        {
            var dir = Path.GetDirectoryName(filePath);
            if (string.IsNullOrWhiteSpace(dir) || !Directory.Exists(dir))
            {
                return null;
            }

            var rootRes = await RunProcessCaptureAsync("git", "rev-parse --show-toplevel", dir, ct);
            if (rootRes.ExitCode != 0 || string.IsNullOrWhiteSpace(rootRes.StdOut))
            {
                return null;
            }

            var repoRoot = rootRes.StdOut.Trim().Replace('/', Path.DirectorySeparatorChar);
            var relPath = Path.GetRelativePath(repoRoot, filePath).Replace('\\', '/');

            var showRes = await RunProcessCaptureAsync("git", $"show \"HEAD:{relPath}\"", repoRoot, ct);
            return showRes.ExitCode == 0 ? showRes.StdOut : null;
        }
        catch
        {
            return null;
        }
    }

    private static async Task<(int ExitCode, string StdOut)> RunProcessCaptureAsync(
        string fileName,
        string arguments,
        string workingDirectory,
        CancellationToken ct)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                WorkingDirectory = workingDirectory,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
                StandardOutputEncoding = Encoding.UTF8
            }
        };

        proc.Start();
        var stdOut = await proc.StandardOutput.ReadToEndAsync(ct);
        await proc.WaitForExitAsync(ct);
        return (proc.ExitCode, stdOut);
    }
}
