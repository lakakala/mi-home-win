using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;
using QRCoder;

namespace MiHomeWin.App.Helpers;

/// <summary>
/// Renders QR code matrices directly into crisp WinUI 3 <see cref="WriteableBitmap"/> instances
/// with zero GDI+ dependency.
/// </summary>
public static class QrBitmapHelper
{
    public static WriteableBitmap CreateQrBitmap(string content, int pixelsPerModule = 7, int quietZoneModules = 2)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(content, QRCodeGenerator.ECCLevel.L);

        var matrix = data.ModuleMatrix;
        var moduleCount = matrix.Count;
        var totalModules = moduleCount + quietZoneModules * 2;
        var sizePx = totalModules * pixelsPerModule;

        var pixels = new byte[sizePx * sizePx * 4];
        // Fill opaque white background (BGRA)
        Array.Fill(pixels, (byte)255);

        // Dark charcoal module color (#141820) for high scan reliability
        const byte DarkB = 0x20;
        const byte DarkG = 0x18;
        const byte DarkR = 0x14;
        const byte Alpha = 0xFF;

        for (var my = 0; my < moduleCount; my++)
        {
            var row = matrix[my];
            for (var mx = 0; mx < moduleCount; mx++)
            {
                if (!row[mx]) continue;

                var startX = (mx + quietZoneModules) * pixelsPerModule;
                var startY = (my + quietZoneModules) * pixelsPerModule;

                for (var dy = 0; dy < pixelsPerModule; dy++)
                {
                    var rowOffset = ((startY + dy) * sizePx + startX) * 4;
                    for (var dx = 0; dx < pixelsPerModule; dx++)
                    {
                        var idx = rowOffset + dx * 4;
                        pixels[idx] = DarkB;
                        pixels[idx + 1] = DarkG;
                        pixels[idx + 2] = DarkR;
                        pixels[idx + 3] = Alpha;
                    }
                }
            }
        }

        var bitmap = new WriteableBitmap(sizePx, sizePx);
        using var stream = bitmap.PixelBuffer.AsStream();
        stream.Write(pixels, 0, pixels.Length);
        bitmap.Invalidate();
        return bitmap;
    }
}
