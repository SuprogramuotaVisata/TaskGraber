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
/// Darbalaukis: visų užduočių būsena vienoje vietoje — kas vykdoma, kur liko atvirų darbų / testų,
/// kurie failai dar neįkelti į TFS. Greita paieška atmintyje (be DI ir be tokenų).
/// </summary>
public sealed class DashboardView : ContentView
{
    private enum DashFilter { Active = 0, PendingTfs = 1, OpenItems = 2, Done = 3, All = 4 }

    private readonly ITaskRepository _taskRepo;
    private readonly Func<long, Task> _onOpenTask;

    private IReadOnlyList<TaskRecord> _allTasks = Array.Empty<TaskRecord>();
    private DashFilter _filter = DashFilter.Active;

    private AppSearchBox _searchBox = null!;
    private SegmentedPillSlider _filterPill = null!;
    private Grid _metricsGrid = null!;
    private Label _resultsCountLabel = null!;
    private CollapsibleSectionCard _resultsSection = null!;
    private VerticalStackLayout _resultsHost = null!;

    public DashboardView(ITaskRepository taskRepo, Func<long, Task> onOpenTask)
    {
        _taskRepo = taskRepo;
        _onOpenTask = onOpenTask;

        BuildLayout();

        ThemeManager.Instance.ThemeChanged += RebuildLayout;
        LocalizationManager.Instance.PropertyChanged += (_, _) => RebuildLayout();
    }

    public async Task RefreshAsync()
    {
        _allTasks = await _taskRepo.GetAllAsync();
        RenderMetrics();
        RenderResults();
    }

    private void RebuildLayout()
    {
        var q = _searchBox?.Text ?? string.Empty;
        BuildLayout();
        _searchBox.Text = q;
        RenderMetrics();
        RenderResults();
    }

    [MemberNotNull(nameof(_resultsSection), nameof(_searchBox))]
    private void BuildLayout()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        _searchBox = new AppSearchBox(loc["PhDashboardSearch"], minWidth: 260);
        _searchBox.TextChanged += (_, _) => RenderResults();
        _searchBox.SearchSubmitted += (_, _) => RenderResults();

        _filterPill = new SegmentedPillSlider(new[]
        {
            loc["DashFilterActive"], loc["DashFilterTfs"], loc["DashFilterOpen"], loc["DashFilterDone"], loc["DashFilterAll"]
        }, (int)_filter);
        _filterPill.SelectedIndexChanged += idx =>
        {
            _filter = (DashFilter)idx;
            RenderResults();
        };

        var filterRow = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        filterRow.Add(_searchBox, 0, 0);
        filterRow.Add(_filterPill, 1, 0);

        // Glausta metrikų eilutė (ne aukšti KPI blokai)
        _metricsGrid = new Grid
        {
            ColumnSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };

        var header = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(11, 8),
            Margin = new Thickness(0, 0, 0, 8),
            Content = new VerticalStackLayout { Spacing = 8, Children = { filterRow, _metricsGrid } }
        };

        _resultsCountLabel = new Label { FontSize = 11, TextColor = t.TextMuted, Margin = new Thickness(2, 0, 0, 4) };
        _resultsHost = new VerticalStackLayout { Spacing = 5 };

        _resultsSection = new CollapsibleSectionCard(
            "SecDashboardTasks",
            new VerticalStackLayout { Spacing = 2, Children = { _resultsCountLabel, _resultsHost } },
            initiallyExpanded: true);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 10, 12, 22),
                Spacing = 0,
                Children = { header, _resultsSection }
            }
        };
    }

    private void RenderMetrics()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        var reports = _allTasks.Select(x => (Task: x, Report: x.GetCompletionReport())).ToList();
        var monthStart = new DateTime(DateTime.Now.Year, DateTime.Now.Month, 1).ToUniversalTime();

        int active = _allTasks.Count(IsActive);
        int tfsFiles = reports.Where(r => r.Task.Status != TaskLifecycleStatus.Archived).Sum(r => r.Report.FilesPendingTfs);
        int openTests = reports.Where(r => r.Task.Status != TaskLifecycleStatus.Archived).Sum(r => r.Report.OpenTests);
        int doneMonth = _allTasks.Count(x => x.Status == TaskLifecycleStatus.Resolved && x.UpdatedAtUtc >= monthStart);

        _metricsGrid.Children.Clear();
        _metricsGrid.Add(Metric(active, loc["DashTileActive"], t.AccentCyan, DashFilter.Active), 0, 0);
        _metricsGrid.Add(Metric(tfsFiles, loc["DashTileTfsFiles"], tfsFiles > 0 ? t.AccentAmber : t.TextMuted, DashFilter.PendingTfs), 1, 0);
        _metricsGrid.Add(Metric(openTests, loc["DashTileOpenTests"], openTests > 0 ? t.AccentViolet : t.TextMuted, DashFilter.OpenItems), 2, 0);
        _metricsGrid.Add(Metric(doneMonth, loc["DashTileDoneMonth"], t.AccentEmerald, DashFilter.Done), 3, 0);
    }

    private View Metric(int value, string label, Color accent, DashFilter target)
    {
        var t = ThemeManager.Instance;
        var view = new Border
        {
            BackgroundColor = t.ElevatedSurface,
            Stroke = _filter == target ? accent : t.SubtleBorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(10, 5),
            Content = new HorizontalStackLayout
            {
                Spacing = 8,
                Children =
                {
                    new Label { Text = value.ToString(), FontSize = 18, FontAttributes = FontAttributes.Bold, TextColor = accent, VerticalTextAlignment = TextAlignment.Center },
                    new Label { Text = label, FontSize = 11.5, TextColor = t.TextSecondary, VerticalTextAlignment = TextAlignment.Center, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation }
                }
            }
        };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) =>
        {
            _filter = target;
            _filterPill.SelectedIndex = (int)target;
            _filterPill.ApplyVisuals();
            RenderMetrics();
            RenderResults();
        };
        view.GestureRecognizers.Add(tap);
        return view;
    }

    private void RenderResults()
    {
        if (_resultsHost is null) return;
        var loc = LocalizationManager.Instance;
        var q = _searchBox.Text;

        var searched = _allTasks.Where(x => TaskWorkspaceService.MatchesQuickSearch(x, q)).ToList();
        var shown = searched
            .Where(MatchesFilter)
            .OrderBy(x => IsActive(x) ? 0 : 1)
            .ThenByDescending(x => x.UpdatedAtUtc)
            .ToList();

        _resultsSection.SetBadge(shown.Count.ToString());
        _resultsCountLabel.Text = string.Format(loc["DashResultsCount"], shown.Count);
        _resultsHost.Children.Clear();

        if (shown.Count == 0)
        {
            _resultsHost.Children.Add(new Label { Text = loc["DashNoResults"], FontSize = 12, TextColor = ThemeManager.Instance.TextMuted, Margin = new Thickness(4, 2) });
            if (_filter != DashFilter.All && searched.Count > 0)
            {
                var showAll = SvUiFactory.CreateActionButton(string.Format(loc["DashSearchAll"], searched.Count));
                showAll.HorizontalOptions = LayoutOptions.Start;
                showAll.Clicked += (_, _) =>
                {
                    _filter = DashFilter.All;
                    _filterPill.SelectedIndex = (int)DashFilter.All;
                    _filterPill.ApplyVisuals();
                    RenderMetrics();
                    RenderResults();
                };
                _resultsHost.Children.Add(showAll);
            }
            return;
        }

        foreach (var task in shown.Take(300))
        {
            _resultsHost.Children.Add(BuildTaskRow(task));
        }
    }

    private View BuildTaskRow(TaskRecord task)
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        var report = task.GetCompletionReport();

        var latest = task.Journal.OrderByDescending(j => j.CreatedAtUtc).FirstOrDefault()?.Headline;
        var nextOpen = task.WorkItems.Where(w => !w.IsDone).OrderBy(w => w.CreatedAtUtc).FirstOrDefault()?.Text;
        var subline = !string.IsNullOrWhiteSpace(nextOpen) ? $"☐ {nextOpen}" : latest ?? string.Empty;

        var number = new Label
        {
            Text = $"#{task.TaskNumber}",
            FontFamily = "Consolas",
            FontSize = 12.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = t.AccentCyan,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1
        };

        var titleStack = new VerticalStackLayout
        {
            Spacing = 1,
            VerticalOptions = LayoutOptions.Center,
            Children =
            {
                new Label { Text = task.ShortDescription, FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = t.TextPrimary, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
            }
        };
        if (!string.IsNullOrWhiteSpace(subline))
        {
            titleStack.Children.Add(new Label { Text = subline, FontSize = 11, TextColor = t.TextMuted, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation });
        }

        var counters = new HorizontalStackLayout { Spacing = 6, VerticalOptions = LayoutOptions.Center };
        int open = report.OpenTodos + report.OpenTests;
        if (report.TotalItems > 0)
        {
            counters.Children.Add(Pill($"☐ {open}/{report.TotalItems}", open > 0 ? t.AccentViolet : t.AccentEmerald,
                string.Format(loc["LblReadiness"], open, report.FilesPendingTfs)));
        }
        if (task.ModifiedFiles.Count > 0)
        {
            var tfsColor = report.FilesPendingTfs > 0 ? t.AccentAmber : t.AccentEmerald;
            counters.Children.Add(Pill($"TFS {report.FilesCheckedIn}/{task.ModifiedFiles.Count - report.FilesExcluded}", tfsColor,
                string.Format(loc["LblTfsSummary"], report.FilesModified, report.FilesReadyForCheckIn, report.FilesCheckedIn)));
        }
        counters.Children.Add(Pill(loc.LocalizeStatus(task.Status), StatusAccent(task.Status), null));

        var date = new Label
        {
            Text = task.UpdatedAtUtc.ToLocalTime().ToString("yyyy-MM-dd"),
            FontFamily = "Consolas",
            FontSize = 11,
            TextColor = t.TextMuted,
            VerticalTextAlignment = TextAlignment.Center
        };

        var copyBtn = SvUiFactory.CreateActionButton(SvIcons.Copy, minWidth: 30);
        copyBtn.WidthRequest = 30;
        copyBtn.HeightRequest = 26;
        copyBtn.Padding = new Thickness(0);
        copyBtn.BorderWidth = 0;
        copyBtn.BackgroundColor = Colors.Transparent;
        ToolTipProperties.SetText(copyBtn, loc["DashCopyContextTip"]);
        copyBtn.Clicked += async (_, _) =>
            await Clipboard.Default.SetTextAsync(TaskHandoffService.BuildClaudeContext(task, loc.IsEn));

        var grid = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(92) },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        grid.Add(number, 0, 0);
        grid.Add(titleStack, 1, 0);
        grid.Add(counters, 2, 0);
        grid.Add(date, 3, 0);
        grid.Add(copyBtn, 4, 0);

        var row = new Border
        {
            BackgroundColor = t.ElevatedSurface,
            Stroke = t.SubtleBorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 7 },
            Padding = new Thickness(10, 6),
            Content = grid
        };

        var tap = new TapGestureRecognizer();
        tap.Tapped += async (_, _) => await _onOpenTask(task.Id);
        titleStack.GestureRecognizers.Add(tap);
        var tapNo = new TapGestureRecognizer();
        tapNo.Tapped += async (_, _) => await _onOpenTask(task.Id);
        number.GestureRecognizers.Add(tapNo);

        return row;
    }

    private static Border Pill(string text, Color color, string? tooltip)
    {
        var t = ThemeManager.Instance;
        var pill = new Border
        {
            BackgroundColor = color.WithAlpha(t.IsLight ? 0.08f : 0.14f),
            Stroke = color.WithAlpha(0.55f),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 9 },
            Padding = new Thickness(7, 1),
            VerticalOptions = LayoutOptions.Center,
            Content = new Label { Text = text, FontSize = 10.5, FontAttributes = FontAttributes.Bold, TextColor = color, MaxLines = 1 }
        };
        if (tooltip is not null) ToolTipProperties.SetText(pill, tooltip);
        return pill;
    }

    private bool MatchesFilter(TaskRecord task) => _filter switch
    {
        DashFilter.Active => IsActive(task),
        DashFilter.PendingTfs => task.Status != TaskLifecycleStatus.Archived && task.GetCompletionReport().FilesPendingTfs > 0,
        DashFilter.OpenItems => task.Status != TaskLifecycleStatus.Archived && task.GetCompletionReport().HasOpenItems,
        DashFilter.Done => task.Status is TaskLifecycleStatus.Resolved or TaskLifecycleStatus.Archived,
        _ => true
    };

    private static bool IsActive(TaskRecord task) =>
        task.Status is TaskLifecycleStatus.New or TaskLifecycleStatus.InProgress or TaskLifecycleStatus.Testing;

    private static Color StatusAccent(TaskLifecycleStatus s)
    {
        var t = ThemeManager.Instance;
        return s switch
        {
            TaskLifecycleStatus.InProgress => t.AccentCyan,
            TaskLifecycleStatus.Testing => t.AccentViolet,
            TaskLifecycleStatus.Resolved => t.AccentEmerald,
            TaskLifecycleStatus.Archived => t.TextMuted,
            _ => t.AccentAmber
        };
    }
}
