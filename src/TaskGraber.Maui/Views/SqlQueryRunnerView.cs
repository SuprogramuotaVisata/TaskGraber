using System.Diagnostics.CodeAnalysis;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Controls;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Testinių T-SQL užklausų langas su maksimaliu ploto prioritetu SQL kodui ir rezultatų lentele:
/// - Redaktoriaus aukščio slankiklis (Glaustai 1 eil. -> 230px -> 430px)
/// - Integruotas vykdymo ProgressBar indikatorius
/// - Rezultatų tankio slankiklis (Santrauka -> Lentelė -> Plytelės -> Kortelės su CSV)
/// </summary>
public sealed class SqlQueryRunnerView : ContentView
{
    private readonly ISettingsRepository _settingsRepo;
    private readonly ISqlTestRunnerService _sqlRunner;
    private readonly ISqlExecutionRepository _sqlRepo;
    private readonly ITaskRepository _taskRepo;
    private readonly Func<TaskRecord> _getActiveTask;

    private AppSettingsRecord _settings = new();
    private SqlQueryExecutionResult? _lastResult;

    private Picker _providerPicker = null!;
    private Label _connPreviewLabel = null!;
    private ProgressBar _busyProgressBar = null!;
    private Editor _sqlEditor = null!;
    private Label _executionStatusLabel = null!;

    private CollapsibleSectionCard _editorSection = null!;
    private CollapsibleSectionCard _resultsSection = null!;
    private CollapsibleSectionCard _recentSection = null!;

    private VerticalStackLayout _resultsBodyHost = null!;
    private VerticalStackLayout _recentRunsHost = null!;

    public SqlQueryRunnerView(
        ISettingsRepository settingsRepo,
        ISqlTestRunnerService sqlRunner,
        ISqlExecutionRepository sqlRepo,
        ITaskRepository taskRepo,
        Func<TaskRecord> getActiveTask)
    {
        _settingsRepo = settingsRepo;
        _sqlRunner = sqlRunner;
        _sqlRepo = sqlRepo;
        _taskRepo = taskRepo;
        _getActiveTask = getActiveTask;

        BuildLayout();

        ThemeManager.Instance.ThemeChanged += RebuildLayout;
        LocalizationManager.Instance.PropertyChanged += (_, _) => RebuildLayout();
    }

    public async Task RefreshAsync()
    {
        _settings = await _settingsRepo.LoadAsync();
        if (_providerPicker.Items.Count > (int)_settings.DefaultSqlProvider)
        {
            _providerPicker.SelectedIndex = (int)_settings.DefaultSqlProvider;
        }
        UpdateConnectionPreview();
        await LoadRecentRunsAsync();
    }

    private void RebuildLayout()
    {
        var savedSql = _sqlEditor?.Text ?? string.Empty;
        var savedProvider = _providerPicker?.SelectedIndex ?? 0;
        var edScale = _editorSection?.ScaleStep ?? 1;
        var resDensity = _resultsSection?.DensityLevel ?? ContentDensityLevel.CompactList;

        BuildLayout();

        if (_sqlEditor is not null) _sqlEditor.Text = savedSql;
        if (_providerPicker is not null && savedProvider >= 0 && savedProvider < _providerPicker.Items.Count)
        {
            _providerPicker.SelectedIndex = savedProvider;
        }
        _editorSection.ScaleStep = edScale;
        _resultsSection.DensityLevel = resDensity;

        UpdateConnectionPreview();
        RenderLastResult();
        _ = LoadRecentRunsAsync();
    }

    // Po BuildLayout() šios sekcijos visada sukurtos (kompiliatorius tai patikrina)
    [MemberNotNull(nameof(_editorSection), nameof(_resultsSection))]
    private void BuildLayout()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        _providerPicker = SvUiFactory.CreateSingleLinePicker(
            loc.GetLocalizedSqlProviders(),
            selectedIndex: (int)_settings.DefaultSqlProvider,
            minWidth: 195);
        _providerPicker.SelectedIndexChanged += (_, _) => UpdateConnectionPreview();

        _connPreviewLabel = new Label
        {
            FontFamily = "Consolas",
            FontSize = 11,
            TextColor = t.TextMuted,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.MiddleTruncation
        };

        var testConnBtn = SvUiFactory.CreateActionButton(loc["BtnTestSqlConn"], minWidth: 120);
        testConnBtn.Clicked += async (_, _) => await TestConnectionAsync();

        var runSqlBtn = SvUiFactory.CreateActionButton(loc["BtnRunSql"], primary: true, minWidth: 115);
        runSqlBtn.Clicked += async (_, _) => await ExecuteSqlAsync();

        var exportCsvBtn = SvUiFactory.CreateActionButton(loc["BtnExportCsv"], minWidth: 125);
        exportCsvBtn.Clicked += async (_, _) => await ExportCsvFileAsync();

        var linkTaskBtn = SvUiFactory.CreateActionButton(loc["BtnAttachSqlToTask"], minWidth: 145);
        linkTaskBtn.Clicked += async (_, _) => await LinkLastRunToActiveTaskAsync();

        _busyProgressBar = new ProgressBar
        {
            Progress = 0,
            HeightRequest = 3,
            IsVisible = false,
            ProgressColor = t.AccentCyan
        };

        _sqlEditor = SvUiFactory.CreateMultilineEditor(
            placeholder: loc["PhSqlScript"],
            height: 235,
            keepDarkCode: true);
        if (string.IsNullOrWhiteSpace(_sqlEditor.Text))
        {
            _sqlEditor.Text = "SELECT 1 AS StatusCode, 'TaskGraber SQL' AS ModuleName;";
        }
        _sqlEditor.TextChanged += (_, _) => _editorSection?.SetPeekText(_sqlEditor.Text);

        _executionStatusLabel = new Label
        {
            Text = string.Empty,
            FontSize = 11.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = t.AccentCyan,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation
        };

        var topToolbarGrid = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        topToolbarGrid.Add(SvUiFactory.WrapFieldBorder(_providerPicker), 0, 0);
        topToolbarGrid.Add(testConnBtn, 1, 0);
        topToolbarGrid.Add(runSqlBtn, 2, 0);
        topToolbarGrid.Add(_connPreviewLabel, 3, 0);
        topToolbarGrid.Add(exportCsvBtn, 4, 0);
        topToolbarGrid.Add(linkTaskBtn, 5, 0);

        var editorBody = new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                topToolbarGrid,
                _busyProgressBar,
                SvUiFactory.WrapFieldBorder(_sqlEditor, keepDark: true),
                _executionStatusLabel
            }
        };

        _editorSection = new CollapsibleSectionCard("SecSqlEditor", editorBody, initiallyExpanded: true);
        _editorSection.SetPeekText(_sqlEditor.Text);
        _editorSection.ScaleStepChanged += step =>
        {
            // Padidinus slankiklį į 2 padėtį — didžiulė 430px erdvė T-SQL skriptams!
            _sqlEditor.HeightRequest = step == 2 ? 430 : 235;
        };

        _resultsBodyHost = new VerticalStackLayout { Spacing = 6 };
        _resultsSection = new CollapsibleSectionCard(
            "SecSqlResults",
            _resultsBodyHost,
            initiallyExpanded: true,
            supportsViewModeToggle: true,
            initialDensity: ContentDensityLevel.CompactList);
        _resultsSection.DensityChanged += _ => RenderLastResult();

        _recentRunsHost = new VerticalStackLayout { Spacing = 5 };
        _recentSection = new CollapsibleSectionCard("SecSqlHistory", _recentRunsHost, initiallyExpanded: false);

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 10, 12, 22),
                Spacing = 0,
                Children = { _editorSection, _resultsSection, _recentSection }
            }
        };
    }

    private SqlConnectionProfile GetSelectedProfile()
    {
        var provider = _providerPicker.SelectedIndex >= 0
            ? (SqlDatabaseProviderType)_providerPicker.SelectedIndex
            : _settings.DefaultSqlProvider;
        return _settings.GetOrCreateSqlProfile(provider);
    }

    private void UpdateConnectionPreview()
    {
        var profile = GetSelectedProfile();
        var rawCs = _sqlRunner.BuildConnectionString(profile);
        var masked = string.IsNullOrWhiteSpace(profile.Password)
            ? rawCs
            : rawCs.Replace(profile.Password, "******");
        _connPreviewLabel.Text = masked;
    }

    private async Task TestConnectionAsync()
    {
        _settings = await _settingsRepo.LoadAsync();
        var profile = GetSelectedProfile();
        _busyProgressBar.IsVisible = true;
        _busyProgressBar.Progress = 0.45;
        var (ok, msg) = await _sqlRunner.TestConnectionAsync(profile);
        _busyProgressBar.Progress = 1.0;
        _busyProgressBar.IsVisible = false;

        _executionStatusLabel.TextColor = ok ? ThemeManager.Instance.AccentEmerald : ThemeManager.Instance.AccentDanger;
        _executionStatusLabel.Text = msg;
    }

    /// <summary>
    /// SQL skriptai vykdomi tiesiogiai prijungtoje DB — prieš pirmą vykdymą reikalingas rizikos patvirtinimas
    /// (išsaugomas su data, keičiamas Nustatymuose → Licencija ir sutikimai).
    /// </summary>
    private async Task<bool> EnsureSqlRiskAcknowledgedAsync()
    {
        if (_settings.SqlRiskAcknowledged) return true;

        var page = Window?.Page;
        if (page is null) return false;

        var loc = LocalizationManager.Instance;
        bool agreed = await page.DisplayAlertAsync(
            loc["MsgSqlConsentRequiredTitle"],
            TaskGraber.Domain.Legal.LegalTerms.GetSqlRiskConsentText(loc.IsEn),
            loc["BtnIAgree"],
            loc["BtnCancel"]);
        if (!agreed) return false;

        _settings.SetSqlRiskAcknowledged(true);
        await _settingsRepo.SaveAsync(_settings);
        return true;
    }

    private async Task ExecuteSqlAsync()
    {
        _settings = await _settingsRepo.LoadAsync();
        if (!await EnsureSqlRiskAcknowledgedAsync()) return;
        var profile = GetSelectedProfile();
        var activeTask = _getActiveTask();

        _busyProgressBar.IsVisible = true;
        _busyProgressBar.Progress = 0.35;
        _executionStatusLabel.TextColor = ThemeManager.Instance.AccentCyan;

        _lastResult = await _sqlRunner.ExecuteQueryAsync(
            profile,
            _sqlEditor.Text ?? string.Empty,
            activeTask.Id > 0 ? activeTask.Id : null,
            activeTask.TaskNumber);

        _busyProgressBar.Progress = 1.0;
        _busyProgressBar.IsVisible = false;

        _executionStatusLabel.TextColor = _lastResult.Succeeded
            ? ThemeManager.Instance.AccentEmerald
            : ThemeManager.Instance.AccentDanger;
        _executionStatusLabel.Text = _lastResult.Message;

        RenderLastResult();
        await LoadRecentRunsAsync();
    }

    private void RenderLastResult()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        _resultsBodyHost.Children.Clear();

        if (_lastResult is null)
        {
            _resultsSection.SetBadge(null);
            _resultsSection.SetPeekText(loc["MsgSqlEmptyHint"]);
            _resultsBodyHost.Children.Add(new Label
            {
                Text = loc["MsgSqlEmptyHint"],
                TextColor = t.TextMuted,
                FontSize = 12
            });
            return;
        }

        _resultsSection.SetBadge($"{_lastResult.RowCount} • {_lastResult.DurationMs} ms");
        _resultsSection.SetProgressRatio(_lastResult.Succeeded ? 1.0 : 1.0, _lastResult.Succeeded ? t.AccentEmerald : t.AccentDanger);
        _resultsSection.SetPeekText(_lastResult.Succeeded
            ? $"{_lastResult.RowCount} rows ({_lastResult.DurationMs} ms) • {(_lastResult.CsvContent.Split('\n').FirstOrDefault() ?? "")}"
            : _lastResult.Message);

        if (!_lastResult.Succeeded)
        {
            _resultsBodyHost.Children.Add(new Label
            {
                Text = _lastResult.Message,
                TextColor = t.AccentDanger,
                FontFamily = "Consolas",
                FontSize = 12.5
            });
            return;
        }

        var density = _resultsSection.DensityLevel;

        if (density == ContentDensityLevel.CompactList && _lastResult.Columns.Count > 0)
        {
            var tableStack = new VerticalStackLayout { Spacing = 1 };

            var headerGrid = new Grid
            {
                BackgroundColor = Color.FromArgb("#131D33"),
                Padding = new Thickness(8, 5),
                ColumnSpacing = 10
            };
            for (int c = 0; c < _lastResult.Columns.Count; c++)
            {
                headerGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                headerGrid.Add(new Label
                {
                    Text = _lastResult.Columns[c],
                    FontFamily = "Consolas",
                    FontAttributes = FontAttributes.Bold,
                    FontSize = 12,
                    TextColor = Color.FromArgb("#67E8F9"),
                    MaxLines = 1,
                    LineBreakMode = LineBreakMode.TailTruncation
                }, c, 0);
            }
            tableStack.Children.Add(headerGrid);

            foreach (var row in _lastResult.Rows.Take(250))
            {
                var rowGrid = new Grid
                {
                    BackgroundColor = Color.FromArgb("#090D16"),
                    Padding = new Thickness(8, 4),
                    ColumnSpacing = 10
                };
                for (int c = 0; c < _lastResult.Columns.Count; c++)
                {
                    rowGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(150) });
                    rowGrid.Add(new Label
                    {
                        Text = c < row.Count ? row[c] : string.Empty,
                        FontFamily = "Consolas",
                        FontSize = 11.5,
                        TextColor = Color.FromArgb("#F8FAFC"),
                        MaxLines = 1,
                        LineBreakMode = LineBreakMode.TailTruncation
                    }, c, 0);
                }
                tableStack.Children.Add(rowGrid);
            }

            _resultsBodyHost.Children.Add(new Border
            {
                BackgroundColor = t.KeepDarkBackground,
                Stroke = t.KeepDarkBorder,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 8 },
                MaximumHeightRequest = 380,
                Content = new ScrollView
                {
                    Orientation = ScrollOrientation.Both,
                    Content = tableStack
                }
            });
        }
        else if (_lastResult.Columns.Count > 0)
        {
            bool isLarge = density == ContentDensityLevel.LargePreview;
            var wrap = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };
            int rowIdx = 1;
            foreach (var row in _lastResult.Rows.Take(100))
            {
                var fieldsStack = new VerticalStackLayout { Spacing = 2 };
                fieldsStack.Children.Add(SvUiFactory.CreateTagChip($"#{rowIdx}"));
                int maxCols = isLarge ? _lastResult.Columns.Count : Math.Min(3, _lastResult.Columns.Count);
                for (int c = 0; c < maxCols; c++)
                {
                    fieldsStack.Children.Add(new Label
                    {
                        Text = $"{_lastResult.Columns[c]}: {(c < row.Count ? row[c] : "")}",
                        FontFamily = "Consolas",
                        FontSize = 11.5,
                        TextColor = t.TextPrimary,
                        MaxLines = 1,
                        LineBreakMode = LineBreakMode.TailTruncation
                    });
                }

                wrap.Children.Add(new Border
                {
                    BackgroundColor = t.ElevatedSurface,
                    Stroke = t.BorderColor,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 7 },
                    Padding = new Thickness(8, 6),
                    Margin = new Thickness(0, 0, 6, 6),
                    WidthRequest = isLarge ? 275 : 215,
                    Content = fieldsStack
                });
                rowIdx++;
            }
            _resultsBodyHost.Children.Add(wrap);
        }

        if (density == ContentDensityLevel.LargePreview && !string.IsNullOrWhiteSpace(_lastResult.CsvContent))
        {
            var csvBox = SvUiFactory.CreateMultilineEditor(height: 110, keepDarkCode: true);
            csvBox.IsReadOnly = true;
            csvBox.Text = _lastResult.CsvContent;
            _resultsBodyHost.Children.Add(SvUiFactory.CreateFieldLabel(loc["LblCsvPreview"]));
            _resultsBodyHost.Children.Add(SvUiFactory.WrapFieldBorder(csvBox, keepDark: true));
        }
    }

    private async Task ExportCsvFileAsync()
    {
        if (_lastResult is null || string.IsNullOrWhiteSpace(_lastResult.CsvContent))
        {
            return;
        }

        var outDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments), "TaskGraber", "SqlCsvResults");
        Directory.CreateDirectory(outDir);
        var csvPath = Path.Combine(outDir, $"sql_result_{DateTime.Now:yyyyMMdd_HHmmss}.csv");
        await File.WriteAllTextAsync(csvPath, _lastResult.CsvContent);
        _executionStatusLabel.Text = $"✓ {csvPath}";
        WindowsPlatformService.OpenFileDirectoryAndSelect(csvPath);
    }

    private async Task LinkLastRunToActiveTaskAsync()
    {
        var activeTask = _getActiveTask();
        if (_lastResult is null || _lastResult.PersistedRecord.Id <= 0 || activeTask.Id <= 0)
        {
            return;
        }

        _lastResult.PersistedRecord.TaskId = activeTask.Id;
        _lastResult.PersistedRecord.TaskNumber = activeTask.TaskNumber;
        await _sqlRepo.SaveExecutionAsync(_lastResult.PersistedRecord);

        if (!activeTask.SqlExecutionIds.Contains(_lastResult.PersistedRecord.Id))
        {
            activeTask.SqlExecutionIds.Add(_lastResult.PersistedRecord.Id);
            await _taskRepo.SaveAsync(activeTask);
        }

        _executionStatusLabel.Text = $"✓ #{activeTask.TaskNumber}";
    }

    private async Task LoadRecentRunsAsync()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        var runs = await _sqlRepo.GetRecentAsync(15);
        _recentSection.SetBadge($"{runs.Count}");
        _recentSection.SetPeekText(runs.FirstOrDefault()?.SqlScript);
        _recentRunsHost.Children.Clear();

        foreach (var r in runs)
        {
            var captured = r;
            var useBtn = SvUiFactory.CreateActionButton(loc["BtnLoadSql"], minWidth: 82);
            useBtn.HeightRequest = 26;
            useBtn.FontSize = 11;
            useBtn.Clicked += (_, _) => _sqlEditor.Text = captured.SqlScript;

            var cardGrid = new Grid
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
                        Text = $"[{r.ExecutedAtUtc.ToLocalTime():MM-dd HH:mm}] {r.Provider} • #{r.TaskNumber} • {r.RowCount} rows • {r.SqlScript.Replace('\n', ' ')}",
                        FontFamily = "Consolas",
                        FontSize = 11.5,
                        TextColor = t.TextPrimary,
                        VerticalTextAlignment = TextAlignment.Center,
                        MaxLines = 1,
                        LineBreakMode = LineBreakMode.TailTruncation
                    },
                    useBtn
                }
            };
            Grid.SetColumn((BindableObject)cardGrid.Children[1], 1);

            _recentRunsHost.Children.Add(new Border
            {
                BackgroundColor = t.ElevatedSurface,
                Stroke = t.SubtleBorderColor,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                Padding = new Thickness(8, 3),
                Content = cardGrid
            });
        }
    }
}
