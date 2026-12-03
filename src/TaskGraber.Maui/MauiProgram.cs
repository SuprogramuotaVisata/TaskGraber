using Microsoft.Extensions.Logging;
using TaskGraber.Application.Services;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Infrastructure.Persistence;
using TaskGraber.Infrastructure.Services;
using TaskGraber.Views;

namespace TaskGraber;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("OpenSans-Regular.ttf", "OpenSansRegular");
                fonts.AddFont("OpenSans-Semibold.ttf", "OpenSansSemibold");
            });

        // SOLID & DDD Dependency Injection registracija
        // Portatyvus režimas: aplankas „data“ šalia TaskGraber.exe → duomenys saugomi jame (be %LOCALAPPDATA%)
        builder.Services.AddSingleton<ObjectBoxNoSqlStore>(_ => new ObjectBoxNoSqlStore(portableDataRoot: PortableDataLocator.Detect()));
        builder.Services.AddSingleton<ITaskRepository>(sp => sp.GetRequiredService<ObjectBoxNoSqlStore>());
        builder.Services.AddSingleton<IBinaryAttachmentRepository>(sp => sp.GetRequiredService<ObjectBoxNoSqlStore>());
        builder.Services.AddSingleton<IAiChatRepository>(sp => sp.GetRequiredService<ObjectBoxNoSqlStore>());
        builder.Services.AddSingleton<ISqlExecutionRepository>(sp => sp.GetRequiredService<ObjectBoxNoSqlStore>());
        builder.Services.AddSingleton<ITaskHistoryRepository>(sp => sp.GetRequiredService<ObjectBoxNoSqlStore>());
        builder.Services.AddSingleton<ISettingsRepository>(sp => sp.GetRequiredService<ObjectBoxNoSqlStore>());
        builder.Services.AddSingleton<IObjectBoxDatabaseInspector>(sp => sp.GetRequiredService<ObjectBoxNoSqlStore>());

        builder.Services.AddSingleton<IDiffService, GitTfsDiffService>();
        builder.Services.AddSingleton<ISqlTestRunnerService, MultiProviderSqlRunnerService>();
        builder.Services.AddSingleton<IAiAgentClientService, AiAgentClientService>();
        builder.Services.AddSingleton<IMarkdownTaskExporter, MarkdownTaskExporterService>();
        builder.Services.AddSingleton<TaskWorkspaceService>();

        builder.Services.AddSingleton<MainShellPage>();

#if WINDOWS
        static void StripNamedTemplateBorders(Microsoft.UI.Xaml.DependencyObject parent)
        {
            int count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(parent);
            for (int i = 0; i < count; i++)
            {
                var child = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(parent, i);
                if (child is Microsoft.UI.Xaml.Controls.Border b &&
                    (b.Name == "Background" ||
                     b.Name == "BorderElement" ||
                     b.Name == "LayoutRoot" ||
                     b.Name == "HighlightBackground" ||
                     b.Name == "FocusedBorder"))
                {
                    b.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
                    b.BorderBrush = null;
                    b.Background = null;
                }
                StripNamedTemplateBorders(child);
            }
        }

        static void AttachBorderlessLifecycle(Microsoft.UI.Xaml.FrameworkElement pv)
        {
            pv.Loaded += (_, _) => StripNamedTemplateBorders(pv);
            pv.GotFocus += (_, _) => StripNamedTemplateBorders(pv);
            pv.PointerEntered += (_, _) => StripNamedTemplateBorders(pv);
            pv.SizeChanged += (_, _) => StripNamedTemplateBorders(pv);
        }

        // Pašaliname vidinius WinUI rėmelius ir fonus (pagal DirbuLt standartą), kad nebūtų dvigubų kontūrų
        Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("CleanPicker", (handler, _) =>
        {
            var pv = handler.PlatformView;
            pv.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            pv.Background = null;
            pv.MinHeight = 0;
            pv.MinWidth = 0;
            pv.Padding = new Microsoft.UI.Xaml.Thickness(4, 0, 0, 0);
            pv.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            pv.VerticalContentAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            pv.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch;
            pv.HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Left;

            // Ryški akcentinė ▾ rodyklė visose būsenose — ComboBox aiškiai atskiriamas nuo paprasto teksto lauko.
            // Per resursus, nes VisualState Setter'iai perrašytų lokaliai nustatytą Foreground.
            var glyphBrush = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                Microsoft.Maui.Platform.ColorExtensions.ToWindowsColor(TaskGraber.Services.ThemeManager.Instance.AccentCyan));
            foreach (var key in new[]
                     {
                         "ComboBoxDropDownGlyphForeground",
                         "ComboBoxDropDownGlyphForegroundFocused",
                         "ComboBoxDropDownGlyphForegroundFocusedPressed",
                         "ComboBoxDropDownGlyphForegroundPointerOver",
                         "ComboBoxDropDownGlyphForegroundPressed"
                     })
            {
                pv.Resources[key] = glyphBrush;
            }
            AttachBorderlessLifecycle(pv);
        });

        // WinUI Picker.Title atvaizduoja kaip Header VIRŠ lauko — 34px aukštyje jis apkarpo turinį ir nustumia rodyklę.
        // Rodome jį kaip placeholder tekstą lauko viduje.
        static void ApplyPickerPlaceholder(Microsoft.Maui.Handlers.IPickerHandler handler, IPicker view)
        {
            var pv = handler.PlatformView;
            pv.Header = null;
            pv.HeaderTemplate = null;
            pv.PlaceholderText = view.Title ?? string.Empty;
            pv.PlaceholderForeground = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                Microsoft.Maui.Platform.ColorExtensions.ToWindowsColor(TaskGraber.Services.ThemeManager.Instance.TextMuted));
        }
        Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping(nameof(IPicker.Title), ApplyPickerPlaceholder);
        Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping(nameof(IPicker.TitleColor), ApplyPickerPlaceholder);
        Microsoft.Maui.Handlers.PickerHandler.Mapper.AppendToMapping("SvPickerPlaceholderOnLoad", (handler, view) =>
            handler.PlatformView.Loaded += (_, _) => ApplyPickerPlaceholder(handler, view));

        Microsoft.Maui.Handlers.SearchBarHandler.Mapper.AppendToMapping("CleanSearchBar", (handler, _) =>
        {
            var pv = handler.PlatformView;
            pv.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            pv.Background = null;
            pv.MinHeight = 0;
            pv.MinWidth = 0;
            pv.Padding = new Microsoft.UI.Xaml.Thickness(0);
            pv.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            pv.VerticalContentAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            AttachBorderlessLifecycle(pv);
        });

        Microsoft.Maui.Handlers.EntryHandler.Mapper.AppendToMapping("CleanEntry", (handler, _) =>
        {
            var pv = handler.PlatformView;
            pv.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            pv.Background = null;
            pv.MinHeight = 0;
            pv.MinWidth = 0;
            pv.Padding = new Microsoft.UI.Xaml.Thickness(2, 0, 2, 0);
            pv.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            pv.VerticalContentAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            AttachBorderlessLifecycle(pv);
        });

        Microsoft.Maui.Handlers.DatePickerHandler.Mapper.AppendToMapping("CleanDatePicker", (handler, _) =>
        {
            var pv = handler.PlatformView;
            pv.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            pv.Background = null;
            pv.MinHeight = 0;
            pv.MinWidth = 0;
            pv.Padding = new Microsoft.UI.Xaml.Thickness(2, 0, 2, 0);
            pv.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            pv.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch;
            pv.HorizontalContentAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch;
            AttachBorderlessLifecycle(pv);
        });

        Microsoft.Maui.Handlers.TimePickerHandler.Mapper.AppendToMapping("CleanTimePicker", (handler, _) =>
        {
            var pv = handler.PlatformView;
            pv.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            pv.Background = null;
            pv.MinHeight = 0;
            pv.MinWidth = 0;
            pv.Padding = new Microsoft.UI.Xaml.Thickness(2, 0, 2, 0);
            pv.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            pv.HorizontalAlignment = Microsoft.UI.Xaml.HorizontalAlignment.Stretch;
            AttachBorderlessLifecycle(pv);
        });

        Microsoft.Maui.Handlers.EditorHandler.Mapper.AppendToMapping("CleanEditor", (handler, _) =>
        {
            var pv = handler.PlatformView;
            pv.BorderThickness = new Microsoft.UI.Xaml.Thickness(0);
            pv.Background = null;
            pv.MinHeight = 0;
            pv.MinWidth = 0;
            pv.Padding = new Microsoft.UI.Xaml.Thickness(2, 4, 2, 4);
            // Ilgas tekstas fiksuoto aukščio lauke: vidinis vertikalus scroll su matoma juosta, eilučių laužymas
            pv.TextWrapping = Microsoft.UI.Xaml.TextWrapping.Wrap;
            Microsoft.UI.Xaml.Controls.ScrollViewer.SetVerticalScrollBarVisibility(pv, Microsoft.UI.Xaml.Controls.ScrollBarVisibility.Auto);
            Microsoft.UI.Xaml.Controls.ScrollViewer.SetVerticalScrollMode(pv, Microsoft.UI.Xaml.Controls.ScrollMode.Enabled);
            Microsoft.UI.Xaml.Controls.ScrollViewer.SetIsVerticalRailEnabled(pv, true);
            AttachBorderlessLifecycle(pv);
        });

        Microsoft.Maui.Handlers.CheckBoxHandler.Mapper.AppendToMapping("CleanCheckBox", (handler, _) =>
        {
            var pv = handler.PlatformView;
            pv.MinWidth = 0;
            pv.MinHeight = 0;
            pv.Padding = new Microsoft.UI.Xaml.Thickness(0);
            pv.Margin = new Microsoft.UI.Xaml.Thickness(0);
            pv.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
        });

        // Mygtukų tekste naudojamos „Segoe Fluent Icons“ piktogramos (SvIcons): pridedame jį kaip atsarginį šriftą,
        // kad Private Use Area simboliai būtų piešiami piktogramomis, o tekstas liktų programos šriftu.
        static void ApplyIconFontFallback(Microsoft.UI.Xaml.DependencyObject element)
        {
            if (element is Microsoft.UI.Xaml.Controls.Control control)
            {
                control.FontFamily = WithIconFallback(control.FontFamily);
            }
            else if (element is Microsoft.UI.Xaml.Controls.TextBlock textBlock)
            {
                textBlock.FontFamily = WithIconFallback(textBlock.FontFamily);
            }

            int count = Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChildrenCount(element);
            for (int i = 0; i < count; i++)
            {
                ApplyIconFontFallback(Microsoft.UI.Xaml.Media.VisualTreeHelper.GetChild(element, i));
            }
        }

        static Microsoft.UI.Xaml.Media.FontFamily WithIconFallback(Microsoft.UI.Xaml.Media.FontFamily? current)
        {
            var source = current?.Source ?? "Segoe UI";
            return source.Contains(TaskGraber.Controls.SvIcons.FontFamily, StringComparison.OrdinalIgnoreCase)
                ? current!
                : new Microsoft.UI.Xaml.Media.FontFamily($"{source}, {TaskGraber.Controls.SvIcons.FontFamily}");
        }

        Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping(nameof(ITextStyle.Font), (handler, _) =>
            ApplyIconFontFallback(handler.PlatformView));
        Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping(nameof(IText.Text), (handler, _) =>
            ApplyIconFontFallback(handler.PlatformView));

        Microsoft.Maui.Handlers.ButtonHandler.Mapper.AppendToMapping("CleanButton", (handler, _) =>
        {
            var pv = handler.PlatformView;
            pv.Loaded += (_, _) => ApplyIconFontFallback(pv);
            pv.MinHeight = 0;
            pv.MinWidth = 0;
            pv.VerticalAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
            pv.VerticalContentAlignment = Microsoft.UI.Xaml.VerticalAlignment.Center;
        });
#endif

#if DEBUG
        builder.Logging.AddDebug();
#endif

        return builder.Build();
    }
}
