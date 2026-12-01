using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Services;

namespace TaskGraber.Controls;

/// <summary>
/// Analogas DirbuLt „AppSearchBox“ valdikliui: vieningas paieškos laukas be vidinių WinUI rėmelių,
/// su paieškos piktograma, placeholderiu ir greito išvalymo (✕) mygtuku.
/// </summary>
public sealed class AppSearchBox : ContentView
{
    private readonly Border _containerBorder;
    private readonly Label _iconLabel;
    private readonly Entry _entry;
    private readonly Button _clearBtn;

    public event EventHandler? SearchSubmitted;
    public event EventHandler<TextChangedEventArgs>? TextChanged;

    public AppSearchBox(string placeholder = "", double minWidth = 240)
    {
        var t = ThemeManager.Instance;

        _iconLabel = new Label
        {
            Text = "🔍",
            FontSize = 12,
            TextColor = t.TextMuted,
            VerticalOptions = LayoutOptions.Center,
            VerticalTextAlignment = TextAlignment.Center
        };

        _entry = new Entry
        {
            Placeholder = placeholder,
            PlaceholderColor = t.TextMuted,
            TextColor = t.TextPrimary,
            BackgroundColor = Colors.Transparent,
            FontSize = 13,
            MinimumHeightRequest = 0,
            MinimumWidthRequest = 0,
            HeightRequest = 34,
            VerticalOptions = LayoutOptions.Center,
            VerticalTextAlignment = TextAlignment.Center,
            HorizontalOptions = LayoutOptions.Fill,
            ClearButtonVisibility = ClearButtonVisibility.Never
        };

        _clearBtn = new Button
        {
            Text = "✕",
            IsVisible = false,
            BackgroundColor = Colors.Transparent,
            TextColor = t.TextMuted,
            BorderWidth = 0,
            FontSize = 11,
            FontAttributes = FontAttributes.Bold,
            Padding = Thickness.Zero,
            WidthRequest = 24,
            HeightRequest = 24,
            MinimumWidthRequest = 0,
            MinimumHeightRequest = 0,
            VerticalOptions = LayoutOptions.Center
        };

        _entry.TextChanged += (s, e) =>
        {
            _clearBtn.IsVisible = !string.IsNullOrEmpty(e.NewTextValue);
            TextChanged?.Invoke(this, e);
        };
        _entry.Completed += (_, _) => SearchSubmitted?.Invoke(this, EventArgs.Empty);

        _clearBtn.Clicked += (_, _) =>
        {
            _entry.Text = string.Empty;
            SearchSubmitted?.Invoke(this, EventArgs.Empty);
        };

        var grid = new Grid
        {
            ColumnSpacing = 6,
            VerticalOptions = LayoutOptions.Center,
            ColumnDefinitions =
            {
                new ColumnDefinition { Width = GridLength.Auto },
                new ColumnDefinition { Width = GridLength.Star },
                new ColumnDefinition { Width = GridLength.Auto }
            }
        };
        grid.Add(_iconLabel, 0, 0);
        grid.Add(_entry, 1, 0);
        grid.Add(_clearBtn, 2, 0);

        _containerBorder = new Border
        {
            BackgroundColor = t.InputBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 8 },
            HeightRequest = 38,
            MinimumWidthRequest = minWidth,
            Padding = new Thickness(10, 0),
            VerticalOptions = LayoutOptions.Center,
            Content = grid
        };

        Content = _containerBorder;
        ThemeManager.Instance.ThemeChanged += ApplyTheme;
    }

    public string Text
    {
        get => _entry.Text ?? string.Empty;
        set => _entry.Text = value;
    }

    public string Placeholder
    {
        get => _entry.Placeholder ?? string.Empty;
        set => _entry.Placeholder = value;
    }

    public void ApplyTheme()
    {
        var t = ThemeManager.Instance;
        _containerBorder.BackgroundColor = t.InputBackground;
        _containerBorder.Stroke = t.BorderColor;
        _iconLabel.TextColor = t.TextMuted;
        _entry.TextColor = t.TextPrimary;
        _entry.PlaceholderColor = t.TextMuted;
        _clearBtn.TextColor = t.TextMuted;
    }
}
