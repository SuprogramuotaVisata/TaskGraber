using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Controls;

/// <summary>
/// „Got it“ / „Mark it“ ir Windows Explorer stiliaus suskleidžiama sekcijos kortelė:
/// Vietoje kelių mygtukų („Kortelės“, „Lentelė“, „Sutraukti“) viršuje turi VIENĄ kelių padėčių slankiklį,
/// integruotą ploną progreso juostą ir dalinės peržiūros („Peek“) juostą sutrauktoje padėtyje.
/// </summary>
public sealed class CollapsibleSectionCard : ContentView
{
    private readonly Border _outerBorder;
    private readonly Border _headerBorder;
    private readonly BoxView _accentBar;
    private readonly Label _titleLabel;
    private readonly Label _badgeLabel;
    private readonly Border _badgeBorder;
    private readonly DensityModeSwitch _densitySlider;
    private readonly SegmentedProgressStrip _progressStrip;
    private readonly ContentView _peekHost;
    private readonly Label _defaultPeekLabel;
    private readonly ContentView _bodyHost;

    private readonly string _titleKey;
    private readonly bool _supportsCollectionDensity;
    private ContentDensityLevel _densityLevel;
    private int _scaleStep; // 0 = Peek, 1 = Normal, 2 = Expanded (kai _supportsCollectionDensity == false)

    public event Action<ContentDensityLevel>? DensityChanged;
    public event Action<int>? ScaleStepChanged;
    public event Action<GroupViewMode>? ViewModeChanged;

    public CollapsibleSectionCard(
        string titleLocalizationKey,
        View bodyContent,
        bool initiallyExpanded = true,
        bool supportsViewModeToggle = false,
        GroupViewMode initialViewMode = GroupViewMode.Cards,
        View? headerRightAccessory = null,
        ContentDensityLevel? initialDensity = null)
    {
        _titleKey = titleLocalizationKey;
        _supportsCollectionDensity = supportsViewModeToggle;

        if (_supportsCollectionDensity)
        {
            _densityLevel = initialDensity ?? (!initiallyExpanded
                ? ContentDensityLevel.Summary
                : (initialViewMode == GroupViewMode.Table ? ContentDensityLevel.CompactList : ContentDensityLevel.MediumTiles));
            _scaleStep = 1;
        }
        else
        {
            _scaleStep = initiallyExpanded ? 1 : 0;
            _densityLevel = ContentDensityLevel.MediumTiles;
        }

        _accentBar = new BoxView
        {
            WidthRequest = 3.5,
            HeightRequest = 15,
            CornerRadius = 2,
            VerticalOptions = LayoutOptions.Center
        };

        _titleLabel = new Label
        {
            FontAttributes = FontAttributes.Bold,
            FontSize = 13,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation,
            VerticalTextAlignment = TextAlignment.Center
        };

        _badgeLabel = new Label
        {
            FontSize = 10.5,
            FontFamily = "Consolas",
            FontAttributes = FontAttributes.Bold,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation,
            VerticalTextAlignment = TextAlignment.Center
        };

        _badgeBorder = new Border
        {
            StrokeThickness = 1,
            Padding = new Thickness(7, 1),
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            IsVisible = false,
            VerticalOptions = LayoutOptions.Center,
            Content = _badgeLabel
        };

        if (_supportsCollectionDensity)
        {
            _densitySlider = new DensityModeSwitch(
                maxStep: 3,
                initialStep: (int)_densityLevel,
                labelResolver: step =>
                {
                    var loc = LocalizationManager.Instance;
                    return step switch
                    {
                        0 => loc["DensitySummary"],
                        1 => loc["DensityList"],
                        2 => loc["DensityMedium"],
                        _ => loc["DensityLarge"]
                    };
                });

            _densitySlider.StepChanged += step =>
            {
                _densityLevel = (ContentDensityLevel)step;
                UpdateVisibilityStates();
                DensityChanged?.Invoke(_densityLevel);
                ViewModeChanged?.Invoke(_densityLevel == ContentDensityLevel.CompactList ? GroupViewMode.Table : GroupViewMode.Cards);
            };
        }
        else
        {
            _densitySlider = new DensityModeSwitch(
                maxStep: 2,
                initialStep: _scaleStep,
                labelResolver: step =>
                {
                    var loc = LocalizationManager.Instance;
                    return step switch
                    {
                        0 => loc["ScalePeek"],
                        1 => loc["ScaleNormal"],
                        _ => loc["ScaleExpanded"]
                    };
                });

            _densitySlider.StepChanged += step =>
            {
                _scaleStep = step;
                UpdateVisibilityStates();
                ScaleStepChanged?.Invoke(_scaleStep);
            };
        }

        var rightRow = new HorizontalStackLayout
        {
            Spacing = 8,
            VerticalOptions = LayoutOptions.Center
        };
        if (headerRightAccessory is not null)
        {
            rightRow.Children.Add(headerRightAccessory);
        }
        rightRow.Children.Add(_densitySlider);

        var leftRow = new HorizontalStackLayout
        {
            Spacing = 7,
            VerticalOptions = LayoutOptions.Center,
            Children = { _accentBar, _titleLabel, _badgeBorder }
        };

        // Spustelėjus antraštę greitai perjungiam tarp Glaustos (0) ir Vidutinės (1/2) būsenos
        var tapGesture = new TapGestureRecognizer();
        tapGesture.Tapped += (_, _) =>
        {
            if (_supportsCollectionDensity)
            {
                DensityLevel = _densityLevel == ContentDensityLevel.Summary
                    ? ContentDensityLevel.MediumTiles
                    : ContentDensityLevel.Summary;
            }
            else
            {
                ScaleStep = _scaleStep == 0 ? 1 : 0;
            }
        };
        leftRow.GestureRecognizers.Add(tapGesture);

        var headerGrid = new Grid
        {
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            },
            Padding = new Thickness(11, 5)
        };
        headerGrid.Add(leftRow, 0, 0);
        headerGrid.Add(rightRow, 1, 0);

        _headerBorder = new Border
        {
            StrokeThickness = 0,
            Content = headerGrid
        };

        _progressStrip = new SegmentedProgressStrip(height: 3)
        {
            IsVisible = false,
            Margin = new Thickness(11, 0, 11, 2)
        };

        _defaultPeekLabel = new Label
        {
            FontSize = 11.5,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation,
            TextColor = ThemeManager.Instance.TextMuted
        };

        _peekHost = new ContentView
        {
            Padding = new Thickness(12, 4, 12, 6),
            IsVisible = false,
            Content = _defaultPeekLabel
        };

        _bodyHost = new ContentView
        {
            Padding = new Thickness(11, 8, 11, 10),
            Content = bodyContent
        };

        var stack = new VerticalStackLayout
        {
            Spacing = 0,
            Children = { _headerBorder, _progressStrip, _peekHost, _bodyHost }
        };

        _outerBorder = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 10 },
            Margin = new Thickness(0, 0, 0, 8),
            Content = stack
        };

        Content = _outerBorder;

        ThemeManager.Instance.ThemeChanged += ApplyVisualState;
        LocalizationManager.Instance.PropertyChanged += (_, _) => ApplyVisualState();
        UpdateVisibilityStates();
        ApplyVisualState();
    }

    public ContentDensityLevel DensityLevel
    {
        get => _densityLevel;
        set
        {
            if (_densityLevel != value)
            {
                _densityLevel = value;
                _densitySlider.CurrentStep = (int)value;
                UpdateVisibilityStates();
                DensityChanged?.Invoke(_densityLevel);
            }
        }
    }

    public int ScaleStep
    {
        get => _scaleStep;
        set
        {
            int clamped = Math.Clamp(value, 0, 2);
            if (_scaleStep != clamped)
            {
                _scaleStep = clamped;
                _densitySlider.CurrentStep = clamped;
                UpdateVisibilityStates();
                ScaleStepChanged?.Invoke(_scaleStep);
            }
        }
    }

    public GroupViewMode CurrentViewMode
    {
        get => _densityLevel == ContentDensityLevel.CompactList ? GroupViewMode.Table : GroupViewMode.Cards;
        set => DensityLevel = value == GroupViewMode.Table ? ContentDensityLevel.CompactList : ContentDensityLevel.MediumTiles;
    }

    public void SetBadge(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            _badgeBorder.IsVisible = false;
            _badgeLabel.Text = string.Empty;
        }
        else
        {
            _badgeBorder.IsVisible = true;
            _badgeLabel.Text = text;
        }
    }

    public void SetProgressRatio(double? ratio01, Color? color = null)
    {
        if (ratio01 is null)
        {
            _progressStrip.IsVisible = false;
            return;
        }
        _progressStrip.IsVisible = true;
        _progressStrip.SetCompletionRatio(ratio01.Value, color);
    }

    public void SetProgressSegments(params (double Weight, Color Color)[] segments)
    {
        _progressStrip.IsVisible = segments.Length > 0 && segments.Any(s => s.Weight > 0);
        _progressStrip.SetSegments(segments);
    }

    public void SetPeekText(string? summarySnippet)
    {
        var loc = LocalizationManager.Instance;
        var clean = string.IsNullOrWhiteSpace(summarySnippet)
            ? loc["MsgEmptyPeek"]
            : summarySnippet.Replace("\r", " ").Replace("\n", " • ").Trim();
        _defaultPeekLabel.Text = clean;
        _peekHost.Content = _defaultPeekLabel;
    }

    public void SetPeekContent(View customPeekView)
    {
        _peekHost.Content = customPeekView;
    }

    private void UpdateVisibilityStates()
    {
        bool isCollapsedPeek = _supportsCollectionDensity
            ? _densityLevel == ContentDensityLevel.Summary
            : _scaleStep == 0;

        _peekHost.IsVisible = isCollapsedPeek;
        _bodyHost.IsVisible = !isCollapsedPeek;
    }

    public void ApplyVisualState()
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        _outerBorder.BackgroundColor = t.CardBackground;
        _outerBorder.Stroke = t.BorderColor;
        _headerBorder.BackgroundColor = t.CardHeaderBackground;
        _accentBar.Color = t.AccentCyan;

        _titleLabel.Text = loc[_titleKey];
        _titleLabel.TextColor = t.TextPrimary;

        _badgeBorder.BackgroundColor = t.ChipBackground;
        _badgeBorder.Stroke = t.ChipBorder;
        _badgeLabel.TextColor = t.ChipText;

        _defaultPeekLabel.TextColor = t.TextMuted;
        _densitySlider.RefreshLabel();
    }

    public static void StyleTabButton(Button btn, bool active, ThemeManager t)
    {
        btn.BackgroundColor = active ? t.ActiveTabBackground : t.InactiveTabBackground;
        btn.TextColor = active ? t.ActiveTabText : t.InactiveTabText;
        btn.BorderColor = active ? t.ActiveTabBorder : t.InactiveTabBorder;
        btn.BorderWidth = 1;
    }
}

/// <summary>
/// Kompaktiška „Suprogramuota Visata“ valdiklių gamykla (be vidinių WinUI rėmelių ir sumažintais tarpais).
/// </summary>
public static class SvUiFactory
{
    public static Entry CreateSingleLineEntry(string placeholder = "", bool isPassword = false, double minWidth = 150)
    {
        var t = ThemeManager.Instance;
        return new Entry
        {
            Placeholder = placeholder,
            IsPassword = isPassword,
            MinimumWidthRequest = minWidth,
            MinimumHeightRequest = 0,
            HeightRequest = 32,
            FontSize = 12.5,
            BackgroundColor = Colors.Transparent,
            TextColor = t.TextPrimary,
            PlaceholderColor = t.TextMuted,
            VerticalOptions = LayoutOptions.Center,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalOptions = LayoutOptions.Fill,
            ClearButtonVisibility = isPassword ? ClearButtonVisibility.Never : ClearButtonVisibility.WhileEditing
        };
    }

    public static Picker CreateSingleLinePicker(IEnumerable<string> items, int selectedIndex = 0, double minWidth = 155, string? titlePlaceholder = null)
    {
        var t = ThemeManager.Instance;
        var picker = new Picker
        {
            Title = titlePlaceholder ?? string.Empty,
            MinimumWidthRequest = minWidth,
            MinimumHeightRequest = 0,
            HeightRequest = 32,
            FontSize = 12.5,
            BackgroundColor = Colors.Transparent,
            TextColor = t.TextPrimary,
            TitleColor = t.TextMuted,
            VerticalOptions = LayoutOptions.Center,
            HorizontalOptions = LayoutOptions.Fill
        };
        foreach (var item in items)
        {
            picker.Items.Add(item);
        }
        if (picker.Items.Count > 0 && selectedIndex >= 0 && selectedIndex < picker.Items.Count)
        {
            picker.SelectedIndex = selectedIndex;
        }
        return picker;
    }

    public static Editor CreateMultilineEditor(string placeholder = "", double height = 90, bool keepDarkCode = false)
    {
        var t = ThemeManager.Instance;
        return new Editor
        {
            Placeholder = placeholder,
            HeightRequest = height,
            MinimumHeightRequest = 0,
            MinimumWidthRequest = 0,
            AutoSize = EditorAutoSizeOption.Disabled,
            FontSize = keepDarkCode ? 12.5 : 13,
            FontFamily = keepDarkCode ? "Consolas" : null,
            BackgroundColor = Colors.Transparent,
            TextColor = keepDarkCode ? t.KeepDarkText : t.TextPrimary,
            PlaceholderColor = keepDarkCode ? Color.FromArgb("#64748B") : t.TextMuted
        };
    }

    public static Border WrapFieldBorder(View control, bool keepDark = false)
    {
        var t = ThemeManager.Instance;
        bool isSingleLine = control is Entry or Picker or DatePicker or TimePicker;
        // Išskleidžiamieji sąrašai vizualiai atskiriami nuo teksto laukų: pakeltas fonas + akcentinė ▾ rodyklė (MauiProgram)
        bool isSelector = control is Picker or DatePicker or TimePicker;
        var background = keepDark
            ? t.KeepDarkBackground
            : (isSelector ? t.ElevatedSurface : t.InputBackground);
        return new Border
        {
            StrokeThickness = 1,
            Stroke = keepDark ? t.KeepDarkBorder : t.BorderColor,
            BackgroundColor = background,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            Padding = isSingleLine ? new Thickness(8, 0) : new Thickness(8, 3),
            HeightRequest = isSingleLine ? 34 : -1,
            VerticalOptions = isSingleLine ? LayoutOptions.Center : LayoutOptions.Fill,
            Content = control
        };
    }

    public static Label CreateFieldLabel(string text)
    {
        var t = ThemeManager.Instance;
        return new Label
        {
            Text = text,
            FontSize = 11.5,
            FontAttributes = FontAttributes.Bold,
            TextColor = t.TextSecondary,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation,
            Margin = new Thickness(0, 0, 0, 2)
        };
    }

    public static Button CreateActionButton(string text, bool primary = false, bool danger = false, double minWidth = 88)
    {
        var t = ThemeManager.Instance;
        // Profesionali 3 lygių hierarchija: Primary (užpildytas akcentas), Secondary (neutralus kontūras),
        // Danger (kontūrinis raudonas — destruktyvus veiksmas neturi dominuoti ekrane).
        var btn = new Button
        {
            Text = text,
            FontSize = 12.5,
            FontAttributes = FontAttributes.None,
            Padding = new Thickness(12, 4),
            HeightRequest = 32,
            MinimumHeightRequest = 0,
            MinimumWidthRequest = 0,
            CornerRadius = 6,
            BorderWidth = 1
        };

        if (danger)
        {
            btn.BackgroundColor = Colors.Transparent;
            btn.TextColor = t.AccentDanger;
            btn.BorderColor = t.AccentDanger.WithAlpha(0.55f);
        }
        else if (primary)
        {
            btn.BackgroundColor = t.PrimaryButtonBackground;
            btn.TextColor = t.PrimaryButtonText;
            btn.BorderColor = t.PrimaryButtonBackground;
            btn.FontAttributes = FontAttributes.Bold;
        }
        else
        {
            btn.BackgroundColor = t.SecondaryButtonBackground;
            btn.TextColor = t.TextPrimary;
            btn.BorderColor = t.BorderColor;
        }

        SvIcons.Attach(btn);
        return btn;
    }

    public static Border CreateTagChip(string text)
    {
        var t = ThemeManager.Instance;
        return new Border
        {
            BackgroundColor = t.ChipBackground,
            Stroke = t.ChipBorder,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 5 },
            Padding = new Thickness(6, 2),
            Margin = new Thickness(0, 0, 5, 3),
            Content = new Label
            {
                Text = text.StartsWith('#') ? text : $"#{text}",
                FontSize = 10.5,
                FontFamily = "Consolas",
                FontAttributes = FontAttributes.Bold,
                TextColor = t.ChipText,
                MaxLines = 1,
                LineBreakMode = LineBreakMode.TailTruncation
            }
        };
    }
}
