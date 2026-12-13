# CHANGELOG

## [0.1.0] — 1404/09/23
### افزود
- هسته فاز ۱: هویت/مجوز، Tenant، دانش‌آموز، والدین، کلاس، سال تحصیلی، کارکنان، پذیرش (گردش کار)، پیام، ممیزی، خطاها
- پوسته RTL فارسی با تم دوگانه و Design System
- Seed دمو با مدرسه کاملاً ساختگی
- Migrationهای InitialCreate و FixMessageDedupeIndex
- ۳۳ تست واحد (تاریخ شمسی، ماشین حالت، Excel)
- مستندات کامل 01 تا 20

### اصلاح
- ایندکس DedupeKey پیام به per-گیرنده (حل تعارض اعلان چندگیرنده)
- ErrorLogService از Singleton به Scoped (خطای DI)
- HTTPS/Cookie Secure فقط در Production