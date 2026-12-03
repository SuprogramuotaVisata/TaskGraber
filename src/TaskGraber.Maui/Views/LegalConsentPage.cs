using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Controls;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Legal;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Galutinio vartotojo licencinės sutarties (EULA v2026.11) langas.
/// <c>requireAcceptance = true</c> — privalomas pirmo paleidimo (ar naujos redakcijos) sutikimas: varnelė + blokuotas
/// „Sutinku ir tęsti“, „Nesutinku“ uždaro programą. <c>false</c> — peržiūra iš Nustatymų.
/// </summary>
public sealed class LegalConsentPage : ContentPage
{
    private readonly ISettingsRepository _settingsRepo;
    private readonly bool _requireAcceptance;
    private readonly TaskCompletionSource<bool> _result = new();

    private readonly Label _titleLabel;
    private readonly Label _versionLabel;
    private readonly Label _warningLabel;
    private readonly Label _bodyLabel;
    private readonly Label _agreeLabel;
    private readonly CheckBox _agreeCheck;
    private readonly Button _acceptBtn;
    private readonly Button _declineBtn;
    private readonly SegmentedPillSlider _langPill;
    private bool _en;

    public LegalConsentPage(ISettingsRepository settingsRepo, bool requireAcceptance)
    {
        _settingsRepo = settingsRepo;
        _requireAcceptance = requireAcceptance;
        _en = LocalizationManager.Instance.IsEn;
        var t = ThemeManager.Instance;

        BackgroundColor = t.PageBackground;

        _titleLabel = new Label { FontSize = 17, FontAttributes = FontAttributes.Bold, TextColor = t.TextPrimary };
        _versionLabel = new Label { FontSize = 11.5, TextColor = t.TextMuted };
        _langPill = new SegmentedPillSlider(new[] { "LT", "EN" }, _en ? 1 : 0) { VerticalOptions = LayoutOptions.Center };
        _langPill.SelectedIndexChanged += idx => { _en = idx == 1; ApplyTexts(); };

        var header = new Grid
        {
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Star }, new ColumnDefinition { Width = GridLength.Auto } }
        };
        header.Add(new VerticalStackLayout { Spacing = 2, Children = { _titleLabel, _versionLabel } }, 0, 0);
        header.Add(_langPill, 1, 0);

        _warningLabel = new Label { FontSize = 12, FontAttributes = FontAttributes.Bold, TextColor = t.AccentAmber };
        var warningBox = new Border
        {
            BackgroundColor = t.AccentAmber.WithAlpha(0.10f),
            Stroke = t.AccentAmber.WithAlpha(0.55f),
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(12, 9),
            Content = _warningLabel
        };

        _bodyLabel = new Label { FontSize = 12.5, LineHeight = 1.3, TextColor = t.TextSecondary };
        var bodyBox = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            Padding = new Thickness(14, 10),
            Content = new ScrollView { Content = _bodyLabel }
        };

        _agreeCheck = new CheckBox { Color = t.AccentCyan, VerticalOptions = LayoutOptions.Start };
        _agreeCheck.CheckedChanged += (_, _) => _acceptBtn!.IsEnabled = _agreeCheck.IsChecked;
        _agreeLabel = new Label { FontSize = 12, TextColor = t.TextPrimary, VerticalTextAlignment = TextAlignment.Center };
        var agreeTap = new TapGestureRecognizer();
        agreeTap.Tapped += (_, _) => _agreeCheck.IsChecked = !_agreeCheck.IsChecked;
        _agreeLabel.GestureRecognizers.Add(agreeTap);

        var agreeRow = new Grid
        {
            ColumnSpacing = 6,
            ColumnDefinitions = { new ColumnDefinition { Width = GridLength.Auto }, new ColumnDefinition { Width = GridLength.Star } }
        };
        agreeRow.Add(_agreeCheck, 0, 0);
        agreeRow.Add(_agreeLabel, 1, 0);

        _acceptBtn = SvUiFactory.CreateActionButton(string.Empty, primary: true);
        _acceptBtn.IsEnabled = false;
        _acceptBtn.Clicked += async (_, _) => await AcceptAsync();

        _declineBtn = SvUiFactory.CreateActionButton(string.Empty, danger: requireAcceptance);
        _declineBtn.Clicked += async (_, _) => await CloseAsync(accepted: false);

        var buttons = new HorizontalStackLayout
        {
            Spacing = 8,
            HorizontalOptions = LayoutOptions.End,
            Children = { _declineBtn, _acceptBtn }
        };

        var root = new Grid
        {
            Padding = new Thickness(22, 18),
            RowSpacing = 12,
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star },
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Auto }
            }
        };
        root.Add(header, 0, 0);
        root.Add(warningBox, 0, 1);
        root.Add(bodyBox, 0, 2);
        root.Add(agreeRow, 0, 3);
        root.Add(buttons, 0, 4);
        Content = root;

        ApplyTexts();
    }

    /// <summary>Užbaigiama, kai langas uždaromas: <c>true</c> — sutikta.</summary>
    public Task<bool> Completion => _result.Task;

    public async Task InitializeAsync()
    {
        var settings = await _settingsRepo.LoadAsync();
        if (!_requireAcceptance && settings.IsEulaAccepted())
        {
            _agreeCheck.IsChecked = true;
        }
    }

    private void ApplyTexts()
    {
        _titleLabel.Text = _en ? "End User License Agreement (EULA)" : "Galutinio vartotojo licencinė sutartis (EULA)";
        _versionLabel.Text = _en
            ? $"{ProductInfo.ProductName} • Coded Universe • Revision v{LegalTerms.CurrentEulaVersion}"
            : $"{ProductInfo.ProductName} • Suprogramuota visata • Redakcija v{LegalTerms.CurrentEulaVersion}";
        _warningLabel.Text = LegalTerms.GetKeyWarning(_en);
        _bodyLabel.Text = LegalTerms.GetFullEulaText(_en);
        _agreeLabel.Text = LegalTerms.GetEulaAgreementText(_en);

        if (_requireAcceptance)
        {
            _acceptBtn.Text = _en ? "I Agree & Continue" : "Sutinku ir tęsti";
            _declineBtn.Text = _en ? "Decline & Exit" : "Nesutinku (išjungti)";
        }
        else
        {
            _acceptBtn.Text = _en ? "Confirm Consent" : "Patvirtinti sutikimą";
            _declineBtn.Text = _en ? "Close" : "Uždaryti";
        }
    }

    private async Task AcceptAsync()
    {
        if (!_agreeCheck.IsChecked) return;
        var settings = await _settingsRepo.LoadAsync();
        settings.AcceptEula();
        await _settingsRepo.SaveAsync(settings);
        await CloseAsync(accepted: true);
    }

    private async Task CloseAsync(bool accepted)
    {
        _result.TrySetResult(accepted);
        await Navigation.PopModalAsync();
    }

    // Privalomame režime „Atgal“ neturi apeiti sutikimo
    protected override bool OnBackButtonPressed() => _requireAcceptance || base.OnBackButtonPressed();
}
