using SkiaSharp;

namespace AbpAdmin.Imaging;

public static class TestImages
{
    public static byte[] ExeBytes { get; } =
    [
        0x4D, 0x5A, 0x90, 0x00, 0x03, 0x00, 0x00, 0x00,
        0x04, 0x00, 0x00, 0x00, 0xFF, 0xFF, 0x00, 0x00,
        0xB8, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00,
        0x40, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00
    ];

    public static byte[] CreatePng(int width, int height)
    {
        return Encode(width, height, SKEncodedImageFormat.Png);
    }

    public static byte[] CreateJpeg(int width, int height)
    {
        return Encode(width, height, SKEncodedImageFormat.Jpeg);
    }

    private static byte[] Encode(int width, int height, SKEncodedImageFormat format)
    {
        using var bitmap = new SKBitmap(width, height);
        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(new SKColor(200, 30, 30));
            using var paint = new SKPaint { Color = new SKColor(30, 30, 200) };
            canvas.DrawRect(width / 4, height / 4, width / 2, height / 2, paint);
            paint.Color = new SKColor(30, 200, 30);
            canvas.DrawCircle(width / 2, height / 2, width / 8f, paint);
        }

        using var data = bitmap.Encode(format, 90);
        return data.ToArray();
    }
}
