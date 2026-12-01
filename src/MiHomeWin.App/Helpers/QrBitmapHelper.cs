using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage.Streams;

namespace MiHomeWin.App.Helpers;

/// <summary>
/// Decodes raw image bytes (e.g. the official PNG returned by Xiaomi Account's QR endpoint)
/// directly into WinUI 3 <see cref="BitmapImage"/> instances with zero disk I/O or third-party dependencies.
/// </summary>
public static class QrBitmapHelper
{
    public static async Task<BitmapImage> CreateBitmapFromBytesAsync(byte[] imageBytes)
    {
        ArgumentNullException.ThrowIfNull(imageBytes);
        if (imageBytes.Length == 0)
        {
            throw new ArgumentException("QR image payload is empty.", nameof(imageBytes));
        }

        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(imageBytes.AsBuffer());
        stream.Seek(0);

        var bitmap = new BitmapImage();
        await bitmap.SetSourceAsync(stream);
        return bitmap;
    }
}
