# 18 — تصمیمات معماری (Architecture Decision Records)

## ADR-001: Modular Monolith با MVC/Razor (به‌جای SPA/Blazor)
- **دلیل**: بند 01.01 استاندارد صریحاً MVC+Razor را الزامی کرده؛ سادگی استقرار و نگهداری برای تیم کوچک؛ فرم‌محوری با PRG کافی است.
- **گزینه‌های کنارگذاشته**: SPA (React/Angular) — پیچیدگی بی‌ضرورت؛ Blazor — تغییر فناوری بدون درخواست مالک ممنوع.

## ADR-002: Tenant با فیلتر سراسری EF Core (به‌جای DB جدا برای هر مدرسه)
- **دلیل**: مدیریت Migration واحد، هزینه پایین‌تر، جداسازی منطقی کافی برای مقیاس فعلی.
- **ریسک**: نشتی کوئری بدون فیلتر → پوشش با آزمون Integration (فاز ۲) و `IgnoreQueryFilters` فقط در مسیرهای صریح و ممیزی.

## ADR-003: مجوز با Policy پویا + جدول RolePermissions
- **دلیل**: تغییر نگاشت نقش→مجوز بدون کدنویسی؛ enforcement سروری (بند 04.05).
- **گزینه کنارگذاشته**: Hardcode نقش در کد — انعطاف‌ناپذیر برای مدارس مختلف.

## ADR-004: تقویم شمسی با PersianCalendar داخلی .NET
- **دلیل**: بدون وابستگی خارجی، تست‌پذیر، دقیق (کبیسه).
- **تصمیم تکمیلی**: ذخیره UTC؛ تبدیل فقط در مرز UI (بند 03.12/17.03).

## ADR-005: Bootstrap 5.3 RTL + وزیرمتن + Chart.js + persian-datepicker + ClosedXML (همه محلی)
- **دلیل**: بند 01.09 (بدون CDN)؛ همه با مجوز MIT/OFL/Apache؛ نسخه پایدار (نه alpha/beta).
- **ثبت مجوز**: Bootstrap MIT، Bootstrap Icons MIT (OFL برای فونت وزیرمتن)، Chart.js MIT، persian-datepicker MIT، ClosedXML MIT، jQuery MIT.

## ADR-006: Audit با Diff ساختاریافته + فیلتر فیلدهای حساس
- **دلیل**: بند 13.03 (قبل/بعد ساختاریافته، نه جمله متنی صرف) و 13.10 (رمز/توکن هرگز ذخیره نمی‌شود).

## ADR-007: خطاهای هم‌زمانی و Dedupe — رخداد‌های واقعی حل‌شده
1. **Dedupe پیام**: ایندکس یکتای global روی DedupeKey باعث خطا زمانی که یک رویداد به چند گیرنده پیام می‌فرستاد → اصلاح به `Unique (RecipientUserId, DedupeKey)` (Migration FixMessageDedupeIndex).
2. **DbUpdateConcurrencyException**: GlobalExceptionFilter آن را به‌صورت پیام فارسی 409 مدیریت می‌کند (خطای موردانتظار تجاری، Critical ثبت نمی‌شود — بند 14.09).
3. **ErrorLogService Singleton→Scoped**: مصرف DbContext scoped در singleton خطای DI می‌داد → Scoped شد.

## ADR-008: استثنائات سند استاندارد
| بند | استثنا | دلیل | جایگزین |
|---|---|---|---|
| 04.12 (HTTPS) | در Development HTTPS غیرفعال | تست محلی HTTP بدون گواهی | الزام در Production + HSTS |
| 04.03 (Lockout) | پیاده‌شده با ۵ تلاش/۱۰ دقیقه | — | — |
| 06.07 (قالب داشبورد) | پوسته اختصاصی روی Bootstrap | قالب‌های آماده RTL رایگان باکیفیت محدود بودند | Design System اختصاصی (سند ۱۳) |

## ADR-009: SignalR برای اعلان بلادرنگ — فاز ۲
- پیام‌ها فعلاً فقط صندوق داخلی؛ اتصال بلادرنگ بعد از پایداری MessageService اضافه می‌شود (بند 12.07: نبود اتصال مانع پیام نیست ✅).