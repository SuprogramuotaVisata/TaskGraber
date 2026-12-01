using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Domain.Enums;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Controls;

/// <summary>
/// „Got it“ / „Mark it“ stiliaus dviejų ar kelių padėčių piliulės slankiklis (pvz. [LT | EN], [🌙 | ☀]),
/// užimantis minimaliai vietos vietoje atskirų didelių mygtukų.
/// </summary>
public sealed class SegmentedPillSlider : ContentView
{
    private readonly Border _trackBorder;
    private readonly HorizontalStackLayout _row;
    private readonly List<Border> _segmentBorders = new();
    private readonly List<Label> _segmentLabels = new();
    private string[] _options;
    private int _selectedIndex;

    public event Action<int>? SelectedIndexChanged;

    public SegmentedPillSlider(IEnumerable<string> options, int initialIndex = 0)
    {
        _options = options.ToArray();
        _selectedIndex = Math.Clamp(initialIndex, 0, Math.Max(0, _options.Length - 1));

        _row = new HorizontalStackLayout
        {
            Spacing = 2,
            VerticalOptions = LayoutOptions.Center
        };

        _trackBorder = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 14 },
            Padding = new Thickness(2),
            HeightRequest = 28,
            VerticalOptions = LayoutOptions.Center,
            Content = _row
        };

        RebuildSegments();
        Content = _trackBorder;
        // Kompaktiškas pagal turinį — neišsitempia per visą formos stulpelį
        HorizontalOptions = LayoutOptions.Start;
        ThemeManager.Instance.ThemeChanged += ApplyVisuals;
    }

    public int SelectedIndex
    {
        get => _selectedIndex;
        set
        {
            var clamped = Math.Clamp(value, 0, Math.Max(0, _options.Length - 1));
            if (_selectedIndex != clamped)
            {
                _selectedIndex = clamped;
                ApplyVisuals();
            }
        }
    }

    public void UpdateOptions(IEnumerable<string> options, int selectedIndex)
    {
        _options = options.ToArray();
        _selectedIndex = Math.Clamp(selectedIndex, 0, Math.Max(0, _options.Length - 1));
        RebuildSegments();
    }

    private void RebuildSegments()
    {
        _row.Children.Clear();
        _segmentBorders.Clear();
        _segmentLabels.Clear();

        for (int i = 0; i < _options.Length; i++)
        {
            int captured = i;
            var lbl = new Label
            {
                Text = _options[i],
                FontSize = 11,
                FontAttributes = FontAttributes.Bold,
                MaxLines = 1,
                LineBreakMode = LineBreakMode.TailTruncation,
                VerticalTextAlignment = TextAlignment.Center,
                HorizontalTextAlignment = TextAlignment.Center
            };

            var seg = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 12 },
                Padding = new Thickness(9, 3),
                VerticalOptions = LayoutOptions.Center,
                Content = lbl
            };

            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                if (_selectedIndex != captured)
                {
                    _selectedIndex = captured;
                    ApplyVisuals();
                    SelectedIndexChanged?.Invoke(_selectedIndex);
                }
            };
            seg.GestureRecognizers.Add(tap);

            _segmentBorders.Add(seg);
            _segmentLabels.Add(lbl);
            _row.Children.Add(seg);
        }

        ApplyVisuals();
    }

    public void ApplyVisuals()
    {
        var t = ThemeManager.Instance;
        _trackBorder.BackgroundColor = t.ElevatedSurface;
        _trackBorder.Stroke = t.BorderColor;

        for (int i = 0; i < _segmentBorders.Count; i++)
        {
            bool active = i == _selectedIndex;
            _segmentBorders[i].BackgroundColor = active ? t.AccentCyan : Colors.Transparent;
            _segmentLabels[i].TextColor = active ? Colors.White : t.TextSecondary;
        }
    }
}

/// <summary>
/// Kompaktiškas vaizdo tankio jungiklis (Windows Explorer „View“ mygtukų stilius):
/// kiekviena padėtis — atskira piktograma su paaiškinimu (tooltip), aktyvi paryškinta.
/// Pakeičia ankstesnį Slider valdiklį, kuris diskrečioms reikšmėms buvo neaiškus ir sunkiai valdomas.
/// </summary>
public sealed class DensityModeSwitch : ContentView
{
    private readonly Border _track;
    private readonly HorizontalStackLayout _row;
    private readonly List<Border> _segments = new();
    private readonly List<Label> _icons = new();
    private readonly int _maxStep;
    private readonly Func<int, string> _labelResolver;
    private int _currentStep;

    public event Action<int>? StepChanged;

    public DensityModeSwitch(int maxStep, int initialStep, Func<int, string> labelResolver)
    {
        _maxStep = Math.Max(1, maxStep);
        _currentStep = Math.Clamp(initialStep, 0, _maxStep);
        _labelResolver = labelResolver;

        _row = new HorizontalStackLayout { Spacing = 1, VerticalOptions = LayoutOptions.Center };
        _track = new Border
        {
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 7 },
            Padding = new Thickness(2),
            VerticalOptions = LayoutOptions.Center,
            Content = _row
        };

        for (int i = 0; i <= _maxStep; i++)
        {
            int captured = i;
            var icon = new Label
            {
                FontSize = 12,
                HorizontalTextAlignment = TextAlignment.Center,
                VerticalTextAlignment = TextAlignment.Center
            };
            var seg = new Border
            {
                StrokeThickness = 0,
                StrokeShape = new RoundRectangle { CornerRadius = 5 },
                WidthRequest = 26,
                HeightRequest = 22,
                Content = icon
            };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                if (_currentStep == captured) return;
                _currentStep = captured;
                ApplyVisuals();
                StepChanged?.Invoke(_currentStep);
            };
            seg.GestureRecognizers.Add(tap);
            _segments.Add(seg);
            _icons.Add(icon);
            _row.Children.Add(seg);
        }

        Content = _track;
        ThemeManager.Instance.ThemeChanged += ApplyVisuals;
        LocalizationManager.Instance.PropertyChanged += (_, _) => RefreshLabel();
        RefreshLabel();
    }

    public int CurrentStep
    {
        get => _currentStep;
        set
        {
            _currentStep = Math.Clamp(value, 0, _maxStep);
            ApplyVisuals();
        }
    }

    public void RefreshLabel()
    {
        for (int i = 0; i < _segments.Count; i++)
        {
            var full = _labelResolver(i);
            _icons[i].Text = ExtractIcon(full);
            ToolTipProperties.SetText(_segments[i], full);
            SemanticProperties.SetDescription(_segments[i], full);
        }
        ApplyVisuals();
    }

    private void ApplyVisuals()
    {
        var t = ThemeManager.Instance;
        _track.BackgroundColor = t.ElevatedSurface;
        _track.Stroke = t.BorderColor;
        for (int i = 0; i < _segments.Count; i++)
        {
            bool active = i == _currentStep;
            _segments[i].BackgroundColor = active ? t.AccentCyan : Colors.Transparent;
            _icons[i].TextColor = active ? Colors.White : t.TextSecondary;
        }
    }

    /// <summary>Iš lokalizuoto teksto „▤ Vidutinis“ paima piktogramą; jei jos nėra — pirmą raidę.</summary>
    private static string ExtractIcon(string label)
    {
        var trimmed = (label ?? string.Empty).Trim();
        if (trimmed.Length == 0) return "•";
        var first = trimmed.Split(' ', 2)[0];
        return first.Any(char.IsLetterOrDigit) ? first[..1].ToUpperInvariant() : first;
    }
}

/// <summary>
/// Užduoties gyvavimo ciklo eigos juosta (Nauja → Vykdoma → Testuojama → Išspręsta → Archyvuota).
/// Būsena yra eiga, todėl rodoma kaip žingsninė progreso juosta: užpildyta iki dabartinės būsenos,
/// kiekvienas segmentas paspaudžiamas ir turi paaiškinimą.
/// </summary>
public sealed class LifecycleStepBar : ContentView
{
    private const double BarHeight = 6;
    private const double HitAreaHeight = 24;
    private readonly Label _statusLabel;
    private readonly List<BoxView> _bars = new();
    private readonly List<ContentView> _hitAreas = new();
    private readonly int _maxStep;
    private readonly Func<int, string> _labelResolver;
    private int _currentStep;

    public event Action<int>? StepChanged;

    public LifecycleStepBar(int maxStep, int initialStep, Func<int, string> labelResolver)
    {
        _maxStep = Math.Max(1, maxStep);
        _currentStep = Math.Clamp(initialStep, 0, _maxStep);
        _labelResolver = labelResolver;

        _statusLabel = new Label
        {
            FontSize = 12,
            FontAttributes = FontAttributes.Bold,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation,
            VerticalTextAlignment = TextAlignment.Center,
            WidthRequest = 86
        };

        var stepsGrid = new Grid { ColumnSpacing = 3, VerticalOptions = LayoutOptions.Center };
        for (int i = 0; i <= _maxStep; i++)
        {
            int captured = i;
            stepsGrid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Star });
            var bar = new BoxView
            {
                HeightRequest = BarHeight,
                CornerRadius = BarHeight / 2,
                VerticalOptions = LayoutOptions.Center
            };
            // Paspaudimo plotas didesnis nei pati juosta — lengviau pataikyti pele ir pirštu
            var hit = new ContentView { HeightRequest = HitAreaHeight, BackgroundColor = Colors.Transparent, Content = bar };
            var tap = new TapGestureRecognizer();
            tap.Tapped += (_, _) =>
            {
                if (_currentStep == captured) return;
                _currentStep = captured;
                ApplyVisuals();
                StepChanged?.Invoke(_currentStep);
            };
            hit.GestureRecognizers.Add(tap);
            _bars.Add(bar);
            _hitAreas.Add(hit);
            stepsGrid.Add(hit, i, 0);
        }

        var layout = new Grid
        {
            ColumnSpacing = 8,
            VerticalOptions = LayoutOptions.Center,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };
        layout.Add(_statusLabel, 0, 0);
        layout.Add(stepsGrid, 1, 0);
        Content = layout;

        ThemeManager.Instance.ThemeChanged += ApplyVisuals;
        LocalizationManager.Instance.PropertyChanged += (_, _) => ApplyVisuals();
        ApplyVisuals();
    }

    public int CurrentStep
    {
        get => _currentStep;
        set
        {
            _currentStep = Math.Clamp(value, 0, _maxStep);
            ApplyVisuals();
        }
    }

    private void ApplyVisuals()
    {
        var t = ThemeManager.Instance;
        bool done = _currentStep >= _maxStep - 1; // Išspręsta arba Archyvuota
        var fill = done ? t.AccentEmerald : t.AccentCyan;
        _statusLabel.Text = _labelResolver(_currentStep);
        _statusLabel.TextColor = fill;
        for (int i = 0; i < _bars.Count; i++)
        {
            _bars[i].Color = i <= _currentStep ? fill : t.SubtleBorderColor;
            ToolTipProperties.SetText(_hitAreas[i], _labelResolver(i));
        }
    }
}

/// <summary>
/// „Got it“ stiliaus plona kelių spalvų segmentinė progreso ir proporcijų juosta (pvz. +Diff/-Diff arba Būsenų santykis).
/// </summary>
public sealed class SegmentedProgressStrip : ContentView
{
    private readonly Grid _barGrid;
    private readonly Border _clipBorder;

    public SegmentedProgressStrip(double height = 5)
    {
        _barGrid = new Grid
        {
            ColumnSpacing = 1,
            HeightRequest = height
        };

        _clipBorder = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = height / 2.0 },
            HeightRequest = height,
            BackgroundColor = ThemeManager.Instance.SubtleBorderColor,
            Content = _barGrid
        };

        Content = _clipBorder;
        ThemeManager.Instance.ThemeChanged += () => _clipBorder.BackgroundColor = ThemeManager.Instance.SubtleBorderColor;
    }

    public void SetSegments(params (double Weight, Color Color)[] segments)
    {
        _barGrid.Children.Clear();
        _barGrid.ColumnDefinitions.Clear();

        var valid = segments.Where(s => s.Weight > 0).ToList();
        if (valid.Count == 0)
        {
            return;
        }

        for (int i = 0; i < valid.Count; i++)
        {
            _barGrid.ColumnDefinitions.Add(new ColumnDefinition
            {
                Width = new GridLength(valid[i].Weight, GridUnitType.Star)
            });
            _barGrid.Add(new BoxView
            {
                Color = valid[i].Color,
                HorizontalOptions = LayoutOptions.Fill,
                VerticalOptions = LayoutOptions.Fill
            }, i, 0);
        }
    }

    public void SetCompletionRatio(double ratio01, Color? fillColor = null)
    {
        var clamped = Math.Clamp(ratio01, 0.0, 1.0);
        var activeColor = fillColor ?? (clamped >= 0.99 ? ThemeManager.Instance.AccentEmerald : ThemeManager.Instance.AccentCyan);
        if (clamped <= 0.001)
        {
            SetSegments((1.0, ThemeManager.Instance.SubtleBorderColor));
            return;
        }
        if (clamped >= 0.999)
        {
            SetSegments((1.0, activeColor));
            return;
        }
        SetSegments(
            (clamped, activeColor),
            (1.0 - clamped, ThemeManager.Instance.SubtleBorderColor));
    }
}
