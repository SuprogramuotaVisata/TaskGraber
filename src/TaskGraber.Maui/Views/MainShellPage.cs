using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Application.Services;
using TaskGraber.Controls;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

public enum MainNavigationTab
{
    Dashboard = 0,
    TaskRegistration = 1,
    HistorySearch = 2,
    SqlRunner = 3,
    ObjectBoxViewer = 4,
    Settings = 5
}

/// <summary>
/// Pagrindinis TaskGraber langas su glausta šonine NavigationRail juosta (198px),
/// „Got it“ stiliaus piliulės slankikliais ([🌙|☀] ir [LT|EN]) bei maksimaliu darbiniu plotu.
/// </summary>
public sealed class MainShellPage : ContentPage
{
    private readonly ISettingsRepository _settingsRepo;
    private readonly DashboardView _dashboardView;
    private readonly TaskRegistrationView _taskView;
    private readonly HistorySearchView _historyView;
    private readonly SqlQueryRunnerView _sqlView;
    private readonly ObjectBoxViewerView _dbView;
    private readonly SettingsView _settingsView;

    private MainNavigationTab _activeTab = MainNavigationTab.Dashboard;

    private Grid _rootGrid = null!;
    private Border _sidebarBorder = null!;
    private ContentView _mainViewport = null!;
    private readonly Dictionary<MainNavigationTab, NavRailItem> _navButtons = new();
    private SegmentedPillSlider _themePill = null!;
    private SegmentedPillSlider _langPill = null!;
    private NavRailItem _quickAiBtn = null!;
    private Label _navSectionLabel = null!;
    private Border _brandMark = null!;
    private Label _brandSubtitleLabel = null!;
    private bool _initialized;

    public MainShellPage(
        ITaskRepository taskRepo,
        IBinaryAttachmentRepository blobRepo,
        ISettingsRepository settingsRepo,
        IAiChatRepository chatRepo,
        ISqlExecutionRepository sqlRepo,
        ITaskHistoryRepository historyRepo,
        IObjectBoxDatabaseInspector dbInspector,
        IDiffService diffService,
        ISqlTestRunnerService sqlRunner,
        IAiAgentClientService aiClient,
        IMarkdownTaskExporter mdExporter,
        TaskWorkspaceService workspaceService)
    {
        _settingsRepo = settingsRepo;

        _taskView = new TaskRegistrationView(
            taskRepo,
            blobRepo,
            settingsRepo,
            chatRepo,
            diffService,
            aiClient,
            mdExporter,
            workspaceService);

        _dashboardView = new DashboardView(taskRepo, async taskId =>
        {
            await _taskView.LoadTaskByIdAsync(taskId);
            await SwitchTabAsync(MainNavigationTab.TaskRegistration);
        });

        _historyView = new HistorySearchView(
            workspaceService,
            blobRepo,
            historyRepo,
            diffService,
            settingsRepo,
            mdExporter,
            async taskId =>
            {
                await _taskView.LoadTaskByIdAsync(taskId);
                await SwitchTabAsync(MainNavigationTab.TaskRegistration);
            });

        _sqlView = new SqlQueryRunnerView(
            settingsRepo,
            sqlRunner,
            sqlRepo,
            taskRepo,
            () => _taskView.CurrentTask);

        _dbView = new ObjectBoxViewerView(dbInspector, blobRepo);
        _settingsView = new SettingsView(settingsRepo, aiClient, sqlRunner);

        BuildShellUi();
        SetupKeyboardAccelerators();

        ThemeManager.Instance.ThemeChanged += ApplyThemeAndLanguage;
        LocalizationManager.Instance.PropertyChanged += (_, _) => ApplyThemeAndLanguage();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        if (_initialized) return;
        _initialized = true;

        var settings = await _settingsRepo.LoadAsync();
        ThemeManager.Instance.CurrentTheme = settings.Theme;
        LocalizationManager.Instance.CurrentLanguage = settings.Language;

        // Privalomas EULA sutikimas pirmo paleidimo metu arba pasikeitus redakcijai (sv-licensing-and-portal §5)
        if (!settings.IsEulaAccepted())
        {
            var consentPage = new LegalConsentPage(_settingsRepo, requireAcceptance: true);
            await Navigation.PushModalAsync(consentPage);
            if (!await consentPage.Completion)
            {
                Microsoft.Maui.Controls.Application.Current?.Quit();
                return;
            }
        }

        await _taskView.InitializeAsync();
        await _dashboardView.RefreshAsync();
        ApplyThemeAndLanguage();
    }

    private void BuildShellUi()
    {
        _navButtons.Clear();

        // Prekės ženklo žymė: kompaktiškas akcentinis kvadratas su Fluent piktograma + pavadinimas įprastu raidžių dydžiu
        _brandMark = new Border
        {
            WidthRequest = 28,
            HeightRequest = 28,
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 7 },
            Content = new Label
            {
                Text = SvIcons.TaskList,
                FontFamily = SvIcons.FontFamily,
                FontSize = 14,
                TextColor = Colors.White,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            }
        };

        var brandTitle = new Label
        {
            Text = "TaskGraber",
            FontSize = 15,
            FontAttributes = FontAttributes.Bold,
            MaxLines = 1
        };

        _brandSubtitleLabel = new Label
        {
            FontSize = 10.5,
            MaxLines = 1
        };

        _navSectionLabel = new Label
        {
            FontSize = 10.5,
            FontAttributes = FontAttributes.Bold,
            CharacterSpacing = 0.8,
            Margin = new Thickness(8, 0, 0, 4)
        };

        var navStack = new VerticalStackLayout
        {
            Spacing = 2,
            Margin = new Thickness(0, 22, 0, 0),
            Children = { _navSectionLabel }
        };

        var navGlyphs = new Dictionary<MainNavigationTab, string>
        {
            [MainNavigationTab.Dashboard] = SvIcons.Dashboard,
            [MainNavigationTab.TaskRegistration] = SvIcons.TaskList,
            [MainNavigationTab.HistorySearch] = SvIcons.History,
            [MainNavigationTab.SqlRunner] = SvIcons.Code,
            [MainNavigationTab.ObjectBoxViewer] = SvIcons.Database,
            [MainNavigationTab.Settings] = SvIcons.Settings
        };

        foreach (var tab in Enum.GetValues<MainNavigationTab>())
        {
            var item = new NavRailItem(navGlyphs[tab], string.Empty);
            var captured = tab;
            item.Tapped += async (_, _) => await SwitchTabAsync(captured);
            _navButtons[tab] = item;
            navStack.Children.Add(item);
        }

        // DI pokalbis — antrinis veiksmas su violetiniu akcentu, o ne visą plotį užimantis spalvotas blokas
        _quickAiBtn = new NavRailItem(SvIcons.Chat, string.Empty, accentOverride: ThemeManager.Instance.AccentViolet);
        _quickAiBtn.Tapped += async (_, _) => await _taskView.OpenAiChatWindowAsync();

        _themePill = new SegmentedPillSlider(new[] { "🌙", "☀" }, ThemeManager.Instance.IsLight ? 1 : 0);
        _themePill.SelectedIndexChanged += async idx =>
        {
            var nextTheme = idx == 1 ? AppThemePreference.Light : AppThemePreference.Dark;
            ThemeManager.Instance.CurrentTheme = nextTheme;
            var cfg = await _settingsRepo.LoadAsync();
            cfg.Theme = nextTheme;
            await _settingsRepo.SaveAsync(cfg);
        };

        _langPill = new SegmentedPillSlider(new[] { "LT", "EN" }, LocalizationManager.Instance.IsEn ? 1 : 0);
        _langPill.SelectedIndexChanged += async idx =>
        {
            var nextLang = idx == 1 ? AppLanguage.EN : AppLanguage.LT;
            LocalizationManager.Instance.CurrentLanguage = nextLang;
            var cfg = await _settingsRepo.LoadAsync();
            cfg.Language = nextLang;
            await _settingsRepo.SaveAsync(cfg);
        };

        var bottomPillsRow = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };
        bottomPillsRow.Add(_themePill, 0, 0);
        bottomPillsRow.Add(_langPill, 1, 0);
        _langPill.HorizontalOptions = LayoutOptions.End;

        var sidebarGrid = new Grid
        {
            Padding = new Thickness(10, 16, 10, 12),
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star },
                new RowDefinition { Height = GridLength.Auto }
            }
        };

        var brandRow = new Grid
        {
            ColumnSpacing = 10,
            Padding = new Thickness(6, 0, 0, 0),
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };
        brandRow.Add(_brandMark, 0, 0);
        brandRow.Add(new VerticalStackLayout
        {
            Spacing = 0,
            VerticalOptions = LayoutOptions.Center,
            Children = { brandTitle, _brandSubtitleLabel }
        }, 1, 0);
        sidebarGrid.Add(brandRow, 0, 0);

        sidebarGrid.Add(navStack, 0, 1);

        sidebarGrid.Add(new VerticalStackLayout
        {
            Spacing = 10,
            Children = { _quickAiBtn, new BoxView { HeightRequest = 1, Color = ThemeManager.Instance.SubtleBorderColor }, bottomPillsRow }
        }, 0, 2);

        _sidebarBorder = new Border
        {
            WidthRequest = 210,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 0 },
            Content = sidebarGrid
        };

        _mainViewport = new ContentView
        {
            Content = _dashboardView
        };

        _rootGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };
        _rootGrid.Add(_sidebarBorder, 0, 0);
        _rootGrid.Add(_mainViewport, 1, 0);

        Content = _rootGrid;
        ApplyThemeAndLanguage();
    }

    private void SetupKeyboardAccelerators()
    {
        var loc = LocalizationManager.Instance;
        var editMenu = new MenuBarItem { Text = loc["MenuActions"] };

        var pasteItem = new MenuFlyoutItem { Text = loc["MenuPasteImage"] };
        pasteItem.KeyboardAccelerators.Add(new KeyboardAccelerator
        {
            Modifiers = KeyboardAcceleratorModifiers.Ctrl,
            Key = "B"
        });
        pasteItem.Clicked += async (_, _) =>
        {
            if (_activeTab == MainNavigationTab.TaskRegistration)
            {
                await _taskView.HandleClipboardPasteShortcutAsync();
            }
        };

        var aiItem = new MenuFlyoutItem { Text = loc["MenuOpenAiChat"] };
        aiItem.KeyboardAccelerators.Add(new KeyboardAccelerator
        {
            Modifiers = KeyboardAcceleratorModifiers.Ctrl,
            Key = "I"
        });
        aiItem.Clicked += async (_, _) => await _taskView.OpenAiChatWindowAsync();

        editMenu.Add(pasteItem);
        editMenu.Add(aiItem);
        MenuBarItems.Add(editMenu);
    }

    public async Task SwitchTabAsync(MainNavigationTab tab)
    {
        _activeTab = tab;
        _mainViewport.Content = tab switch
        {
            MainNavigationTab.Dashboard => _dashboardView,
            MainNavigationTab.TaskRegistration => _taskView,
            MainNavigationTab.HistorySearch => _historyView,
            MainNavigationTab.SqlRunner => _sqlView,
            MainNavigationTab.ObjectBoxViewer => _dbView,
            MainNavigationTab.Settings => _settingsView,
            _ => _taskView
        };

        ApplyThemeAndLanguage();

        switch (tab)
        {
            case MainNavigationTab.Dashboard:
                await _dashboardView.RefreshAsync();
                break;
            case MainNavigationTab.HistorySearch:
                await _historyView.RefreshAsync();
                break;
            case MainNavigationTab.SqlRunner:
                await _sqlView.RefreshAsync();
                break;
            case MainNavigationTab.ObjectBoxViewer:
                await _dbView.RefreshAsync();
                break;
            case MainNavigationTab.Settings:
                await _settingsView.LoadSettingsAsync();
                break;
        }
    }

    private void ApplyThemeAndLanguage()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        Title = loc["AppTitle"];
        BackgroundColor = t.PageBackground;
        _rootGrid.BackgroundColor = t.PageBackground;

        _sidebarBorder.BackgroundColor = t.SidebarBackground;
        _sidebarBorder.Stroke = t.BorderColor;

        _brandMark.BackgroundColor = t.AccentCyan;
        var brandRow = (Grid)((Grid)_sidebarBorder.Content!).Children[0];
        var brandText = (VerticalStackLayout)brandRow.Children[1];
        ((Label)brandText.Children[0]).TextColor = t.TextPrimary;
        _brandSubtitleLabel.Text = loc["BrandSubtitle"];
        _brandSubtitleLabel.TextColor = t.TextMuted;

        _navSectionLabel.Text = loc["NavSectionWorkspace"].ToUpperInvariant();
        _navSectionLabel.TextColor = t.NavSectionLabel;

        _navButtons[MainNavigationTab.Dashboard].Text = loc["NavDashboard"];
        _navButtons[MainNavigationTab.TaskRegistration].Text = loc["NavTasks"];
        _navButtons[MainNavigationTab.HistorySearch].Text = loc["NavHistory"];
        _navButtons[MainNavigationTab.SqlRunner].Text = loc["NavSqlRunner"];
        _navButtons[MainNavigationTab.ObjectBoxViewer].Text = loc["NavObjectBox"];
        _navButtons[MainNavigationTab.Settings].Text = loc["NavSettings"];

        foreach (var (tab, item) in _navButtons)
        {
            item.IsActive = tab == _activeTab;
        }

        _quickAiBtn.Text = SvIcons.Split(loc["BtnOpenAiChat"]).Text;

        _themePill.SelectedIndex = t.IsLight ? 1 : 0;
        _themePill.ApplyVisuals();

        _langPill.SelectedIndex = loc.IsEn ? 1 : 0;
        _langPill.ApplyVisuals();
    }
}
