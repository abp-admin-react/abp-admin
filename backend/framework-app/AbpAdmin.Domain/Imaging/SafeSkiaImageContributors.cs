using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Options;
using SkiaSharp;
using Volo.Abp.DependencyInjection;
using Volo.Abp.Http;
using Volo.Abp.Imaging;

namespace AbpAdmin.Imaging;

file static class SkiaImageFormats
{
    public static bool SupportsMimeType(string? mimeType) =>
        mimeType is MimeTypes.Image.Jpeg or MimeTypes.Image.Png or MimeTypes.Image.Webp;

    public static bool CanEncode(SKEncodedImageFormat format) =>
        format is SKEncodedImageFormat.Jpeg or SKEncodedImageFormat.Png or SKEncodedImageFormat.Webp;
}

public class SafeSkiaSharpImageResizerContributor : IImageResizerContributor, ITransientDependency
{
    protected SkiaSharpResizerOptions Options { get; }

    public SafeSkiaSharpImageResizerContributor(IOptions<SkiaSharpResizerOptions> options)
    {
        Options = options.Value;
    }

    public virtual async Task<ImageResizeResult<byte[]>> TryResizeAsync(
        byte[] bytes, ImageResizeArgs resizeArgs, string? mimeType = null, CancellationToken cancellationToken = default)
    {
        if (!mimeType.IsNullOrWhiteSpace() && !CanResize(mimeType))
        {
            return new ImageResizeResult<byte[]>(bytes, ImageProcessState.Unsupported);
        }

        using var memoryStream = new MemoryStream(bytes);
        var result = await TryResizeAsync(memoryStream, resizeArgs, mimeType, cancellationToken);

        if (result.State != ImageProcessState.Done)
        {
            return new ImageResizeResult<byte[]>(bytes, result.State);
        }

        var newBytes = await result.Result.GetAllBytesAsync(cancellationToken);
        result.Result.Dispose();

        return new ImageResizeResult<byte[]>(newBytes, result.State);
    }

    public virtual async Task<ImageResizeResult<Stream>> TryResizeAsync(
        Stream stream, ImageResizeArgs resizeArgs, string? mimeType = null, CancellationToken cancellationToken = default)
    {
        if (!mimeType.IsNullOrWhiteSpace() && !CanResize(mimeType))
        {
            return new ImageResizeResult<Stream>(stream, ImageProcessState.Unsupported);
        }

        using var data = await LoadSkDataAsync(stream, cancellationToken);
        using var codec = SKCodec.Create(data);
        if (codec is null || !CanEncodeFormat(codec.EncodedFormat))
        {
            return new ImageResizeResult<Stream>(stream, ImageProcessState.Unsupported);
        }

        using var original = SKBitmap.Decode(data);
        if (original is null)
        {
            return new ImageResizeResult<Stream>(stream, ImageProcessState.Unsupported);
        }

        using var resized = ApplyResize(original, resizeArgs);
        using var image = SKImage.FromBitmap(resized);

        var output = new MemoryStream();
        try
        {
            using var encoded = image.Encode(codec.EncodedFormat, Options.Quality);
            encoded.SaveTo(output);
            output.Position = 0;
            return new ImageResizeResult<Stream>(output, ImageProcessState.Done);
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    internal static async Task<SKData> LoadSkDataAsync(Stream stream, CancellationToken cancellationToken)
    {
        var position = stream.CanSeek ? stream.Position : 0;
        try
        {
            using var buffer = new MemoryStream();
            await stream.CopyToAsync(buffer, cancellationToken);
            buffer.Position = 0;
            return SKData.Create(buffer);
        }
        finally
        {
            if (stream.CanSeek)
            {
                stream.Position = position;
            }
        }
    }

    protected virtual bool CanResize(string? mimeType) => SkiaImageFormats.SupportsMimeType(mimeType);

    protected virtual bool CanEncodeFormat(SKEncodedImageFormat format) => SkiaImageFormats.CanEncode(format);

    protected virtual SKBitmap ApplyResize(SKBitmap source, ImageResizeArgs resizeArgs)
    {
        var targetWidth = (int)resizeArgs.Width;
        var targetHeight = (int)resizeArgs.Height;

        if (targetWidth <= 0 && targetHeight <= 0)
        {
            return source.Copy();
        }

        if (targetWidth <= 0)
        {
            targetWidth = Math.Max(1, (int)Math.Round((double)source.Width * targetHeight / source.Height));
        }
        else if (targetHeight <= 0)
        {
            targetHeight = Math.Max(1, (int)Math.Round((double)source.Height * targetWidth / source.Width));
        }

        SKBitmap ResizeProportionally(bool cover)
        {
            var widthScale = (double)targetWidth / source.Width;
            var heightScale = (double)targetHeight / source.Height;
            var scale = cover ? Math.Max(widthScale, heightScale) : Math.Min(widthScale, heightScale);
            var size = new SKImageInfo(
                Math.Max(1, (int)Math.Round(source.Width * scale)),
                Math.Max(1, (int)Math.Round(source.Height * scale)));
            return source.Resize(size, Options.SKSamplingOptions);
        }

        SKBitmap Pad(SKBitmap image)
        {
            var bitmap = new SKBitmap(targetWidth, targetHeight);
            try
            {
                using var canvas = new SKCanvas(bitmap);
                canvas.Clear(SKColors.Transparent);
                canvas.DrawBitmap(image, new SKPoint((targetWidth - image.Width) / 2, (targetHeight - image.Height) / 2));
                return bitmap;
            }
            catch
            {
                bitmap.Dispose();
                throw;
            }
        }

        switch (resizeArgs.Mode)
        {
            case ImageResizeMode.Default:
            case ImageResizeMode.None:
            case ImageResizeMode.Stretch:
                return source.Resize(new SKImageInfo(targetWidth, targetHeight), Options.SKSamplingOptions);

            case ImageResizeMode.Max:
                return ResizeProportionally(cover: false);
            case ImageResizeMode.Min:
                return ResizeProportionally(cover: true);

            case ImageResizeMode.Crop:
            {
                using var intermediate = ResizeProportionally(cover: true);
                var bitmap = new SKBitmap(targetWidth, targetHeight);
                try
                {
                    using var canvas = new SKCanvas(bitmap);
                    var srcX = (intermediate.Width - targetWidth) / 2;
                    var srcY = (intermediate.Height - targetHeight) / 2;
                    canvas.DrawBitmap(
                        intermediate,
                        new SKRect(srcX, srcY, srcX + targetWidth, srcY + targetHeight),
                        new SKRect(0, 0, targetWidth, targetHeight));
                    return bitmap;
                }
                catch
                {
                    bitmap.Dispose();
                    throw;
                }
            }

            case ImageResizeMode.BoxPad when source.Width <= targetWidth && source.Height <= targetHeight:
                return Pad(source);

            case ImageResizeMode.BoxPad:
            case ImageResizeMode.Pad:
            {
                using var scaled = ResizeProportionally(cover: false);
                return Pad(scaled);
            }

            default:
                throw new NotSupportedException("Resize mode " + resizeArgs.Mode + " is not supported!");
        }
    }
}

public class SafeSkiaSharpImageCompressorContributor : IImageCompressorContributor, ITransientDependency
{
    protected SkiaSharpCompressOptions Options { get; }

    public SafeSkiaSharpImageCompressorContributor(IOptions<SkiaSharpCompressOptions> options)
    {
        Options = options.Value;
    }

    public virtual async Task<ImageCompressResult<Stream>> TryCompressAsync(
        Stream stream, string? mimeType = null, CancellationToken cancellationToken = default)
    {
        if (!mimeType.IsNullOrWhiteSpace() && !CanCompress(mimeType))
        {
            return new ImageCompressResult<Stream>(stream, ImageProcessState.Unsupported);
        }

        var originalLength = stream.CanSeek ? stream.Length : 0;
        using var data = await SafeSkiaSharpImageResizerContributor.LoadSkDataAsync(stream, cancellationToken);
        using var codec = SKCodec.Create(data);
        if (codec is null || !CanEncodeFormat(codec.EncodedFormat))
        {
            return new ImageCompressResult<Stream>(stream, ImageProcessState.Unsupported);
        }

        using var bitmap = SKBitmap.Decode(data);
        if (bitmap is null)
        {
            return new ImageCompressResult<Stream>(stream, ImageProcessState.Unsupported);
        }

        using var image = SKImage.FromBitmap(bitmap);
        using var encoded = image.Encode(codec.EncodedFormat, Options.Quality);

        var output = new MemoryStream();
        try
        {
            encoded.SaveTo(output);
            output.Position = 0;

            if (output.Length < originalLength)
            {
                return new ImageCompressResult<Stream>(output, ImageProcessState.Done);
            }

            output.Dispose();
            return new ImageCompressResult<Stream>(stream, ImageProcessState.Canceled);
        }
        catch
        {
            output.Dispose();
            throw;
        }
    }

    public virtual async Task<ImageCompressResult<byte[]>> TryCompressAsync(
        byte[] bytes, string? mimeType = null, CancellationToken cancellationToken = default)
    {
        if (!mimeType.IsNullOrWhiteSpace() && !CanCompress(mimeType))
        {
            return new ImageCompressResult<byte[]>(bytes, ImageProcessState.Unsupported);
        }

        using var memoryStream = new MemoryStream(bytes);
        var result = await TryCompressAsync(memoryStream, mimeType, cancellationToken);

        if (result.State != ImageProcessState.Done)
        {
            return new ImageCompressResult<byte[]>(bytes, result.State);
        }

        var newBytes = await result.Result.GetAllBytesAsync(cancellationToken);
        result.Result.Dispose();

        return new ImageCompressResult<byte[]>(newBytes, result.State);
    }

    protected virtual bool CanCompress(string? mimeType) => SkiaImageFormats.SupportsMimeType(mimeType);

    protected virtual bool CanEncodeFormat(SKEncodedImageFormat format) => SkiaImageFormats.CanEncode(format);
}
