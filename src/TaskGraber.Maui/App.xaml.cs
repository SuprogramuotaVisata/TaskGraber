using TaskGraber.Views;

namespace TaskGraber;

public partial class App : Microsoft.Maui.Controls.Application
{
    private readonly IServiceProvider _services;

    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
    }

    protected override Window CreateWindow(IActivationState? activationState)
    {
        var mainPage = _services.GetRequiredService<MainShellPage>();
        return new Window(mainPage)
        {
            Title = "TaskGraber • Suprogramuota Visata",
            Width = 1420,
            Height = 900,
            MinimumWidth = 960,
            MinimumHeight = 640
        };
    }
}
