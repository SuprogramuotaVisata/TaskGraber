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
/// Užduočių registracijos ir vykdymo langas pagal „Got it“ / „Mark it“ ir Windows Explorer tankio principus:
/// - Kelių padėčių slankikliai kiekvienoje sekcijoje (Santrauka -> Sąrašas -> Plytelės -> Kortelės)
/// - Integruota užduoties užpildymo ir būsenos progreso juosta + Diff pokyčių proporcijų juostos
/// - Kompaktiška vienos eilutės buferio/failų įrankių juosta, taupanti vietą vykdymo eigai ir aprašymams
/// </summary>
public sealed partial class TaskRegistrationView : ContentView
{
    private readonly ITaskRepository _taskRepo;
    private readonly IBinaryAttachmentRepository _blobRepo;
    private readonly ISettingsRepository _settingsRepo;
    private readonly IAiChatRepository _chatRepo;
    private readonly IDiffService _diffService;
    private readonly IAiAgentClientService _aiClient;
    private readonly IMarkdownTaskExporter _mdExporter;
    private readonly TaskWorkspaceService _workspaceService;

    private TaskRecord _currentTask = new();
    private List<TaskRecord> _allTasks = new();
    private readonly Dictionary<long, byte[]> _thumbnailCache = new();

    private Picker _taskQuickPicker = null!;
    private Entry _taskNumberEntry = null!;
    private LifecycleStepBar _statusSlider = null!;
    private SegmentedPillSlider _priorityPill = null!;
    private Entry _tagsEntry = null!;
    private Entry _shortDescEntry = null!;
    private Editor _problemGoalEditor = null!;
    private Editor _executionFlowEditor = null!;
    private Editor _fixedSummaryEditor = null!;
    private Editor _remainingSummaryEditor = null!;

    private Entry _manualProjectEntry = null!;
    private Entry _manualFilePathEntry = null!;
    private Picker _attachmentFilterPicker = null!;
    private Label _statusBannerLabel = null!;
    private Label _completionPercentLabel = null!;
    private SegmentedProgressStrip _taskCompletionBar = null!;

    private CollapsibleSectionCard _identitySection = null!;
    private CollapsibleSectionCard _problemSection = null!;
    private CollapsibleSectionCard _filesSection = null!;
    private CollapsibleSectionCard _attachmentsSection = null!;
    private CollapsibleSectionCard _executionSection = null!;

    private VerticalStackLayout _filesListHost = null!;
    private VerticalStackLayout _attachmentsListHost = null!;

    // TFS būsena, kontrolinis sąrašas ir sesijų žurnalas
    private Label _readinessLabel = null!;
    private Label _tfsSummaryLabel = null!;
    private CollapsibleSectionCard _checklistSection = null!;
    private VerticalStackLayout _workItemsHost = null!;
    private VerticalStackLayout _journalHost = null!;
    private Entry _workItemEntry = null!;
    private SegmentedPillSlider _workKindPill = null!;
    private Editor _journalEditor = null!;
    private Picker _journalKindPicker = null!;
    private bool _showAllJournal;

    private bool _suppressQuickPickerEvent;

    public TaskRegistrationView(
        ITaskRepository taskRepo,
        IBinaryAttachmentRepository blobRepo,
        ISettingsRepository settingsRepo,
        IAiChatRepository chatRepo,
        IDiffService diffService,
        IAiAgentClientService aiClient,
        IMarkdownTaskExporter mdExporter,
        TaskWorkspaceService workspaceService)
    {
        _taskRepo = taskRepo;
        _blobRepo = blobRepo;
        _settingsRepo = settingsRepo;
        _chatRepo = chatRepo;
        _diffService = diffService;
        _aiClient = aiClient;
        _mdExporter = mdExporter;
        _workspaceService = workspaceService;

        BuildLayout();

        ThemeManager.Instance.ThemeChanged += RebuildPreservingFormState;
        LocalizationManager.Instance.PropertyChanged += (_, _) => RebuildPreservingFormState();
    }

    public TaskRecord CurrentTask => _currentTask;

    public async Task InitializeAsync()
    {
        var settings = await _settingsRepo.LoadAsync();
        var defaultDensity = settings.DefaultGroupViewMode == GroupViewMode.Table
            ? ContentDensityLevel.CompactList
            : ContentDensityLevel.MediumTiles;

        _filesSection.DensityLevel = defaultDensity;
        _attachmentsSection.DensityLevel = defaultDensity;

        _allTasks = (await _taskRepo.GetAllAsync()).ToList();
        if (_allTasks.Count > 0)
        {
            await LoadTaskIntoFormAsync(_allTasks[0]);
        }
        else
        {
            await StartNewTaskAsync();
        }
    }

    public async Task LoadTaskByIdAsync(long taskId)
    {
        var found = await _taskRepo.GetByIdAsync(taskId);
        if (found is not null)
        {
            _allTasks = (await _taskRepo.GetAllAsync()).ToList();
            await LoadTaskIntoFormAsync(found);
        }
    }

    public async Task HandleClipboardPasteShortcutAsync() => await PasteFromClipboardAsync();

    private void RebuildPreservingFormState()
    {
        SyncFormToModel();
        var savedTask = _currentTask;
        var fDensity = _filesSection?.DensityLevel ?? ContentDensityLevel.MediumTiles;
        var aDensity = _attachmentsSection?.DensityLevel ?? ContentDensityLevel.MediumTiles;
        var pStep = _problemSection?.ScaleStep ?? 1;
        var eStep = _executionSection?.ScaleStep ?? 1;

        BuildLayout();

        _filesSection.DensityLevel = fDensity;
        _attachmentsSection.DensityLevel = aDensity;
        _problemSection.ScaleStep = pStep;
        _executionSection.ScaleStep = eStep;

        PopulateFormFromModel(savedTask);
        RefreshQuickSwitcherItems();
        RenderModifiedFilesList();
        RenderAttachmentsList();
        RenderChecklistAndJournal();
        RefreshAllPeeksAndProgress();
    }

    // Po BuildLayout() šios sekcijos visada sukurtos (kompiliatorius tai patikrina)
    [MemberNotNull(nameof(_filesSection), nameof(_attachmentsSection), nameof(_problemSection), nameof(_executionSection), nameof(_checklistSection))]
    private void BuildLayout()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        // 0. Kompaktiška viršutinė valdymo ir progreso juosta
        _taskQuickPicker = SvUiFactory.CreateSingleLinePicker(Array.Empty<string>(), -1, minWidth: 210, titlePlaceholder: loc["PhQuickTaskSelect"]);
        _taskQuickPicker.WidthRequest = 280;
        _taskQuickPicker.SelectedIndexChanged += async (_, _) =>
        {
            if (_suppressQuickPickerEvent || _taskQuickPicker.SelectedIndex < 0 || _taskQuickPicker.SelectedIndex >= _allTasks.Count)
            {
                return;
            }
            await LoadTaskIntoFormAsync(_allTasks[_taskQuickPicker.SelectedIndex]);
        };

        var newTaskBtn = SvUiFactory.CreateActionButton(loc["BtnNewTask"], minWidth: 82);
        newTaskBtn.Clicked += async (_, _) => await StartNewTaskAsync();

        var saveTaskBtn = SvUiFactory.CreateActionButton(loc["BtnSaveTask"], primary: true, minWidth: 112);
        saveTaskBtn.Clicked += async (_, _) => await SaveCurrentTaskAsync();

        // Antriniai veiksmai — neutralūs kontūriniai mygtukai; vienintelis užpildytas mygtukas ekrane yra „Išsaugoti“
        var aiChatBtn = SvUiFactory.CreateActionButton(loc["BtnOpenAiChat"]);
        aiChatBtn.Clicked += async (_, _) => await OpenAiChatWindowAsync();

        var genMdBtn = SvUiFactory.CreateActionButton(loc["BtnGenerateMd"]);
        genMdBtn.Clicked += async (_, _) => await GenerateMarkdownAsync();

        // Darbo eiga su Claude per buferį: kompaktiškas kontekstas + Task_<Nr> aplankas
        var copyClaudeBtn = SvUiFactory.CreateActionButton(loc["BtnCopyClaudeContext"]);
        copyClaudeBtn.Clicked += async (_, _) => await CopyClaudeContextAsync();

        var folderBtn = SvUiFactory.CreateActionButton(loc["BtnTaskFolder"]);
        folderBtn.Clicked += async (_, _) => await OpenTaskFolderAsync();

        // Destruktyvus veiksmas — tik piktograma su paaiškinimu, raudonas kontūras
        var deleteBtn = SvUiFactory.CreateActionButton("🗑", danger: true);
        deleteBtn.WidthRequest = 34;
        deleteBtn.Padding = new Thickness(0);
        ToolTipProperties.SetText(deleteBtn, SvIcons.Split(loc["BtnDeleteTask"]).Text);
        SemanticProperties.SetDescription(deleteBtn, SvIcons.Split(loc["BtnDeleteTask"]).Text);
        deleteBtn.Clicked += async (_, _) => await DeleteCurrentTaskAsync();

        _completionPercentLabel = new Label
        {
            Text = "0%",
            FontSize = 11,
            FontFamily = "Consolas",
            FontAttributes = FontAttributes.Bold,
            TextColor = t.AccentCyan,
            VerticalTextAlignment = TextAlignment.Center
        };

        _statusBannerLabel = new Label
        {
            Text = string.Empty,
            FontSize = 11.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = t.AccentCyan,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation
        };

        _taskCompletionBar = new SegmentedProgressStrip(height: 4);

        _readinessLabel = new Label
        {
            FontSize = 11,
            TextColor = t.AccentAmber,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1
        };

        var statusAndProgressRow = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(160) }
            }
        };
        statusAndProgressRow.Add(_statusBannerLabel, 0, 0);
        statusAndProgressRow.Add(_readinessLabel, 1, 0);
        statusAndProgressRow.Add(new HorizontalStackLayout
        {
            Spacing = 4,
            Children =
            {
                new Label { Text = loc["LblCompletion"], FontSize = 11, TextColor = t.TextMuted, VerticalTextAlignment = TextAlignment.Center },
                _completionPercentLabel
            }
        }, 2, 0);
        statusAndProgressRow.Add(_taskCompletionBar, 3, 0);

        var actionToolbar = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(11, 7),
            Margin = new Thickness(0, 0, 0, 8),
            Content = new VerticalStackLayout
            {
                Spacing = 5,
                Children =
                {
                    new FlexLayout
                    {
                        Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                        JustifyContent = Microsoft.Maui.Layouts.FlexJustify.SpaceBetween,
                        AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center,
                        Children =
                        {
                            new HorizontalStackLayout
                            {
                                Spacing = 6,
                                Children =
                                {
                                    SvUiFactory.WrapFieldBorder(_taskQuickPicker),
                                    newTaskBtn,
                                    saveTaskBtn
                                }
                            },
                            new HorizontalStackLayout
                            {
                                Spacing = 6,
                                Children = { copyClaudeBtn, folderBtn, aiChatBtn, genMdBtn, deleteBtn }
                            }
                        }
                    },
                    statusAndProgressRow
                }
            }
        };

        // 1. Pagrindinė informacija — Būsena ir Prioritetas valdomi kompaktiškais slankikliais!
        _taskNumberEntry = SvUiFactory.CreateSingleLineEntry(loc["PhTaskNumber"], minWidth: 120);
        _taskNumberEntry.TextChanged += (_, _) => RefreshAllPeeksAndProgress();

        // Būsena yra eiga (Nauja → … → Archyvuota), todėl rodoma žingsnine progreso juosta, ne slankikliu
        _statusSlider = new LifecycleStepBar(
            maxStep: Enum.GetValues<TaskLifecycleStatus>().Length - 1,
            initialStep: 0,
            labelResolver: step => LocalizationManager.Instance.LocalizeStatus((TaskLifecycleStatus)step));
        _statusSlider.StepChanged += async step =>
        {
            var previous = _currentTask.Status;
            var next = (TaskLifecycleStatus)step;
            if (next == TaskLifecycleStatus.Resolved && !await ConfirmResolveAsync())
            {
                _statusSlider.CurrentStep = (int)previous;
                return;
            }
            _currentTask.Status = next;
            RefreshAllPeeksAndProgress();
        };

        _priorityPill = new SegmentedPillSlider(loc.GetLocalizedPriorities(), initialIndex: 1);
        _priorityPill.SelectedIndexChanged += idx =>
        {
            _currentTask.Priority = (TaskPriority)idx;
            RefreshAllPeeksAndProgress();
        };

        _tagsEntry = SvUiFactory.CreateSingleLineEntry(loc["PhTags"], minWidth: 160);
        _shortDescEntry = SvUiFactory.CreateSingleLineEntry(loc["PhTaskDesc"], minWidth: 260);
        _shortDescEntry.TextChanged += (_, _) => RefreshAllPeeksAndProgress();

        var idGrid = new Grid
        {
            ColumnSpacing = 10,
            RowSpacing = 7,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = new GridLength(0.75, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1.25, GridUnitType.Star) },
                new ColumnDefinition { Width = new GridLength(1.0, GridUnitType.Star) }
            },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }
            }
        };

        var statusBox = new Border
        {
            BackgroundColor = t.InputBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            HeightRequest = 34,
            Padding = new Thickness(8, 0),
            Content = _statusSlider
        };

        idGrid.Add(BuildLabeledField(loc["LblTaskNumber"], SvUiFactory.WrapFieldBorder(_taskNumberEntry)), 0, 0);
        idGrid.Add(BuildLabeledField(loc["LblStatus"], statusBox), 1, 0);
        idGrid.Add(BuildLabeledField(loc["LblPriority"], _priorityPill), 2, 0);
        idGrid.Add(BuildLabeledField(loc["LblTags"], SvUiFactory.WrapFieldBorder(_tagsEntry)), 3, 0);

        var descField = BuildLabeledField(loc["LblTaskDesc"], SvUiFactory.WrapFieldBorder(_shortDescEntry));
        idGrid.Add(descField, 0, 1);
        Grid.SetColumnSpan(descField, 4);

        _identitySection = new CollapsibleSectionCard("SecTaskIdentity", idGrid, initiallyExpanded: true);
        _identitySection.ScaleStepChanged += step =>
        {
            descField.IsVisible = step >= 1;
        };

        // 2. Problema ir tikslas (slankiklis keičia aukštį: 0=Peek 1 eil., 1=82px, 2=220px)
        _problemGoalEditor = SvUiFactory.CreateMultilineEditor(loc["PhProblemGoal"], height: 82);
        _problemGoalEditor.TextChanged += (_, _) => RefreshAllPeeksAndProgress();
        _problemSection = new CollapsibleSectionCard(
            "SecProblemGoal",
            SvUiFactory.WrapFieldBorder(_problemGoalEditor),
            initiallyExpanded: true);
        _problemSection.ScaleStepChanged += step =>
        {
            _problemGoalEditor.HeightRequest = step == 2 ? 220 : 82;
            RefreshAllPeeksAndProgress();
        };

        // 3. Koreguojami failai (4 padėčių slankiklis: 0=Santrauka, 1=Sąrašas, 2=Plytelės, 3=Kortelės)
        var pickModifiedBtn = SvUiFactory.CreateActionButton(loc["BtnAddModifiedFiles"], primary: true, minWidth: 135);
        pickModifiedBtn.Clicked += async (_, _) => await PickAndAddModifiedFilesAsync();

        _manualProjectEntry = SvUiFactory.CreateSingleLineEntry(loc["PhManualProject"], minWidth: 140);
        _manualFilePathEntry = SvUiFactory.CreateSingleLineEntry(loc["PhManualFilePath"], minWidth: 240);
        var addManualFileBtn = SvUiFactory.CreateActionButton("+", minWidth: 38);
        addManualFileBtn.Clicked += async (_, _) => await AddManualModifiedFileAsync();

        var addFileToolbar = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = new GridLength(0.32, GridUnitType.Star) },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        addFileToolbar.Add(pickModifiedBtn, 0, 0);
        addFileToolbar.Add(SvUiFactory.WrapFieldBorder(_manualProjectEntry), 1, 0);
        addFileToolbar.Add(SvUiFactory.WrapFieldBorder(_manualFilePathEntry), 2, 0);
        addFileToolbar.Add(addManualFileBtn, 3, 0);

        _tfsSummaryLabel = new Label
        {
            FontSize = 11.5,
            TextColor = t.TextSecondary,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation
        };
        var copyTfsBtn = SvUiFactory.CreateActionButton(loc["BtnCopyTfsList"]);
        copyTfsBtn.Clicked += async (_, _) => await CopyTfsListAsync();
        var markCheckedInBtn = SvUiFactory.CreateActionButton(loc["BtnMarkCheckedIn"]);
        markCheckedInBtn.Clicked += async (_, _) => await MarkPendingFilesCheckedInAsync();

        var tfsRow = new Grid
        {
            ColumnSpacing = 6,
            Margin = new Thickness(0, 6, 0, 0),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        tfsRow.Add(_tfsSummaryLabel, 0, 0);
        tfsRow.Add(copyTfsBtn, 1, 0);
        tfsRow.Add(markCheckedInBtn, 2, 0);

        _filesListHost = new VerticalStackLayout { Spacing = 5, Margin = new Thickness(0, 6, 0, 0) };
        var filesBody = new VerticalStackLayout
        {
            Spacing = 4,
            Children = { addFileToolbar, tfsRow, _filesListHost }
        };

        _filesSection = new CollapsibleSectionCard(
            "SecModifiedFiles",
            filesBody,
            initiallyExpanded: true,
            supportsViewModeToggle: true,
            initialDensity: ContentDensityLevel.CompactList);
        _filesSection.DensityChanged += _ => RenderModifiedFilesList();

        // 4. Vaizdai ir priedai — vienoje glaustoje eilėje buferio zona + filtro slankiklis/parinkiklis + "+" mygtukas!
        var pasteBtn = SvUiFactory.CreateActionButton(loc["BtnPasteClipboard"]);
        pasteBtn.Clicked += async (_, _) => await PasteFromClipboardAsync();

        _attachmentFilterPicker = SvUiFactory.CreateSingleLinePicker(
            new[]
            {
                loc["Filter1All"],
                loc["Filter2Md"],
                loc["Filter3Img"],
                loc["Filter4Pdf"]
            },
            selectedIndex: 0,
            minWidth: 210);

        var plusAttachBtn = SvUiFactory.CreateActionButton(loc["BtnAttachPlus"], primary: true, minWidth: 105);
        plusAttachBtn.Clicked += async (_, _) => await PickAndAttachFilesAsync();

        var compactAttachBar = new Border
        {
            BackgroundColor = t.ElevatedSurface,
            Stroke = t.AccentCyan,
            StrokeThickness = 1,
            StrokeDashArray = new DoubleCollection { 4, 3 },
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(10, 6),
            Content = new Grid
            {
                ColumnSpacing = 8,
                ColumnDefinitions =
                {
                    new ColumnDefinition { Width = GridLength.Star },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Auto },
                    new ColumnDefinition { Width = GridLength.Auto }
                },
                Children =
                {
                    new Label
                    {
                        Text = $"{loc["ClipboardDropTitle"]} — {loc["ClipboardDropHint"]}",
                        FontSize = 11.5,
                        TextColor = t.TextSecondary,
                        VerticalTextAlignment = TextAlignment.Center,
                        MaxLines = 1,
                        LineBreakMode = LineBreakMode.TailTruncation
                    },
                    pasteBtn,
                    SvUiFactory.WrapFieldBorder(_attachmentFilterPicker),
                    plusAttachBtn
                }
            }
        };
        var attachBarGrid = (Grid)compactAttachBar.Content;
        Grid.SetColumn((BindableObject)attachBarGrid.Children[1], 1);
        Grid.SetColumn((BindableObject)attachBarGrid.Children[2], 2);
        Grid.SetColumn((BindableObject)attachBarGrid.Children[3], 3);

        var tapPaste = new TapGestureRecognizer();
        tapPaste.Tapped += async (_, _) => await PasteFromClipboardAsync();
        ((Label)attachBarGrid.Children[0]).GestureRecognizers.Add(tapPaste);

        _attachmentsListHost = new VerticalStackLayout { Spacing = 6, Margin = new Thickness(0, 6, 0, 0) };
        var attachmentsBody = new VerticalStackLayout
        {
            Spacing = 4,
            Children = { compactAttachBar, _attachmentsListHost }
        };

        _attachmentsSection = new CollapsibleSectionCard(
            "SecAttachments",
            attachmentsBody,
            initiallyExpanded: true,
            supportsViewModeToggle: true,
            initialDensity: ContentDensityLevel.MediumTiles);
        _attachmentsSection.DensityChanged += _ => RenderAttachmentsList();

        // 5. Vykdymo eiga, atlikti ir likę darbai (slankiklis didina vykdymo eigos erdvę iki 260px!)
        _executionFlowEditor = SvUiFactory.CreateMultilineEditor(loc["PhExecutionContext"], height: 110);
        _executionFlowEditor.TextChanged += (_, _) => RefreshAllPeeksAndProgress();
        _fixedSummaryEditor = SvUiFactory.CreateMultilineEditor(loc["PhFixedSummary"], height: 80);
        _fixedSummaryEditor.TextChanged += (_, _) => RefreshAllPeeksAndProgress();
        _remainingSummaryEditor = SvUiFactory.CreateMultilineEditor(loc["PhRemainingSummary"], height: 80);
        _remainingSummaryEditor.TextChanged += (_, _) => RefreshAllPeeksAndProgress();

        var bottomTwoCols = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };
        bottomTwoCols.Add(BuildLabeledField(loc["LblFixedSummary"], SvUiFactory.WrapFieldBorder(_fixedSummaryEditor)), 0, 0);
        bottomTwoCols.Add(BuildLabeledField(loc["LblRemainingSummary"], SvUiFactory.WrapFieldBorder(_remainingSummaryEditor)), 1, 0);

        var execStack = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                BuildLabeledField(loc["LblExecutionContext"], SvUiFactory.WrapFieldBorder(_executionFlowEditor)),
                bottomTwoCols
            }
        };
        _executionSection = new CollapsibleSectionCard("SecExecutionFlow", execStack, initiallyExpanded: true);
        _executionSection.ScaleStepChanged += step =>
        {
            _executionFlowEditor.HeightRequest = step == 2 ? 260 : 110;
            _fixedSummaryEditor.HeightRequest = step == 2 ? 150 : 80;
            _remainingSummaryEditor.HeightRequest = step == 2 ? 150 : 80;
            RefreshAllPeeksAndProgress();
        };

        _checklistSection = BuildChecklistAndJournalSection();

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 10, 12, 22),
                Spacing = 0,
                Children =
                {
                    actionToolbar,
                    _identitySection,
                    _problemSection,
                    _checklistSection,
                    _filesSection,
                    _attachmentsSection,
                    _executionSection
                }
            }
        };
    }

    private static View BuildLabeledField(string labelText, View inputControl) =>
        new VerticalStackLayout
        {
            Spacing = 1,
            Children =
            {
                SvUiFactory.CreateFieldLabel(labelText),
                inputControl
            }
        };

    private void RefreshAllPeeksAndProgress()
    {
        var t = ThemeManager.Instance;
        _identitySection?.SetPeekText($"#{_taskNumberEntry?.Text} • {_shortDescEntry?.Text}");
        _problemSection?.SetPeekText(_problemGoalEditor?.Text);
        _executionSection?.SetPeekText(_executionFlowEditor?.Text);

        // Apskaičiuojame realų užduoties paruošimo ir užbaigimo progresą (0..1)
        int points = 0;
        if (!string.IsNullOrWhiteSpace(_taskNumberEntry?.Text)) points++;
        if (!string.IsNullOrWhiteSpace(_shortDescEntry?.Text)) points++;
        if (!string.IsNullOrWhiteSpace(_problemGoalEditor?.Text)) points++;
        if (_currentTask.ModifiedFiles.Count > 0 || _currentTask.Attachments.Count > 0) points++;
        if (!string.IsNullOrWhiteSpace(_executionFlowEditor?.Text)) points++;
        if (!string.IsNullOrWhiteSpace(_fixedSummaryEditor?.Text)) points++;

        double ratio = _currentTask.Status == TaskLifecycleStatus.Resolved
            ? 1.0
            : Math.Clamp(points / 6.0, 0.05, 0.95);

        _taskCompletionBar?.SetCompletionRatio(ratio);
        if (_completionPercentLabel is not null)
        {
            _completionPercentLabel.Text = $"{(int)Math.Round(ratio * 100)}%";
        }

        UpdateReadinessIndicators();

        // Vykdymo eigos santykio juosta (Atlikti darbai vs Likę darbai)
        int fixedLines = CountLines(_fixedSummaryEditor?.Text);
        int remLines = CountLines(_remainingSummaryEditor?.Text);
        if (fixedLines + remLines > 0)
        {
            _executionSection?.SetProgressSegments(
                (fixedLines, t.AccentEmerald),
                (remLines, t.AccentAmber));
        }
        else
        {
            _executionSection?.SetProgressRatio(null);
        }
    }

    private static int CountLines(string? s) =>
        string.IsNullOrWhiteSpace(s)
            ? 0
            : s.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Length;

    private async Task StartNewTaskAsync()
    {
        var suggestedNo = await _taskRepo.SuggestNextTaskNumberAsync();
        _currentTask = new TaskRecord
        {
            TaskNumber = suggestedNo,
            Status = TaskLifecycleStatus.New,
            Priority = TaskPriority.Medium
        };
        _thumbnailCache.Clear();
        _showAllJournal = false;
        PopulateFormFromModel(_currentTask);
        RefreshQuickSwitcherItems();
        RenderModifiedFilesList();
        RenderAttachmentsList();
        RenderChecklistAndJournal();
        RefreshAllPeeksAndProgress();
        SetStatus($"#{suggestedNo}");
    }

    private async Task LoadTaskIntoFormAsync(TaskRecord task)
    {
        _currentTask = task;
        _thumbnailCache.Clear();

        if (_currentTask.Id > 0)
        {
            var blobs = await _blobRepo.GetBlobsForTaskAsync(_currentTask.Id);
            foreach (var b in blobs.Where(x => x.IsImage && x.BinaryData.Length > 0))
            {
                _thumbnailCache[b.Id] = b.BinaryData;
            }
        }

        _showAllJournal = false;
        PopulateFormFromModel(_currentTask);
        RefreshQuickSwitcherItems();
        RenderModifiedFilesList();
        RenderAttachmentsList();
        RenderChecklistAndJournal();
        RefreshAllPeeksAndProgress();
        SetStatus($"✓ #{_currentTask.TaskNumber} — {_currentTask.ShortDescription}");
    }

    private void PopulateFormFromModel(TaskRecord task)
    {
        _taskNumberEntry.Text = task.TaskNumber;
        _statusSlider.CurrentStep = (int)task.Status;
        _priorityPill.SelectedIndex = (int)task.Priority;
        _tagsEntry.Text = string.Join(", ", task.Tags);
        _shortDescEntry.Text = task.ShortDescription;
        _problemGoalEditor.Text = task.ProblemOrGoalDescription;
        _executionFlowEditor.Text = task.ExecutionContextAndFlow;
        _fixedSummaryEditor.Text = task.FixedSummary;
        _remainingSummaryEditor.Text = task.RemainingWorkSummary;
    }

    private void SyncFormToModel()
    {
        if (_taskNumberEntry is null) return;
        _currentTask.TaskNumber = (_taskNumberEntry.Text ?? string.Empty).Trim();
        _currentTask.Status = (TaskLifecycleStatus)_statusSlider.CurrentStep;
        _currentTask.Priority = (TaskPriority)_priorityPill.SelectedIndex;
        _currentTask.Tags = (_tagsEntry.Text ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(x => x.TrimStart('#'))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
        _currentTask.ShortDescription = (_shortDescEntry.Text ?? string.Empty).Trim();
        _currentTask.ProblemOrGoalDescription = _problemGoalEditor.Text ?? string.Empty;
        _currentTask.ExecutionContextAndFlow = _executionFlowEditor.Text ?? string.Empty;
        _currentTask.FixedSummary = _fixedSummaryEditor.Text ?? string.Empty;
        _currentTask.RemainingWorkSummary = _remainingSummaryEditor.Text ?? string.Empty;
    }

    private void RefreshQuickSwitcherItems()
    {
        _suppressQuickPickerEvent = true;
        try
        {
            _taskQuickPicker.Items.Clear();
            int selectedIdx = -1;
            for (int i = 0; i < _allTasks.Count; i++)
            {
                var item = _allTasks[i];
                _taskQuickPicker.Items.Add($"#{item.TaskNumber} — {item.ShortDescription}");
                if (item.Id == _currentTask.Id && item.Id > 0)
                {
                    selectedIdx = i;
                }
            }
            _taskQuickPicker.SelectedIndex = selectedIdx;
        }
        finally
        {
            _suppressQuickPickerEvent = false;
        }
    }

    private async Task<bool> SaveCurrentTaskAsync()
    {
        try
        {
            SyncFormToModel();
            if (string.IsNullOrWhiteSpace(_currentTask.ShortDescription))
            {
                _currentTask.ShortDescription = $"Task {_currentTask.TaskNumber}";
                _shortDescEntry.Text = _currentTask.ShortDescription;
            }

            _currentTask = await _taskRepo.SaveAsync(_currentTask);
            _allTasks = (await _taskRepo.GetAllAsync()).ToList();
            RefreshQuickSwitcherItems();
            RefreshAllPeeksAndProgress();

            SetStatus(LocalizationManager.Instance.IsEn
                ? $"✓ Saved #{_currentTask.TaskNumber}"
                : $"✓ Išsaugota Nr. {_currentTask.TaskNumber}");
            return true;
        }
        catch (Exception ex)
        {
            SetStatus($"⚠ {ex.Message}", isError: true);
            return false;
        }
    }

    private async Task DeleteCurrentTaskAsync()
    {
        if (_currentTask.Id <= 0)
        {
            await StartNewTaskAsync();
            return;
        }

        await _taskRepo.DeleteAsync(_currentTask.Id);
        _allTasks = (await _taskRepo.GetAllAsync()).ToList();
        if (_allTasks.Count > 0)
        {
            await LoadTaskIntoFormAsync(_allTasks[0]);
        }
        else
        {
            await StartNewTaskAsync();
        }
    }

    private async Task PickAndAddModifiedFilesAsync()
    {
        var paths = await WindowsPlatformService.PickMultipleFilesWithTemplateAsync(AttachmentFilterPreset.AllFiles);
        if (paths.Count == 0)
        {
            return;
        }

        foreach (var path in paths)
        {
            if (_currentTask.ModifiedFiles.Any(f => string.Equals(f.FilePath, path, StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }
            var entry = await _workspaceService.CreateModifiedFileEntryAsync(path, _manualProjectEntry.Text);
            _currentTask.ModifiedFiles.Add(entry);
        }

        RenderModifiedFilesList();
        RefreshAllPeeksAndProgress();
        SetStatus(string.Format(LocalizationManager.Instance["MsgAddedFilesCount"], paths.Count));
    }

    private async Task AddManualModifiedFileAsync()
    {
        var rawPath = (_manualFilePathEntry.Text ?? string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(rawPath))
        {
            return;
        }

        var entry = await _workspaceService.CreateModifiedFileEntryAsync(rawPath, _manualProjectEntry.Text);
        _currentTask.ModifiedFiles.Add(entry);
        _manualFilePathEntry.Text = string.Empty;
        RenderModifiedFilesList();
        RefreshAllPeeksAndProgress();
    }

    private void RenderModifiedFilesList()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        _filesSection.SetBadge($"{_currentTask.ModifiedFiles.Count}");
        UpdateReadinessIndicators();
        int totalAdd = _currentTask.ModifiedFiles.Sum(f => f.AddedLines);
        int totalRem = _currentTask.ModifiedFiles.Sum(f => f.RemovedLines);
        if (totalAdd + totalRem > 0)
        {
            _filesSection.SetProgressSegments((totalAdd, t.AccentEmerald), (totalRem, t.AccentDanger));
        }
        else
        {
            _filesSection.SetProgressRatio(null);
        }

        // 0 padėtis (Santrauka): dalinė turinio peržiūra vienoje horizontalioje juostoje!
        if (_currentTask.ModifiedFiles.Count > 0)
        {
            var peekRow = new HorizontalStackLayout { Spacing = 6 };
            foreach (var mf in _currentTask.ModifiedFiles.Take(6))
            {
                peekRow.Children.Add(SvUiFactory.CreateTagChip($"{mf.FileName} ({mf.DiffSummaryBadge})"));
            }
            _filesSection.SetPeekContent(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = peekRow });
        }
        else
        {
            _filesSection.SetPeekText(loc["MsgNoModifiedFiles"]);
        }

        _filesListHost.Children.Clear();
        if (_currentTask.ModifiedFiles.Count == 0)
        {
            _filesListHost.Children.Add(new Label
            {
                Text = loc["MsgNoModifiedFiles"],
                TextColor = t.TextMuted,
                FontSize = 12,
                Margin = new Thickness(4, 2)
            });
            return;
        }

        var density = _filesSection.DensityLevel;

        if (density == ContentDensityLevel.CompactList)
        {
            foreach (var mf in _currentTask.ModifiedFiles)
            {
                var capturedMf = mf;
                var projEntry = SvUiFactory.CreateSingleLineEntry(loc["PhManualProject"], minWidth: 95);
                projEntry.Text = mf.ProjectName;
                projEntry.TextChanged += (_, e) => mf.ProjectName = e.NewTextValue ?? string.Empty;

                var pathBtn = new Button
                {
                    Text = $"📂 {mf.FilePath}",
                    FontSize = 11.5,
                    FontFamily = "Consolas",
                    BackgroundColor = Colors.Transparent,
                    TextColor = t.AccentCyan,
                    Padding = new Thickness(2, 0),
                    HeightRequest = 28,
                    HorizontalOptions = LayoutOptions.Start
                };
                pathBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileDirectoryAndSelect(capturedMf.FilePath);

                var diffStrip = new SegmentedProgressStrip(height: 4) { WidthRequest = 48, VerticalOptions = LayoutOptions.Center };
                diffStrip.SetSegments((Math.Max(1, mf.AddedLines), t.AccentEmerald), (Math.Max(mf.RemovedLines, mf.AddedLines == 0 ? 1 : 0), t.AccentDanger));

                var diffBtn = SvUiFactory.CreateActionButton($"± {mf.DiffSummaryBadge}", primary: true, minWidth: 96);
                diffBtn.HeightRequest = 28;
                diffBtn.FontSize = 11;
                diffBtn.Padding = new Thickness(8, 2);
                diffBtn.Clicked += (_, _) => DiffViewerPage.OpenInDedicatedWindow(capturedMf, _diffService, _ => RenderModifiedFilesList());

                var rmBtn = SvUiFactory.CreateActionButton("✕", danger: true, minWidth: 30);
                rmBtn.HeightRequest = 28;
                rmBtn.Padding = new Thickness(4, 2);
                rmBtn.Clicked += (_, _) =>
                {
                    _currentTask.ModifiedFiles.Remove(capturedMf);
                    RenderModifiedFilesList();
                };

                var g = new Grid
                {
                    ColumnSpacing = 8,
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = new GridLength(135) },
                        new ColumnDefinition { Width = new GridLength(155) },
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = GridLength.Auto }
                    }
                };
                g.Add(SvUiFactory.WrapFieldBorder(projEntry), 0, 0);
                g.Add(new Label
                {
                    Text = mf.FileName,
                    FontAttributes = FontAttributes.Bold,
                    FontSize = 12,
                    TextColor = t.TextPrimary,
                    VerticalTextAlignment = TextAlignment.Center,
                    MaxLines = 1,
                    LineBreakMode = LineBreakMode.TailTruncation
                }, 1, 0);
                g.Add(pathBtn, 2, 0);
                g.Add(new HorizontalStackLayout { Spacing = 5, VerticalOptions = LayoutOptions.Center, Children = { BuildTfsChip(capturedMf), diffStrip, diffBtn, rmBtn } }, 3, 0);

                _filesListHost.Children.Add(new Border
                {
                    BackgroundColor = t.ElevatedSurface,
                    Stroke = t.SubtleBorderColor,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(8, 3),
                    Content = g
                });
            }
        }
        else
        {
            bool isLarge = density == ContentDensityLevel.LargePreview;
            var wrap = new FlexLayout
            {
                Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                JustifyContent = Microsoft.Maui.Layouts.FlexJustify.Start
            };

            foreach (var mf in _currentTask.ModifiedFiles)
            {
                var capturedMf = mf;
                var diffBar = new SegmentedProgressStrip(height: 3.5);
                diffBar.SetSegments((Math.Max(1, mf.AddedLines), t.AccentEmerald), (mf.RemovedLines, t.AccentDanger));

                var folderBtn = SvUiFactory.CreateActionButton("📂", minWidth: 34);
                folderBtn.HeightRequest = 26;
                folderBtn.Padding = new Thickness(4, 0);
                folderBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileDirectoryAndSelect(capturedMf.FilePath);

                var diffBtn = SvUiFactory.CreateActionButton($"± {mf.DiffSummaryBadge}", primary: true, minWidth: 88);
                diffBtn.HeightRequest = 26;
                diffBtn.FontSize = 11;
                diffBtn.Padding = new Thickness(6, 0);
                diffBtn.Clicked += (_, _) => DiffViewerPage.OpenInDedicatedWindow(capturedMf, _diffService, _ => RenderModifiedFilesList());

                var rmBtn = SvUiFactory.CreateActionButton("✕", danger: true, minWidth: 28);
                rmBtn.HeightRequest = 26;
                rmBtn.Padding = new Thickness(4, 0);
                rmBtn.Clicked += (_, _) =>
                {
                    _currentTask.ModifiedFiles.Remove(capturedMf);
                    RenderModifiedFilesList();
                };

                var tileStack = new VerticalStackLayout
                {
                    Spacing = 4,
                    Children =
                    {
                        new Grid
                        {
                            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } },
                            Children =
                            {
                                new Label
                                {
                                    Text = mf.FileName,
                                    FontAttributes = FontAttributes.Bold,
                                    FontSize = 12,
                                    TextColor = t.TextPrimary,
                                    MaxLines = 1,
                                    LineBreakMode = LineBreakMode.MiddleTruncation
                                },
                                new Label
                                {
                                    Text = mf.ProjectName,
                                    FontSize = 10,
                                    FontFamily = "Consolas",
                                    TextColor = t.AccentCyan,
                                    MaxLines = 1
                                }
                            }
                        },
                        diffBar
                    }
                };
                Grid.SetColumn((BindableObject)((Grid)tileStack.Children[0]).Children[1], 1);

                if (isLarge)
                {
                    // Didelių kortelių režime parodome ir dalinę failo kodo ištrauką (kaip Windows Explorer Content Preview!)
                    string snippet = mf.DirectoryPath;
                    if (File.Exists(mf.FilePath))
                    {
                        try
                        {
                            var ext = Path.GetExtension(mf.FilePath).ToLowerInvariant();
                            if (ext is ".cs" or ".sql" or ".md" or ".json" or ".xml" or ".txt" or ".xaml")
                            {
                                var previewLines = File.ReadLines(mf.FilePath).Where(l => !string.IsNullOrWhiteSpace(l)).Take(3);
                                snippet = string.Join("\n", previewLines);
                            }
                        }
                        catch { }
                    }
                    tileStack.Children.Add(new Border
                    {
                        BackgroundColor = t.KeepDarkBackground,
                        StrokeThickness = 0,
                        StrokeShape = new RoundRectangle { CornerRadius = 5 },
                        Padding = new Thickness(6, 4),
                        Content = new Label
                        {
                            Text = snippet,
                            FontFamily = "Consolas",
                            FontSize = 10.5,
                            TextColor = Color.FromArgb("#CBD5E1"),
                            MaxLines = 3,
                            LineBreakMode = LineBreakMode.TailTruncation
                        }
                    });
                }

                tileStack.Children.Add(new Grid
                {
                    ColumnSpacing = 5,
                    ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } },
                    Children =
                    {
                        BuildTfsChip(capturedMf),
                        new HorizontalStackLayout { Spacing = 5, Children = { folderBtn, diffBtn, rmBtn } }
                    }
                });
                var tileActions = (Grid)tileStack.Children[^1];
                Grid.SetColumn((BindableObject)tileActions.Children[1], 1);

                wrap.Children.Add(new Border
                {
                    BackgroundColor = t.ElevatedSurface,
                    Stroke = t.BorderColor,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 8 },
                    Padding = new Thickness(9, 7),
                    Margin = new Thickness(0, 0, 7, 7),
                    WidthRequest = isLarge ? 290 : 228,
                    Content = tileStack
                });
            }

            _filesListHost.Children.Add(wrap);
        }
    }

    private async Task PasteFromClipboardAsync()
    {
        if (_currentTask.Id <= 0)
        {
            var saved = await SaveCurrentTaskAsync();
            if (!saved) return;
        }

        var (imgBytes, copiedPaths, statusMsg) = await WindowsPlatformService.ReadClipboardMediaAsync();
        if (imgBytes is { Length: > 0 })
        {
            var meta = await _workspaceService.StoreClipboardImageBytesAsync(
                _currentTask.Id,
                _currentTask.TaskNumber,
                imgBytes);

            _thumbnailCache[meta.BlobId] = imgBytes;
            _currentTask.Attachments.Add(meta);
            await _taskRepo.SaveAsync(_currentTask);
            RenderAttachmentsList();
            RefreshAllPeeksAndProgress();
            SetStatus($"✓ {statusMsg}");
            return;
        }

        if (copiedPaths.Count > 0)
        {
            foreach (var p in copiedPaths.Where(File.Exists))
            {
                var meta = await _workspaceService.StoreFileAttachmentAsync(_currentTask.Id, _currentTask.TaskNumber, p);
                if (meta.IsImage)
                {
                    _thumbnailCache[meta.BlobId] = await File.ReadAllBytesAsync(p);
                }
                _currentTask.Attachments.Add(meta);
            }
            await _taskRepo.SaveAsync(_currentTask);
            RenderAttachmentsList();
            RefreshAllPeeksAndProgress();
            SetStatus($"✓ {statusMsg}");
            return;
        }

        SetStatus($"ℹ {statusMsg}");
    }

    private async Task PickAndAttachFilesAsync()
    {
        var preset = _attachmentFilterPicker.SelectedIndex switch
        {
            1 => AttachmentFilterPreset.MarkdownFiles,
            2 => AttachmentFilterPreset.ImageFiles,
            3 => AttachmentFilterPreset.PdfFiles,
            _ => AttachmentFilterPreset.AllFiles
        };

        var files = await WindowsPlatformService.PickMultipleFilesWithTemplateAsync(preset);
        if (files.Count == 0)
        {
            return;
        }

        if (_currentTask.Id <= 0)
        {
            var saved = await SaveCurrentTaskAsync();
            if (!saved) return;
        }

        foreach (var path in files.Where(File.Exists))
        {
            var meta = await _workspaceService.StoreFileAttachmentAsync(_currentTask.Id, _currentTask.TaskNumber, path);
            if (meta.IsImage)
            {
                _thumbnailCache[meta.BlobId] = await File.ReadAllBytesAsync(path);
            }
            _currentTask.Attachments.Add(meta);
        }

        await _taskRepo.SaveAsync(_currentTask);
        RenderAttachmentsList();
        RefreshAllPeeksAndProgress();
        SetStatus($"+ {files.Count}");
    }

    private void RenderAttachmentsList()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        _attachmentsSection.SetBadge($"{_currentTask.Attachments.Count}");

        // 0 padėtis (Santrauka): miniatiūrų ir priedų dalinės peržiūros juosta!
        if (_currentTask.Attachments.Count > 0)
        {
            var peekRow = new HorizontalStackLayout { Spacing = 6 };
            foreach (var att in _currentTask.Attachments.Take(8))
            {
                if (att.IsImage && _thumbnailCache.TryGetValue(att.BlobId, out var b) && b.Length > 0)
                {
                    peekRow.Children.Add(new Border
                    {
                        StrokeShape = new RoundRectangle { CornerRadius = 4 },
                        StrokeThickness = 1,
                        Stroke = t.BorderColor,
                        WidthRequest = 26,
                        HeightRequest = 22,
                        Content = new Image { Source = ImageSource.FromStream(() => new MemoryStream(b)), Aspect = Aspect.AspectFill }
                    });
                }
                peekRow.Children.Add(SvUiFactory.CreateTagChip(att.FileName));
            }
            _attachmentsSection.SetPeekContent(new ScrollView { Orientation = ScrollOrientation.Horizontal, Content = peekRow });
        }
        else
        {
            _attachmentsSection.SetPeekText(loc["MsgNoAttachments"]);
        }

        _attachmentsListHost.Children.Clear();
        if (_currentTask.Attachments.Count == 0)
        {
            _attachmentsListHost.Children.Add(new Label
            {
                Text = loc["MsgNoAttachments"],
                TextColor = t.TextMuted,
                FontSize = 12,
                Margin = new Thickness(4, 2)
            });
            return;
        }

        var density = _attachmentsSection.DensityLevel;

        if (density == ContentDensityLevel.CompactList)
        {
            foreach (var att in _currentTask.Attachments)
            {
                var capturedAtt = att;
                var openBtn = SvUiFactory.CreateActionButton(loc["BtnOpen"], primary: true, minWidth: 88);
                openBtn.HeightRequest = 26;
                openBtn.FontSize = 11;
                openBtn.Clicked += async (_, _) => await BinaryPreviewWindowPage.OpenBlobAsync(capturedAtt.BlobId, _blobRepo);

                var rmBtn = SvUiFactory.CreateActionButton("✕", danger: true, minWidth: 28);
                rmBtn.HeightRequest = 26;
                rmBtn.Clicked += async (_, _) =>
                {
                    if (capturedAtt.BlobId > 0) await _blobRepo.DeleteBlobAsync(capturedAtt.BlobId);
                    _currentTask.Attachments.Remove(capturedAtt);
                    RenderAttachmentsList();
                };

                var g = new Grid
                {
                    ColumnSpacing = 8,
                    ColumnDefinitions =
                    {
                        new ColumnDefinition { Width = GridLength.Star },
                        new ColumnDefinition { Width = new GridLength(120) },
                        new ColumnDefinition { Width = GridLength.Auto }
                    }
                };
                g.Add(new Label
                {
                    Text = $"{(att.IsImage ? "🖼" : "📎")} {att.FileName}",
                    FontAttributes = FontAttributes.Bold,
                    FontSize = 12,
                    TextColor = t.TextPrimary,
                    VerticalTextAlignment = TextAlignment.Center,
                    MaxLines = 1,
                    LineBreakMode = LineBreakMode.MiddleTruncation
                }, 0, 0);
                g.Add(new Label
                {
                    Text = att.FormattedSize,
                    FontFamily = "Consolas",
                    FontSize = 11.5,
                    TextColor = t.TextMuted,
                    VerticalTextAlignment = TextAlignment.Center
                }, 1, 0);
                g.Add(new HorizontalStackLayout { Spacing = 5, Children = { openBtn, rmBtn } }, 2, 0);

                _attachmentsListHost.Children.Add(new Border
                {
                    BackgroundColor = t.ElevatedSurface,
                    Stroke = t.SubtleBorderColor,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 6 },
                    Padding = new Thickness(8, 3),
                    Content = g
                });
            }
        }
        else
        {
            bool isLarge = density == ContentDensityLevel.LargePreview;
            var wrap = new FlexLayout { Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap };

            foreach (var att in _currentTask.Attachments)
            {
                var capturedAtt = att;
                double imgHeight = isLarge ? 125 : 54;

                View thumbView;
                if (att.IsImage && _thumbnailCache.TryGetValue(att.BlobId, out var bytes) && bytes.Length > 0)
                {
                    thumbView = new Border
                    {
                        StrokeShape = new RoundRectangle { CornerRadius = 6 },
                        StrokeThickness = 1,
                        Stroke = t.SubtleBorderColor,
                        BackgroundColor = t.KeepDarkBackground,
                        HeightRequest = imgHeight,
                        WidthRequest = isLarge ? -1 : 68,
                        Content = new Image
                        {
                            Source = ImageSource.FromStream(() => new MemoryStream(bytes)),
                            Aspect = isLarge ? Aspect.AspectFit : Aspect.AspectFill
                        }
                    };
                }
                else
                {
                    thumbView = new Border
                    {
                        StrokeShape = new RoundRectangle { CornerRadius = 6 },
                        StrokeThickness = 1,
                        Stroke = t.SubtleBorderColor,
                        BackgroundColor = t.KeepDarkBackground,
                        HeightRequest = imgHeight,
                        WidthRequest = isLarge ? -1 : 68,
                        Content = new Label
                        {
                            Text = att.IsImage ? "🖼" : Path.GetExtension(att.FileName).ToUpperInvariant(),
                            FontFamily = "Consolas",
                            FontSize = 12,
                            FontAttributes = FontAttributes.Bold,
                            TextColor = Color.FromArgb("#67E8F9"),
                            HorizontalTextAlignment = TextAlignment.Center,
                            VerticalTextAlignment = TextAlignment.Center
                        }
                    };
                }

                var openBtn = SvUiFactory.CreateActionButton("👁", primary: true, minWidth: 34);
                openBtn.HeightRequest = 26;
                openBtn.Padding = new Thickness(4, 0);
                openBtn.Clicked += async (_, _) => await BinaryPreviewWindowPage.OpenBlobAsync(capturedAtt.BlobId, _blobRepo);

                var rmBtn = SvUiFactory.CreateActionButton("✕", danger: true, minWidth: 28);
                rmBtn.HeightRequest = 26;
                rmBtn.Padding = new Thickness(4, 0);
                rmBtn.Clicked += async (_, _) =>
                {
                    if (capturedAtt.BlobId > 0) await _blobRepo.DeleteBlobAsync(capturedAtt.BlobId);
                    _currentTask.Attachments.Remove(capturedAtt);
                    RenderAttachmentsList();
                };

                View cardBody;
                if (!isLarge)
                {
                    // Vidutinių plytelių režimas (Windows Explorer Tiles): kairėje miniatiūra, dešinėje tekstas ir mygtukai!
                    var g = new Grid
                    {
                        ColumnSpacing = 8,
                        ColumnDefinitions =
                        {
                            new ColumnDefinition { Width = GridLength.Auto },
                            new ColumnDefinition { Width = GridLength.Star }
                        }
                    };
                    g.Add(thumbView, 0, 0);
                    g.Add(new VerticalStackLayout
                    {
                        Spacing = 3,
                        VerticalOptions = LayoutOptions.Center,
                        Children =
                        {
                            new Label
                            {
                                Text = att.FileName,
                                FontAttributes = FontAttributes.Bold,
                                FontSize = 11.5,
                                TextColor = t.TextPrimary,
                                MaxLines = 1,
                                LineBreakMode = LineBreakMode.MiddleTruncation
                            },
                            new HorizontalStackLayout
                            {
                                Spacing = 5,
                                Children =
                                {
                                    new Label
                                    {
                                        Text = att.FormattedSize,
                                        FontSize = 10.5,
                                        FontFamily = "Consolas",
                                        TextColor = t.TextMuted,
                                        VerticalTextAlignment = TextAlignment.Center
                                    },
                                    openBtn,
                                    rmBtn
                                }
                            }
                        }
                    }, 1, 0);
                    cardBody = g;
                }
                else
                {
                    cardBody = new VerticalStackLayout
                    {
                        Spacing = 5,
                        Children =
                        {
                            thumbView,
                            new Label
                            {
                                Text = att.FileName,
                                FontAttributes = FontAttributes.Bold,
                                FontSize = 12,
                                TextColor = t.TextPrimary,
                                MaxLines = 1,
                                LineBreakMode = LineBreakMode.MiddleTruncation
                            },
                            new Grid
                            {
                                ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } },
                                Children =
                                {
                                    new Label { Text = att.FormattedSize, FontSize = 11, FontFamily = "Consolas", TextColor = t.TextMuted, VerticalTextAlignment = TextAlignment.Center },
                                    new HorizontalStackLayout { Spacing = 5, Children = { openBtn, rmBtn } }
                                }
                            }
                        }
                    };
                    Grid.SetColumn((BindableObject)((Grid)((VerticalStackLayout)cardBody).Children[2]).Children[1], 1);
                }

                var tapOpen = new TapGestureRecognizer();
                tapOpen.Tapped += async (_, _) => await BinaryPreviewWindowPage.OpenBlobAsync(capturedAtt.BlobId, _blobRepo);
                thumbView.GestureRecognizers.Add(tapOpen);

                wrap.Children.Add(new Border
                {
                    BackgroundColor = t.ElevatedSurface,
                    Stroke = t.BorderColor,
                    StrokeThickness = 1,
                    StrokeShape = new RoundRectangle { CornerRadius = 8 },
                    Padding = new Thickness(8, 6),
                    Margin = new Thickness(0, 0, 7, 7),
                    WidthRequest = isLarge ? 235 : 225,
                    Content = cardBody
                });
            }

            _attachmentsListHost.Children.Add(wrap);
        }
    }

    public async Task OpenAiChatWindowAsync()
    {
        SyncFormToModel();
        if (_currentTask.Id <= 0 && !string.IsNullOrWhiteSpace(_currentTask.TaskNumber))
        {
            await SaveCurrentTaskAsync();
        }

        AiChatWindowPage.OpenInDedicatedWindow(
            _currentTask,
            _settingsRepo,
            _chatRepo,
            _aiClient,
            appendedText =>
            {
                var existing = _executionFlowEditor.Text ?? string.Empty;
                var sep = string.IsNullOrWhiteSpace(existing) ? string.Empty : "\n\n";
                _executionFlowEditor.Text = $"{existing}{sep}[DI {DateTime.Now:HH:mm}]:\n{appendedText}";
                SyncFormToModel();
                RefreshAllPeeksAndProgress();
            });
    }

    private async Task GenerateMarkdownAsync()
    {
        var saved = await SaveCurrentTaskAsync();
        if (!saved)
        {
            return;
        }

        var settings = await _settingsRepo.LoadAsync();
        var (mdPath, _) = await _mdExporter.GenerateAndSaveTaskMarkdownAsync(_currentTask, settings);
        _currentTask.LastGeneratedMarkdownPath = mdPath;
        await _taskRepo.SaveAsync(_currentTask);

        SetStatus($"✓ {mdPath}");
        WindowsPlatformService.OpenFileDirectoryAndSelect(mdPath);
    }

    private void SetStatus(string text, bool isError = false)
    {
        var t = ThemeManager.Instance;
        _statusBannerLabel.Text = text;
        _statusBannerLabel.TextColor = isError ? t.AccentDanger : t.AccentCyan;
    }
}
