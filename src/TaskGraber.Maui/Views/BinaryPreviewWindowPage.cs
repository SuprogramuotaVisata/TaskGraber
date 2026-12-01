using System.Text;
using RoundRectangle = Microsoft.Maui.Controls.Shapes.RoundRectangle;
using TaskGraber.Controls;
using TaskGraber.Domain.Entities;
using TaskGraber.Domain.Interfaces;
using TaskGraber.Domain.Localization;
using TaskGraber.Services;

namespace TaskGraber.Views;

/// <summary>
/// Greitos peržiūros langas paveiksliukams ir binary failams, išsaugotiems „objectbox-db“ NoSQL bazėje.
/// </summary>
public sealed class BinaryPreviewWindowPage : ContentPage
{
    public BinaryPreviewWindowPage(BinaryAttachmentBlob blob, IBinaryAttachmentRepository blobRepo)
    {
        var t = ThemeManager.Instance;
        var loc = LocalizationManager.Instance;

        Title = $"{blob.FileName} (objectbox-db Blob #{blob.Id})";
        BackgroundColor = t.PageBackground;

        var openExternalBtn = SvUiFactory.CreateActionButton(
            loc["BtnOpenExternal"],
            primary: true,
            minWidth: 190);
        openExternalBtn.Clicked += async (_, _) =>
        {
            var tempPath = await blobRepo.MaterializeBlobToTempOrExportAsync(blob.Id);
            WindowsPlatformService.OpenFileOrUrlWithDefaultApp(tempPath);
        };

        var openFolderBtn = SvUiFactory.CreateActionButton(loc["BtnOpenFolder"], minWidth: 130);
        openFolderBtn.Clicked += async (_, _) =>
        {
            var tempPath = await blobRepo.MaterializeBlobToTempOrExportAsync(blob.Id);
            WindowsPlatformService.OpenFileDirectoryAndSelect(tempPath);
        };

        var closeBtn = SvUiFactory.CreateActionButton(loc["BtnClose"], danger: true, minWidth: 110);
        closeBtn.Clicked += (_, _) =>
        {
            if (this.Window is not null && Microsoft.Maui.Controls.Application.Current?.Windows.Count > 1)
            {
                Microsoft.Maui.Controls.Application.Current.CloseWindow(this.Window);
            }
        };

        View viewerBody;
        if (blob.IsImage && blob.BinaryData.Length > 0)
        {
            viewerBody = new ScrollView
            {
                Orientation = ScrollOrientation.Both,
                Content = new Image
                {
                    Source = ImageSource.FromStream(() => new MemoryStream(blob.BinaryData)),
                    Aspect = Aspect.AspectFit,
                    MinimumHeightRequest = 420
                }
            };
        }
        else
        {
            string previewText;
            var ext = Path.GetExtension(blob.FileName).ToLowerInvariant();
            if (ext is ".md" or ".txt" or ".sql" or ".csv" or ".json" or ".xml" or ".cs")
            {
                previewText = Encoding.UTF8.GetString(blob.BinaryData);
            }
            else
            {
                var hexSample = Convert.ToHexString(blob.BinaryData.Take(1024).ToArray());
                previewText = $"[Binary Object #{blob.Id} • {blob.MimeType} • {blob.ByteLength:N0} bytes]\nSHA-256: {blob.Sha256Hash}\n\nHEX Header (first 1024 bytes):\n{hexSample}";
            }

            viewerBody = new ScrollView
            {
                Content = new Label
                {
                    Text = previewText,
                    FontFamily = "Consolas",
                    FontSize = 12.5,
                    TextColor = t.KeepDarkText,
                    Padding = new Thickness(12)
                }
            };
        }

        var rootGrid = new Grid
        {
            Padding = new Thickness(16),
            RowSpacing = 12,
            RowDefinitions =
            {
                new RowDefinition { Height = GridLength.Auto },
                new RowDefinition { Height = GridLength.Star }
            }
        };

        var headerBorder = new Border
        {
            BackgroundColor = t.CardBackground,
            Stroke = t.BorderColor,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(14, 10),
            Content = new FlexLayout
            {
                Wrap = Microsoft.Maui.Layouts.FlexWrap.Wrap,
                JustifyContent = Microsoft.Maui.Layouts.FlexJustify.SpaceBetween,
                AlignItems = Microsoft.Maui.Layouts.FlexAlignItems.Center,
                Children =
                {
                    new VerticalStackLayout
                    {
                        Spacing = 3,
                        Children =
                        {
                            new Label
                            {
                                Text = $"📎 {blob.FileName}",
                                FontAttributes = FontAttributes.Bold,
                                FontSize = 15,
                                TextColor = t.TextPrimary,
                                MaxLines = 1,
                                LineBreakMode = LineBreakMode.TailTruncation
                            },
                            new Label
                            {
                                Text = $"Blob #{blob.Id} • {blob.MimeType} • {blob.ByteLength:N0} bytes • SHA-256: {blob.Sha256Hash[..Math.Min(16, blob.Sha256Hash.Length)]}...",
                                FontFamily = "Consolas",
                                FontSize = 11.5,
                                TextColor = t.TextMuted,
                                MaxLines = 1,
                                LineBreakMode = LineBreakMode.TailTruncation
                            }
                        }
                    },
                    new HorizontalStackLayout
                    {
                        Spacing = 8,
                        Children = { openExternalBtn, openFolderBtn, closeBtn }
                    }
                }
            }
        };

        var contentBorder = new Border
        {
            BackgroundColor = t.KeepDarkBackground,
            Stroke = t.KeepDarkBorder,
            StrokeThickness = 1,
            StrokeShape = new RoundRectangle { CornerRadius = 12 },
            Padding = new Thickness(8),
            Content = viewerBody
        };

        rootGrid.Add(headerBorder, 0, 0);
        rootGrid.Add(contentBorder, 0, 1);

        Content = rootGrid;
    }

    public static async Task OpenBlobAsync(long blobId, IBinaryAttachmentRepository blobRepo)
    {
        var blob = await blobRepo.GetBlobByIdAsync(blobId);
        if (blob is null)
        {
            return;
        }

        var page = new BinaryPreviewWindowPage(blob, blobRepo);
        var window = new Window(page)
        {
            Title = $"{blob.FileName} — objectbox-db Binary Viewer",
            Width = 920,
            Height = 700
        };
        Microsoft.Maui.Controls.Application.Current?.OpenWindow(window);
    }
}
