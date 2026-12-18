# ۰۲ — مدل داده (Phase 3)

موجودیت‌های جدید Phase 3 (Migration `AddPhase3ProductMaturity`):

| موجودیت | کاربرد |
|---|---|
| `DocumentType` / `Document` | تعریف نوع مدرک + بارگذاری چندفایلی با کنترل دسترسی، تأیید/رد، نسخه‌ها |
| `Homework` / `HomeworkSubmission` / `HomeworkSubmissionLog` | تکالیف، پاسخ‌ها و تاریخچهٔ تغییر نمره/بازخورد (هرگز بازنویسی نمی‌شود) |
| `LearningContent` | محتوای آموزشی (فصل/جلسه/لینک) |
| `VirtualClassServer` / `VirtualClassSession` / `VirtualClassAttendance` | سرورهای کلاس مجازی، جلسات و سابقهٔ ورود |
| `SchoolCalendarEvent` | رویدادهای تقویم (دستی + خودکار از ماژول‌ها با Dedupe) |
| `StudentCardToken` | توکن تصادفی QR کارت (بدون اطلاعات شخصی، قابل ابطال) |
| `StudentEnrollment` | تاریخچهٔ ثبت‌نام/انتقال (جلوگیری از از بین رفتن سوابق تحصیلی) |

گسترش موجودیت‌های موجود: `School` (پروفایل جامع: کد مدرسه، جنسیت پذیرش، شیفت، روزهای کاری، ظرفیت، SettingsJson)، `Student` (فیلدهای هویتی/تماس/اضطراری)، `StudentGuardian` (مجوز تحویل، اولویت تماس، دسترسی‌ها)، `StaffMember` (پرونده پرسنلی)، `AppMessage` (انواع اعلان Phase 3).
کلید یکتای `(Source, SourceId)` روی `SchoolCalendarEvent` از رویداد تکراری خودکار جلوگیری می‌کند.