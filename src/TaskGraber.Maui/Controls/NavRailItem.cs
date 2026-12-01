using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Services;

namespace TaskGraber.Controls;

/// <summary>
/// Šoninės navigacijos elementas (Fluent / VS Code stilius): be rėmelio, monochromatinė Fluent piktograma,
/// akcentinis vertikalus indikatorius kairėje aktyviam puslapiui ir subtilus fonas užvedus pelę.
/// </summary>
public sealed class NavRailItem : ContentView
{
    private const double ItemHeight = 36;
    private readonly Border _container;
    private readonly BoxView _indicator;
    private readonly Label _iconLabel;
    private readonly Label _textLabel;
    private readonly Color? _accentOverride;
    private bool _isActive;
    private bool _isHovered;

    public event EventHandler? Tapped;

    public NavRailItem(string glyph, string text, Color? accentOverride = null)
    {
        _accentOverride = accentOverride;

        _indicator = new BoxView
        {
            WidthRequest = 3,
            HeightRequest = 18,
            CornerRadius = 1.5,
            VerticalOptions = LayoutOptions.Center
        };

        _iconLabel = new Label
        {
            Text = glyph,
            FontFamily = SvIcons.FontFamily,
            FontSize = 15,
            WidthRequest = 20,
            HorizontalTextAlignment = TextAlignment.Center,
            VerticalTextAlignment = TextAlignment.Center
        };

        _textLabel = new Label
        {
            Text = text,
            FontSize = 13,
            MaxLines = 1,
            LineBreakMode = LineBreakMode.TailTruncation,
            VerticalTextAlignment = TextAlignment.Center
        };

        var grid = new Grid
        {
            ColumnSpacing = 10,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star }
            }
        };
        grid.Add(_indicator, 0, 0);
        grid.Add(_iconLabel, 1, 0);
        grid.Add(_textLabel, 2, 0);

        _container = new Border
        {
            StrokeThickness = 0,
            StrokeShape = new RoundRectangle { CornerRadius = 6 },
            HeightRequest = ItemHeight,
            Padding = new Thickness(4, 0, 10, 0),
            Content = grid
        };

        var tap = new TapGestureRecognizer();
        tap.Tapped += (_, _) => Tapped?.Invoke(this, EventArgs.Empty);
        _container.GestureRecognizers.Add(tap);

        var pointer = new PointerGestureRecognizer();
        pointer.PointerEntered += (_, _) => { _isHovered = true; ApplyVisuals(); };
        pointer.PointerExited += (_, _) => { _isHovered = false; ApplyVisuals(); };
        _container.GestureRecognizers.Add(pointer);

        SemanticProperties.SetDescription(_container, text);
        Content = _container;
        ThemeManager.Instance.ThemeChanged += ApplyVisuals;
        ApplyVisuals();
    }

    public bool IsActive
    {
        get => _isActive;
        set
        {
            _isActive = value;
            ApplyVisuals();
        }
    }

    public string Text
    {
        get => _textLabel.Text;
        set
        {
            _textLabel.Text = value;
            SemanticProperties.SetDescription(_container, value);
        }
    }

    public void ApplyVisuals()
    {
        var t = ThemeManager.Instance;
        var accent = _accentOverride ?? t.AccentCyan;

        _container.BackgroundColor = _isActive
            ? t.NavItemActiveBackground
            : (_isHovered ? t.NavItemHoverBackground : Colors.Transparent);
        _indicator.Color = _isActive ? accent : Colors.Transparent;
        _iconLabel.TextColor = _isActive || _accentOverride is not null ? accent : t.NavItemText;
        _textLabel.TextColor = _isActive || _isHovered ? t.NavItemActiveText : t.NavItemText;
        _textLabel.FontAttributes = _isActive ? FontAttributes.Bold : FontAttributes.None;
    }
}
