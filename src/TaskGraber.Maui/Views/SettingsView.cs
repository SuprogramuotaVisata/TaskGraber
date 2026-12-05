using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Controls;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Legal;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Glaustas Nustatymų langas su „Got it“ / „Mark it“ piliulės slankikliais ([Tamsi|Šviesi], [LT|EN], [Sąrašas|Plytelės]),
/// sekcijų slankikliais ir progreso indikatoriumi tikrinant ryšius.
/// </summary>
public sealed class SettingsView : ContentView
{
    private readonly ISettingsRepository _settingsRepo;
    private readonly IAiAgentClientService _aiClient;
    private readonly ISqlTestRunnerService _sqlRunner;

    private AppSettingsRecord _settings = new();
    private SqlDatabaseProviderType _editingSqlProvider = SqlDatabaseProviderType.Sybase12;

    private SegmentedPillSlider _themePill = null!;
    private SegmentedPillSlider _langPill = null!;
    private SegmentedPillSlider _defaultLayoutPill = null!;
    private Switch _touchModeSwitch = null!;

    private Picker _aiProviderPicker = null!;
    private SegmentedPillSlider _aiAuthPill = null!;
    private Entry _msEmailEntry = null!;
    private Entry _cliCmdEntry = null!;
    private View _emailField = null!;
    private View _cliField = null!;
    private View _apiKeyField = null!;
    private Button _openMsSsoBtn = null!;
    private Entry _aiModelEntry = null!;
    private Entry _aiApiKeyEntry = null!;
    private Entry _aiEndpointEntry = null!;
    private Label _aiStatusLabel = null!;

    private Picker _defaultSqlProviderPicker = null!;
    private Picker _editSqlProfilePicker = null!;
    private Entry _sqlHostEntry = null!;
    private Entry _sqlPortEntry = null!;
    private Entry _sqlDbNameEntry = null!;
    private Entry _sqlDriverOrDsnEntry = null!;
    private Entry _sqlUserEntry = null!;
    private Entry _sqlPassEntry = null!;
    private CheckBox _sybaseAseTdsCheck = null!;
    private CheckBox _sqlIntegratedCheck = null!;
    private Entry _sqlCustomCsEntry = null!;
    private Label _sqlStatusLabel = null!;

    private Entry _objectBoxDirEntry = null!;
    private CollapsibleSectionCard _secAi = null!;
    private CollapsibleSectionCard _secStorage = null!;
    private Entry _mdExportDirEntry = null!;
    private Entry _tasksRootEntry = null!;
    private Label _saveStatusLabel = null!;
    private Label _eulaStatusLabel = null!;
    private CheckBox _aiConsentCheck = null!;
    private Label _aiConsentDateLabel = null!;
    private CheckBox _sqlConsentCheck = null!;
    private Label _sqlConsentDateLabel = null!;
    private ProgressBar _probeProgressBar = null!;

    private bool _suppressEvents;

    public SettingsView(
        ISettingsRepository settingsRepo,
        IAiAgentClientService aiClient,
        ISqlTestRunnerService sqlRunner)
    {
        _settingsRepo = settingsRepo;
        _aiClient = aiClient;
        _sqlRunner = sqlRunner;

        BuildLayout();

        ThemeManager.Instance.ThemeChanged += RebuildPreservingSettings;
        LocalizationManager.Instance.PropertyChanged += (_, _) => RebuildPreservingSettings();
    }

    public async Task LoadSettingsAsync()
    {
        _settings = await _settingsRepo.LoadAsync();
        _editingSqlProvider = _settings.DefaultSqlProvider;
        PopulateControlsFromSettings();
    }

    private void RebuildPreservingSettings()
    {
        if (_aiModelEntry is not null && _sqlHostEntry is not null)
        {
            SaveCurrentAiFieldsIntoSettings();
            SaveEditedSqlProfileIntoSettings();
        }
        BuildLayout();
        PopulateControlsFromSettings();
    }

    private void BuildLayout()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        var saveAllBtn = SvUiFactory.CreateActionButton(loc["BtnSaveSettings"], primary: true, minWidth: 135);
        saveAllBtn.Clicked += async (_, _) => await SaveAllSettingsAsync();

        _saveStatusLabel = new Label
        {
            Text = string.Empty,
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            TextColor = t.AccentEmerald,
            VerticalTextAlignment = TextAlignment.Center,
            MaxLines = 1
        };

        _probeProgressBar = new ProgressBar
        {
            IsVisible = false,
            HeightRequest = 3,
            ProgressColor = t.AccentCyan
        };

        var topSaveBar = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Padding = new Thickness(12, 7),
            Margin = new Thickness(0, 0, 0, 8),
            Content = new VerticalStackLayout
            {
                Spacing = 4,
                Children =
                {
                    new Grid
                    {
                        ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } },
                        Children =
                        {
                            new HorizontalStackLayout
                            {
                                Spacing = 10,
                                VerticalOptions = LayoutOptions.Center,
                                Children =
                                {
                                    new Label { Text = loc["SettingsPageTitle"], FontSize = 15, FontAttributes = FontAttributes.Bold, TextColor = t.TextPrimary, VerticalTextAlignment = TextAlignment.Center },
                                    _saveStatusLabel
                                }
                            },
                            saveAllBtn
                        }
                    },
                    _probeProgressBar
                }
            }
        };
        Grid.SetColumn((BindableObject)((Grid)((VerticalStackLayout)topSaveBar.Content).Children[0]).Children[1], 1);

        // 1. Išvaizda ir kalba — pilnai valdoma kompaktiškais piliulės slankikliais!
        _themePill = new SegmentedPillSlider(new[] { loc["BtnThemeDark"], loc["BtnThemeLight"] }, _settings.Theme == AppThemePreference.Light ? 1 : 0);
        _themePill.SelectedIndexChanged += idx =>
        {
            if (_suppressEvents) return;
            _settings.Theme = idx == 1 ? AppThemePreference.Light : AppThemePreference.Dark;
            ThemeManager.Instance.CurrentTheme = _settings.Theme;
        };

        _langPill = new SegmentedPillSlider(new[] { "LT", "EN" }, _settings.Language == AppLanguage.EN ? 1 : 0);
        _langPill.SelectedIndexChanged += idx =>
        {
            if (_suppressEvents) return;
            _settings.Language = idx == 1 ? AppLanguage.EN : AppLanguage.LT;
            LocalizationManager.Instance.CurrentLanguage = _settings.Language;
        };

        _defaultLayoutPill = new SegmentedPillSlider(new[] { loc["DensityMedium"], loc["DensityList"] }, _settings.DefaultGroupViewMode == GroupViewMode.Table ? 1 : 0);
        _touchModeSwitch = new Switch { OnColor = t.AccentCyan, VerticalOptions = LayoutOptions.Center };

        var uiFlex = new FlexLayout
        {
            Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
            JustifyContent = Microsoft.Maui.Layouts.FlexJustify.SpaceBetween,
            AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center,
            Children =
            {
                Field(loc["LblTheme"], _themePill),
                Field(loc["LblLanguage"], _langPill),
                Field(loc["LblDefaultLayout"], _defaultLayoutPill),
                new HorizontalStackLayout
                {
                    Spacing = 6,
                    VerticalOptions = LayoutOptions.End,
                    Children = { _touchModeSwitch, new Label { Text = loc["LblTouchMode"], FontSize = 12, TextColor = t.TextSecondary, VerticalTextAlignment = TextAlignment.Center } }
                }
            }
        };

        var secUi = new CollapsibleSectionCard("SecSettingsUi", uiFlex, initiallyExpanded: true);
        secUi.SetPeekText($"{loc["LblTheme"]} • {loc["LblLanguage"]}");

        // 2. DI asistentas (numatytasis suskleidimas pagal SV DI kortelės standartą arba kompaktiškas!)
        _aiProviderPicker = SvUiFactory.CreateSingleLinePicker(loc.GetLocalizedAiProviders(), 0, minWidth: 190);
        _aiProviderPicker.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            SaveCurrentAiFieldsIntoSettings();
            _settings.ActiveAiProvider = (AiProviderType)_aiProviderPicker.SelectedIndex;
            PopulateAiFieldsFromSettings();
        };

        _aiAuthPill = new SegmentedPillSlider(
            new[] { "SSO", "CLI", "API" },
            (int)_settings.ActiveAiAuthMode);
        _aiAuthPill.SelectedIndexChanged += idx => UpdateAuthFieldStates((AiAuthMode)idx);

        _msEmailEntry = SvUiFactory.CreateSingleLineEntry(loc["PhMsEmail"], minWidth: 190);
        _cliCmdEntry = SvUiFactory.CreateSingleLineEntry(loc["PhCliCmd"], minWidth: 140);
        _aiModelEntry = SvUiFactory.CreateSingleLineEntry(loc["PhModelId"], minWidth: 180);
        _aiApiKeyEntry = SvUiFactory.CreateSingleLineEntry(loc["PhApiKey"], isPassword: true, minWidth: 200);
        _aiEndpointEntry = SvUiFactory.CreateSingleLineEntry(loc["PhEndpointUrl"], minWidth: 240);

        var openMsSsoBtn = SvUiFactory.CreateActionButton(loc["BtnOpenMsSso"], minWidth: 185);
        openMsSsoBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileOrUrlWithDefaultApp("https://claude.ai/login");

        var testAiBtn = SvUiFactory.CreateActionButton(loc["BtnTestAi"], primary: true, minWidth: 155);
        testAiBtn.Clicked += async (_, _) => await TestAiConnectionAsync();

        _aiStatusLabel = new Label { FontSize = 12, TextColor = t.AccentCyan, VerticalTextAlignment = TextAlignment.Center };

        // Kontekstinis prisijungimo laukas: rodomas tik pasirinktam būdui reikalingas laukas
        // (SSO → el. paštas, CLI → komanda, API → raktas), o ne trys vienu metu.
        _emailField = Field(loc["LblMsEmail"], SvUiFactory.WrapFieldBorder(_msEmailEntry));
        _cliField = Field(loc["LblCliCmd"], SvUiFactory.WrapFieldBorder(_cliCmdEntry));
        _apiKeyField = Field(loc["LblApiKey"], SvUiFactory.WrapFieldBorder(_aiApiKeyEntry));
        _openMsSsoBtn = openMsSsoBtn;

        var aiGrid = new Grid
        {
            ColumnSpacing = 12,
            RowSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }
            }
        };
        aiGrid.Add(Field(loc["LblAiProvider"], SvUiFactory.WrapFieldBorder(_aiProviderPicker)), 0, 0);
        aiGrid.Add(Field(loc["LblModelId"], SvUiFactory.WrapFieldBorder(_aiModelEntry)), 1, 0);

        aiGrid.Add(Field(loc["LblAiAuthMode"], _aiAuthPill), 0, 1);
        aiGrid.Add(_emailField, 1, 1);
        aiGrid.Add(_cliField, 1, 1);
        aiGrid.Add(_apiKeyField, 1, 1);

        var endpointWrap = Field(loc["LblEndpointUrl"], SvUiFactory.WrapFieldBorder(_aiEndpointEntry));
        aiGrid.Add(endpointWrap, 0, 2);
        Grid.SetColumnSpan(endpointWrap, 2);

        var aiActions = new HorizontalStackLayout { Spacing = 8, Children = { testAiBtn, openMsSsoBtn, _aiStatusLabel } };
        aiGrid.Add(aiActions, 0, 3);
        Grid.SetColumnSpan(aiActions, 2);

        UpdateAuthFieldStates(_settings.ActiveAiAuthMode);

        var secAi = new CollapsibleSectionCard("SecSettingsAi", aiGrid, initiallyExpanded: true);
        _secAi = secAi;

        // 3. Duomenų bazių ryšiai
        var sqlNames = loc.GetLocalizedSqlProviders();
        _defaultSqlProviderPicker = SvUiFactory.CreateSingleLinePicker(sqlNames, 0, minWidth: 190);
        _editSqlProfilePicker = SvUiFactory.CreateSingleLinePicker(sqlNames, 0, minWidth: 190);
        _editSqlProfilePicker.SelectedIndexChanged += (_, _) =>
        {
            if (_suppressEvents) return;
            SaveEditedSqlProfileIntoSettings();
            _editingSqlProvider = (SqlDatabaseProviderType)_editSqlProfilePicker.SelectedIndex;
            PopulateSqlProfileFields();
        };

        _sqlHostEntry = SvUiFactory.CreateSingleLineEntry(loc["PhServerHost"], minWidth: 160);
        _sqlPortEntry = SvUiFactory.CreateSingleLineEntry(loc["PhPort"], minWidth: 90);
        _sqlDbNameEntry = SvUiFactory.CreateSingleLineEntry(loc["PhDbName"], minWidth: 180);
        _sqlDriverOrDsnEntry = SvUiFactory.CreateSingleLineEntry(loc["PhOdbcDriver"], minWidth: 170);
        _sqlUserEntry = SvUiFactory.CreateSingleLineEntry(loc["PhUsername"], minWidth: 150);
        _sqlPassEntry = SvUiFactory.CreateSingleLineEntry(loc["PhPassword"], isPassword: true, minWidth: 150);
        _sybaseAseTdsCheck = new CheckBox { Color = t.AccentCyan };
        _sqlIntegratedCheck = new CheckBox { Color = t.AccentCyan };
        _sqlCustomCsEntry = SvUiFactory.CreateSingleLineEntry(loc["PhCustomConnStr"], minWidth: 280);

        var testSqlBtn = SvUiFactory.CreateActionButton(loc["BtnTestSqlConn"], primary: true, minWidth: 145);
        testSqlBtn.Clicked += async (_, _) =>
        {
            SaveEditedSqlProfileIntoSettings();
            _probeProgressBar.IsVisible = true;
            _probeProgressBar.Progress = 0.5;
            var prof = _settings.GetOrCreateSqlProfile(_editingSqlProvider);
            var (ok, msg) = await _sqlRunner.TestConnectionAsync(prof);
            _probeProgressBar.IsVisible = false;
            _sqlStatusLabel.TextColor = ok ? t.AccentEmerald : t.AccentDanger;
            _sqlStatusLabel.Text = msg;
        };

        _sqlStatusLabel = new Label { FontSize = 12, TextColor = t.AccentCyan, VerticalTextAlignment = TextAlignment.Center };

        var sqlGrid = new Grid
        {
            ColumnSpacing = 10,
            RowSpacing = 8,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Star }
            },
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }
            }
        };

        sqlGrid.Add(Field(loc["LblDefaultSqlProvider"], SvUiFactory.WrapFieldBorder(_defaultSqlProviderPicker)), 0, 0);
        sqlGrid.Add(Field(loc["LblEditSqlProfile"], SvUiFactory.WrapFieldBorder(_editSqlProfilePicker)), 1, 0);
        sqlGrid.Add(Field(loc["LblOdbcDriver"], SvUiFactory.WrapFieldBorder(_sqlDriverOrDsnEntry)), 2, 0);

        sqlGrid.Add(Field(loc["LblServerHost"], SvUiFactory.WrapFieldBorder(_sqlHostEntry)), 0, 1);
        sqlGrid.Add(Field(loc["LblPort"], SvUiFactory.WrapFieldBorder(_sqlPortEntry)), 1, 1);
        sqlGrid.Add(Field(loc["LblDbName"], SvUiFactory.WrapFieldBorder(_sqlDbNameEntry)), 2, 1);

        sqlGrid.Add(Field(loc["LblUsername"], SvUiFactory.WrapFieldBorder(_sqlUserEntry)), 0, 2);
        sqlGrid.Add(Field(loc["LblPassword"], SvUiFactory.WrapFieldBorder(_sqlPassEntry)), 1, 2);
        sqlGrid.Add(new HorizontalStackLayout
        {
            Spacing = 10,
            VerticalOptions = LayoutOptions.End,
            Children =
            {
                new HorizontalStackLayout { Spacing = 4, Children = { _sybaseAseTdsCheck, new Label { Text = loc["LblSybaseTds"], FontSize = 11.5, TextColor = t.TextSecondary, VerticalTextAlignment = TextAlignment.Center } } },
                new HorizontalStackLayout { Spacing = 4, Children = { _sqlIntegratedCheck, new Label { Text = loc["LblWinAuth"], FontSize = 11.5, TextColor = t.TextSecondary, VerticalTextAlignment = TextAlignment.Center } } }
            }
        }, 2, 2);

        var customCsField = Field(loc["LblCustomConnStr"], SvUiFactory.WrapFieldBorder(_sqlCustomCsEntry));
        sqlGrid.Add(customCsField, 0, 3);
        Grid.SetColumnSpan(customCsField, 3);

        var sqlTestRow = new HorizontalStackLayout { Spacing = 10, Children = { testSqlBtn, _sqlStatusLabel } };
        sqlGrid.Add(sqlTestRow, 0, 4);
        Grid.SetColumnSpan(sqlTestRow, 3);

        var secSql = new CollapsibleSectionCard("SecSettingsSql", sqlGrid, initiallyExpanded: true);
        secSql.SetPeekText($"{_settings.DefaultSqlProvider}");

        // 4. Saugykla ir katalogai
        _objectBoxDirEntry = SvUiFactory.CreateSingleLineEntry(loc["PhObjectBoxDir"], minWidth: 280);
        var browseObjBtn = SvUiFactory.CreateActionButton(loc["BtnBrowse"], minWidth: 96);
        browseObjBtn.Clicked += async (_, _) =>
        {
            var f = await WindowsPlatformService.PickFolderAsync();
            if (!string.IsNullOrWhiteSpace(f)) _objectBoxDirEntry.Text = f;
        };

        _mdExportDirEntry = SvUiFactory.CreateSingleLineEntry(loc["PhMdExportDir"], minWidth: 280);
        var browseMdBtn = SvUiFactory.CreateActionButton(loc["BtnBrowse"], minWidth: 96);
        browseMdBtn.Clicked += async (_, _) =>
        {
            var f = await WindowsPlatformService.PickFolderAsync();
            if (!string.IsNullOrWhiteSpace(f)) _mdExportDirEntry.Text = f;
        };

        // Portatyviame režime DB vieta fiksuota šalia exe — keisti negalima
        if (TaskGraber.Infrastructure.Persistence.PortableDataLocator.IsPortable)
        {
            _objectBoxDirEntry.IsEnabled = false;
            browseObjBtn.IsEnabled = false;
        }

        var dbDirGrid = new Grid { ColumnSpacing = 6, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } } };
        dbDirGrid.Add(SvUiFactory.WrapFieldBorder(_objectBoxDirEntry), 0, 0);
        dbDirGrid.Add(browseObjBtn, 1, 0);

        _tasksRootEntry = SvUiFactory.CreateSingleLineEntry(loc["PhTasksRoot"], minWidth: 280);
        var browseTasksBtn = SvUiFactory.CreateActionButton(loc["BtnBrowse"], minWidth: 96);
        browseTasksBtn.Clicked += async (_, _) =>
        {
            var f = await WindowsPlatformService.PickFolderAsync();
            if (!string.IsNullOrWhiteSpace(f)) _tasksRootEntry.Text = f;
        };
        var tasksRootGrid = new Grid { ColumnSpacing = 6, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } } };
        tasksRootGrid.Add(SvUiFactory.WrapFieldBorder(_tasksRootEntry), 0, 0);
        tasksRootGrid.Add(browseTasksBtn, 1, 0);

        var mdDirGrid = new Grid { ColumnSpacing = 6, ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } } };
        mdDirGrid.Add(SvUiFactory.WrapFieldBorder(_mdExportDirEntry), 0, 0);
        mdDirGrid.Add(browseMdBtn, 1, 0);

        var storageStack = new VerticalStackLayout
        {
            Spacing = 8,
            Children =
            {
                Field(loc["LblObjectBoxDir"], dbDirGrid),
                Field(loc["LblTasksRoot"], tasksRootGrid),
                Field(loc["LblMdExportDir"], mdDirGrid)
            }
        };

        var secStorage = new CollapsibleSectionCard("SecSettingsStorage", storageStack, initiallyExpanded: false);
        _secStorage = secStorage;
        RefreshSectionPeekTexts();

        // 5. Licencija ir sutikimai (EULA v2026.11 + DI duomenų perdavimas + SQL rizika)
        var secLegal = new CollapsibleSectionCard("SecSettingsLegal", BuildLegalSection(), initiallyExpanded: true);
        secLegal.SetPeekText($"EULA v{LegalTerms.CurrentEulaVersion}");

        // 6. Apie programą (SV Info standartas: Mark it / Got it / Voice it)
        var secAbout = new CollapsibleSectionCard("SecSettingsAbout", BuildAboutSection(), initiallyExpanded: false);
        secAbout.SetPeekText($"{ProductInfo.ProductName} v{AppInfo.Current.VersionString} • {ProductInfo.GetCopyright(loc.IsEn)}");

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = new Thickness(12, 10, 12, 22),
                Spacing = 0,
                Children = { topSaveBar, secUi, secAi, secSql, secStorage, secLegal, secAbout }
            }
        };
    }

    private View BuildLegalSection()
    {
        var loc = LocalizationManager.Instance;
        var t = ThemeManager.Instance;

        _eulaStatusLabel = new Label { FontSize = 12.5, FontAttributes = FontAttributes.Bold, VerticalTextAlignment = TextAlignment.Center };
        var viewEulaBtn = SvUiFactory.CreateActionButton(loc["BtnViewEula"]);
        viewEulaBtn.Clicked += async (_, _) => await OpenEulaAsync();

        var eulaRow = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } }
        };
        eulaRow.Add(Field(loc["LblEulaStatus"], _eulaStatusLabel), 0, 0);
        eulaRow.Add(viewEulaBtn, 1, 0);

        _aiConsentCheck = new CheckBox { Color = t.AccentCyan, VerticalOptions = LayoutOptions.Start };
        _aiConsentDateLabel = new Label { FontSize = 11, TextColor = t.TextMuted };
        var aiRow = BuildConsentRow(loc["LblAiDataConsent"], LegalTerms.GetAiDataConsentText(loc.IsEn), _aiConsentCheck, _aiConsentDateLabel);

        _sqlConsentCheck = new CheckBox { Color = t.AccentCyan, VerticalOptions = LayoutOptions.Start };
        _sqlConsentDateLabel = new Label { FontSize = 11, TextColor = t.TextMuted };
        var sqlRow = BuildConsentRow(loc["LblSqlRiskConsent"], LegalTerms.GetSqlRiskConsentText(loc.IsEn), _sqlConsentCheck, _sqlConsentDateLabel);

        return new VerticalStackLayout
        {
            Spacing = 12,
            Children =
            {
                eulaRow,
                new BoxView { HeightRequest = 1, Color = t.SubtleBorderColor },
                aiRow,
                sqlRow
            }
        };
    }

    private static View BuildConsentRow(string title, string text, CheckBox check, Label dateLabel)
    {
        var t = ThemeManager.Instance;
        var body = new Label { Text = text, FontSize = 12, TextColor = t.TextSecondary, LineHeight = 1.2 };
        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => check.IsChecked = !check.IsChecked;
        body.GestureRecognizers.Add(tap);

        var grid = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Star } }
        };
        grid.Add(check, 0, 0);
        grid.Add(new VerticalStackLayout
        {
            Spacing = 3,
            Children =
            {
                new Label { Text = title, FontSize = 12.5, FontAttributes = FontAttributes.Bold, TextColor = t.TextPrimary },
                body,
                dateLabel
            }
        }, 1, 0);
        return grid;
    }

    private View BuildAboutSection()
    {
        var loc = LocalizationManager.Instance;
        var t = ThemeManager.Instance;
        bool en = loc.IsEn;

        var version = $"{AppInfo.Current.VersionString} (build {AppInfo.Current.BuildString}) • Windows • .NET {Environment.Version.Major}";
        var portableRoot = TaskGraber.Infrastructure.Persistence.PortableDataLocator.Detect();
        var dataMode = TaskGraber.Infrastructure.Persistence.PortableDataLocator.IsPortable
            ? string.Format(loc["MsgDataModePortable"], Path.Combine(portableRoot, TaskGraber.Infrastructure.Persistence.PortableDataLocator.DatabaseFileName))
            : string.Format(loc["MsgDataModeInstalled"], _settings.ObjectBoxDbDirectory);

        var emailBtn = SvUiFactory.CreateActionButton($"✉ {LegalTerms.ContactEmail}");
        emailBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileOrUrlWithDefaultApp($"mailto:{LegalTerms.ContactEmail}");

        var eulaBtn = SvUiFactory.CreateActionButton(loc["BtnViewEula"]);
        eulaBtn.Clicked += async (_, _) => await OpenEulaAsync();

        var privacyBtn = SvUiFactory.CreateActionButton(loc["BtnPrivacyPolicy"]);
        privacyBtn.Clicked += (_, _) => WindowsPlatformService.OpenFileOrUrlWithDefaultApp(ProductInfo.PrivacyPolicyUrl);

        var ossBtn = SvUiFactory.CreateActionButton(loc["BtnOpenSourceLicenses"]);
        ossBtn.Clicked += async (_, _) =>
        {
            var lines = string.Join("\n", ProductInfo.OpenSourceComponents.Select(c => $"• {c.Component} — {c.License}"));
            var page = Window?.Page;
            if (page is not null)
            {
                await page.DisplayAlertAsync(loc["BtnOpenSourceLicenses"], $"{lines}\n\n{ProductInfo.GetCopyright(en)}", "OK");
            }
        };

        return new VerticalStackLayout
        {
            Spacing = 6,
            Children =
            {
                new Label
                {
                    Text = $"{ProductInfo.ProductName} — {ProductInfo.GetSlogan(en)}",
                    FontSize = 14,
                    FontAttributes = FontAttributes.Bold,
                    TextColor = t.TextPrimary
                },
                new Label { Text = $"{loc["LblVersion"]}: {version}", FontSize = 12.5, TextColor = t.TextSecondary },
                new Label { Text = $"{loc["LblDataMode"]}: {dataMode}", FontSize = 12.5, TextColor = t.TextSecondary },
                new Label { Text = $"{loc["LblAuthor"]}: {ProductInfo.Author}", FontSize = 12.5, TextColor = t.TextSecondary },
                new Label { Text = ProductInfo.GetAiNote(en), FontSize = 12, TextColor = t.AccentViolet },
                new FlexLayout
                {
                    Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                    Margin = new Thickness(0, 6, 0, 0),
                    Children =
                    {
                        WithRightMargin(emailBtn),
                        WithRightMargin(eulaBtn),
                        WithRightMargin(privacyBtn),
                        ossBtn
                    }
                },
                new Label { Text = ProductInfo.GetCopyright(en), FontSize = 11, TextColor = t.TextMuted, Margin = new Thickness(0, 6, 0, 0) }
            }
        };
    }

    private static View WithRightMargin(View view)
    {
        view.Margin = new Thickness(0, 0, 8, 6);
        return view;
    }

    private async Task OpenEulaAsync()
    {
        var page = new LegalConsentPage(_settingsRepo, requireAcceptance: false);
        await page.InitializeAsync();
        await Navigation.PushModalAsync(page);
        if (await page.Completion)
        {
            var fresh = await _settingsRepo.LoadAsync();
            _settings.AcceptedEulaVersion = fresh.AcceptedEulaVersion;
            _settings.EulaAcceptedAtUtc = fresh.EulaAcceptedAtUtc;
        }
        RefreshLegalStatus();
    }

    private void RefreshLegalStatus()
    {
        var loc = LocalizationManager.Instance;
        var t = ThemeManager.Instance;

        if (_settings.IsEulaAccepted() && _settings.EulaAcceptedAtUtc is { } acceptedAt)
        {
            _eulaStatusLabel.Text = string.Format(loc["MsgEulaAccepted"], LegalTerms.CurrentEulaVersion, FormatLocal(acceptedAt));
            _eulaStatusLabel.TextColor = t.AccentEmerald;
        }
        else
        {
            _eulaStatusLabel.Text = string.Format(loc["MsgEulaNotAccepted"], LegalTerms.CurrentEulaVersion);
            _eulaStatusLabel.TextColor = t.AccentAmber;
        }

        _aiConsentDateLabel.Text = ConsentDateText(_settings.AiDataSharingConsent, _settings.AiDataSharingConsentAtUtc);
        _sqlConsentDateLabel.Text = ConsentDateText(_settings.SqlRiskAcknowledged, _settings.SqlRiskAcknowledgedAtUtc);
    }

    private static string ConsentDateText(bool granted, DateTime? atUtc)
    {
        var loc = LocalizationManager.Instance;
        return granted && atUtc is { } at
            ? string.Format(loc["MsgConsentGivenAt"], FormatLocal(at))
            : loc["MsgConsentNotGiven"];
    }

    private static string FormatLocal(DateTime utc) => utc.ToLocalTime().ToString("yyyy-MM-dd HH:mm");

    private static View Field(string label, View input) => new VerticalStackLayout
    {
        Spacing = 2,
        Children = { SvUiFactory.CreateFieldLabel(label), input }
    };

    /// <summary>
    /// Suskleistų skilčių santraukos imamos iš įkeltų nustatymų (ne iš numatytųjų, su kuriais kuriamas maketas).
    /// </summary>
    private void RefreshSectionPeekTexts()
    {
        _secAi?.SetPeekText($"{_settings.ActiveAiProvider} • {_settings.ClaudeModel}");
        _secStorage?.SetPeekText(_settings.ObjectBoxDbDirectory);
    }

    private void PopulateControlsFromSettings()
    {
        _suppressEvents = true;
        try
        {
            _themePill.SelectedIndex = _settings.Theme == AppThemePreference.Light ? 1 : 0;
            _langPill.SelectedIndex = _settings.Language == AppLanguage.EN ? 1 : 0;
            _defaultLayoutPill.SelectedIndex = _settings.DefaultGroupViewMode == GroupViewMode.Table ? 1 : 0;
            _touchModeSwitch.IsToggled = _settings.TouchFriendlyMode;

            _aiProviderPicker.SelectedIndex = (int)_settings.ActiveAiProvider;
            _aiAuthPill.SelectedIndex = (int)_settings.ActiveAiAuthMode;
            _msEmailEntry.Text = _settings.MicrosoftAccountEmail;
            _cliCmdEntry.Text = _settings.InstalledCliCommand;
            PopulateAiFieldsFromSettings();
            UpdateAuthFieldStates(_settings.ActiveAiAuthMode);

            _defaultSqlProviderPicker.SelectedIndex = (int)_settings.DefaultSqlProvider;
            _editSqlProfilePicker.SelectedIndex = (int)_editingSqlProvider;
            PopulateSqlProfileFields();

            _objectBoxDirEntry.Text = _settings.ObjectBoxDbDirectory;
            _mdExportDirEntry.Text = _settings.MarkdownExportDirectory;
            _tasksRootEntry.Text = _settings.TasksRootDirectory;

            _aiConsentCheck.IsChecked = _settings.AiDataSharingConsent;
            _sqlConsentCheck.IsChecked = _settings.SqlRiskAcknowledged;
            RefreshLegalStatus();
            RefreshSectionPeekTexts();
        }
        finally
        {
            _suppressEvents = false;
        }
    }

    private void PopulateAiFieldsFromSettings()
    {
        switch (_settings.ActiveAiProvider)
        {
            case AiProviderType.ClaudeAnthropic:
                _aiModelEntry.Text = _settings.ClaudeModel;
                _aiApiKeyEntry.Text = _settings.ClaudeApiKey;
                break;
            case AiProviderType.GoogleGemini:
                _aiModelEntry.Text = _settings.GeminiModel;
                _aiApiKeyEntry.Text = _settings.GeminiApiKey;
                break;
            case AiProviderType.OpenAi:
                _aiModelEntry.Text = _settings.OpenAiModel;
                _aiApiKeyEntry.Text = _settings.OpenAiApiKey;
                break;
            case AiProviderType.AzureMicrosoftAi:
                _aiModelEntry.Text = _settings.AzureModelDeployment;
                _aiApiKeyEntry.Text = _settings.AzureApiKey;
                _aiEndpointEntry.Text = _settings.AzureEndpoint;
                break;
            case AiProviderType.XaiGrok:
                _aiModelEntry.Text = _settings.GrokModel;
                _aiApiKeyEntry.Text = _settings.GrokApiKey;
                break;
            case AiProviderType.DeepSeek:
                _aiModelEntry.Text = _settings.DeepSeekModel;
                _aiApiKeyEntry.Text = _settings.DeepSeekApiKey;
                break;
            case AiProviderType.LocalOllama:
                _aiModelEntry.Text = _settings.OllamaModel;
                _aiApiKeyEntry.Text = string.Empty;
                _aiEndpointEntry.Text = _settings.OllamaEndpoint;
                break;
        }
    }

    /// <summary>
    /// Rodomas tik pasirinktam prisijungimo būdui reikalingas laukas: SSO → el. paštas (+ Microsoft prisijungimas),
    /// CLI → įdiegto agento komanda (pvz. „claude“), API → API raktas.
    /// </summary>
    private void UpdateAuthFieldStates(AiAuthMode mode)
    {
        _emailField.IsVisible = mode == AiAuthMode.MicrosoftEmailAccount;
        _openMsSsoBtn.IsVisible = mode == AiAuthMode.MicrosoftEmailAccount;
        _cliField.IsVisible = mode == AiAuthMode.InstalledCliAgent;
        _apiKeyField.IsVisible = mode == AiAuthMode.ApiKey;
    }

    private void SaveCurrentAiFieldsIntoSettings()
    {
        _settings.ActiveAiAuthMode = (AiAuthMode)_aiAuthPill.SelectedIndex;
        _settings.MicrosoftAccountEmail = (_msEmailEntry.Text ?? string.Empty).Trim();
        _settings.InstalledCliCommand = (_cliCmdEntry.Text ?? "claude").Trim();

        var model = (_aiModelEntry.Text ?? string.Empty).Trim();
        var key = (_aiApiKeyEntry.Text ?? string.Empty).Trim();
        var endpoint = (_aiEndpointEntry.Text ?? string.Empty).Trim();

        switch (_settings.ActiveAiProvider)
        {
            case AiProviderType.ClaudeAnthropic:
                _settings.ClaudeModel = model;
                _settings.ClaudeApiKey = key;
                break;
            case AiProviderType.GoogleGemini:
                _settings.GeminiModel = model;
                _settings.GeminiApiKey = key;
                break;
            case AiProviderType.OpenAi:
                _settings.OpenAiModel = model;
                _settings.OpenAiApiKey = key;
                break;
            case AiProviderType.AzureMicrosoftAi:
                _settings.AzureModelDeployment = model;
                _settings.AzureApiKey = key;
                if (!string.IsNullOrWhiteSpace(endpoint)) _settings.AzureEndpoint = endpoint;
                break;
            case AiProviderType.XaiGrok:
                _settings.GrokModel = model;
                _settings.GrokApiKey = key;
                break;
            case AiProviderType.DeepSeek:
                _settings.DeepSeekModel = model;
                _settings.DeepSeekApiKey = key;
                break;
            case AiProviderType.LocalOllama:
                _settings.OllamaModel = model;
                if (!string.IsNullOrWhiteSpace(endpoint)) _settings.OllamaEndpoint = endpoint;
                break;
        }
    }

    private void PopulateSqlProfileFields()
    {
        var p = _settings.GetOrCreateSqlProfile(_editingSqlProvider);
        _sqlHostEntry.Text = p.ServerHost;
        _sqlPortEntry.Text = p.Port;
        _sqlDbNameEntry.Text = p.DatabaseName;
        _sqlDriverOrDsnEntry.Text = p.OdbcDriverOrDsn;
        _sqlUserEntry.Text = p.Username;
        _sqlPassEntry.Text = p.Password;
        _sybaseAseTdsCheck.IsChecked = p.UseSybaseAseTdsMode;
        _sqlIntegratedCheck.IsChecked = p.UseIntegratedSecurity;
        _sqlCustomCsEntry.Text = p.CustomConnectionString;
    }

    private void SaveEditedSqlProfileIntoSettings()
    {
        var p = _settings.GetOrCreateSqlProfile(_editingSqlProvider);
        p.ServerHost = (_sqlHostEntry.Text ?? string.Empty).Trim();
        p.Port = (_sqlPortEntry.Text ?? string.Empty).Trim();
        p.DatabaseName = (_sqlDbNameEntry.Text ?? string.Empty).Trim();
        p.OdbcDriverOrDsn = (_sqlDriverOrDsnEntry.Text ?? string.Empty).Trim();
        p.Username = (_sqlUserEntry.Text ?? string.Empty).Trim();
        p.Password = _sqlPassEntry.Text ?? string.Empty;
        p.UseSybaseAseTdsMode = _sybaseAseTdsCheck.IsChecked;
        p.UseIntegratedSecurity = _sqlIntegratedCheck.IsChecked;
        p.CustomConnectionString = (_sqlCustomCsEntry.Text ?? string.Empty).Trim();
    }

    private async Task TestAiConnectionAsync()
    {
        SaveCurrentAiFieldsIntoSettings();
        _probeProgressBar.IsVisible = true;
        _probeProgressBar.Progress = 0.45;
        var (ok, msg, cliList) = await _aiClient.ProbeEnvironmentAndTestAsync(_settings);
        _probeProgressBar.IsVisible = false;
        var cliSuffix = cliList.Count > 0 ? $" | CLI: {string.Join(", ", cliList)}" : string.Empty;
        _aiStatusLabel.TextColor = ok ? ThemeManager.Instance.AccentEmerald : ThemeManager.Instance.AccentAmber;
        _aiStatusLabel.Text = msg + cliSuffix;
    }

    private async Task SaveAllSettingsAsync()
    {
        _settings.Theme = _themePill.SelectedIndex == 1 ? AppThemePreference.Light : AppThemePreference.Dark;
        _settings.Language = _langPill.SelectedIndex == 1 ? AppLanguage.EN : AppLanguage.LT;
        _settings.DefaultGroupViewMode = _defaultLayoutPill.SelectedIndex == 1 ? GroupViewMode.Table : GroupViewMode.Cards;
        _settings.TouchFriendlyMode = _touchModeSwitch.IsToggled;

        SaveCurrentAiFieldsIntoSettings();
        _settings.DefaultSqlProvider = _defaultSqlProviderPicker.SelectedIndex >= 0
            ? (SqlDatabaseProviderType)_defaultSqlProviderPicker.SelectedIndex
            : SqlDatabaseProviderType.Sybase12;
        SaveEditedSqlProfileIntoSettings();

        _settings.ObjectBoxDbDirectory = (_objectBoxDirEntry.Text ?? string.Empty).Trim();
        _settings.MarkdownExportDirectory = (_mdExportDirEntry.Text ?? string.Empty).Trim();
        _settings.TasksRootDirectory = (_tasksRootEntry.Text ?? string.Empty).Trim();

        // Sutikimų laikas fiksuojamas tik pasikeitus reikšmei (audito pėdsakas)
        _settings.SetAiDataSharingConsent(_aiConsentCheck.IsChecked);
        _settings.SetSqlRiskAcknowledged(_sqlConsentCheck.IsChecked);

        await _settingsRepo.SaveAsync(_settings);
        RefreshLegalStatus();
        ThemeManager.Instance.CurrentTheme = _settings.Theme;
        LocalizationManager.Instance.CurrentLanguage = _settings.Language;

        _saveStatusLabel.Text = LocalizationManager.Instance.IsEn ? "✓ Saved" : "✓ Išsaugota";
    }
}
