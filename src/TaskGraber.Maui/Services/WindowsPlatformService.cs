using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using TaskGraber.Domain.Enums;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics.Imaging;
using Windows.Storage;
using Windows.Storage.Pickers;
using Windows.Storage.Streams;

namespace TaskGraber.Services;

/// <summary>
/// Windows specifinės integracijos paslaugos:
/// - Vaizdų (Bitmap / Screenshot) ir failų nuskaitymas tiesiai iš Windows buferio (Clipboard) į PNG byte[]
/// - Kelių failų pasirinkimo dialogas su reikalaujamais filtrų šablonais (1.*.*, 2.*.md, 3.*.jpg/png/bmp/gif, 4.*.pdf)
/// - Failo katalogo atidarymas ir failo pažymėjimas Windows Explorer programoje
/// </summary>
public static class WindowsPlatformService
{
    public static IntPtr GetActiveWindowHandle()
    {
        var mauiWin = Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault();
        if (mauiWin?.Handler?.PlatformView is Microsoft.UI.Xaml.Window winUiWindow)
        {
            return WinRT.Interop.WindowNative.GetWindowHandle(winUiWindow);
        }
        return IntPtr.Zero;
    }

    public static async Task<IReadOnlyList<string>> PickMultipleFilesWithTemplateAsync(AttachmentFilterPreset preset)
    {
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.Thumbnail,
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };

        var hwnd = GetActiveWindowHandle();
        if (hwnd != IntPtr.Zero)
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        }

        switch (preset)
        {
            case AttachmentFilterPreset.MarkdownFiles:
                picker.FileTypeFilter.Add(".md");
                picker.FileTypeFilter.Add(".markdown");
                break;

            case AttachmentFilterPreset.ImageFiles:
                picker.FileTypeFilter.Add(".jpg");
                picker.FileTypeFilter.Add(".jpeg");
                picker.FileTypeFilter.Add(".png");
                picker.FileTypeFilter.Add(".bmp");
                picker.FileTypeFilter.Add(".gif");
                break;

            case AttachmentFilterPreset.PdfFiles:
                picker.FileTypeFilter.Add(".pdf");
                break;

            case AttachmentFilterPreset.AllFiles:
            default:
                picker.FileTypeFilter.Add("*");
                break;
        }

        var files = await picker.PickMultipleFilesAsync();
        if (files is null || files.Count == 0)
        {
            return Array.Empty<string>();
        }

        return files.Select(f => f.Path).Where(p => !string.IsNullOrWhiteSpace(p)).ToList();
    }

    public static async Task<string?> PickSingleFileAsync(params string[] extensions)
    {
        var picker = new FileOpenPicker
        {
            ViewMode = PickerViewMode.List,
            SuggestedStartLocation = PickerLocationId.ComputerFolder
        };

        var hwnd = GetActiveWindowHandle();
        if (hwnd != IntPtr.Zero)
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        }

        if (extensions is null || extensions.Length == 0)
        {
            picker.FileTypeFilter.Add("*");
        }
        else
        {
            foreach (var ext in extensions)
            {
                picker.FileTypeFilter.Add(ext.StartsWith('.') ? ext : $".{ext}");
            }
        }

        var file = await picker.PickSingleFileAsync();
        return file?.Path;
    }

    public static async Task<string?> PickFolderAsync()
    {
        var picker = new FolderPicker
        {
            SuggestedStartLocation = PickerLocationId.DocumentsLibrary
        };
        picker.FileTypeFilter.Add("*");

        var hwnd = GetActiveWindowHandle();
        if (hwnd != IntPtr.Zero)
        {
            WinRT.Interop.InitializeWithWindow.Initialize(picker, hwnd);
        }

        var folder = await picker.PickSingleFolderAsync();
        return folder?.Path;
    }

    /// <summary>
    /// Nuskaito vaizdą (Bitmap) arba nukopijuotus failus iš Windows iškarpinės (Clipboard).
    /// </summary>
    public static async Task<(byte[]? ImageBytes, IReadOnlyList<string> CopiedFilePaths, string StatusMessage)> ReadClipboardMediaAsync()
    {
        try
        {
            var dataView = Windows.ApplicationModel.DataTransfer.Clipboard.GetContent();
            if (dataView is null)
            {
                return (null, Array.Empty<string>(), "Iškarpinė tuščia / Clipboard is empty.");
            }

            if (dataView.Contains(StandardDataFormats.Bitmap))
            {
                RandomAccessStreamReference bmpRef = await dataView.GetBitmapAsync();
                using IRandomAccessStreamWithContentType stream = await bmpRef.OpenReadAsync();
                BitmapDecoder decoder = await BitmapDecoder.CreateAsync(stream);
                SoftwareBitmap softBmp = await decoder.GetSoftwareBitmapAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Premultiplied);

                using var outStream = new InMemoryRandomAccessStream();
                BitmapEncoder encoder = await BitmapEncoder.CreateAsync(BitmapEncoder.PngEncoderId, outStream);
                encoder.SetSoftwareBitmap(softBmp);
                await encoder.FlushAsync();

                var bytes = new byte[outStream.Size];
                await outStream.ReadAsync(bytes.AsBuffer(), (uint)outStream.Size, InputStreamOptions.None);
                return (bytes, Array.Empty<string>(), $"Nuskaitytas vaizdas iš buferio ({bytes.Length / 1024.0:F1} KB).");
            }

            if (dataView.Contains(StandardDataFormats.StorageItems))
            {
                var items = await dataView.GetStorageItemsAsync();
                var paths = items
                    .OfType<StorageFile>()
                    .Select(f => f.Path)
                    .Where(p => !string.IsNullOrWhiteSpace(p))
                    .ToList();

                if (paths.Count > 0)
                {
                    return (null, paths, $"Nuskaityti {paths.Count} failai iš buferio.");
                }
            }

            return (null, Array.Empty<string>(), "Iškarpinėje nerasta paveiksliuko arba failų (nukopijuokite su Win+Shift+S / PrintScreen).");
        }
        catch (Exception ex)
        {
            return (null, Array.Empty<string>(), $"Buferio skaitymo klaida: {ex.Message}");
        }
    }

    public static void OpenFileDirectoryAndSelect(string filePath)
    {
        if (string.IsNullOrWhiteSpace(filePath))
        {
            return;
        }

        try
        {
            if (File.Exists(filePath))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"/select,\"{filePath}\"",
                    UseShellExecute = true
                });
                return;
            }

            var dir = Directory.Exists(filePath) ? filePath : Path.GetDirectoryName(filePath);
            if (!string.IsNullOrWhiteSpace(dir) && Directory.Exists(dir))
            {
                Process.Start(new ProcessStartInfo
                {
                    FileName = "explorer.exe",
                    Arguments = $"\"{dir}\"",
                    UseShellExecute = true
                });
            }
        }
        catch
        {
        }
    }

    public static void OpenFileOrUrlWithDefaultApp(string pathOrUrl)
    {
        if (string.IsNullOrWhiteSpace(pathOrUrl))
        {
            return;
        }

        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = pathOrUrl,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }
}
