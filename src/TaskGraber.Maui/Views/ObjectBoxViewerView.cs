using System.Diagnostics.CodeAnalysis;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Controls;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Localization;
using TaskGraber.Infrastructure.Persistence;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Vietinės „objectbox-db“ NoSQL duomenų bazės peržiūros langas su segmentine saugyklos užimtumo juosta
/// ir kompaktišku kolekcijų piliulės slankikliu (taupančiu vietą JSON ir Binary vaizdų inspektoriui).
/// </summary>
public sealed class ObjectBoxViewerView : ContentView
{
    private static readonly string[] OrderedBoxes =
    {
        ObjectBoxNoSqlStore.BoxTasks,
        ObjectBoxNoSqlStore.BoxBinaryBlobs,
        ObjectBoxNoSqlStore.BoxAiChats,
        ObjectBoxNoSqlStore.BoxSqlRuns,
        ObjectBoxNoSqlStore.BoxHistory,
        ObjectBoxNoSqlStore.BoxSettings
    };

    private readonly IObjectBoxDatabaseInspector _inspector;
    private readonly IBinaryAttachmentRepository _blobRepo;

    private string _selectedBox = ObjectBoxNoSqlStore.BoxTasks;
    private ObjectBoxDatabaseSummary? _summary;
    private IReadOnlyList<ObjectBoxRecordPreview> _records = Array.Empty<ObjectBoxRecordPreview>();

    private Label _dbPathInfoLabel = null!;
    private SegmentedProgressStrip _storageBar = null!;
    private SegmentedPillSlider _boxSelectorPill = null!;
    private AppSearchBox _searchBox = null!;
    private CollapsibleSectionCard _recordsSection = null!;
    private VerticalStackLayout _recordsHost = null!;
    private Editor _jsonInspectorEditor = null!;
    private Border _binaryImagePreviewBorder = null!;
    private Image _binaryPreviewImage = null!;

    public ObjectBoxViewerView(
        IObjectBoxDatabaseInspector inspector,
        IBinaryAttachmentRepository blobRepo)
    {
        _inspector = inspector;
        _blobRepo = blobRepo;

        BuildLayout();

        ThemeManager.Instance.ThemeChanged += RebuildLayout;
        LocalizationManager.Instance.PropertyChanged += (_, _) => RebuildLayout();
    }

    public async Task RefreshAsync()
    {
        _summary = await _inspector.GetSummaryAsync();
        RenderSummaryHeader();
        await LoadBoxRecordsAsync();
    }

    private void RebuildLayout()
    {
        var q = _searchBox?.Text ?? string.Empty;
        var rDensity = _recordsSection?.DensityLevel ?? ContentDensityLevel.CompactList;
        BuildLayout();
        if (_searchBox is not null) _searchBox.Text = q;
        _recordsSection.DensityLevel = rDensity;
        if (_summary is not null)
        {
            RenderSummaryHeader();
            RenderRecords();
        }
    }

    // Po BuildLayout() šios sekcijos visada sukurtos (kompiliatorius tai patikrina)
    [MemberNotNull(nameof(_recordsSection))]
    private void BuildLayout()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        _dbPathInfoLabel = new Label
        {
            FontFamily = "Consolas",
            FontSize = 11.5,
            TextColor = t.AccentCyan,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.MiddleTruncation
        };

        _storageBar = new SegmentedProgressStrip(height: 5);

        var refreshBtn = SvUiFactory.CreateActionButton(loc["BtnRefreshDb"], primary: true, minWidth: 105);
        refreshBtn.Clicked += async (_, _) => await RefreshAsync();

        var openFolderBtn = SvUiFactory.CreateActionButton("📂", minWidth: 38);
        openFolderBtn.Clicked += (_, _) =>
        {
            if (_summary is not null)
                WindowsPlatformService.OpenFileDirectoryAndSelect(_summary.DatabaseFilePath);
        };

        var compactBtn = SvUiFactory.CreateActionButton(loc["BtnCompactDb"], minWidth: 110);
        compactBtn.Clicked += async (_, _) =>
        {
            await _inspector.CompactDatabaseAsync();
            await RefreshAsync();
        };

        var backupBtn = SvUiFactory.CreateActionButton(loc["BtnBackupDb"], minWidth: 130);
        backupBtn.Clicked += async (_, _) =>
        {
            var folder = await WindowsPlatformService.PickFolderAsync();
            if (!string.IsNullOrWhiteSpace(folder))
            {
                var backupPath = await _inspector.BackupDatabaseAsync(folder);
                WindowsPlatformService.OpenFileDirectoryAndSelect(backupPath);
            }
        };

        _boxSelectorPill = new SegmentedPillSlider(
            new[] { "Tasks", "Blobs", "Chats", "SQL", "Audit", "Cfg" },
            Array.IndexOf(OrderedBoxes, _selectedBox));
        _boxSelectorPill.SelectedIndexChanged += async idx =>
        {
            _selectedBox = OrderedBoxes[Math.Clamp(idx, 0, OrderedBoxes.Length - 1)];
            await LoadBoxRecordsAsync();
        };

        var topBar = new Border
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
                    new FlexLayout
                    {
                        Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                        JustifyContent = Microsoft.Maui.Layouts.FlexJustify.SpaceBetween,
                        AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center,
                        Children =
                        {
                            _boxSelectorPill,
                            new HorizontalStackLayout
                            {
                                Spacing = 6,
                                Children = { refreshBtn, openFolderBtn, compactBtn, backupBtn }
                            }
                        }
                    },
                    new Grid
                    {
                        ColumnSpacing = 10,
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Auto },
                            new ColumnDefinition { Width = GridLength.Star }
                        },
                        Children = { _dbPathInfoLabel, _storageBar }
                    }
                }
            }
        };
        Grid.SetColumn((BindableObject)((Grid)((VerticalStackLayout)topBar.Content).Children[1]).Children[1], 1);

        _searchBox = new AppSearchBox(loc["PhDbSearch"], minWidth: 240);
        _searchBox.TextChanged += async (_, _) => await LoadBoxRecordsAsync();
        _searchBox.SearchSubmitted += async (_, _) => await LoadBoxRecordsAsync();

        _recordsHost = new VerticalStackLayout { Spacing = 5 };
        _jsonInspectorEditor = SvUiFactory.CreateMultilineEditor(height: 360, keepDarkCode: true);
        _jsonInspectorEditor.IsReadOnly = true;

        _binaryPreviewImage = new Image
        {
            HeightRequest = 200,
            Aspect = Aspect.AspectFit
        };
        _binaryImagePreviewBorder = new Border
        {
            IsVisible = false,
            BackgroundColor = t.KeepDarkBackground,
            Stroke = t.AccentCyan,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(6),
            Content = _binaryPreviewImage
        };

        var recordsAndInspector = new Grid
        {
            ColumnSpacing = 12,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(0.52, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(0.48, GridUnitType.Star) }
            }
        };
        recordsAndInspector.Add(new VerticalStackLayout
        {
            Spacing = 6,
            Children = { _searchBox, _recordsHost }
        }, 0, 0);
        recordsAndInspector.Add(new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                SvUiFactory.CreateFieldLabel(loc["LblDbInspector"]),
                _binaryImagePreviewBorder,
                SvUiFactory.WrapFieldBorder(_jsonInspectorEditor, keepDark: true)
            }
        }, 1, 0);

        _recordsSection = new CollapsibleSectionCard(
            "SecDbRecords",
            recordsAndInspector,
            initiallyExpanded: true,
            supportsViewModeToggle: true,
            initialDensity: ContentDensityLevel.CompactList);
        _recordsSection.DensityChanged += _ => RenderRecords();

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 10, 12, 22),
                Spacing = 0,
                Children = { topBar, _recordsSection }
            }
        };
    }

    private void RenderSummaryHeader()
    {
        if (_summary is null) return;
        var t = ThemeManager.Instance;

        _dbPathInfoLabel.Text = $"{_summary.DatabaseFilePath} ({_summary.FileSizeBytes / 1024.0:F1} KB)";

        var labels = OrderedBoxes.Select(boxName =>
        {
            var found = _summary.Boxes.FirstOrDefault(b => b.BoxName == boxName);
            var shortLabel = boxName.Replace("_box", "").Replace("history_events", "audit").Replace("binary_blobs", "blobs");
            return $"{shortLabel} ({found?.Count ?? 0})";
        });
        _boxSelectorPill.UpdateOptions(labels, Math.Max(0, Array.IndexOf(OrderedBoxes, _selectedBox)));

        var palette = new[] { t.AccentCyan, t.AccentViolet, t.AccentEmerald, t.AccentAmber, Color.FromArgb("#38BDF8"), t.TextMuted };
        var segs = _summary.Boxes
            .Select((b, idx) => ((double)Math.Max(128, b.ApproxPayloadBytes), palette[idx % palette.Length]))
            .ToArray();
        _storageBar.SetSegments(segs);
    }

    private async Task LoadBoxRecordsAsync()
    {
        _records = await _inspector.BrowseBoxAsync(_selectedBox, _searchBox.Text);
        _recordsSection.SetBadge($"{_records.Count}");
        _recordsSection.SetPeekText(_records.FirstOrDefault()?.PrimaryTitle);
        RenderRecords();
    }

    private void RenderRecords()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;
        _recordsHost.Children.Clear();

        if (_records.Count == 0)
        {
            _recordsHost.Children.Add(new Label
            {
                Text = loc["MsgNoBoxRecords"],
                TextColor = t.TextMuted,
                FontSize = 12
            });
            return;
        }

        bool isCompact = _recordsSection.DensityLevel == ContentDensityLevel.CompactList;

        foreach (var rec in _records)
        {
            var captured = rec;
            var inspectBtn = SvUiFactory.CreateActionButton("🔍", primary: true, minWidth: 34);
            inspectBtn.HeightRequest = 26;
            inspectBtn.Padding = new Thickness(4, 0);
            inspectBtn.Clicked += async (_, _) => await InspectRecordAsync(captured);

            var openBlobBtn = SvUiFactory.CreateActionButton("👁", minWidth: 34);
            openBlobBtn.HeightRequest = 26;
            openBlobBtn.Padding = new Thickness(4, 0);
            openBlobBtn.IsVisible = rec.HasBinaryPayload;
            openBlobBtn.Clicked += async (_, _) => await BinaryPreviewWindowPage.OpenBlobAsync(captured.EntityId, _blobRepo);

            var delBtn = SvUiFactory.CreateActionButton("✕", danger: true, minWidth: 28);
            delBtn.HeightRequest = 26;
            delBtn.Padding = new Thickness(4, 0);
            delBtn.IsVisible = _selectedBox != ObjectBoxNoSqlStore.BoxSettings;
            delBtn.Clicked += async (_, _) =>
            {
                await _inspector.DeleteRecordAsync(_selectedBox, captured.EntityId);
                await RefreshAsync();
            };

            var cardGrid = new Grid
            {
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                ColumnSpacing = 6
            };

            if (isCompact)
            {
                cardGrid.Add(new Label
                {
                    Text = $"{rec.PrimaryTitle}  •  {rec.SecondarySummary}",
                    FontSize = 12,
                    TextColor = t.TextPrimary,
                    VerticalTextAlignment = TextAlignment.Center,
                    MaxLines = 1,
                    LineBreakMode = LineBreakMode.TailTruncation
                }, 0, 0);
            }
            else
            {
                cardGrid.Add(new VerticalStackLayout
                {
                    Spacing = 2,
                    Children =
                    {
                        new Label { Text = rec.PrimaryTitle, FontAttributes = FontAttributes.Bold, FontSize = 12.5, TextColor = t.TextPrimary, MaxLines = 1, LineBreakMode = LineBreakMode.TailTruncation },
                        new Label { Text = rec.SecondarySummary, FontFamily = "Consolas", FontSize = 11, TextColor = t.TextMuted, MaxLines = 2, LineBreakMode = LineBreakMode.TailTruncation }
                    }
                }, 0, 0);
            }

            cardGrid.Add(new HorizontalStackLayout
            {
                Spacing = 4,
                VerticalOptions = LayoutOptions.Center,
                Children = { inspectBtn, openBlobBtn, delBtn }
            }, 1, 0);

            _recordsHost.Children.Add(new Border
            {
                BackgroundColor = t.ElevatedSurface,
                Stroke = t.SubtleBorderColor,
                StrokeThickness = 1,
                StrokeShape = new RoundRectangle { CornerRadius = 6 },
                Padding = new Thickness(8, isCompact ? 3 : 6),
                Content = cardGrid
            });
        }
    }

    private async Task InspectRecordAsync(ObjectBoxRecordPreview rec)
    {
        _jsonInspectorEditor.Text = rec.JsonDocument;
        if (rec.HasBinaryPayload && rec.IsImageBinary)
        {
            var bytes = await _inspector.GetRawBinaryPreviewAsync(rec.EntityId);
            if (bytes is { Length: > 0 })
            {
                _binaryPreviewImage.Source = ImageSource.FromStream(() => new MemoryStream(bytes));
                _binaryImagePreviewBorder.IsVisible = true;
                return;
            }
        }
        _binaryImagePreviewBorder.IsVisible = false;
    }
}
