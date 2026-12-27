using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using QRCoder;

namespace UpdateExpress.Services.Health;

/// <summary>Renders a QR module matrix for the health report. Quiet zone is included.</summary>
internal static class HealthQrCode
{
    internal const int QuietZone = 4;

    internal static bool[,] Modules(string payload)
    {
        using var generator = new QRCodeGenerator();
        using var data = generator.CreateQrCode(
            payload,
            QRCodeGenerator.ECCLevel.M,
            forceUtf8: true,
            utf8BOM: false,
            eciMode: QRCodeGenerator.EciMode.Utf8);
        var matrix = data.ModuleMatrix;
        int raw = matrix.Count;
        int inset = 0;
        while (inset < raw && !RowHasDark(matrix[inset]))
            inset++;
        int inner = raw - inset * 2;
        if (inner < 21)
        {
            inset = 0;
            inner = raw;
        }
        int size = inner + QuietZone * 2;
        var modules = new bool[size, size];
        for (int y = 0; y < inner; y++)
        {
            var row = matrix[y + inset];
            for (int x = 0; x < inner; x++)
                modules[y + QuietZone, x + QuietZone] = row[x + inset];
        }
        return modules;
    }

    private static bool RowHasDark(System.Collections.BitArray row)
    {
        for (int i = 0; i < row.Count; i++)
        {
            if (row[i]) return true;
        }
        return false;
    }

    internal static BitmapSource ToBitmap(string payload, int pixelsPerModule = 4)
    {
        var modules = Modules(payload);
        int size = modules.GetLength(0);
        int pixels = Math.Max(1, pixelsPerModule);
        int width = size * pixels;
        var bitmap = new WriteableBitmap(width, width, 96, 96, PixelFormats.Bgra32, null);
        int stride = width * 4;
        var buffer = new byte[stride * width];
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                byte value = modules[y, x] ? (byte)0 : (byte)255;
                for (int py = 0; py < pixels; py++)
                {
                    int row = (y * pixels + py) * stride;
                    for (int px = 0; px < pixels; px++)
                    {
                        int i = row + (x * pixels + px) * 4;
                        buffer[i] = value;
                        buffer[i + 1] = value;
                        buffer[i + 2] = value;
                        buffer[i + 3] = 255;
                    }
                }
            }
        }
        bitmap.WritePixels(new Int32Rect(0, 0, width, width), buffer, stride, 0);
        bitmap.Freeze();
        return bitmap;
    }
}
