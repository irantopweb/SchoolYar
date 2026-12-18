# ۰۸ — یکپارچگی کلاس مجازی (BigBlueButton)

**معماری:** `IVirtualClassProvider` (قرارداد: Create/Get/End/Recordings/TestConnection) +
`IVirtualClassProviderFactory`. Providerها: `BigBlueButtonProvider` (API واقعی) و
`MockVirtualClassProvider` (توسعه). افزودن ارائه‌دهندهٔ دیگر بدون تغییر لایهٔ کسب‌وکار.

**چرخهٔ ورود کنترل‌شده:** جلسه Scheduled → معلم Start (ایجاد Meeting در Provider — idempotent؛
کلیک تکراری جلسهٔ تکراری نمی‌سازد) → WaitingForTeacher → TeacherJoin (تأیید حضور واقعی معلم →
Live + فعال‌سازی ورود دانش‌آموزان + اعلان) → ورود دانش‌آموز (فقط وقتی Live و عضو کلاس) → End.
«در انتظار ورود معلم» تا پیش از ورود معلم؛ صرف کلیک روی لینک، حضور محسوب نمی‌شود.

**امنیت:** Shared Secret با DataProtection رمزنگاری (`ISecretProtector`) — هرگز در Frontend/Git/Log.
لینک Moderator فقط برای معلم/مدیر. Polling سبک (۱۰ ثانیه) در صفحهٔ انتظار.

**⚠ وضعیت اتصال واقعی:** پیاده‌سازی مطابق مستندات API BBB انجام شده اما سرور واقعی در دسترس نبوده
و اتصال واقعی آزمون نشده است (مطابق مأموریت، موفق اعلام نمی‌شود). چرخهٔ ورود با Mock آزمون شده (سناریوهای ۹ و ۱۰).