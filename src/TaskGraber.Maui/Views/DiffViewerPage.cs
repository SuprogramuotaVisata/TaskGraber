using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Controls;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Langas, kuriame spalvotai atvaizduojami +++ / --- diff pokyčiai (kaip Git arba TFS peržiūrose)
/// lyginant dabartinį failą su buvusia versija (Git HEAD, TFS arba išsaugotu baziniu snapshot'u).
/// </summary>
public sealed class DiffViewerPage : ContentPage
{
    private readonly TaskModifiedFileEntry _fileEntry;
    private readonly IDiffService _diffService;
    private readonly Action<TaskModifiedFileEntry>? _onBaselineUpdated;

    private readonly Label _summaryHeaderLabel;
    private readonly Label _statsBadgeLabel;
    private readonly VerticalStackLayout _diffLinesStack;
    private FileDiffResult? _currentDiff;

    public DiffViewerPage(
        TaskModifiedFileEntry fileEntry,
        IDiffService diffService,
        Action<TaskModifiedFileEntry>? onBaselineUpdated = null)
    {
        _fileEntry = fileEntry;
        _diffService = diffService;
        _onBaselineUpdated = onBaselineUpdated;

        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        Title = $"{loc["DiffWindowTitle"]} — {_fileEntry.FileName}";
        BackgroundColor = t.PageBackground;

        _summaryHeaderLabel = new Label
        {
            Text = $"{_fileEntry.ProjectName} • {_fileEntry.FilePath}",
            FontSize = 13,
            FontFamily = "Consolas",
            TextColor = t.TextSecondary,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.MiddleTruncation
        };

        _statsBadgeLabel = new Label
        {
            Text = "+0 / -0",
            FontSize = 13,
            FontFamily = "Consolas",
            FontAttributes = FontAttributes.Bold,
            TextColor = Color.FromArgb("#67E8F9"),
            VerticalTextAlignment = TextAlignment.Center
        };

        var openDirBtn = SvUiFactory.CreateActionButton(loc["BtnOpenFolder"], minWidth: 120);
        openDirBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileDirectoryAndSelect(_fileEntry.FilePath);

        var compareOtherBtn = SvUiFactory.CreateActionButton(loc["BtnCompareExternal"], minWidth: 190);
        compareOtherBtn.Clicked += async (_, _) => await CompareWithPickedFileAsync();

        var updateBaseBtn = SvUiFactory.CreateActionButton(loc["BtnUpdateBaseline"], minWidth: 240);
        updateBaseBtn.Clicked += async (_, _) => await UpdateBaselineSnapshotAsync();

        var copyDiffBtn = SvUiFactory.CreateActionButton(loc["BtnCopyDiff"], primary: true, minWidth: 140);
        copyDiffBtn.Clicked += async (_, _) =>
        {
            if (_currentDiff is not null)
            {
                await Clipboard.Default.SetTextAsync(_currentDiff.UnifiedDiffText);
                await DisplayAlertAsync("Diff", LocalizationManager.Instance.IsEn ? "Unified diff copied to clipboard." : "Unified diff nukopijuotas į iškarpinę.", "OK");
            }
        };

        var closeBtn = SvUiFactory.CreateActionButton(loc["BtnClose"], danger: true, minWidth: 110);
        closeBtn.Clicked += (_, _) => CloseThisWindow();

        var toolbarWrap = new FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            JustifyContent = Microsoft.Maui.Layouts.FlexJustify.SpaceBetween,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center,
            Children =
            {
                new HorizontalStackLayout
                {
                    Spacing = 10,
                    Children = { openDirBtn, compareOtherBtn, updateBaseBtn }
                },
                new HorizontalStackLayout
                {
                    Spacing = 8,
                    Children = { copyDiffBtn, closeBtn }
                }
            }
        };

        var topCard = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(14, 12),
            Content = new VerticalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Star },
                            new ColumnDefinition { Width = GridLength.Auto }
                        },
                        Children =
                        {
                            new Label
                            {
                                Text = $"🔀 {loc["DiffWindowTitle"]}",
                                FontSize = 16,
                                FontAttributes = FontAttributes.Bold,
                                TextColor = t.TextPrimary,
                                MaxLines = 1,
                                LineBreakMode = LineBreakMode.TailTruncation
                            },
                            new Border
                            {
                                BackgroundColor = Color.FromArgb("#090D16"),
                                Stroke = Color.FromArgb("#06B6D4"),
                                StrokeThickness = 1,
                                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                                Padding = new Thickness(10, 4),
                                Content = _statsBadgeLabel
                            }
                        }
                    },
                    _summaryHeaderLabel,
                    toolbarWrap
                }
            }
        };
        Grid.SetColumn((BindableObject)((Grid)((VerticalStackLayout)topCard.Content).Children[0]).Children[1], 1);

        _diffLinesStack = new VerticalStackLayout
        {
            Spacing = 1,
            Padding = new Thickness(8)
        };

        // .keep-dark apsaugota tamsos zona diff kodui
        var diffScroll = new ScrollView
        {
            Orientation = ScrollOrientation.Both,
            Content = _diffLinesStack
        };

        var keepDarkBorder = new Border
        {
            BackgroundColor = t.KeepDarkBackground,
            Stroke = t.KeepDarkBorder,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Content = diffScroll
        };

        var rootGrid = new Grid
        {
            Padding = new Thickness(16),
            RowSpacing = 12,
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star }
            }
        };
        rootGrid.Add(topCard, 0, 0);
        rootGrid.Add(keepDarkBorder, 0, 1);

        Content = rootGrid;
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        await LoadDiffAsync(_fileEntry.BaselineContent, _fileEntry.BaselineSource);
    }

    private async Task LoadDiffAsync(string? baselineContent, string? baselineSource)
    {
        var t = ThemeManager.Instance;
        _diffLinesStack.Children.Clear();

        _currentDiff = await _diffService.ComputeDiffAsync(_fileEntry.FilePath, baselineContent, baselineSource);
        _fileEntry.AddedLines = _currentDiff.AddedCount;
        _fileEntry.RemovedLines = _currentDiff.RemovedCount;

        _statsBadgeLabel.Text = $"+++ {_currentDiff.AddedCount}   --- {_currentDiff.RemovedCount}   ({_currentDiff.BaselineLabel})";

        foreach (var line in _currentDiff.Lines)
        {
            Color rowBg = Colors.Transparent;
            Color textFg = Color.FromArgb("#E2E8F0");

            switch (line.Kind)
            {
                case DiffLineKind.FileHeader:
                    rowBg = Color.FromArgb("#161B2E");
                    textFg = t.DiffHeaderText;
                    break;
                case DiffLineKind.HunkHeader:
                    rowBg = t.DiffHunkBackground;
                    textFg = t.DiffHunkText;
                    break;
                case DiffLineKind.Added:
                    rowBg = t.DiffAddedBackground;
                    textFg = t.DiffAddedText;
                    break;
                case DiffLineKind.Removed:
                    rowBg = t.DiffRemovedBackground;
                    textFg = t.DiffRemovedText;
                    break;
            }

            var oldNoStr = line.OldLineNumber?.ToString().PadLeft(4) ?? "    ";
            var newNoStr = line.NewLineNumber?.ToString().PadLeft(4) ?? "    ";
            var lineText = line.Kind is DiffLineKind.FileHeader or DiffLineKind.HunkHeader
                ? $"          {line.Text}"
                : $"{oldNoStr} {newNoStr} │ {line.Prefix} {line.Text}";

            var rowGrid = new Grid
            {
                BackgroundColor = rowBg,
                Padding = new Thickness(8, 2),
                MinimumWidthRequest = 920,
                Children =
                {
                    new Label
                    {
                        Text = lineText,
                        FontFamily = "Consolas",
                        FontSize = 12.5,
                        TextColor = textFg,
                        LineBreakMode = LineBreakMode.NoWrap
                    }
                }
            };

            _diffLinesStack.Children.Add(rowGrid);
        }

        _onBaselineUpdated?.Invoke(_fileEntry);
    }

    private async Task CompareWithPickedFileAsync()
    {
        var otherFile = await WindowsPlatformService.PickSingleFileAsync("*");
        if (string.IsNullOrWhiteSpace(otherFile) || !File.Exists(otherFile))
        {
            return;
        }

        if (!TextFileInspector.IsSupportedTextFile(otherFile))
        {
            return;
        }

        var baselineText = await File.ReadAllTextAsync(otherFile);
        await LoadDiffAsync(baselineText, $"Compared File: {Path.GetFileName(otherFile)}");
    }

    private async Task UpdateBaselineSnapshotAsync()
    {
        if (!File.Exists(_fileEntry.FilePath) || !TextFileInspector.IsSupportedTextFile(_fileEntry.FilePath))
        {
            return;
        }

        _fileEntry.BaselineContent = await File.ReadAllTextAsync(_fileEntry.FilePath);
        _fileEntry.BaselineSource = $"Snapshot ({DateTime.Now:yyyy-MM-dd HH:mm:ss})";
        await LoadDiffAsync(_fileEntry.BaselineContent, _fileEntry.BaselineSource);
    }

    private void CloseThisWindow()
    {
        var win = this.Window;
        if (win is not null && Microsoft.Maui.Controls.Application.Current is not null &&
            Microsoft.Maui.Controls.Application.Current.Windows.Count > 1)
        {
            Microsoft.Maui.Controls.Application.Current.CloseWindow(win);
        }
    }

    public static void OpenInDedicatedWindow(
        TaskModifiedFileEntry entry,
        IDiffService diffService,
        Action<TaskModifiedFileEntry>? onUpdated = null)
    {
        var page = new DiffViewerPage(entry, diffService, onUpdated);
        var window = new Window(page)
        {
            Title = $"{LocalizationManager.Instance["DiffWindowTitle"]} — {entry.FileName}",
            Width = 1060,
            Height = 760
        };
        Microsoft.Maui.Controls.Application.Current?.OpenWindow(window);
    }
}
