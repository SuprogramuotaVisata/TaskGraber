using System.Diagnostics.CodeAnalysis;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Application.Services;
using TaskGraber.Controls;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Istorijos ir greitos paieškos langas pagal „Got it“ / „Mark it“:
/// - Vietoje aukštų KPI blokų naudojama glausta metrikų eilutė su segmentine būsenų progreso juosta
/// - 4 padėčių turinio tankio slankiklis užduočių sąrašui (Santrauka -> Sąrašas -> Plytelės -> Kortelės)
/// - Maksimali erdvė paieškos rezultatams ir greitam paveiksliukų / failų atidarymui
/// </summary>
public sealed class HistorySearchView : ContentView
{
    private readonly TaskWorkspaceService _workspaceService;
    private readonly IBinaryAttachmentRepository _blobRepo;
    private readonly ITaskHistoryRepository _historyRepo;
    private readonly IDiffService _diffService;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IMarkdownTaskExporter _mdExporter;
    private readonly Func<long, Task> _onOpenTaskInEditor;

    private IReadOnlyList<TaskRecord> _matchedTasks = Array.Empty<TaskRecord>();
    private HistoryAnalyticsSummary? _analytics;

    private AppSearchBox _searchBox = null!;
    private Picker _statusFilterPicker = null!;
    private CheckBox _onlyImagesCheck = null!;
    private CheckBox _onlySqlCheck = null!;
    private Label _metricsSummaryLabel = null!;
    private SegmentedProgressStrip _statusRatioStrip = null!;

    private CollapsibleSectionCard _resultsSection = null!;
    private CollapsibleSectionCard _auditSection = null!;
    private VerticalStackLayout _resultsHost = null!;
    private VerticalStackLayout _auditHost = null!;

    public HistorySearchView(
        TaskWorkspaceService workspaceService,
        IBinaryAttachmentRepository blobRepo,
        ITaskHistoryRepository historyRepo,
        IDiffService diffService,
        ISettingsRepository settingsRepo,
        IMarkdownTaskExporter mdExporter,
        Func<long, Task> onOpenTaskInEditor)
    {
        _workspaceService = workspaceService;
        _blobRepo = blobRepo;
        _historyRepo = historyRepo;
        _diffService = diffService;
        _settingsRepo = settingsRepo;
        _mdExporter = mdExporter;
        _onOpenTaskInEditor = onOpenTaskInEditor;

        BuildLayout();

        ThemeManager.Instance.ThemeChanged += RebuildLayout;
        LocalizationManager.Instance.PropertyChanged += (_, _) => RebuildLayout();
    }

    public async Task RefreshAsync()
    {
        await ExecuteSearchAsync();
        await LoadAuditTimelineAsync();
    }

    private void RebuildLayout()
    {
        var savedQ = _searchBox?.Text ?? string.Empty;
        var rDensity = _resultsSection?.DensityLevel ?? ContentDensityLevel.CompactList;
        BuildLayout();
        if (_searchBox is not null) _searchBox.Text = savedQ;
        _resultsSection.DensityLevel = rDensity;
        RenderAnalyticsStrip();
        RenderResults();
        _ = LoadAuditTimelineAsync();
    }

    // Po BuildLayout() šios sekcijos visada sukurtos (kompiliatorius tai patikrina)
    [MemberNotNull(nameof(_resultsSection))]
    private void BuildLayout()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        _searchBox = new AppSearchBox(loc["PhSearchHistory"], minWidth: 260);
        _searchBox.TextChanged += async (_, _) => await ExecuteSearchAsync();
        _searchBox.SearchSubmitted += async (_, _) => await ExecuteSearchAsync();

        // Būsenos filtras — kategorinis pasirinkimas (Visos / konkreti būsena), todėl naudojamas išskleidžiamasis sąrašas
        _statusFilterPicker = SvUiFactory.CreateSingleLinePicker(
            new[] { loc["StatusAll"] }.Concat(loc.GetLocalizedStatuses()),
            selectedIndex: 0,
            minWidth: 150);
        _statusFilterPicker.SelectedIndexChanged += async (_, _) => await ExecuteSearchAsync();

        _onlyImagesCheck = new CheckBox { Color = t.AccentCyan };
        _onlyImagesCheck.CheckedChanged += async (_, _) => await ExecuteSearchAsync();

        _onlySqlCheck = new CheckBox { Color = t.AccentCyan };
        _onlySqlCheck.CheckedChanged += async (_, _) => await ExecuteSearchAsync();

        _metricsSummaryLabel = new Label
        {
            FontFamily = "Consolas",
            FontSize = 11.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = t.TextSecondary,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation
        };

        _statusRatioStrip = new SegmentedProgressStrip(height: 5);

        var filterGrid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        filterGrid.Add(_searchBox, 0, 0);
        filterGrid.Add(SvUiFactory.WrapFieldBorder(_statusFilterPicker), 1, 0);
        filterGrid.Add(new HorizontalStackLayout
        {
            Spacing = 4,
            VerticalOptions = LayoutOptions.Center,
            Children = { _onlyImagesCheck, new Label { Text = "🖼", VerticalTextAlignment = TextAlignment.Center, FontSize = 13 } }
        }, 2, 0);
        filterGrid.Add(new HorizontalStackLayout
        {
            Spacing = 4,
            VerticalOptions = LayoutOptions.Center,
            Children = { _onlySqlCheck, new Label { Text = "SQL", FontFamily = "Consolas", FontAttributes = FontAttributes.Bold, TextColor = t.TextSecondary, VerticalTextAlignment = TextAlignment.Center, FontSize = 11.5 } }
        }, 3, 0);

        var topCompactHeader = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(11, 8),
            Margin = new Thickness(0, 0, 0, 8),
            Content = new VerticalStackLayout
            {
                Spacing = 6,
                Children =
                {
                    filterGrid,
                    new Grid
                    {
                        ColumnSpacing = 10,
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Auto },
                            new ColumnDefinition { Width = GridLength.Star }
                        },
                        Children = { _metricsSummaryLabel, _statusRatioStrip }
                    }
                }
            }
        };
        Grid.SetColumn((BindableObject)((Grid)((VerticalStackLayout)topCompactHeader.Content).Children[1]).Children[1], 1);

        _resultsHost = new VerticalStackLayout { Spacing = 6 };
        _resultsSection = new CollapsibleSectionCard(
            "SecHistoryResults",
            _resultsHost,
            initiallyExpanded: true,
            supportsViewModeToggle: true,
            initialDensity: ContentDensityLevel.CompactList);
        _resultsSection.DensityChanged += _ => RenderResults();

        _auditHost = new VerticalStackLayout { Spacing = 4 };
        _auditSection = new CollapsibleSectionCard("SecAuditTimeline", _auditHost, initiallyExpanded: false);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 10, 12, 22),
                Spacing = 0,
                Children = { topCompactHeader, _resultsSection, _auditSection }
            }
        };
    }

    private async Task ExecuteSearchAsync()
    {
        TaskLifecycleStatus? st = _statusFilterPicker.SelectedIndex > 0
            ? (TaskLifecycleStatus)(_statusFilterPicker.SelectedIndex - 1)
            : null;

        var (analytics, tasks) = await _workspaceService.SearchHistoryAsync(new HistorySearchFilter(
            QueryText: _searchBox.Text,
            Status: st,
            OnlyWithImages: _onlyImagesCheck.IsChecked,
            OnlyWithSqlTests: _onlySqlCheck.IsChecked));

        _analytics = analytics;
        _matchedTasks = tasks;

        RenderAnalyticsStrip();
        RenderResults();
    }

    private void RenderAnalyticsStrip()
    {
        if (_analytics is null) return;
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        _metricsSummaryLabel.Text =
            $"{loc["KpiTotalTasks"]}: {_analytics.TotalTasks}  •  {loc["KpiActiveTasks"]}: {_analytics.ActiveTasks}  •  {loc["KpiResolvedTasks"]}: {_analytics.ResolvedTasks}  •  📂 {_analytics.TotalModifiedFiles}  •  🖼 {_analytics.TotalImagesCount}";

        int other = Math.Max(0, _analytics.TotalTasks - _analytics.ActiveTasks - _analytics.ResolvedTasks);
        _statusRatioStrip.SetSegments(
            (_analytics.ActiveTasks, t.AccentAmber),
            (_analytics.ResolvedTasks, t.AccentEmerald),
            (Math.Max(other, _analytics.TotalTasks == 0 ? 1 : 0), t.AccentCyan));
    }

    private void RenderResults()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        _resultsSection.SetBadge($"{_matchedTasks.Count}");

        if (_matchedTasks.Count > 0)
        {
            var peekRow = new HorizontalStackLayout { Spacing = 5 };
            foreach (var task in _matchedTasks.Take(8))
            {
                peekRow.Children.Add(SvUiFactory.CreateTagChip($"#{task.TaskNumber} {task.ShortDescription}"));
            }
            _resultsSection.SetPeekContent(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = peekRow });
        }
        else
        {
            _resultsSection.SetPeekText(loc["MsgNoHistoryMatches"]);
        }

        _resultsHost.Children.Clear();
        if (_matchedTasks.Count == 0)
        {
            _resultsHost.Children.Add(new Label
            {
                Text = loc["MsgNoHistoryMatches"],
                TextColor = t.TextMuted,
                FontSize = 12.5
            });
            return;
        }

        var density = _resultsSection.DensityLevel;

        if (density == ContentDensityLevel.CompactList)
        {
            foreach (var task in _matchedTasks)
            {
                var capturedTask = task;
                var editBtn = SvUiFactory.CreateActionButton("📝", primary: true, minWidth: 34);
                editBtn.HeightRequest = 26;
                editBtn.Padding = new Thickness(4, 0);
                editBtn.Clicked += async (_, _) => await _onOpenTaskInEditor(capturedTask.Id);

                var openMdBtn = SvUiFactory.CreateActionButton("MD", minWidth: 40);
                openMdBtn.HeightRequest = 26;
                openMdBtn.FontSize = 10.5;
                openMdBtn.Padding = new Thickness(6, 0);
                openMdBtn.Clicked += async (_, _) => await OpenOrGenerateMdAsync(capturedTask);

                var inlineLinks = new HorizontalStackLayout { Spacing = 4, VerticalOptions = LayoutOptions.Center };
                foreach (var att in task.Attachments.Take(3))
                {
                    var capturedAtt = att;
                    var attBtn = SvUiFactory.CreateActionButton(att.IsImage ? $"🖼 {att.FileName}" : $"📎 {att.FileName}", minWidth: 70);
                    attBtn.HeightRequest = 24;
                    attBtn.FontSize = 10.5;
                    attBtn.Padding = new Thickness(6, 0);
                    attBtn.Clicked += async (_, _) => await BinaryPreviewWindowPage.OpenBlobAsync(capturedAtt.BlobId, _blobRepo);
                    inlineLinks.Children.Add(attBtn);
                }
                foreach (var mf in task.ModifiedFiles.Take(2))
                {
                    var capturedMf = mf;
                    var fBtn = SvUiFactory.CreateActionButton($"📂 {mf.FileName}", minWidth: 70);
                    fBtn.HeightRequest = 24;
                    fBtn.FontSize = 10.5;
                    fBtn.Padding = new Thickness(6, 0);
                    fBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileDirectoryAndSelect(capturedMf.FilePath);
                    inlineLinks.Children.Add(fBtn);
                }

                var g = new Grid
                {
                    ColumnSpacing = 8,
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = new GridLength(82) },
                        new ColumnDefinition { Width = new GridLength(95) },
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Auto },
                        new ColumnDefinition { Width = GridLength.Auto }
                    }
                };
                g.Add(new Label { Text = $"#{task.TaskNumber}", FontFamily = "Consolas", FontAttributes = FontAttributes.Bold, FontSize = 12, TextColor = t.AccentCyan, VerticalTextAlignment = TextAlignment.Center, MaxLines = 1 }, 0, 0);
                g.Add(new Label { Text = loc.LocalizeStatus(task.Status), FontSize = 11.5, TextColor = t.TextSecondary, VerticalTextAlignment = TextAlignment.Center, MaxLines = 1 }, 1, 0);
                g.Add(new Label { Text = task.ShortDescription, FontAttributes = FontAttributes.Bold, FontSize = 12.5, TextColor = t.TextPrimary, VerticalTextAlignment = TextAlignment.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation }, 2, 0);
                g.Add(inlineLinks, 3, 0);
                g.Add(new HorizontalStackLayout { Spacing = 4, Children = { editBtn, openMdBtn } }, 4, 0);

                _resultsHost.Children.Add(new Border
                {
                    BackgroundColor = t.ElevatedSurface,
                    Stroke = t.SubtleBorderColor,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(8, 4),
                    Content = g
                });
            }
        }
        else
        {
            bool isLarge = density == ContentDensityLevel.LargePreview;
            var wrap = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };

            foreach (var task in _matchedTasks)
            {
                var capturedTask = task;
                var prog = new SegmentedProgressStrip(height: 3.5);
                prog.SetCompletionRatio(ComputeTaskProgress(task));

                var editBtn = SvUiFactory.CreateActionButton(loc["BtnLoadTask"], primary: true, minWidth: 96);
                editBtn.HeightRequest = 26;
                editBtn.FontSize = 11;
                editBtn.Padding = new Thickness(8, 0);
                editBtn.Clicked += async (_, _) => await _onOpenTaskInEditor(capturedTask.Id);

                var mdBtn = SvUiFactory.CreateActionButton("📄 MD", minWidth: 62);
                mdBtn.HeightRequest = 26;
                mdBtn.FontSize = 11;
                mdBtn.Padding = new Thickness(6, 0);
                mdBtn.Clicked += async (_, _) => await OpenOrGenerateMdAsync(capturedTask);

                var quickLinksWrap = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
                foreach (var att in task.Attachments.Take(isLarge ? 6 : 3))
                {
                    var capturedAtt = att;
                    var attBtn = SvUiFactory.CreateActionButton($"{(att.IsImage ? "🖼" : "📎")} {att.FileName}", minWidth: 90);
                    attBtn.HeightRequest = 24;
                    attBtn.FontSize = 10.5;
                    attBtn.Padding = new Thickness(6, 0);
                    attBtn.Margin = new Thickness(0, 2, 4, 2);
                    attBtn.Clicked += async (_, _) => await BinaryPreviewWindowPage.OpenBlobAsync(capturedAtt.BlobId, _blobRepo);
                    quickLinksWrap.Children.Add(attBtn);
                }
                foreach (var mf in task.ModifiedFiles.Take(isLarge ? 5 : 2))
                {
                    var capturedMf = mf;
                    var fileBtn = SvUiFactory.CreateActionButton($"📂 {mf.FileName}", minWidth: 90);
                    fileBtn.HeightRequest = 24;
                    fileBtn.FontSize = 10.5;
                    fileBtn.Padding = new Thickness(6, 0);
                    fileBtn.Margin = new Thickness(0, 2, 4, 2);
                    fileBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileDirectoryAndSelect(capturedMf.FilePath);
                    quickLinksWrap.Children.Add(fileBtn);
                }

                var stack = new VerticalStackLayout
                {
                    Spacing = 5,
                    Children =
                    {
                        new Grid
                        {
                            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } },
                            ColumnSpacing = 6,
                            Children =
                            {
                                SvUiFactory.CreateTagChip($"#{task.TaskNumber}"),
                                new Label
                                {
                                    Text = task.ShortDescription,
                                    FontAttributes = FontAttributes.Bold,
                                    FontSize = 12.5,
                                    TextColor = t.TextPrimary,
                                    VerticalTextAlignment = TextAlignment.Center,
                                    MaxLines = 1,
                                    LineBreakMode = LineBreakMode.TailTruncation
                                },
                                new Label
                                {
                                    Text = loc.LocalizeStatus(task.Status),
                                    FontSize = 10.5,
                                    TextColor = t.AccentCyan,
                                    VerticalTextAlignment = TextAlignment.Center
                                }
                            }
                        },
                        prog
                    }
                };
                var hdrG = (Grid)stack.Children[0];
                Grid.SetColumn((BindableObject)hdrG.Children[1], 1);
                Grid.SetColumn((BindableObject)hdrG.Children[2], 2);

                if (isLarge && !string.IsNullOrWhiteSpace(task.ProblemOrGoalDescription))
                {
                    stack.Children.Add(new Label
                    {
                        Text = task.ProblemOrGoalDescription,
                        FontSize = 11.5,
                        TextColor = t.TextSecondary,
                        MaxLines = 2,
                        LineBreakMode = LineBreakMode.TailTruncation
                    });
                }

                stack.Children.Add(quickLinksWrap);
                stack.Children.Add(new HorizontalStackLayout { Spacing = 6, HorizontalOptions = LayoutOptions.End, Children = { editBtn, mdBtn } });

                wrap.Children.Add(new Border
                {
                    BackgroundColor = t.ElevatedSurface,
                    Stroke = t.BorderColor,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 8 },
                    Padding = new Thickness(10, 8),
                    Margin = new Thickness(0, 0, 8, 8),
                    WidthRequest = isLarge ? 360 : 285,
                    Content = stack
                });
            }

            _resultsHost.Children.Add(wrap);
        }
    }

    private async Task OpenOrGenerateMdAsync(TaskRecord task)
    {
        if (!string.IsNullOrWhiteSpace(task.LastGeneratedMarkdownPath) && File.Exists(task.LastGeneratedMarkdownPath))
        {
            WindowsPlatformService.OpenFileOrUrlWithDefaultApp(task.LastGeneratedMarkdownPath);
            return;
        }
        var settings = await _settingsRepo.LoadAsync();
        var (mdPath, _) = await _mdExporter.GenerateAndSaveTaskMarkdownAsync(task, settings);
        WindowsPlatformService.OpenFileOrUrlWithDefaultApp(mdPath);
    }

    private static double ComputeTaskProgress(TaskRecord t)
    {
        if (t.Status == TaskLifecycleStatus.Resolved) return 1.0;
        int pts = 1;
        if (!string.IsNullOrWhiteSpace(t.ProblemOrGoalDescription)) pts++;
        if (t.ModifiedFiles.Count > 0 || t.Attachments.Count > 0) pts++;
        if (!string.IsNullOrWhiteSpace(t.ExecutionContextAndFlow)) pts++;
        if (!string.IsNullOrWhiteSpace(t.FixedSummary)) pts++;
        return pts / 5.0;
    }

    private async Task LoadAuditTimelineAsync()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        var events = await _historyRepo.GetRecentAsync(40);
        _auditSection.SetBadge($"{events.Count}");
        _auditSection.SetPeekText(events.FirstOrDefault()?.Description);
        _auditHost.Children.Clear();

        foreach (var ev in events)
        {
            var captured = ev;
            var row = new HorizontalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label
                    {
                        Text = $"{ev.OccurredAtUtc.ToLocalTime():MM-dd HH:mm}",
                        FontFamily = "Consolas",
                        FontSize = 11,
                        TextColor = t.TextMuted,
                        VerticalTextAlignment = TextAlignment.Center
                    },
                    SvUiFactory.CreateTagChip(ev.EventType),
                    new Label
                    {
                        Text = ev.Description,
                        FontSize = 12,
                        TextColor = t.TextPrimary,
                        VerticalTextAlignment = TextAlignment.Center,
                        MaxLines = 1,
                        LineBreakMode = LineBreakMode.TailTruncation
                    }
                }
            };

            if (ev.RelatedBlobId is long relatedBlobId && relatedBlobId > 0)
            {
                var openImgBtn = SvUiFactory.CreateActionButton("🖼", minWidth: 34);
                openImgBtn.HeightRequest = 24;
                openImgBtn.Padding = new Thickness(4, 0);
                openImgBtn.Clicked += async (_, _) => await BinaryPreviewWindowPage.OpenBlobAsync(relatedBlobId, _blobRepo);
                row.Children.Add(openImgBtn);
            }
            else if (!string.IsNullOrWhiteSpace(ev.RelatedFilePath))
            {
                var openFileBtn = SvUiFactory.CreateActionButton("📂", minWidth: 34);
                openFileBtn.HeightRequest = 24;
                openFileBtn.Padding = new Thickness(4, 0);
                openFileBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileDirectoryAndSelect(captured.RelatedFilePath!);
                row.Children.Add(openFileBtn);
            }

            _auditHost.Children.Add(row);
        }
    }
}
