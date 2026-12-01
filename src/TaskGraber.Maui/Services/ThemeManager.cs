using System.ComponentModel;
using TaskGraber.Domain.Enums;

namespace TaskGraber.Services;

/// <summary>
/// „Suprogramuota Visata“ (Coded Universe) Dark / Light temų valdiklis su griežtu WCAG 2.1 AAA kontrastu
/// ir apsaugotomis tamsos zonomis (.keep-dark) terminalams, T-SQL ir Git Diff kodui.
/// </summary>
public sealed class ThemeManager : INotifyPropertyChanged
{
    public static ThemeManager Instance { get; } = new();

    private AppThemePreference _currentTheme = AppThemePreference.Dark;

    public event PropertyChangedEventHandler? PropertyChanged;
    public event Action? ThemeChanged;

    public AppThemePreference CurrentTheme
    {
        get => _currentTheme;
        set
        {
            if (_currentTheme != value)
            {
                _currentTheme = value;
                if (Microsoft.Maui.Controls.Application.Current is not null)
                {
                    Microsoft.Maui.Controls.Application.Current.UserAppTheme =
                        value == AppThemePreference.Light ? AppTheme.Light : AppTheme.Dark;
                }
                PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
                ThemeChanged?.Invoke();
            }
        }
    }

    public bool IsLight => _currentTheme == AppThemePreference.Light;

    // Pagrindiniai paviršiai
    public Color PageBackground => IsLight ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#020617");
    public Color SidebarBackground => IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#090D16");
    public Color CardBackground => IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#0F172A");
    public Color CardHeaderBackground => IsLight ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#131D33");
    public Color ElevatedSurface => IsLight ? Color.FromArgb("#F8FAFC") : Color.FromArgb("#1E293B");
    public Color InputBackground => IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#090D16");
    public Color BorderColor => IsLight ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#334155");
    public Color SubtleBorderColor => IsLight ? Color.FromArgb("#E2E8F0") : Color.FromArgb("#1E293B");

    // Griežtas WCAG 2.1 AAA tekstų kontrastas (jokių pilkų raidžių pilkame fone!)
    public Color TextPrimary => IsLight ? Color.FromArgb("#0F172A") : Color.FromArgb("#F8FAFC");
    public Color TextSecondary => IsLight ? Color.FromArgb("#334155") : Color.FromArgb("#CBD5E1");
    public Color TextMuted => IsLight ? Color.FromArgb("#475569") : Color.FromArgb("#94A3B8");

    // Vieninga skirtukų (Tabs / Nav) sistema pagal SKILL.md
    public Color ActiveTabBackground => IsLight ? Color.FromArgb("#0F172A") : Color.FromArgb("#0E3A47");
    public Color ActiveTabText => IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#67E8F9");
    public Color ActiveTabBorder => IsLight ? Color.FromArgb("#0F172A") : Color.FromArgb("#06B6D4");

    public Color InactiveTabBackground => IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#0F172A");
    public Color InactiveTabText => IsLight ? Color.FromArgb("#334155") : Color.FromArgb("#CBD5E1");
    public Color InactiveTabBorder => IsLight ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#334155");

    // Žymos (#tags / chips)
    public Color ChipBackground => IsLight ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#1E293B");
    public Color ChipText => IsLight ? Color.FromArgb("#0F172A") : Color.FromArgb("#67E8F9");
    public Color ChipBorder => IsLight ? Color.FromArgb("#CBD5E1") : Color.FromArgb("#0E7490");

    // Akcentų spalvos
    public Color AccentCyan => IsLight ? Color.FromArgb("#0369A1") : Color.FromArgb("#06B6D4");
    public Color AccentViolet => IsLight ? Color.FromArgb("#6D28D9") : Color.FromArgb("#8B5CF6");
    public Color AccentEmerald => IsLight ? Color.FromArgb("#047857") : Color.FromArgb("#10B981");
    public Color AccentAmber => IsLight ? Color.FromArgb("#B45309") : Color.FromArgb("#F59E0B");
    public Color AccentDanger => IsLight ? Color.FromArgb("#B91C1C") : Color.FromArgb("#EF4444");

    public Color PrimaryButtonBackground => IsLight ? Color.FromArgb("#0F172A") : Color.FromArgb("#0891B2");
    public Color PrimaryButtonText => Color.FromArgb("#FFFFFF");
    public Color SecondaryButtonBackground => IsLight ? Color.FromArgb("#FFFFFF") : Color.FromArgb("#162033");

    // Šoninė navigacija (Fluent / VS Code stilius: be rėmelių, akcentinis indikatorius kairėje)
    public Color NavItemHoverBackground => IsLight ? Color.FromArgb("#F1F5F9") : Color.FromArgb("#111A2B");
    public Color NavItemActiveBackground => IsLight ? Color.FromArgb("#E0F2FE") : Color.FromArgb("#0C2A36");
    public Color NavItemActiveText => IsLight ? Color.FromArgb("#0F172A") : Color.FromArgb("#F8FAFC");
    public Color NavItemText => IsLight ? Color.FromArgb("#334155") : Color.FromArgb("#94A3B8");
    public Color NavSectionLabel => IsLight ? Color.FromArgb("#64748B") : Color.FromArgb("#64748B");

    // Pokalbio lango spalvinis atskyrimas (Vartotojas vs DI Agentas)
    public Color UserBubbleBackground => IsLight ? Color.FromArgb("#E0F2FE") : Color.FromArgb("#0C3547");
    public Color UserBubbleBorder => IsLight ? Color.FromArgb("#0284C7") : Color.FromArgb("#06B6D4");
    public Color UserBubbleText => IsLight ? Color.FromArgb("#0C4A6E") : Color.FromArgb("#F0F9FF");

    public Color AgentBubbleBackground => IsLight ? Color.FromArgb("#F3E8FF") : Color.FromArgb("#1E1B3A");
    public Color AgentBubbleBorder => IsLight ? Color.FromArgb("#7C3AED") : Color.FromArgb("#8B5CF6");
    public Color AgentBubbleText => IsLight ? Color.FromArgb("#2E1065") : Color.FromArgb("#F5F3FF");

    // Apsaugotos tamsos zonos (.keep-dark) — visada tamsios tiek Dark, tiek Light režime!
    public Color KeepDarkBackground => Color.FromArgb("#090D16");
    public Color KeepDarkBorder => Color.FromArgb("#1E293B");
    public Color KeepDarkText => Color.FromArgb("#F8FAFC");

    // Git / TFS Diff spalvos (.keep-dark fone)
    public Color DiffAddedBackground => Color.FromArgb("#093824");
    public Color DiffAddedText => Color.FromArgb("#6EE7B7");
    public Color DiffRemovedBackground => Color.FromArgb("#45121B");
    public Color DiffRemovedText => Color.FromArgb("#FCA5A5");
    public Color DiffHunkBackground => Color.FromArgb("#112840");
    public Color DiffHunkText => Color.FromArgb("#67E8F9");
    public Color DiffHeaderText => Color.FromArgb("#C4B5FD");
}
