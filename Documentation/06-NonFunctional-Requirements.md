# 06 — نیازمندی‌های غیرعملکردی (Non-Functional Requirements)

## NFR-01: امنیت
- احراز هویت با ASP.NET Core Identity؛ رمزها هرگز به‌صورت متن ساده ذخیره نمی‌شوند
- Cookie با HttpOnly/SameSite؛ SecurePolicy=Always در Production
- محافظت CSRF (Antiforgery)، XSS (Razor encode خودکار)، Mass Assignment (فقط ViewModel)
- مجوزسروری در همه Actionها؛ پنهان‌سازی منو جایگزین Authorization نیست
- Open Redirect: فقط `Url.IsLocalUrl`
- Rate limiting برای عملیات حساس (فاز ۲ — بسته ASPNET Core RateLimit آماده است)
- Secretها خارج از Repo (فایل محلی Development؛ در Production: env var / user-secrets)

## NFR-02: جداسازی داده (Multi-Tenancy)
- فیلتر سراسری EF Core: `SchoolId == currentUser.SchoolId`
- PlatformAdmin فقط با `IgnoreQueryFilters` صریح و قابل ممیزی
- آزمون جداسازی: کاربر مدرسه A نباید حتی با UUID مستقیم داده مدرسه B را ببیند

## NFR-03: کارایی
- صفحه‌بندی/جستجو/مرتب‌سازی همیشه در دیتابیس (نه در حافظه)
- AsNoTracking برای خواندن؛ Projection برای فهرست‌ها
- ایندکس‌ها: فیلدهای پرجستجو + کلیدهای یکتا + OccurredAt ممیزی
- هدف: فهرست ۱۰۰۰ رکورد کمتر از ۵۰۰ms (اندازه‌گیری در فاز آزمون عملکرد)

## NFR-04: دسترس‌پذیری و UI
- RTL کامل، فونت وزیرمتن (مجوز OFL)، کنتراست در هر دو تم
- واکنش‌گرا تا موبایل؛ ناوبری کیبورد و focus مرئی
- پیام‌های خطای فارسی قابل اقدام

## NFR-05: قابلیت نگهداری
- Modular Monolith با تفکیک Domain / Infrastructure / Web
- Migrationهای نسخه‌دار EF Core
- Structured Logging + HealthCheck

## NFR-06: انطباق قانونی و حفاظت داده
- حداقل‌سازی داده دانش‌آموز؛ داده حساس با مجوز جدا (`student.sensitive.view`)
- عدم ارسال داده واقعی به سرویس خارجی بدون سازوکار حفاظت
- سیاست نگهداری قابل تنظیم؛ آرشیو ممیزی در فاز ۲

## NFR-07: قابلیت آزمون
- Unit برای منطق خالص (ماشین حالت، تاریخ شمسی، Excel)
- Integration با SQL Server واقعی برای Queryها/Constraintها/Transaction
- E2E مسیرهای بحرانی (WebApplicationFactory) — فاز آزمون