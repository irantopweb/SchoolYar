using Microsoft.AspNetCore.Hosting;

namespace SchoolYar.Infrastructure.Services;

/// <summary>فایل ذخیره‌شده و مشخصات آن.</summary>
public sealed record StoredFile(string RelativePath, long SizeBytes, string Sha256, string ContentType);

/// <summary>
/// ذخیره‌سازی فایل بومی — ریشهٔ ذخیره خارج از wwwroot است (دسترسی مستقیم HTTP ممکن نیست)
/// و دانلود فقط از طریق کنترلر با کنترل دسترسی انجام می‌شود (بند 24 مأموریت Phase 3).
/// نام فایل همیشه تصادفی است و نام اصلی کاربر ذخیره نمی‌شود.
/// </summary>
public interface IFileStorage
{
    /// <summary>ذخیرهٔ جریان با نام تصادفی؛ بازگرداندن مسیر نسبی و مشخصات.</summary>
    Task<StoredFile> SaveAsync(Stream content, string originalFileName, string categoryFolder,
        Guid schoolId, long maxSizeBytes, CancellationToken ct = default);

    /// <summary>باز کردن برای خواندن (فایل باید زیر ریشهٔ ذخیره باشد — جلوگیری از path traversal).</summary>
    Task<Stream?> OpenReadAsync(string relativePath, CancellationToken ct = default);

    Task<bool> ExistsAsync(string relativePath, CancellationToken ct = default);
    Task DeleteAsync(string relativePath, CancellationToken ct = default);
    string GetPhysicalPath(string relativePath);
}

public sealed class LocalFileStorage : IFileStorage
{
    private readonly string _root;

    public LocalFileStorage(IWebHostEnvironment env)
    {
        // App_Data خارج از wwwroot است — فایل‌ها با URL مستقیم سرو نمی‌شوند
        _root = Path.Combine(env.ContentRootPath, "App_Data", "uploads");
        Directory.CreateDirectory(_root);
    }

    public async Task<StoredFile> SaveAsync(Stream content, string originalFileName, string categoryFolder,
        Guid schoolId, long maxSizeBytes, CancellationToken ct = default)
    {
        var ext = Path.GetExtension(originalFileName).ToLowerInvariant();
        if (ext.Length > 6) ext = string.Empty; // پسوند نامعتبر → بدون پسوند
        var randomName = Guid.NewGuid().ToString("N") + ext;
        var folder = Path.Combine(schoolId.ToString("N").Length > 0 ? schoolId.ToString("N") : "shared", categoryFolder);
        var dir = Path.Combine(_root, folder);
        Directory.CreateDirectory(dir);
        var physical = Path.Combine(dir, randomName);
        // نوشتن اتمیک: ابتدا فایل موقت، سپس جابه‌جایی — اگر نوشتن halfway قطع شود،
        // فایل نهایی ناقص/قفل‌شده باقی نمی‌ماند (جلوگیری از IOException ویندوز روی فایل در حال استفاده).
        var tempPath = physical + ".tmp";

        using var sha = System.Security.Cryptography.SHA256.Create();
        long total = 0;
        await using (var output = new FileStream(tempPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            int read;
            while ((read = await content.ReadAsync(buffer, ct)) > 0)
            {
                total += read;
                if (total > maxSizeBytes)
                {
                    await output.DisposeAsync();
                    TryDelete(tempPath);
                    throw new InvalidOperationException($"حجم فایل بیش از حد مجاز ({maxSizeBytes / 1048576} مگابایت) است.");
                }
                await output.WriteAsync(buffer.AsMemory(0, read), ct);
                // هش به‌صورت افزایشی حین نوشتن (بدون بازخوانی فایل — جلوگیری از قفل فایل)
                sha.TransformBlock(buffer, 0, read, null, 0);
            }
            await output.FlushAsync(ct);
        }
        sha.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        var hash = Convert.ToHexString(sha.Hash ?? Array.Empty<byte>()).ToLowerInvariant();

        // جابه‌جایی اتمیک با retry کوتاه (آنتی‌ویروس/پنجره preview ممکن است لحظه‌ای قفل ایجاد کند)
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                File.Move(tempPath, physical, overwrite: true);
                break;
            }
            catch (IOException) when (attempt < 3)
            {
                await Task.Delay(120, ct);
            }
            catch (IOException)
            {
                TryDelete(tempPath);
                throw;
            }
        }
        var relative = Path.Combine(folder, randomName).Replace('\\', '/');
        return new StoredFile(relative, total, hash, ResolveContentType(ext));
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); } catch { /* بهترین تلاش */ }
    }

    public Task<Stream?> OpenReadAsync(string relativePath, CancellationToken ct = default)
    {
        var physical = GetPhysicalPath(relativePath);
        if (!File.Exists(physical)) return Task.FromResult<Stream?>(null);
        // FileShare.ReadWrite: خواننده‌ها یکدیگر (و ویرایشگرها) را قفل نمی‌کنند — جلوگیری از IOException هنگام preview/آنتی‌ویروس.
        Stream s = new FileStream(physical, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        return Task.FromResult<Stream?>(s);
    }

    public Task<bool> ExistsAsync(string relativePath, CancellationToken ct = default)
        => Task.FromResult(File.Exists(GetPhysicalPath(relativePath)));

    public Task DeleteAsync(string relativePath, CancellationToken ct = default)
    {
        var physical = GetPhysicalPath(relativePath);
        if (File.Exists(physical))
        {
            // retry کوتاه: فایل در حال استفاده (preview/آنتی‌ویروس) فوراً حذف نشود
            for (var attempt = 0; ; attempt++)
            {
                try { File.Delete(physical); break; }
                catch (IOException) when (attempt < 3) { Thread.Sleep(120); }
                catch (IOException) { break; /* بهترین تلاش — فایل بعداً به‌صورت مجازی حذف می‌شود */ }
            }
        }
        return Task.CompletedTask;
    }

    public string GetPhysicalPath(string relativePath)
    {
        // جلوگیری از path traversal: مسیر باید زیر ریشهٔ ذخیره بماند
        var full = Path.GetFullPath(Path.Combine(_root, relativePath.Replace('/', Path.DirectorySeparatorChar)));
        var rootFull = Path.GetFullPath(_root);
        if (!full.StartsWith(rootFull, StringComparison.Ordinal))
            throw new InvalidOperationException("مسیر فایل نامعتبر است.");
        return full;
    }

    private static string ResolveContentType(string ext) => ext switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".pdf" => "application/pdf",
        ".doc" => "application/msword",
        ".docx" => "application/vnd.openxmlformats-officedocument.wordprocessingml.document",
        ".xls" => "application/vnd.ms-excel",
        ".xlsx" => "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
        ".txt" => "text/plain",
        _ => "application/octet-stream",
    };
}