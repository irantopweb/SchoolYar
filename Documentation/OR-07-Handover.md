# OR-07 — گزارش انتقال کار (Handover) برای نشست بعدی

> **به‌روزرسانی OR-07.1 (۱۴۰۵/۱۰/۰۴):** زیرفاز ۱ و ۲ تکمیل شد (`c7146ef` + `f07f308` + `1d19bd2`؛ نسخه ۰.۱۲.۳۲).
> **زیرفازهای بعدی (شروع نشده در OR-07.1):** TASK 03 «مرکز ارتباطات مدرسه» (اطلاعیه/پیام/Payload)، TASK 05 «پرونده پیگیری تحصیلی دانش‌آموز»، TASK 06 «داشبورد ارتباطات والد».
>
> ## ✅ OR-07.1 — انجام‌شده
> - **زیرفاز ۱ (Commit `c7146ef` + `f07f308` → نسخه ۰.۱۲.۳۱):** رفع باگ‌های تقویم/زمان‌بندی جلسات (`FirstSlot` با `PersianDateHelper`؛ `CalendarSyncService.SyncParentMeetingAsync` کلید Meeting.Id؛ تداخل؛ Audit؛ محدودیت معلم)، مرتب‌سازی اولویت‌دار تکالیف دانش‌آموز، سیاست یکپارچهٔ `CanSaveDraft`، ابزار `Homework/DueDateRepair` (قواعد `IsSuspiciousDueDate`، Audit، بدون حدس)، ستون‌های صادرکننده/ابطال در جدول تفویض، دکمهٔ انتشار نتایج مستقل + شمارش، DbSeeder پایدار (`TryStudentNumberFromFileNumber`).
> - **زیرفاز ۲ (Commit `1d19bd2` → نسخه ۰.۱۲.۳۲):** گردش کار کامل جلسهٔ اولیا–معلم + مرکز مدیریت جلسات (`MeetingsAdminController`) + نمای والد/دانش‌آموز + محرمانگی. جزئیات کامل در `CHANGELOG.md` بخش `[0.12.32]` و شواهد عملیاتی TASK 07.
> - **Migrationها:** `20261224123804_AddParentMeetingWorkflow` (روی Test و Dev اعمال شد؛ دادهٔ Dev دست‌نخورده).
>
> ## ⏳ OR-07 باقی‌مانده (برای نشست بعدی)
> ### TASK 03 — مرکز ارتباطات مدرسه (انجام‌نشده)
> پیام‌ها و اطلاع‌ها بر پایهٔ `AppMessage`/`MessageService`/`NotificationDispatcher`/`MessagesController` موجود:
> - اطلاعیهٔ عمومی/پایه/کلاسی، پیام اختصاصی والد، معلم→والد دانش‌آموز، پاسخ والد، خوانده/نخوانده (موجود)، پیوست فایل، تاریخچه مکالمه، اولویت/دسته‌بندی، جست‌وجو/فیلتر، گزارش «دیده‌شدن اطلاعیه توسط مخاطبان».
> - مجوز ارسال/مشاهده/دریافت فایل سمت سرور.
> ### TASK 05 — پرونده پیگیری تحصیلی دانش‌آموز (انجام‌نشده)
> در تب پروندهٔ ۳۶۰ (`/Students/Profile`) — موجودیت جانبی برای: مشکل مشاهده‌شده، درس مرتبط، گزارش معلم، اقدام پیشنهادی، مسئول پیگیری، تاریخ پیگیری بعدی، نتیجه، وضعیت باز/در حال پیگیری/مختومه، سوابق جلسات مرتبط (اکنون `ParentMeetingRequest` موجود است — سابقه در `/MeetingsAdmin?searchStudent=`)، مستندات/پیوست. دادهٔ محرمانهٔ مشاوره‌ای باید برای والد/دانش‌آموز پنهان باشد (همان الگوی `InternalNoteFa` در جلسات).
> ### TASK 06 — داشبورد ارتباطات والد (انجام‌نشده)
> در پنل والد یک محیط کامل: وضعیت فرزندان، تکالیف نیازمند پیگیری (اکنون در `/StudentPortal`)، نمرات منتشرشده، حضور، اطلاعیه‌ها (موجود در `ParentPortal/Child`)، پیام‌ها، جلسات آینده (اکنون در `ParentPortal/Child` تحت `MyMeetings`)، درخواست‌های در انتظار، برنامهٔ هفتگی، مطالبات مالی — با دادهٔ واقعی.
> ### نکات فنی مفید برای ادامه
> - `ParentMeetingWorkflow` (Domain) ماشین حالت خالص؛ `ParentMeetingMode`/`ParentMeetingAttendance` enumها؛ `FirstSlot` در سه کنترلر (TeacherPortal/ParentPortal/MeetingsAdmin) تکرار کوچک — می‌توان به `PersianDateHelper` منتقل کرد.
> - در این اپ `Forbid()` → ریدایرکت `/Account/AccessDenied` (302) — هنگام تست دسترسی، این را «AccessDenied» حساب کنید نه «اجرا نشد».
> - صفحه‌های `SchoolCalendar` عنوان رویدادها را HTML-encoded می‌گذارند (`&#x62C;…`) — در تست متنی باید `System.Net.WebUtility.HtmlDecode` انجام شود.
> - `AuditLog` فیلدها: `EntityType` (نه EntityName)، `OccurredAt` (نه TimestampUtc)، `SummaryFa`.
> - DbSeeder: اتصال حساب‌های نمایشی دانش‌آموز بر اساس FileNumber استاندارد `S####` (S1001 → student01) — دانش‌آموزان با FileNumber غیراستاندارد حساب نمایشی نمی‌گیرند.
> - `scripts/switch-env.ps1 -TargetEnv Test` → پورت ۵۰۹۹؛ `-TargetEnv Dev` → پورت ۵۰۰۷. Build تک‌کارگری نیاز به توقف Instance فعال دارد (فایل exe قفل می‌شود).
>
> ---
> ---
> (زیر سند اصلی — برای مرجع تاریخی)

> تاریخ: ۱۴۰۵/۱۰/۰۳ — نقطهٔ شروع: `0.12.30` — Commit `4f3e453` — شاخه `main` — محیط: `SchoolYar_Test` روی پورت `5099` (اسکریپت `scripts/switch-env.ps1 -TargetEnv Test`).

## ✅ انجام‌شده تا این نقطه
### OR-06.3
- **TASK 01 (Commit `a042e57`):** زیرساخت مشترک تاریخ+ساعت در `PersianDateHelper`
  (`TryParseTimeOfDay`, `TryParseJalaliLocalDateTime`, `TryJalaliDateTimeToUtc`, `UtcToJalaliDay`, `UtcToLocalTime`)
  + رفع کامل `Homework/DueAtLocal` (فیلد `DueDateJalali` رشته‌ای؛ `ResolveDueUtc`؛ اعتبارسنجی روز/کبیسه/ارقام فارسی؛ رد ورودی نامعتبر)
  + `VirtualClass/CreateSession` پارس ساعت با زیرساخت مشترک.
  تست: `DateAndTimeInfrastructureTests` (۲۱)؛ سوئیت ۳۲۵/۳۲۵.
- **TASK 02 (Commit `4f3e453`):** مهلت انقضای تفویض تصحیح (`expiresJalali`/`expiresTime`) + UI فیلدهای مهلت در `Delegations.cshtml`.
  راستی‌آزمایی کامل در Test (پیش/پس تفویض، ابطال، Audit، محدودیت به تکلیف مشخص).
- **ناسازگاری دادهٔ تست رفع شد:** دانش‌آموز مصنوعی `OR062-NS` (از OR-06.2) حذف شد؛ `student01` → `S1001`.
  (ریشه: `DbSeeder` دانش‌آموزان را با `OrderBy(FileNumber).Take(12)` می‌سازد و نام حرف‌اول `O…` باعث جابه‌جایی `student01` شد.)

## ▶️ آغاز OR-07 — آنچه باید انجام شود

### وضعیت موجود (پایه‌های قابل استفاده)
- **پیام‌ها:** `AppMessage` + `MessageService` + `NotificationDispatcher` + صندوق پیام (`MessagesController`) — پیام داخلی، Dedupe per گیرنده، خوانده/نخوانده.
- **جلسات والد–معلم:** `ParentMeetingRequest` (وضعیت‌ها: Requested/UnderReview/Accepted/Rescheduled/Rejected/Completed/Cancelled)
  + درخواست والد در `ParentPortalController.RequestMeeting/CancelMeeting`
  + پاسخ معلم در `TeacherPortalController.Meetings/MeetingRespond(action: review|accept|reschedule|reject|complete|cancel)`
  + رویداد تقویم `UpsertMeetingCalendarEventAsync` (Source=ParentMeeting، Audience=Parent,Teacher).
- **پرونده ۳۶۰ دانش‌آموز:** `/Students/Profile` (بخش‌های سلامت/انضباط/… موجود از فازهای قبل).
- **تقویم مدرسه:** `SchoolCalendarEvent` + `SchoolCalendarController` + `CalendarSyncService` (Dedupe `(Source,SourceId)`).
- **پنل والد:** `ParentPortalController` + `ParentPortal/Child/{id}` (برنامه، نمرات، حضور، مالی، جلسات).
- **پیوست فایل:** `Document` + `IFileStorage` + `FilesController` (ساز و کار دانلود/آپلود موجود است).

### کارهای باقی‌مانده (به ترتیب پیشنهادی)
1. **TASK 03 — مرکز ارتباطات مدرسه:** تکمیل `Messages` به اطلاعیهٔ عمومی/پایه/کلاس، پیام اختصاصی والد، معلم→والد دانش‌آموز، پاسخ والد، پیوست فایل، تاریخچه مکالمه، اولویت/دسته‌بندی، جست‌وجو و فیلتر، گزارش «دیده‌شدن اطلاعیه توسط مخاطبان». مجوز ارسال/مشاهده/دریافت فایل سمت سرور.
2. **TASK 04 — تکمیل جلسات اولیا و معلمان:**
   - «حضوری/آنلاین» (فیلد جدید / بررسی شود).
   - «تأیید زمان توسط والد» (اکنون `accept` توسط معلم زمان می‌گذارد؛ گام تأیید والد وجود ندارد).
   - «جلوگیری از تداخل جلسات» (هم‌پوشانی معلم/والد/دانش‌آموز — پیاده نشده).
   - «یادآوری جلسه» (اعلان/پیام — پیاده نشده).
   - «لغو و تغییر زمان» از سمت والد (فقط `CancelMeeting` والد هست؛ تغییر زمان والد نیست).
   - «ثبت نتیجه جلسه و اقدامات بعدی» (فیلدهای `OutcomeFa`/`NextActions` ندارد).
   - «نظارت مدیر» بر درخواست‌های باز / انجام‌شده / نیازمند پیگیری.
   - **ماشین حالت خالص** (گذارهای مجاز، شبیه `AdmissionWorkflow`) باید در Domain اضافه شود.
   - **باگ:** `FirstSlot` از `DateTime.TryParse` (میلادی) استفاده می‌کند — «زمان‌های پیشنهادی» فارسی را می‌شکند → باید از `PersianDateHelper` استفاده کند.
   - **باگ:** `UpsertMeetingCalendarEventAsync` کلید Dedupe را `SourceId=meeting.StudentId` گرفته؛ برای چند جلسهٔ یک دانش‌آموز، همه روی یک رویداد می‌نشینند (باید `meeting.Id` باشد).
3. **TASK 05 — پرونده پیگیری تحصیلی دانش‌آموز:** موجودیت جانبی (مشکل، درس، گزارش معلم، اقدام پیشنهادی، مسئول، تاریخ پیگیری بعدی، نتیجه، وضعیت باز/درحال‌پیگیری/مختومه، سوابق جلسات، مستندات/پیوست) در تب پروندهٔ ۳۶۰؛ با مجوز امنیتی برای دادهٔ محرمانه مشاوره‌ای.
4. **TASK 06 — داشبورد ارتباطات والد:** داده‌های واقعی از `ParentPortal` (وضعیت فرزندان/تکالیف/نمرات/حضور/اطلاعیه‌ها/پیام‌ها/جلسات آینده/درخواست‌های درانتظار/برنامه هفتگی/مطالبات).
5. **TASK 07 — اتصال به تقویم مدرسه:** جلوگیری از رویداد تکراری (رفع `SourceId` فوق)، همگام‌سازی تغییر زمان/لغو (`Planned→Cancelled`)، مخاطب‌ها، نمایش نقش‌محور تقویم.
6. **TASK 08 — سناریوی پذیرش واقعی** روی Test.

## نکات فنی مهم
- **زیرساخت تاریخ (استفاده کنید):** `PersianDateHelper.TryJalaliDateTimeToUtc(dateJalali, time)` + `TryParseTimeOfDay` + `UtcToJalaliDay`/`UtcToLocalTime`. **از `DateTime.TryParse` برای ورودی‌های کاربر استفاده نکنید.**
- **سیاست دسترسی تکلیف:** `EducationAccessService` + `HomeworkAccessRules` (تدریس جفت درس-کلاس یا تفویض مؤثر؛ مالکیت تنها مجاز نیست).
- **نکتهٔ Seed:** `DbSeeder` دانش‌آموزان را با `OrderBy(FileNumber).Take(12)` به `student{si:00}` متصل می‌کند؛ افزودن دانش‌آموز جدید با FileNumber حرف‌اولی که ترتیب را بهم زند می‌تواند `student01` را به دانش‌آموز دیگری بدهد.
- **SQL روی جداول دارای Filtered Index:** قبل از DELETE، `SET QUOTED_IDENTIFIER ON;`.
- **محیط Test:** `powershell -ExecutionPolicy Bypass -File scripts\switch-env.ps1 -TargetEnv Test` (پورت ۵۰۹۹، SchoolYar_Test؛ نشان «محیط آزمایشی»)؛ بازگشت با `-TargetEnv Dev` (پورت ۵۰۰۷).
- **اسکریپت‌های راستی‌آزمایی:** در `artifacts/` به‌صورت `.ps1` (خارج از Git) — الگوی curl/anti-forgery و مبدل UTF-8 به BOM.

## قواعد کاری این مخزن (AGENTS.md)
- فایل‌های فارسی UTF-8 حفظ شوند (ویرایش با Editor؛ بدون بازنویسی با PS 5.1).
- Build تک‌کارگری: `dotnet build SchoolYar.sln -m:1`.
- بدون Stress/Load/Benchmark؛ بدون تغییر دادهٔ `SchoolYar_Dev`؛ بدون Reset/Delete دیتابیس؛ بدون Git Push.
- هر زیرفاز: Commit معنادار + به‌روزرسانی CHANGELOG (نسخه در `SchoolYar.Web.csproj`).
- پیش از هر Build، Instance فعال را متوقف کنید (فایل exe قفل می‌شود).

## آخرین وضعیت Commitها
```
4f3e453 feat(delegation): OR-06.3 TASK 02 add expiry to homework grading delegation (with date infrastructure)
a042e57 fix(datetime): OR-06.3 TASK 01 shared Jalali date+time infrastructure; fix homework due-date misparse
24e7516 feat(access,reportcards): OR-06.2 ...
```
