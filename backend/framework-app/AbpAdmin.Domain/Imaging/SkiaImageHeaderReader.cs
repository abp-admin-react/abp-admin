using System;
using System.IO;
using SkiaSharp;

namespace AbpAdmin.Imaging;

public static class SkiaImageHeaderReader
{
    private const int HeaderBudgetBytes = 1 << 20;

    public static bool TryReadInfo(Stream stream, out int width, out int height, out string? extension)
    {
        var position = stream.CanSeek ? stream.Position : 0;
        try
        {
            if (stream.CanSeek)
            {
                stream.Position = 0;
            }

            var buffer = new byte[HeaderBudgetBytes];
            var read = 0;
            while (read < buffer.Length)
            {
                var n = stream.Read(buffer, read, buffer.Length - read);
                if (n <= 0)
                {
                    break;
                }

                read += n;
            }

            using var header = new MemoryStream(buffer, 0, read, writable: false);
            using var data = SKData.Create(header);
            using var codec = SKCodec.Create(data);
            if (codec is null)
            {
                width = 0;
                height = 0;
                extension = null;
                return false;
            }

            width = codec.Info.Width;
            height = codec.Info.Height;
            extension = codec.EncodedFormat switch
            {
                SKEncodedImageFormat.Jpeg => ".jpg",
                SKEncodedImageFormat.Png => ".png",
                SKEncodedImageFormat.Webp => ".webp",
                SKEncodedImageFormat.Gif => ".gif",
                SKEncodedImageFormat.Bmp => ".bmp",
                _ => null
            };
            return width > 0 && height > 0;
        }
        catch (Exception)
        {
            width = 0;
            height = 0;
            extension = null;
            return false;
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = position;
            }
        }
    }
}
