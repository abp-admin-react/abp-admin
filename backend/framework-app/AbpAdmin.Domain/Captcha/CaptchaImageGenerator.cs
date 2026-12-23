using SkiaSharp;

namespace AbpAdmin.Captcha;

public class CaptchaImageGenerator : Volo.Abp.Domain.Services.DomainService
{
    public const string Alphabet = "23456789ABCDEFGHJKMNPQRSTUVWXYZ";

    private const int Width = 120;
    private const int Height = 44;
    private const int CharCount = 4;

    public virtual (string Code, byte[] Png) Generate()
    {
        var code = GenerateCode();
        return (code, Render(code));
    }

    protected virtual string GenerateCode()
    {
        var chars = new char[CharCount];
        for (var i = 0; i < CharCount; i++)
        {
            chars[i] = Alphabet[System.Security.Cryptography.RandomNumberGenerator.GetInt32(Alphabet.Length)];
        }

        return new string(chars);
    }

    protected virtual byte[] Render(string code)
    {
        using var bitmap = new SKBitmap(Width, Height);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(new SKColor(250, 250, 250));

        DrawNoiseLines(canvas);
        DrawCharacters(canvas, code);
        DrawNoisePixels(canvas);

        using var image = SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SKEncodedImageFormat.Png, 90);
        return png.ToArray();
    }

    private static void DrawCharacters(SKCanvas canvas, string code)
    {
        using var typeface = SKTypeface.FromFamilyName(null, SKFontStyle.Bold);
        using var font = new SKFont(typeface, 26);

        var slotWidth = (float)Width / code.Length;
        for (var i = 0; i < code.Length; i++)
        {
            var x = slotWidth * i + slotWidth / 2f;
            var y = Height / 2f + NextFloat(-4, 4);

            canvas.Save();
            canvas.Translate(x, y);
            canvas.RotateDegrees(NextFloat(-14, 14));

            using var paint = new SKPaint
            {
                Color = new SKColor(
                    (byte)NextInt(20, 100),
                    (byte)NextInt(20, 100),
                    (byte)NextInt(20, 100)),
                IsAntialias = true
            };
            canvas.DrawText(code[i].ToString(), 0, 0, font, paint);
            canvas.Restore();
        }
    }

    private static void DrawNoiseLines(SKCanvas canvas)
    {
        for (var i = 0; i < 4; i++)
        {
            using var paint = new SKPaint
            {
                Color = new SKColor(
                    (byte)NextInt(120, 200),
                    (byte)NextInt(120, 200),
                    (byte)NextInt(120, 200)),
                StrokeWidth = 1.4f,
                IsAntialias = true,
                Style = SKPaintStyle.Stroke
            };
            canvas.DrawLine(
                NextFloat(0, Width), NextFloat(0, Height),
                NextFloat(0, Width), NextFloat(0, Height), paint);
        }
    }

    private static void DrawNoisePixels(SKCanvas canvas)
    {
        for (var i = 0; i < 80; i++)
        {
            using var paint = new SKPaint
            {
                Color = new SKColor(
                    (byte)NextInt(80, 220),
                    (byte)NextInt(80, 220),
                    (byte)NextInt(80, 220))
            };
            canvas.DrawRect(
                NextFloat(0, Width), NextFloat(0, Height), 1.5f, 1.5f, paint);
        }
    }

    private static int NextInt(int minInclusive, int maxExclusive)
    {
        return System.Security.Cryptography.RandomNumberGenerator.GetInt32(minInclusive, maxExclusive);
    }

    private static float NextFloat(float minInclusive, float maxExclusive)
    {
        return minInclusive + NextInt(0, 1_000_000) / 1_000_000f * (maxExclusive - minInclusive);
    }
}
