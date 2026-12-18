using SixLabors.ImageSharp;
using SixLabors.ImageSharp.Formats;
using SixLabors.ImageSharp.Formats.Jpeg;
using SixLabors.ImageSharp.Formats.Png;
using SixLabors.ImageSharp.Formats.Webp;
using SixLabors.ImageSharp.Processing;

namespace SchoolYar.Infrastructure.Services;

public sealed record ImageProcessingOptions(
    int MaxWidth = 1600,
    int MaxHeight = 1600,
    long MaxBytes = 4 * 1024 * 1024,
    bool GenerateThumbnail = true,
    int ThumbnailSize = 256,
    string OutputFormat = "jpeg"); // jpeg | png | webp

public sealed record ImageProcessingResult(
    bool Success,
    string? ErrorFa,
    byte[]? ImageBytes,
    byte[]? ThumbnailBytes,
    string ContentType,
    long SizeBytes,
    int Width,
    int Height);

/// <summary>
/// پردازش تصویر: بررسی نوع واقعی فایل (magic bytes، نه پسوند)، محدودیت ابعاد/حجم،
/// تغییر اندازهٔ متناسب، تولید Thumbnail و حذف Metadata (با انکود مجدد — EXIF حذف می‌شود).
/// از JPEG/PNG/WebP پشتیبانی می‌شود. چرخش/برش سمت کلاینت انجام می‌شود.
/// </summary>
public interface IImageService
{
    Task<ImageProcessingResult> ProcessAsync(Stream input, string originalFileName,
        ImageProcessingOptions? options = null, CancellationToken ct = default);
}

public sealed class ImageSharpImageService : IImageService
{
    // شناسه‌های جادویی (magic bytes) — نوع واقعی فایل، نه پسوند آن
    private static readonly byte[] JpegMagic = [0xFF, 0xD8, 0xFF];
    private static readonly byte[] PngMagic = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
    private static readonly byte[] WebpMagicRiff = "RIFF"u8.ToArray();
    private static readonly byte[] WebpMagicWebp = "WEBP"u8.ToArray();

    public async Task<ImageProcessingResult> ProcessAsync(Stream input, string originalFileName,
        ImageProcessingOptions? options = null, CancellationToken ct = default)
    {
        options ??= new ImageProcessingOptions();

        // ۱) خواندن کامل و بررسی حجم
        using var ms = new MemoryStream();
        await input.CopyToAsync(ms, ct);
        var bytes = ms.ToArray();
        if (bytes.Length == 0)
            return Fail("فایل خالی است.");
        if (bytes.Length > options.MaxBytes)
            return Fail($"حجم تصویر بیش از حد مجاز ({options.MaxBytes / 1048576} مگابایت) است.");

        // ۲) بررسی نوع واقعی با magic bytes
        var detected = DetectFormat(bytes);
        if (detected is null)
            return Fail("قالب تصویر پشتیبانی نمی‌شود. فقط JPEG، PNG و WebP مجاز هستند (بررسی نوع واقعی فایل).");

        // ۳) رمزگشایی و اعتبارسنجی ابعاد (نوع واقعی قبلاً با magic bytes تأیید شده)
        Image identity;
        try
        {
            identity = Image.Load(bytes);
        }
        catch (Exception ex) when (ex is UnknownImageFormatException or ArgumentException or InvalidOperationException)
        {
            return Fail("فایل تصویر معتبر نیست یا خراب است.");
        }
        using (identity)
        {
            if (identity.Width > 8000 || identity.Height > 8000)
                return Fail("ابعاد تصویر بیش از حد زیاد است (حداکثر ۸۰۰۰ پیکسل).");

            // ۴) تغییر اندازهٔ متناسب (فقط کوچک‌کردن؛ بزرگ‌نمایی انجام نمی‌شود)
            var needResize = identity.Width > options.MaxWidth || identity.Height > options.MaxHeight;
            byte[] mainBytes, thumbBytes;
            string contentType;
            int outW, outH;

            if (needResize)
            {
                using var resized = identity.Clone(ctx => ctx.Resize(options.MaxWidth, options.MaxHeight));
                outW = resized.Width; outH = resized.Height;
                (mainBytes, thumbBytes, contentType) = await EncodeWithThumbnailAsync(resized, options, ct);
            }
            else
            {
                outW = identity.Width; outH = identity.Height;
                (mainBytes, thumbBytes, contentType) = await EncodeWithThumbnailAsync(identity, options, ct);
            }

            // انکود مجدد یعنی Metadata (EXIF) حذف شده است
            return new ImageProcessingResult(true, null, mainBytes, thumbBytes, contentType, mainBytes.Length, outW, outH);
        }
    }

    private static IImageFormat? DetectFormat(byte[] bytes)
    {
        if (StartsWith(bytes, JpegMagic)) return JpegFormat.Instance;
        if (StartsWith(bytes, PngMagic)) return PngFormat.Instance;
        if (StartsWith(bytes, WebpMagicRiff) && bytes.Length > 12 && StartsWithAt(bytes, 8, WebpMagicWebp))
            return WebpFormat.Instance;
        return null;
    }

    private static bool StartsWith(byte[] data, byte[] magic) =>
        data.Length >= magic.Length && data.AsSpan(0, magic.Length).SequenceEqual(magic);

    private static bool StartsWithAt(byte[] data, int offset, byte[] magic) =>
        data.Length >= offset + magic.Length && data.AsSpan(offset, magic.Length).SequenceEqual(magic);

    private static async Task<(byte[] Main, byte[]? Thumb, string ContentType)> EncodeWithThumbnailAsync(
        Image image, ImageProcessingOptions options, CancellationToken ct)
    {
        IImageEncoder encoder = options.OutputFormat switch
        {
            "png" => new PngEncoder(),
            "webp" => new WebpEncoder { Quality = 85 },
            _ => new JpegEncoder { Quality = 85 },
        };
        string contentType = options.OutputFormat switch
        {
            "png" => "image/png",
            "webp" => "image/webp",
            _ => "image/jpeg",
        };

        using var mainMs = new MemoryStream();
        await image.SaveAsync(mainMs, encoder, ct);

        byte[]? thumb = null;
        if (options.GenerateThumbnail)
        {
            using var thumbImage = image.Clone(ctx => ctx.Resize(options.ThumbnailSize, options.ThumbnailSize));
            using var thumbMs = new MemoryStream();
            await thumbImage.SaveAsync(thumbMs, encoder, ct);
            thumb = thumbMs.ToArray();
        }
        return (mainMs.ToArray(), thumb, contentType);
    }

    private static ImageProcessingResult Fail(string errorFa) =>
        new(false, errorFa, null, null, string.Empty, 0, 0, 0);
}