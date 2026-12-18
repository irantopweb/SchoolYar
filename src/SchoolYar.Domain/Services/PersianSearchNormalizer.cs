namespace SchoolYar.Domain.Services;

/// <summary>
/// نرمال‌سازی متن جست‌وجوی فارسی (Phase 6):
/// - تبدیل ارقام فارسی/عربی به لاتین (برای تطبیق با شماره پرونده/کد ملی ذخیره‌شده).
/// - یکسان‌سازی شکل‌های حروف فارسی/عربی پرتکرار (ي→ی، ك→ک، ة→ه، ۀ→ه، …).
/// توجه: این نرمال‌سازی روی عبارتِ ورودی اعمال می‌شود؛ تطبیق با ستون‌های DB که با
/// شکل استاندارد ذخیره شده‌اند انجام می‌شود (بدون تغییر Schema).
/// </summary>
public static class PersianSearchNormalizer
{
    private const string PersianDigits = "۰۱۲۳۴۵۶۷۸۹";
    private const string ArabicDigits = "٠١٢٣٤٥٦٧٨٩";

    public static string NormalizeDigits(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        var chars = input.ToCharArray();
        for (int i = 0; i < chars.Length; i++)
        {
            int p = PersianDigits.IndexOf(chars[i]);
            if (p >= 0) { chars[i] = (char)('0' + p); continue; }
            int a = ArabicDigits.IndexOf(chars[i]);
            if (a >= 0) chars[i] = (char)('0' + a);
        }
        return new string(chars);
    }

    public static string NormalizeLetters(string input)
    {
        if (string.IsNullOrEmpty(input)) return input;
        // تبدیل شکل‌های رایج ي/ك/ة/ۀ به معادل استاندارد فارسی
        return input
            .Replace('ي', 'ی')   // Arabic yeh → Persian yeh
            .Replace('ى', 'ی')   // Arabic alif maksura → yeh
            .Replace('ك', 'ک')   // Arabic kaf → Persian kaf
            .Replace('ۀ', 'ه')   //ieh → he
            .Replace('ة', 'ه')   //ta marbuta → he (تطبیق ساده)
            .Replace("‌", " ");   // ZWNJ → space (تطبیق انعطاف‌پذیرتر)
    }

    /// <summary>نرمال‌سازی کامل: ارقام + حروف + حذف فاصله‌های اضافی + Trim.</summary>
    public static string Normalize(string input)
    {
        if (string.IsNullOrWhiteSpace(input)) return string.Empty;
        var s = NormalizeDigits(input);
        s = NormalizeLetters(s);
        return s.Trim();
    }
}