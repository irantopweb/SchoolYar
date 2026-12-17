namespace SchoolYar.Domain.Entities;

/// <summary>
/// ماشین حالت خالص چرخهٔ عمر برنامهٔ هوشمند (بدون EF/HTTP، قابل تست).
/// گذارهای مجاز صریح‌اند؛ هر گذار نامعتبر <see cref="InvalidOperationException"/> می‌دهد
/// تا خطای برنامه‌ای زود وخوانا رخ دهد (بند ۵ مأموریت موتور زمان‌بندی).
/// </summary>
public static class TimetablePlanRules
{
    /// <summary>آیا گذار از <paramref name="from"/> به <paramref name="to"/> مجاز است؟</summary>
    public static bool CanTransition(TimetablePlanStatus from, TimetablePlanStatus to) =>
        (from, to) switch
        {
            // صف و شروع حل
            (TimetablePlanStatus.Draft, TimetablePlanStatus.Queued) => true,
            (TimetablePlanStatus.Queued, TimetablePlanStatus.Solving) => true,
            (TimetablePlanStatus.Queued, TimetablePlanStatus.Cancelled) => true,   // لغو پیش از شروع
            (TimetablePlanStatus.Solving, TimetablePlanStatus.Generated) => true,
            (TimetablePlanStatus.Solving, TimetablePlanStatus.Failed) => true,
            (TimetablePlanStatus.Solving, TimetablePlanStatus.Cancelled) => true,  // لغو حین حل
            // بازتولید/لغو پس از تولید
            (TimetablePlanStatus.Generated, TimetablePlanStatus.Approved) => true,
            (TimetablePlanStatus.Generated, TimetablePlanStatus.Queued) => true,   // بازتولید با ورودی جدید
            (TimetablePlanStatus.Generated, TimetablePlanStatus.Cancelled) => true,
            (TimetablePlanStatus.Failed, TimetablePlanStatus.Queued) => true,      // تلاش دوباره
            (TimetablePlanStatus.Failed, TimetablePlanStatus.Cancelled) => true,
            // تأیید و انتشار
            (TimetablePlanStatus.Approved, TimetablePlanStatus.Published) => true,
            (TimetablePlanStatus.Approved, TimetablePlanStatus.Generated) => true, // بازگشت تأیید (رد شدن)
            (TimetablePlanStatus.Approved, TimetablePlanStatus.Cancelled) => true,
            // بایگانی خودکار با انتشار برنامهٔ جدیدتر برای همان سال
            (TimetablePlanStatus.Published, TimetablePlanStatus.Archived) => true,
            _ => false,
        };

    /// <summary>اعمال گذار با گارد؛ در صورت غیرمجاز بودن خطای صریح فارسی می‌دهد.</summary>
    public static void AssertTransition(TimetablePlanStatus from, TimetablePlanStatus to)
    {
        if (!CanTransition(from, to))
            throw new InvalidOperationException(
                $"گذار مجاز نیست: {StatusFa(from)} ← {StatusFa(to)}.");
    }

    /// <summary>نام فارسی وضعیت‌ها (برای نمایش و پیام‌ها).</summary>
    public static string StatusFa(TimetablePlanStatus status) => status switch
    {
        TimetablePlanStatus.Draft => "پیش‌نویس",
        TimetablePlanStatus.Queued => "در صف",
        TimetablePlanStatus.Solving => "در حال حل",
        TimetablePlanStatus.Generated => "تولید شده",
        TimetablePlanStatus.Failed => "ناموفق",
        TimetablePlanStatus.Cancelled => "لغو شده",
        TimetablePlanStatus.Approved => "تأیید شده",
        TimetablePlanStatus.Published => "منتشر شده",
        TimetablePlanStatus.Archived => "بایگانی شده",
        _ => status.ToString(),
    };

    /// <summary>آیا این وضعیت «terminal» است (دیگر تغییر نمی‌کند مگر با گذارهای فوق)?</summary>
    public static bool IsTerminal(TimetablePlanStatus status) =>
        status is TimetablePlanStatus.Published or TimetablePlanStatus.Archived or TimetablePlanStatus.Cancelled;
}