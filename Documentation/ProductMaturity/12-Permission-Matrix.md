# ۱۲ — ماتریس مجوزها (Phase 3)

مجوزهای جدید Phase 3 (در ``Permissions``): ``document.view``، ``document.manage``، ``homework.manage``،
``content.manage``، ``virtualclass.manage``، ``virtualclass.server.manage``، ``calendar.view``،
``calendar.manage``، ``report.print``.

| نقش | مجوزهای کلیدی Phase 3 |
|---|---|
| SchoolAdmin / Principal | همه (شامل ``virtualclass.server.manage``، ``calendar.manage``، ``document.manage``) |
| DeputyEducation | homework/content/virtualclass manage، calendar.manage، document.manage، report.print |
| Teacher | homework.manage، content.manage، virtualclass.manage، document.view، calendar.view، report.print |
| Counselor | document.view، calendar.view |
| FinancialOfficer | document.view، report.print |
| ExecutiveStaff | document.view، calendar.view، report.print |
| Parent / StudentRole | (پرتال‌ها با کنترل دسترسی مبتنی بر ارتباط — نه permission عمومی) |

کنترل‌های سطح رکورد: فایل/تصویر فقط از ``/Files`` با بررسی مالکیت (دانش‌آموز: خودش؛ والد: فرزند validated؛
کارکنان: بر اساس مجوز). مدرک: بر اساس ``OwnerType`` و نقش. جلسهٔ مجازی: معلم تخصیص‌یافته یا مدیر.
ابزارهای فنی (Benchmark، پنل خطا) در گروه «مدیریت فنی» و فقط برای کاربران مجاز (``errors.view``).