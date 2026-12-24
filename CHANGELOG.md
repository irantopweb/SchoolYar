# CHANGELOG

## [0.12.44] — ۱۴۰۵/۱۰/۰۵
### OR-08.2.2 + OR-08.2.3 — جلسات مشاوره، محرمانگی توصیه‌ها، اقدامات پیگیری و خاتمهٔ پرونده (Commit مستقل)

- **جلسات مشاوره (TASK 04) — `CounselorController`:**
  - `GET /Counselor/CreateSession?caseId=` + `POST` (زمان شمسی با `PersianDateHelper`، آینده، مدت ۱۵–۲۴۰ دقیقه، حضوری/آنلاین، فردی/خانوادگی)؛ کنترل تداخل مشاور (`CounselorConflictAsync`)؛ Audit.
  - `POST /Counselor/RescheduleSession` (زمان جدید، کنترل تداخل، همان رویداد تقویم به‌روزرسانی — بدون تکرار).
  - `POST /Counselor/CancelSession` (دلیل الزامی؛ رویداد تقویم → لغو).
  - `POST /Counselor/RecordSession` (حضور مشاور/والد/دانش‌آموز، زمان واقعی شروع/پایان، خلاصهٔ قابل‌اشتراک، یادداشت خصوصی محرمانه `PrivateNoteFa`، توصیهٔ قابل‌اشتراک `PublicRecommendationFa`، جلسهٔ بعدی؛ حداقل یکی از خلاصه/توصیه/یادداشت الزامی؛ رویداد تقویم پس از برگزاری لغو می‌شود).
  - **تقویم (TASK 04/05):** `CalendarEventSource.Counseling = 8` + `ICalendarSyncService.SyncCounselingSessionAsync` — عنوان عمومی «جلسهٔ مشاوره — نام دانش‌آموز» (بدون افشای موضوع محرمانه)، **مخاطب فقط `Staff`** (دانش‌آموز/والد/معلم رویداد مشاوره را نمی‌بینند)؛ Dedupe با `(Source=Counseling, SourceId=sessionId)`.
  - **ویو `CaseDetails` تب «جلسات»**: فهرست جلسات + فرم ثبت برگزاری + تغییر زمان/لغو.
- **محرمانگی و توصیه‌های منتشرشده (TASK 05):**
  - `POST /Counselor/PublishRecommendation` (تابع: والد/دانش‌آموز/معلم — صریح؛ هدف والد = سرپرست اصلی دانش‌آموز در صورت نبود هدف) و `POST /Counselor/RevokeRecommendation` (لغو انتشار). تب «توصیه‌های منتشرشده» با فرم انتشار/لغو.
  - **نمایش صریح و محدود:** والد فقط `Audience=Parent` با `TargetGuardianId==guardian.Id` (یا null) در `ParentPortal/Child`؛ دانش‌آموز فقط `Audience=Student` در `StudentPortal/Dashboard`؛ معلم فقط `Audience=Teacher` (TargetStaffId==staff.Id یا null) در `TeacherPortal/Index`. یادداشت محرمانه (`PrivateNoteFa`) هرگز برای این نقش‌ها واکشی/نمایش نمی‌شود.
- **اقدامات پیگیری مشاوره (TASK 06) — جدا از FollowUps عمومی:**
  - موجودیت `CounselingAction` (عنوان/شرح، مسئول مشاور/والد/دانش‌آموز/معلم، مهلت، وضعیت `Open/InProgress/Done/Cancelled`، پیشرفت، نتیجه، تاریخ انجام) + Migration افزایشی `20261224213629_AddCounselingActions` روی Test.
  - `POST /Counselor/CreateAction` (فقط پروندهٔ فعال؛ مسئول = سرپرست/دانش‌آموز/مشاور/معلم)، `POST /Counselor/UpdateAction` (تغییر وضعیت + پیشرفت/نتیجه؛ «انجام‌شده» الزام نتیجه). تب «اقدامات پیگیری» در `CaseDetails` (تعریف + به‌روزرسانی).
- **خاتمه/بازگشایی پرونده (TASK 07):** `POST /Counselor/CloseCase` (الزام «نتیجهٔ نهایی» و «دلیل خاتمه»؛ شمارش اقدامات باز در Audit و پیام) و `POST /Counselor/ReopenCase` (دلیل الزامی؛ سوابق قبلی حفظ می‌شود). فرم‌ها در تب خلاصه.
- **UX (TASK 09):** تب‌های `CaseDetails` تکمیل شد؛ تاریخ شمسی و برچسب‌های فارسی؛ Empty Stateها.
- **Build/تست:** Build تک‌کارگری `0 Error(s)`؛ نسخه `0.12.44`؛ Migration فقط روی Test (Dev دست‌نخورده)؛ Git Push نشد.

## [0.12.43] — ۱۴۰۵/۱۰/۰۵
### OR-08.2.1 — هستهٔ نظام مشاوره: پنل مشاور، ارجاع و تشکیل پرونده (Commit مستقل)

- **مدل داده (Domain `CounselingEntities.cs`):** `CounselingReferral` (ارجاع: شماره یکتا `CR-####`، دانش‌آموز، سال تحصیلی، عنوان، دستهٔ قابل‌تنظیم `CounselingCategory` با ۹ نوع مشاوره، شرح، اولویت، منبع درخواست، وضعیت گردش، مشاور تخصیص‌یافته، دلیل برگشت/رد، Audit)، `CounselingCase` (پرونده: شماره یکتای `CN-####`, ارجاع منبع با ایندکس یکتا → جلوگیری از پروندهٔ تکراری، مشاور مسئول، اهداف حمایتی، خلاصه قابل‌اشتراک، سازوکار خاتمه و بازگشایی)، `CounselingSession` (جلسه: زمان‌بندی، نوع فردی/خانوادگی، حضوری/آنلاین، حضور، زمان واقعی، خلاصه، یادداشت محرمانه `PrivateNoteFa`، توصیه قابل‌اشتراک، جلسه بعدی)، `CounselingRecommendation` (توصیهٔ صریحاً منتشرشده برای مخاطب مشخص: والد/دانش‌آموز/معلم).
- **Migration افزایشی `20261224203621_AddCounselingModule`** روی `SchoolYar_Test` اعمال شد (۴ جدول + ایندکس‌ها + FKها). `SchoolYar_Dev` دست‌نخورده.
- **پنل مشاور — `CounselorController.Index` (`/Counselor`)**: رفع خطای ۴۰۴. کارت‌های آماری واقعی و قابل‌کلیک (ارجاع‌های تخصیص‌یافته، پرونده‌های فعال، جلسات امروز/آینده، پرونده‌های خاتمه‌یافته) + جستجو/فیلتر وضعیت + فهرست ارجاع‌ها و پرونده‌ها. فقط نقش Counselor؛ همه‌چیز دامنه‌بندی‌شده به `CounselorStaffId == MyStaffId` (سیاست پیش‌فرض: عدم دسترسی).
- **ارجاع (TASK 02) — `CounselingController`**: `GET /Counseling` (درخواست‌های مشاورهٔ من)، `GET/POST /Counseling/Create` (فرم ثبت ارجاع با دانش‌آموز/عنوان/دسته/اولویت/شرح: دانش‌آموز فقط خودش، والد فقط فرزندان، معلم فقط دانش‌آموزان کلاس‌هایش، مدیر همه — **اعتبارسنجی سمت سرور**؛ ارجاع برای دانش‌آموز خارج از حوزه → Forbid). شمارهٔ یکتای `CR-####`؛ Audit.
- **صفحهٔ اداری مدیر — `CounselingAdminController`**: `GET /CounselingAdmin` (فهرست ارجاع‌های مدرسه با فیلتر وضعیت)، `GET /CounselingAdmin/Details/{id}`، `POST /CounselingAdmin/Assign` (تخصیص به مشاور → Assigned)، `POST /CounselingAdmin/Reject` (رد با دلیل الزامی). فقط SchoolAdmin/Principal/DeputyEducation. Audit.
- **گردش مشاور (`CounselorController`)**: `GET /Counselor/Referrals`, `GET /Counselor/ReferralDetails/{id}` (NotFound برای ارجاع دیگران — بدون افشا)، `POST /Counselor/AcceptReferral` (Assigned → AcceptedByCounselor)، `POST /Counselor/ReturnReferral` (دلیل الزامی → ReturnedForInfo)، `POST /Counselor/CreateCase` (فقط از ارجاع پذیرفته‌شده؛ جلوگیری از پروندهٔ تکراری با ایندکس یکتا + بررسی صریح؛ شمارهٔ یکتای CN)، `GET /Counselor/CaseDetails/{id}?tab=` (تب‌ها: خلاصه/اهداف، جلسات، توصیه‌های منتشرشده، تاریخچه)، `POST /Counselor/UpdateCase` (اهداف حمایتی + خلاصهٔ قابل‌اشتراک). همه: فقط مشاور مسئول (`CounselorStaffId == MyStaffId`) و Audit.
- **منوها (`_Layout.cshtml`)**: «میز کار مشاور» (Counselor)، «مدیریت ارجاع‌های مشاوره» (کادر مدیر)، «درخواست مشاوره» (سایر نقش‌ها).
- **حساب آزمایشی**: `counselor1` به `DemoAccounts` (فقط در محیط Test/Development — DevelopmentController شرط `IsDevelopment` دارد) اضافه شد؛ حساب تکراری ساخته نشد (حساب از قبل در Test موجود بود: `/Counselor` را باز می‌کند).
- **تست/راستی‌آزمایی این نشست:** Build تک‌کارگری `0 Error(s)`. آزمون عملیاتی کامل روی Test (سناریوی OR082-Counseling-Lifecycle TASK 08) و زیرفازهای بعدی (جلسات مشاوره TASK 04، محرمانگی TASK 05، پیگیری TASK 06، خاتمه TASK 07، UX TASK 09) **در این نشست اجرا/تکمیل نشدند** — ادامه در نشست بعد (سند `Documentation/OR-08-Handover.md`).

## [0.12.42] — ۱۴۰۵/۱۰/۰۵
### OR-08.1 TASK 00 — رفع ایرادات باقی‌مانده پیش از نظام مشاوره (Commit مستقل)

- **مسیر اصلی نقش‌محور (`/`):** `DashboardController.Index` — دانش‌آموز → `/StudentPortal/Dashboard`، والد → `/ParentPortal`، معلم → `/TeacherPortal`، مشاور → `/Counselor`؛ مدیرکل پلتفرم (بدون schoolId) همچنان داشبورد پلتفرم را می‌بیند. مدیر/کادر مدیریتی داشبورد مدیریتی را می‌بینند.
  - **شواهد Test (curl):** student `302→/StudentPortal/Dashboard`، parent `302→/ParentPortal`، teacher `302→/TeacherPortal`، schooladmin `200` (داشبورد مدیریتی). (دانش‌آموز دیگر داشبورد مدیریتی و نام متقاضیان پذیرش را نمی‌بیند.)
- **صفحهٔ فارسی «این مورد در دسترس نیست» + مسیر بازگشت:** ویو مشترک جدید `Views/Shared/ResourceNotFound.cshtml` (Layout متناسب با نقش؛ دکمهٔ بازگشت به پنل همان نقش + صفحهٔ اصلی) با HTTP 404. در `StudentPortalController.HomeworkDetails` و `SubmitHomework` (منبع ناموجود/تخصیص‌نیافته) به‌جای `NotFound` خام و پیام افشاگر «به شما تخصیص نیافته»، پیام **یکسان** («این مورد در دسترس نیست») برگردانده می‌شود.
  - **شواهد Test:** `/StudentPortal/Homework/82d3ac41-…` → 302 به `HomeworkDetails` → **final 404** با صفحهٔ فارسی «این مورد در دسترس نیست» و لینک بازگشت؛ عبارت افشاگر «به شما تخصیص نیافته» در پاسخ نیست.
- **دلیل بازگرداندن پس از تأیید نهایی:** در `FollowUps/Index.cshtml`، `RevisionReasonFa` فقط در وضعیت `NeedsRevision` به‌عنوان «دلیل نیازمند اصلاح» (جاری) نمایش داده می‌شود؛ در سایر وضعیت‌ها به‌عنوان «آخرین دلیل بازگرداندن (تاریخچه)» و تاریخچهٔ کامل از AuditLogs در بخش «تاریخچهٔ تغییرات» می‌آید.
  - **شواهد Test:** `OR0722-BROWSER` (Approved) دیگر «دلیل نیازمند اصلاح» جاری ندارد و در تاریخچه نمایش داده می‌شود.
- **تبدیل کنترل‌شدهٔ مصوبهٔ متنی قدیمی (`FollowUpActionsFa`) به اقدام پیگیری ساختاریافته:** اکشن جدید `POST /MeetingsAdmin/ConvertLegacyFollowUp` + فرم در `MeetingsAdmin/Details` (عنوان اختیاری، مسئول کادر/والد/دانش‌آموز، مهلت شمسی). متن قدیمی در `DescriptionFa` حفظ و رکورد جلسه دست‌نخورده می‌ماند؛ مسئول/مهلت توسط کاربر مجاز تعیین می‌شود (جعل نمی‌شود)؛ تبدیل تکراری با نشانگر `legacy-convert:{meetingId}` در AuditLog مسدود می‌شود؛ Audit ثبت می‌شود.
  - **شواهد Test:** روی جلسهٔ `FB65B0A9…` یک اقدام ساخته شد (`OR081-مصوبه ساختاریافته`، مسئول والد، مهلت `1405/11/05 10:00`)، ۱ Audit legacy؛ تلاش سوم → پیام «قبلاً … تبدیل شده است».
- **راستی‌آزمایی PDF واقعی:** تست متمرکز `Or0724PdfVerificationTests` اجرا و **پاس شد** (فایل‌های واقعی در `artifacts/or0724_pdf/` — خارج از Git): PDF عمومی معتبر با `OR0722-PUBLIC` و **بدون SECRET**؛ PDF داخلی با `OR0722-SECRET`؛ فونت جاسازی‌شده و متن قابل استخراج/RTL سالم.
- **تست متمرکز:** ۴۴/۴۴ سبز (FollowUpWorkflow + ParentMeetingCompleteness + ParentMeetingTiming + Or0724PdfVerification). Build تک‌کارگری: ۰ خطا. نسخه `0.12.42`. Git Push نشد.
- **صادقانه:** نسخهٔ چاپی HTML از قبل موجود است (از OR-07.2.4)؛ تبدیل legacy یک‌بار روی یک جلسهٔ Test اجرا شد و در Test حفظ می‌شود؛ «درخواست مشاوره» و دیگر TASKهای OR-08.1 در نشست‌های بعدی.

## [0.12.41] — ۱۴۰۵/۱۰/۰۴
### OR-07.2.4 — بستن ایرادات نهایی جلسات/مصوبات پیش از نظام مشاوره (TASK 01–04)

- **TASK 01 — راستی‌آزمایی واقعی PDF صورت‌جلسه (OR0722-MINUTES):**
  - دانلود واقعی با نشست مدیر از `/MeetingsAdmin/MinutesPdf/{id}` روی `SchoolYar_Test`: PDF داخلی (۴۹٬۸۹۰ بایت) و PDF عمومی (۴۷٬۱۸۷ بایت)، هر دو `200 OK` با `Content-Type: application/pdf` و `Content-Disposition: attachment; filename=…pdf` (هر دو دارای `filename*` UTF-8).
  - راستی‌آزمایی واقعی محتوای دو فایل با PdfPig (`Or0724PdfVerificationTests`، فایل‌ها در `artifacts/or0724_pdf/` خارج از Git): هر دو PDF معتبر (`%PDF-1.4`، `%%EOF`، FontFile2 و FlateDecode)؛ متن قابل استخراج؛ **حاوی `OR0722-PUBLIC` در عمومی و `OR0722-SECRET` در داخلی؛ PDF عمومی به هیچ شکل حاوی `SECRET` یا «محرمانه» نیست**؛ شکل‌دهی حروف فارسی (Presentation Forms) سالم؛ هیچ کلمه‌ای از محدودهٔ صفحه خارج نیست.
  - کنترل دسترسی مستقیم حفظ شد: دانش‌آموز → `302 AccessDenied` روی هر سه مسیر؛ والد غیرصاحب → `302` روی `MinutesPdf`، و `200` روی مسیر اختصاصی خودش (`/ParentPortal/MeetingMinutesPdf/{id}`).
  - **علت `ERR_BLOCKED_BY_CLIENT` (مرورگر ارزیاب):** مسدودسازی در سطح کلاینت (افزونه/بلاکر) برای دانلود فایل با پسوند pdf، نه در سرور. بدون تضعیف تنظیمات امنیتی رفع شد: مسیر جدید **`GET /ParentPortal/MeetingMinutesPrint/{id}`** (ویو `ParentPortal/MeetingMinutesPrint.cshtml`، صفحهٔ چاپی HTML مستقل با دکمهٔ چاپ مرورگر؛ فقط دادهٔ عمومیِ همان والد، بدون یادداشت محرمانه) و لینک «نمای چاپی صورت‌جلسه» در `ParentPortal/MeetingDetails.cshtml`. بررسی عملی: `200`، حاوی `OR0722` و **بدون `SECRET`**.
- **TASK 02 — رفع ریشه‌ای لینک شکستهٔ اعلان (OR063-AfterDue / `82d3ac41-…`):**
  - ریشه‌یابی: تکلیف `82d3ac41…` در `SchoolYar_Test` **وجود ندارد** (تکلیف واقعی `OR063-AfterDue` شناسهٔ `1066B7CE-…` دارد)؛ ۴ اعلان تاریخی با `LinkUrl=/StudentPortal/Homework/82d3ac41…` از دادهٔ قدیمی باقی مانده بود و به صفحهٔ ۴۰۴ می‌خورد.
  - سرویس جدید `NotificationLinkValidator` (اعتبارسنجی لینک اعلان): برای مسیرهای شناخته‌شده (تکلیف، درس، پذیرش) وجود منبع و وضعیت قابل‌دسترس را بررسی می‌کند؛ اگر نامعتبر → لینک نمایش داده نمی‌شود (`LinkUrl=null`) و پرچم `LinkInvalid` ست و پیام فارسی «منبع این اعلان دیگر در دسترس نیست» نمایش داده می‌شود؛ **اعلان حذف نمی‌شود**. اعمال در `MessagesController.Index` (و `MessageListRow.LinkInvalid`) + `StudentPortalController.Dashboard` (اعلان‌ها). پیام فارسی در `Messages/Index.cshtml` و `StudentPortal/Dashboard.cshtml`.
  - بررسی عملی: داشبورد دانش‌آموز دیگر `82d3ac41` را لینک نمی‌کند، `OR063-AfterDue` حفظ شده و پیام «منبع این اعلان دیگر در دسترس نیست» نمایش داده می‌شود.
- **TASK 03 — تاریخ‌های تاریخی نامعتبر (سال ۰۷۸۴):**
  - متد مشترک `HomeworkRules.DueDisplayFa(dueUtc)` (Domain): برای تاریخ مشکوک (`IsSuspiciousDueDate` — سال خارج از ۱۹۰۰–۲۱۰۰) به‌جای تاریخ غیرمنطقی عبارت **«تاریخ نیازمند بررسی»** برمی‌گرداند و برای معتبر تاریخ شمسی. اعمال در `StudentPortal/Dashboard` (هر دو بخش)، `StudentPortal/Homework`, `StudentPortal/HomeworkDetails`, `Homework/Index`, `Homework/Details`, `ParentPortal/Child`, `TeacherPortal/Grading` و `StudentPortalController.Subject` (DueAtJalali).
  - ابزار کنترل‌شدهٔ مدیر `Homework/DueDateRepair` (تأیید صریح `confirmed`، ورود دستی تاریخ معتبر، Audit، همگام‌سازی تقویم) بدون تغییر حفظ شد؛ هیچ اصلاح خودکاری روی داده اجرا نشد. بررسی عملی: در داشبورد دانش‌آموز دیگر `0784` نمایش داده نمی‌شود و به‌جایش «تاریخ نیازمند بررسی» می‌آید.
- **TASK 04 — جزئیات نهایی مصوبات:**
  - ماشین حالت `FollowUpWorkflow`: گذار جدید `(Approved → NeedsRevision)` = «بازگرداندن پس از تأیید نهایی» (فقط مدیر و با دلیل اجباری).
  - `FollowUpsController.RequestRevision`: اجازهٔ بازگرداندن برای دو وضعیت `SubmittedForApproval` و `Approved`؛ برای پس از تأیید نهایی، `RevisionReasonFa` با پیشوند `[پس از تأیید نهایی]` ذخیره و Audit با متن «بازگرداندن پس از تأیید نهایی … دلیل: …».
  - تاریخچهٔ تغییرات هر اقدام در `/FollowUps` (`ViewData["History"]` از `AuditLogs` با `EntityType=MeetingFollowUpAction`) به‌صورت `<details>` جدا از وضعیت جاری نمایش داده می‌شود؛ دکمهٔ «بازگرداندن پس از تأیید» برای مدیر روی اقدام `Approved` در ویو اضافه شد.
  - بررسی عملی `/FollowUps` مدیر: بخش «تاریخچهٔ تغییرات» و «بازگرداندن پس از تأیید» دیده می‌شود. **تبدیل مصوبات متنی تاریخی (`FollowUpActionsFa`) به اقدامات ساخت‌یافته در این نشست انجام نشد** (باقی؛ مصوبات قبلی دست‌نخورده و بدون شمارش دوباره).
- **تست‌ها:** `Or0724PdfVerificationTests` (۱ تست جدید — بررسی واقعی دو فایل PDF با PdfPig)؛ اجرای متمرکز: **۴۴/۴۴ سبز** (FollowUp + Completeness + Timing + PDF). Build تک‌کارگری: ۰ خطا. نسخه در Sponsor: `0.12.41`.
- **صادقانه — تست‌نشده/انجام‌نشده:** «تبدیل کنترل‌شدهٔ مصوبات متنی تاریخی به اقدامات پیگیری» باید بررسی شود (در این نشست تکمیل نشد)؛ «مصوبهٔ Approved → NeedsRevision» فقط در کد و ویو دیده شد (سناریوی واقعی Test به‌صورت گردش کامل اجرا نشد)؛ روی `SchoolYar_Dev` هیچ عملیاتی انجام نشد.

## [0.12.40] — ۱۴۰۵/۱۰/۰۴
### OR-07.2.3 زیرفاز ۲ — مستند رسمی صورت‌جلسه (PDF عمومی و داخلی) (TASK 04)

- **سازندهٔ مشترک صورت‌جلسه (یک نقطهٔ تفکیک محرمانگی):** `SchoolYar.Web.Services.MeetingMinutesReportBuilder.Build(header, meeting, actions, internalVersion)` — با استفاده از `IPdfReportService`/`PersianReportInput` موجود: سربرگ و لوگوی مدرسه، عنوان، شمارهٔ جلسه، تاریخ تولید، مشخصات دانش‌آموز/کلاس/معلم، نوع برگزاری، وضعیت، وضعیت کامل بودن (سیاست واحد)، زمان واقعی برگزاری (یا اعلام «ثبت نشده»)، حضور فردی، نتیجه/صورت‌جلسه، موضوعات، مسائل، مصوبات، پیشنهادها، توافقات، خلاصهٔ قابل انتشار، جدول مصوبات (مصوبه/مسئول/مهلت/وضعیت اجرا با علامت «معوق»)، محل امضا.
- **تفکیک در خود تولید سند:** `internalVersion=false` (نسخهٔ عمومی خانواده) هرگز یادداشت محرمانه (`InternalNoteFa`)، `ResponseNote` یا مشخصات ثبت‌کننده را شامل نمی‌شود؛ `internalVersion=true` (نسخهٔ داخلی) شامل یادداشت محرمانه، یادداشت پاسخ و هویت ثبت‌کننده است.
- **کنترل دسترسی در خود endpoint (نه فقط UI):**
  - `GET /MeetingsAdmin/MinutesPdf/{id}?internalVersion=true|false` — فقط کادر (`IsStaffView`)؛ معلم فقط جلسات خودش (`TeacherStaffId`)؛ لینک‌های «PDF داخلی» و «PDF عمومی» در هدر `/MeetingsAdmin/Details/{id}`.
  - `GET /ParentPortal/MeetingMinutesPdf/{id}` — فقط جلسات متعلق به همین والد (`GuardianId` همان والد)؛ همیشه نسخهٔ عمومی (`internalVersion=false`)؛ لینک «دریافت PDF صورت‌جلسه» در `ParentPortal/MeetingDetails.cshtml`.
  - برای نقش غیرمجاز → `Forbid` (AccessDenied)؛ جلسهٔ ناموجود → `NotFound`.
- **تزریق وابستگی:** `IPdfReportService` و `IFileStorage` به `MeetingsAdminController` و `ParentPortalController` اضافه شد (بدون سرویس جدید — استفاده از زیرساخت PDF موجود).
- **Build تک‌کارگری:** ۰ خطا.
- **صادقانه — تست‌نشده/انجام‌نشده در این زیرفاز:** تولید واقعی PDF و بررسی «نبود نشانگر محرمانه در PDF عمومی» روی Test اجرا نشد؛ «نسخهٔ چاپ HTML» جداگانه پیاده نشد (چاپ مرورگر از همان PDF یا از ویو جزئیات ممکن است)؛ TASK 05/06/07/08 سناریوی پذیرش انجام نشدند.

## [0.12.39] — ۱۴۰۵/۱۰/۰۴
### OR-07.2.3 زیرفاز ۱ — اعتبارسنجی زمان جلسات + سیاست تفصیلی وضعیت + پیام‌های مبتنی بر داده (TASK 01/02/03)

- **TASK 01 — زمان گذشته مجاز نیست (اعتبارسنجی سمت سرور):**
  - زیرساخت مشترک جدید در `PersianDateHelper`: `ParseSlotsCsvToUtc` و `FirstSlotUtc` (تک‌منبع برای والد/معلم/مدیر — `FirstSlot` تکراری در هر سه کنترلر به آن واگذار شد).
  - قواعد خالص جدید در `ParentMeetingTimingRules`: `IsSlotPast`، `ValidateProposedSlotsFa(csv, now)` (زمان‌های نامعتبر نادیده؛ اگر هیچ معتبر نبود پیام «نامعتبر»؛ اگر همه گذشته → «زمان پیشنهادی در گذشته است…») و `ValidateAcceptableSlotFa(slotUtc, now)`.
  - اعمال در `ParentPortalController.RequestMeeting` (درخواست عادی)، `ParentPortalController.ParentProposeTime`، `ParentPortalController.ConfirmMeetingTime` (تأیید زمان منقضی‌شده)، `TeacherPortalController.MeetingRespond` (accept/propose/reschedule) و `MeetingsAdminController.Create` (حتی مدیر).
- **TASK 01 — فرآیند مستقل «ثبت جلسهٔ برگزارشدهٔ گذشته»:** `GET/POST /MeetingsAdmin/RecordHeld` (ویو `MeetingsAdmin/RecordHeld.cshtml`، لینک در هدر `/MeetingsAdmin`): مخصوص کادر مجاز؛ الزام دلیل ثبت با تأخیر (`delayReasonFa`)، زمان واقعی شروع/پایان با `PersianDateHelper` و در گذشته، حضور کلی/فردی، صورت‌جلسه (موضوعات/مصوبات/توافقات/نتیجه/مشکلات/پیشنهادها/خلاصه قابل انتشار/یادداشت محرمانه)؛ ثبت `RequestedByUserId`+`RespondedByUserId`، `ResponseNote` حاوی دلیل؛ همگام‌سازی تقویم؛ Audit با هویت ثبت‌کننده — «راه میان‌بر» برای درخواست عادی گذشته نیست.
- **TASK 02 — سیاست تفصیلی وضعیت زمان‌بندی/برگزاری (سیاست مشترک همه نقش‌ها):**
  - `ParentMeetingCompleteness` گسترش یافت: `AwaitingConfirmation` (در انتظار تأیید طرفین = TimeProposed/Rescheduled)، `PastNoOutcome` (موعد گذشته؛ وضعیت برگزاری مشخص نشده)، `NotHeld` (برگزار نشده/عدم حضور)، `OpenActions` (صورت‌جلسه تکمیل‌شده با مصوبات باز)، `ActionsCompleted` (همه اقدامات تأیید نهایی).
  - «کامل» سخت‌گیرانه: `HasActualTiming` (زمان واقعی شروع/پایان) و `HasIndividualAttendance` (حضور فردی) نیز لازم‌اند → `IsMinutesIncomplete` برای نمونهٔ OR071-T7 (صورت‌جلسه پر ولی بدون زمان واقعی/حضور فردی) حالا «برگزارشده — صورت‌جلسه ناقص» می‌دهد.
  - `Classify(m, now, actions)` اختیاری: تفکیک «دارای مصوبات باز» / «مصوبات تکمیل‌شده» با داده `MeetingFollowUpAction`؛ اعمال در `MeetingsAdmin/Index` (به همتای `actionsByMeeting`)، `MeetingsAdmin/Details` و `ParentPortal/MeetingDetails` (`ViewData["Completeness"]`)، `TeacherPortal/Meetings`.
  - `IsNoShow(m, now)` برای «برگزار نشده / عدم حضور» (زمان گذشته + عدم حضور).
- **TASK 03 — پیام‌ها و گام بعدی مبتنی بر دادهٔ واقعی:** اورلود جدید `ParentMeetingWorkflow.NextStepFa(m, now, actions)` (به‌جای پیام ثابت «جلسه برگزار شد — نتیجه و پیگیری‌ها ثبت شد»): ناقص بودن صورت‌جلسه با ذکر موارد ناقص (صورت‌جلسه/زمان واقعی/حضور فردی/حضور کلی)، نبود اقدام پیگیری، اقدامات در انتظار تأیید مدیر، اقدامات باز، تکمیل همه اقدامات، موعد گذشته بدون برگزاری، عدم حضور، در انتظار تأیید طرفین. اعمال در `MeetingsAdmin/Details`، `ParentPortal/MeetingDetails` و `ParentPortal/Child` (MyMeetings).
- **تست‌ها:** `ParentMeetingCompletenessRulesTests` به‌روزرسانی و گسترش یافت (Classify با actions، اعتبارسنجی زمان گذشته، عدم حضور، Awaiting/PastNoOutcome)؛ اجرای متمرکز: **۶۴/۶۴ سبز** (Completeness + Timing + FollowUp + DateAndTime). Build تک‌کارگری ۰ خطا.
- **صادقانه — انجام‌نشده در این زیرفاز:** TASK 04 (PDF/چاپ صورت‌جلسه)، TASK 05 (تبدیل مصوبات تاریخی + دلیل بازگرداندن در تاریخچه + دسترسی مدیر به اصلاح)، TASK 06 (یکپارچگی تاریخ‌های تاریخی)، TASK 07 (لینک شکسته اعلان HomeworkDetails 404)، TASK 08 (سناریوی پذیرش) — در نشست/زیرفازهای بعد. تمرین روی Test برای این زیرفاز اجرا نشد.

## [0.12.38] — ۱۴۰۵/۱۰/۰۴
### OR-07.2.2 زیرفاز ۲ — محرمانگی تقویم جلسات + حذف لینک شکستهٔ رویدادهای یتیم (TASK 05)

- **محرمانگی تقویم جلسه برای دانش‌آموز:** `ICalendarSyncService.SyncParentMeetingAsync` پارامتر `bool studentInvited = false` گرفت؛ مخاطب پیش‌فرض `Parent,Teacher,Staff` است و `StudentRole` فقط در صورت «دعوت صریح» اضافه می‌شود. `ParentMeetingWorkflowService.SyncCalendarAsync` پرچم دعوت را از `StudentAttendance == Present` (حضور ثبت‌شدهٔ دانش‌آموز در جلسه) می‌دهد. در نتیجه جلسهٔ خصوصی والد–معلم به‌صورت پیش‌فرض در تقویم دانش‌آموز دیده نمی‌شود؛ دید والد/معلم/کادر بدون تغییر است (والد → `CategoryVisibleForRole`/`IsVisibleTo` برای Parent؛ معلم Staff؛ کادر همهٔ رویدادهای مدرسه).
- **دادهٔ Test (کنترل‌شده، فقط Test):** ۶ رویداد جلسه (Source=4) در `SchoolYar_Test` که مخاطب قدیمی `Parent,StudentRole,Teacher,Staff` داشتند به `Parent,Teacher,Staff` به‌روز شد (هیچ جلسهٔ Completed در Test StudentAttendance=Present ندارد؛ Dev دست‌نخورده).
- **رویدادهای یتیم تکلیف و لینک شکسته:** `SchoolCalendarController.ExcludeOrphanHomeworkEventsAsync` — رویدادهای `Source=Homework` که تکلیف مرجعشان حذف‌شده/ناموجود است از فهرست نمایش (ماهانه/هفتگی/روزانه/بازه) کنار گذاشته می‌شوند تا لینک شکسته نمایش داده نشود. رکورد تقویم حذف/تغییر نمی‌کند (بدون پاکسازی انبوه). علت رویدادهای ظاهراً تکراری تکلیف همان تکالیف هم‌نام با شناسه‌های متفاوت است (از قبل با کد کوتاه در عنوان تفکیک می‌شد — OR-07.2 TASK 07)؛ «رویدادهای مستقل معتبر حذف نمی‌شوند».
- **تست‌ها/Build:** Build تک‌کارگری ۰ خطا؛ سوئیت متمرکز از زیرفاز قبل ۳۵/۳۵ (تست جدید برای این زیرفاز اضافه نشد — تغییرات عمدتاً در لایهٔ سرویس/کنترلر و اثبات عملیاتی لازم است).
- **صادقانه — تست‌نشده در این زیرفاز:** اثر محرمانه‌بودن روی تقویم دانش‌آموز (رویداد جلسه در `/SchoolCalendar` نقش دانش‌آموز دیده نشود) و نبودن رویداد یتیم (لینک شکسته) روی Test در مرورگر/curl اجرا نشد — در ادامه یا نشست بعد انجام شود.

## [0.12.37] — ۱۴۰۵/۱۰/۰۴
### OR-07.2.2 زیرفاز ۱ — یکپارچه‌سازی مسیر دسترسی نقش‌ها (TASK 01) + نمای جزئیات جلسهٔ والد (TASK 02) + سیاست واحد کامل بودن (TASK 03)

- **TASK 01 — مسیرهای دسترسی از منو (بدون نیاز به URL دستی):**
  - منوی اصلی (`_Layout.cshtml`): گزینهٔ «اقدامات پیگیری من» برای نقش‌های والد و دانش‌آموز.
  - منوی پنل والد (`_ParentPortalLayout.cshtml`): «اقدامات پیگیری من» اضافه شد. در `ParentPortal/Index`: کارت شمارندهٔ اقدامات والد با داده واقعی — باز، معوق، نیازمند اصلاح، در انتظار تأیید مدیر — با لینک مستقیم به `/FollowUps`.
  - منوی پنل معلم (`_TeacherPortalLayout.cshtml`): «اقدامات پیگیری من» اضافه شد. در داشبورد معلم (`TeacherPortal/Index`): بخش «اقدامات پیگیری من» (باز/معوق + فهرست کوتاه با لینک به `/FollowUps`).
  - مدیر: در `/MeetingsAdmin` لینک «صف تأیید اقدامات پیگیری (n)» و «اقدامات پیگیری»؛ کارت‌های آماری «اقدامات در انتظار تأیید مدیر» و «اقدامات نیازمند اصلاح» (از داده واقعی `MeetingFollowUpAction`) اضافه شد؛ کارت «اقدامات پیگیری باز» و «معوق» به `/FollowUps` لینک شد.
  - داشبورد مدیر (`Dashboard/Index`): ردیف لینک مستقیم «مرکز جلسات»، «اقدامات در انتظار تأیید مدیر»، «اقدامات پیگیری معوق» — شمارنده‌ها از `DashboardController.Index` (فقط نقش‌های کادر مدیر).
  - در `ParentPortal/Child`: بخش «مصوبات و اقدامات پیگیری جلسات این فرزند» (جدول با وضعیت/نتیجه/لینک جلسه) + در هر جلسه لینک «جزئیات و مصوبات این جلسه».
- **TASK 02 — رفع لینک اشتباه جزئیات جلسه برای والد:**
  - اکشن جدید `ParentPortalController.MeetingDetails(Guid id)` + ویو `ParentPortal/MeetingDetails.cshtml` (layout والد) — فقط جلسات مرتبط با فرزند همین والد؛ فقط اطلاعات عمومی/قابل انتشار (زمان، وضعیت، کامل بودن، خلاصه/نتیجه، توافقات، مصوبات، اقدامات پیگیری همان جلسه). بدون یادداشت محرمانه/داخلی.
  - در `FollowUps/Index.cshtml` لینک «جزئیات جلسه» بر اساس نقش فعال: والد → `/ParentPortal/MeetingDetails/{id}`؛ دانش‌آموز → `/StudentPortal/Meetings`؛ کادر/معلم → `/MeetingsAdmin/Details/{id}`.
- **TASK 03 — سیاست واحد کامل بودن جلسه:**
  - قواعد خالص جدید `ParentMeetingCompletenessRules` (Domain): `HasMinutesContent`, `HasAttendance`, `IsMinutesIncomplete`, `HasCompleteMinutes`, `Classify(meeting, now)` → `Scheduled | HeldIncomplete | HeldComplete | Cancelled | InProgress`, برچسب‌های `ToFa`/`BadgeClass`.
  - `ParentMeetingRequest.IsIncomplete` اکنون به همین سیاست واگذار شد (تک‌منبع).
  - نمایش وضعیت کامل بودن در `MeetingsAdmin/Index` (به‌جای برچسب سادهٔ «ناقص»)، `MeetingsAdmin/Details`، `TeacherPortal/Meetings`, `ParentPortal/MeetingDetails`.
- **تست‌ها:** `ParentMeetingCompletenessRulesTests` (۱۱ تست جدید) — اجرای متمرکز: ۳۵/۳۵ سبز (این + Timing + FollowUp). Build تک‌کارگری: ۰ خطا.
- **صادقانه — انجام‌نشده در این زیرفاز (در ادامهٔ نشست/یا نشست بعد):** TASK 04 (تبدیل مصوبات تاریخی متنی به اقدام ساختاریافته + Audit + پرچم «مصوبهٔ تاریخی»)، TASK 05 (محرمانگی تقویم دانش‌آموز + رویدادهای یتیم + علت رویدادهای ظاهراً تکراری)، TASK 06 (تکمیل گردش مصوبات: پیوست مستندات)، TASK 07 (PDF/چاپ صورت‌جلسه — نسخهٔ عمومی/داخلی)، TASK 08 (کیفیت UX)، TASK 09 (سناریوی پذیرش). هیچکدام در این زیرفاز پیاده نشدند.

## [0.12.36] — ۱۴۰۵/۱۰/۰۴
### OR-07.2.1 زیرفاز ۳ — گردش اجرایی اقدامات پیگیری (TASK 04)

- **موجودیت جدید `MeetingFollowUpAction`** (چند اقدام مستقل برای هر جلسه): عنوان/شرح، اولویت (`FollowUpPriority`: پایین/عادی/بالا/فوری)، مهلت UTC، مسئول (`FollowUpOwnerKind`: کادر/معلم، والد/سرپرست، دانش‌آموز + FK برای هر سه)، وضعیت (`FollowUpActionStatus`: Pending/InProgress/SubmittedForApproval/Approved/NeedsRevision/Cancelled)، نتیجه (`ResultFa`), مستندات (`EvidenceFa`)، تاریخ ارسال/تکمیل، `ReviewedByUserId`/`ReviewedAtUtc`/`ReviewNoteFa` (تأییدکننده)، `RevisionReasonFa`، `CancellationReasonFa`، `IsOverdue(now)` و `IsOpen`.
- **ماشین حالت خالص `FollowUpWorkflow`** (Domain): گذارهای مجاز «در انتظار انجام ← در حال انجام ← ارسال برای تأیید ← تأیید نهایی»؛ بازگرداندن برای اصلاح (NeedsRevision) و لغو از وضعیت‌های باز؛ `CanStart`/`CanSubmit`/`CanReview`/`IsFinal`.
- **Migration افزایشی `20261224145221_AddMeetingFollowUpActions`** (جدول `MeetingFollowUpActions` + ایندکس‌ها + FKها) روی Test و Dev اعمال شد.
- **کنترلر `FollowUpsController`** (مشترک برای همه نقش‌ها):
  - `GET /FollowUps` — «اقدامات پیگیری من»: مسئول فقط اقدامات خودش (معلم با `StaffMember`، والد با `Guardian`، دانش‌آموز با `Student`)؛ مدیر (`SchoolAdmin`/`Principal`/`DeputyEducation`) همه را برای بازبینی می‌بیند؛ فیلتر وضعیت و «فقط معوق».
  - `POST /FollowUps/Start` (مسئول → در حال انجام)، `POST /FollowUps/Submit` (مسئول + الزام نتیجه → در انتظار تأیید مدیر).
  - `POST /FollowUps/Approve` (مدیر → تأیید نهایی + یادداشت)، `POST /FollowUps/RequestRevision` (مدیر + الزام دلیل → نیازمند اصلاح)، `POST /FollowUps/Cancel` (مدیر یا مسئول + الزام دلیل → لغو).
  - همهٔ عملیات: کنترل مالکیت سمت سرور (`IsActionOwnerAsync`) / کنترل نقش بازبین (`IsReviewer`)، گذار طبق `FollowUpWorkflow`، `AuditLog` (EntityType=`MeetingFollowUpAction`) با وضعیت قبل/بعد و دلیل.
- **`MeetingsAdminController.AddFollowUpAction`** + فرم «تعریف اقدام پیگیری» در `/MeetingsAdmin/Details/{id}` (مدیر/کادر یا معلم ذی‌ربط؛ عنوان الزامی؛ مسئول بر اساس نوع (برای والد: اولین سرپرست دانش‌آموز)، اولویت، مهلت شمسی با `PersianDateHelper`).
- **نمایش فهرست** اقدامات پیگیری در `MeetingsAdmin/Details` (عنوان/مسئول/اولویت/مهلت/وضعیت (با badge معوق)/نتیجه/تأییدکننده).
- **تست‌ها:** `FollowUpWorkflowTests` (۱۹ تست جدید: گذارها/CanReview/CanSubmit/IsOverdue/برچسب‌ها) → سوئیت فیلترشده **۳۹۴/۳۹۴ سبز**؛ Build تک‌کارگری ۰ خطا.
- **صادقانه — تست‌نشده در این زیرفاز:** تأیید عملیات واقعی گردش اقدامات (تعریف، شروع، ارسال، تأیید/بازگرداندن) روی Test در سناریوی TASK 06 انجام می‌شود؛ لینک «اقدامات پیگیری من» به منو/پنل‌های نقش‌ها (والد/دانش‌آموز/معلم) اضافه نشد — فعلاً فقط از مسیر `/FollowUps` و از لینک صفحهٔ جزئیات جلسهٔ مدیر در دسترس است.

## [0.12.35] — ۱۴۰۵/۱۰/۰۴
### OR-07.2.1 زیرفاز ۲ — میز کار واقعی مدیر مدرسه (TASK 02)

- **لینک منوی اصلی:** در `_Layout.cshtml` برای کادر (StaffRole) آیتم «مرکز جلسات اولیا و مربیان» → `/MeetingsAdmin` اضافه شد.
- **رفع باگ `schooladmin` در `/TeacherPortal/Meetings`:** اگر کاربر کادرِ غیرمعلم (StaffMember نیست) باشد، به `MeetingsAdmin.Index` هدایت می‌شود (پیش‌تر با `staff==null` فیلترِ «جلسات بدون معلم» می‌خورد و صفحه خالی «درخواستی ثبت نشده» نمایش می‌داد).
- **کارت‌های آماری تکمیل‌شده (مطابق مأموریت)** در `/MeetingsAdmin`: درخواست‌های جدید (Requested)؛ در انتظار پاسخ (Requested+UnderReview)؛ در انتظار تأیید طرفین (TimeProposed/Rescheduled)؛ جلسات تأییدشده (Accepted)؛ جلسات امروز؛ جلسات هفتهٔ آینده؛ جلسات برگزارشده (Completed)؛ لغوشده/ردشده؛ **جلسات ناقص** (خاتمه‌یافته بدون نتیجه/حضور — از `ParentMeetingRequest.IsIncomplete`، بدون تغییر خودکار)؛ اقدامات پیگیری باز؛ پیگیری‌های معوق.
- **فیلتر نوع جلسه (Mode):** `Index` پارامتر `meetingMode` (InPerson/Online) گرفت و select «نوع جلسه» در فرم فیلتر اضافه شد (کنار سال/کلاس/معلم/دانش‌آموز/وضعیت).
- **علامت «ناقص»** در ستون وضعیت جدول `MeetingsAdmin/Index` برای رکوردهای ناسازگار قدیمی (۳ جلسهٔ Completed بدون Outcome/Attendance در Test).
- **سابقهٔ جلسات در پروندهٔ ۳۶۰ دانش‌آموز:** `StudentsController.Profile` جلسات را از `ParentMeetingRequest` می‌گیرد و در `Students/Profile.cshtml` بخش «جلسات اولیا و معلمان» (زمان/معلم/موضوع/وضعیت/نتیجه/اقدام پیگیری/و لینک به جزئیات) با لینک به `/MeetingsAdmin/Details/{id}` و «مرکز مدیریت جلسات».
- **ایجاد جلسه توسط مدیر و مشاهدهٔ جزئیات/تاریخچه:** از قبل موجود (`/MeetingsAdmin/Create` و `/MeetingsAdmin/Details` با خط زمانی `AuditLogs`) و حالا از منو/پرونده در دسترس است.
- **بازبینی:** Build تک‌کارگری 0 خطا؛ سوئیت فیلترشده ۳۷۵/۳۷۵ سبز (نسخه 0.12.35).
- **صادقانه — تست‌نشده در این زیرفاز:** نمایش صفتی کارت‌ها/فیلترها/سابقهٔ ۳۶۰ از سمت UI در مرورگر واقعی اجرا نشد (فقط Build و بررسی کد)؛ در سناریوی پایانی TASK 06 دیده می‌شوند. «نمای تقویم جلسات» (که مأموریت قبلی OR-07.2 خواسته بود) پیاده نشد — فعلاً فقط نمای فهرست؛ این مورد در گزارش موارد ناقص ثبت است.

## [0.12.34] — ۱۴۰۵/۱۰/۰۴
### OR-07.2.1 زیرفاز ۱ — جلوگیری قطعی از خاتمهٔ نامعتبر جلسه + فرم ثبت صورت‌جلسه (TASK 01 + بخشی از TASK 03)

- **سرویس مرکزی انتقال وضعیت:** `IParentMeetingWorkflowService`/`ParentMeetingWorkflowService` (Infrastructure) — تنها مسیر مجاز تغییر وضعیت جلسه: ماشین حالت `ParentMeetingWorkflow.CanTransition` + قواعد زمان‌بندی `ParentMeetingTimingRules` + Audit + همگام‌سازی تقویم (کلید Meeting.Id). در DI ثبت شد (`AddScoped<IParentMeetingWorkflowService, ParentMeetingWorkflowService>`).
- **قواعد خالص جدید `ParentMeetingTimingRules` (Domain):** `HasElapsed`, `IsFuture`, `CanMarkCompleted`, `IsAwaitingScheduledTime`, `CompletionBlockReasonFa` — خاتمهٔ جلسهٔ آینده یا بی‌زمان سمت سرور رد می‌شود.
- **`TeacherPortalController.MeetingRespond`:** دیگر action=`complete` را نمی‌پذیرد (پیام: خاتمه فقط از فرم ثبت برگزاری و پس از سپری‌شدن زمان). همهٔ انتقال‌ها (review/accept/propose/reschedule/reject/cancel) از سرویس مرکزی عبور می‌کنند.
- **`TeacherPortalController.MeetingResult`:** الزامات سمت سرور: گذار مجاز + سپری‌شدن زمان جلسه + ثبت «نتیجه/مصوبات یا موضوعات» + ثبت «حضور» (کلی یا شرکت‌کنندگان)؛ ثبت زمان واقعی شروع/پایان (شمسی از زیرساخت تاریخ)، حضور هر شرکت‌کننده (معلم/والد/دانش‌آموز)، و صورت‌جلسه ساخت‌یافته (موضوعات، مشکلات، مصوبات، پیشنهادها، توافقات، خلاصه قابل انتشار، یادداشت محرمانه، نتیجهٔ کلی، عنوان، مسئول/مهلت پیگیری). اصلاح جلسهٔ خاتمه‌یافته فقط با «دلیل اصلاح» و مدیریت شمارندهٔ اصلاح (`MinutesRevisionCount`) + Audit.
- **پیام صادقانه:** «نتیجهٔ جلسه و پیگیری‌های آن ثبت شد» فقط وقتی اقدام پیگیری واقعاً ثبت شده باشد؛ در غیر این صورت «نتیجهٔ جلسه ثبت و جلسه خاتمه یافت (اقدام پیگیری ثبت نشده است)».
- **دکمهٔ «انجام شد» در `/TeacherPortal/Meetings`:** به فرم ثبت برگزاری (`GET /TeacherPortal/MeetingComplete/{id}`) هدایت می‌شود؛ برای جلسهٔ Completed دکمهٔ «مشاهده/اصلاح صورت‌جلسه». صفحهٔ جدید `MeetingComplete` با فرم زمان واقعی + حضور + صورت‌جلسه و نمایش دلیل مسدودبودن برای جلسهٔ آینده.
- **MeetingsAdmin/Details:** فرم قدیمی خاتمه حذف و با نمایش خلاصهٔ صورت‌جلسه/زمان واقعی + لینک به فرم کامل جایگزین شد.
- **فیلدهای جدید `ParentMeetingRequest` (Migration افزایشی `20261224143335_AddMeetingLifecycleDetails` روی Test و Dev):** `ActualStartUtc`, `ActualEndUtc`, `TeacherAttendance`, `ParentAttendance`, `StudentAttendance`, `TitleFa`, `MinutesTopicsFa`, `MinutesDecisionsFa`, `MinutesSuggestionsFa`, `MinutesAgreementsFa`, `MinutesIssuesFa`, `MinutesRecordedByUserId`, `MinutesRecordedAtUtc`, `MinutesRevisionCount`, `MinutesLastRevisionReasonFa` + `IsIncomplete` (جلسهٔ خاتمه‌یافته بدون نتیجه یا حضور — برای شناسایی رکوردهای ناسازگار بدون تغییر خودکار).
- **تست‌ها:** `ParentMeetingTimingTests` (۵ تست جدید) → سوئیت فیلترشده **۳۷۵/۳۷۵ سبز**؛ Build تک‌کارگری ۰ خطا.
- **صادقانه — تست‌نشده در این زیرفاز:** تأیید عملیاتی «تلاش خاتمهٔ جلسهٔ آینده رد شد» روی Test در سناریوی TASK 06 انجام می‌شود؛ رکوردهای قدیمی ناسازگار (۳ جلسهٔ Completed بدون `OutcomeFa` و `Attendance` — دیدیم در SQL) شناسایی شدند از طریق `IsIncomplete` و در میز مدیر (زیرفاز بعد) به‌عنوان «ناقص» نشان داده می‌شوند؛ تغییر خودکار روی آن‌ها اعمال نشد.

## [0.12.33] — ۱۴۰۵/۱۰/۰۴
### OR-07.2 زیرفاز ۱ — رفع قطعی ایرادات تکالیف (TASK 07)

- **قفل پاسخ یکدست Submitted و Late (ریشهٔ ایراد ۱ و ۳):** در `HomeworkRules.CanSubmit` شاخهٔ `SubmissionStatus.Late` از `hw.AllowLateSubmission` به **`false`** تغییر یافت (مجاز بودن تحویل اولیه با تأخیر ≠ مجاز بودن ارسال نامحدود پاسخ). بازکردن مجدد فقط با `ReturnedForRevision` صریح معلم (allowResubmission) ممکن است. `CanSaveDraft` برای `Late` نیز `false` شد. در `SubmitHomework` پارامتر `isResubmit` فقط `ReturnedForRevision` را شامل می‌شود. در `HomeworkDetails` پیام قفل برای `Late` («پاسخ شما تحویل شده است؛ تا انتشار نتیجه نمی‌توانید آن را تغییر دهید. (تحویل با تأخیر)») نمایش داده می‌شود.
- **Late = «انجام‌شده» نه «در انتظار اقدام» (ریشهٔ ایراد ۳ و ۴):** `HomeworkRules.NeedsStudentAction` دیگر `Late` را شامل نمی‌شود؛ `IsSubmittedOrDone` نیز `Late` را شامل می‌شود. در `StudentPortal/Dashboard`، `StudentOrderingKey` و `SortForStudent` با سیاست جدید هم‌راستا شدند — تکلیف Late در بخش «تحویل‌شده / تکمیل‌شده» نمایش داده می‌شود و در «در انتظار اقدام شما» نیست.
- **تمایز تکالیف هم‌نام در تقویم و اعلان‌ها (ریشهٔ ایراد ۲ و ۴):** قاعدهٔ جدید `HomeworkRules.ShortCode(Guid)` (۶ کاراکتر پایدار از Id)؛ در `CalendarSyncService.SyncHomeworkDeadlineAsync` عنوان رویداد به‌شکل «مهلت تحویل: {Title} ({SHORT})» ساخته می‌شود و در `HomeworkController.SetStatus` (انتشار) متن اعلان دانش‌آموز کاراکتر کد را درج می‌کند. **هیچ رکوردی به‌دلیل عنوان یکسان حذف/ادغام نشد** (طبق دستور)؛ سه تکلیف همنام «OR-06 HW CYCLE»/دو تکلیف «OR063-AfterDue»/دو «OR063-BeforeDue» در Test اکنون با کد کوتاه از هم قابل تفکیک‌اند (به‌صورت یکباره در Test با UPDATE تنها روی عنوان رویدادهای تکلیف تنظیم شد؛ در آینده همگام‌سازی خودکار همین را می‌سازد).
- **تأیید صریح مدیر در DueDateRepair (مورد ۵):** `RepairDueDate` پارامتر `confirmed` گرفت؛ بدون تیک «تأیید صریح مدیر» رد پیام‌دار («این ابزار بدون تأیید تاریخ را حدس نمی‌زند و تغییر نمی‌دهد»). تیک را در `DueDateRepair.cshtml` اضافه شد.
- **هشدار زنگ‌های بدون ساعت در ساعت‌بندی (مورد ۶):** در `SchedulesController.Bells` (GET) روشن شد که زنگ‌های برنامهٔ هفتگی که در الگوی روزانهٔ خود (پیش‌فرض یا اختصاصی همان روز) ساعت تعریف‌شده ندارند (دادهٔ Test: روز شنبه و سه‌شنبه زنگ‌های ۴، ۵، ۶) شناسایی و در `ViewData["MissingBellPeriods"]` (`List<MissingBellRow>`) به `Bells.cshtml` به‌صورت یک هشدار صریح با راه‌حل نمایش داده می‌شود.
- **تست‌ها:** `HomeworkStudentOrderingTests` دستخوش هم‌راستایی با سیاست جدید (CanSubmit/CanSaveDraft/NeedsStudentAction/IsSubmittedOrDone برای Late + `ShortCode`) — سوئیت فیلترشده **۳۷۰/۳۷۰ سبز**؛ Build تک‌کارگری ۰ خطا (نسخه `0.12.33`).
- **شواهد عملیاتی روی SchoolYar_Test (پورت ۵۰۹۹):**
  - تکلیف `OR063-AfterDue` (id `1066b7ce…`) برای student01: قبل از تلاش `Status=3 (Late)` با پاسخ «پاسخ بعد از مهلت OR063 — آزمون ارسال مجدد مرورگر».
  - تلاش ارسال مجدد (`isDraft=false`) → HTTP 302، وضعیت و متن پاسخ **تغییر نکرد** (TAMPERING stored=NO — blocked OK).
  - تلاش پیش‌نویس (`isDraft=true`) → HTTP 302، `DraftAnswer` ذخیره نشد (blocked OK).
  - داشبورد دانش‌آموز: بخش «در انتظار اقدام شما» خالی؛ OR063-AfterDue فقط در بخش «تحویل‌شده / تکمیل‌شده» (خطوط زیر عنوان «تحویل‌شده») دیده می‌شود.
  - تقویم دانش‌آموز: عنوان رویدادهای تکلیف هم‌نام اکنون به «مهلت تحویل: OR063-AfterDue (1066B7)» و «(82D3AC)»، «OR-06 HW CYCLE (007807)/(1B48BB)/(3C3B06)» و … تمیز شد.

**صادقانه — تست‌نشده در این زیرفاز:**
- `Schedules/Bells` هشدار «zنگ بدون ساعت» تازه پیاده شد و در Test از طریق کد از سمت UI چک نشد؛ دادهٔ Test نشان داد بررسی SQL که ۶ ترکیب (روز شنبه و سه‌شنبه، زنگ‌های ۴–۶) بدون الگوی ساعت هستند (نمایش صفحه بعد از اجرا باید بررسی شود).
- ارسال مجدد «مجاز» برای تکلیفی با `AllowResubmission=true` در سناریوی جدید اجرا نشد؛ قواعد آن در تست واحد `CanSubmit_Late_IsLocked` (ReturnedForRevision → true) پوشش دارد.
- پیام‌های منتشرشدهٔ قبلیِ «تکلیف … منتشر شد» برای تکالیف هم‌نام در پیام‌های ذخیره‌شدهٔ Test قدیمی هستند (کد کوتاه در متن جدید برای پیام‌های آینده؛ پیام‌های قبلی تغییر نکردند — تغییر پیام تاریخی نکردیم).

## [0.12.32] — ۱۴۰۵/۱۰/۰۴
### OR-07.1 (زیرفاز ۲) — مرکز جلسات اولیا و مربیان: گردش کار کامل + میز کار هر نقش

**مدل و قواعد (Domain + Migration افزایشی `20261224123804_AddParentMeetingWorkflow`)**
- `ParentMeetingStatus.TimeProposed = 7` (زمان پیشنهادی — در انتظار تأیید والد)؛ enumهای `ParentMeetingMode` (حضوری/آنلاین) و `ParentMeetingAttendance` (حضور/غایب/ثبت‌نشده).
- فیلدهای افزایشی `ParentMeetingRequest`: `Mode`, `ReasonFa`, `RequestedByStaff`, `RequestedByUserId`, `InternalNoteFa` (محرمانه), `SharedSummaryFa` (قابل انتشار), `OutcomeFa`, `FollowUpActionsFa`, `FollowUpOwnerStaffId` (FK به `StaffMembers`، `NoAction`), `FollowUpDueUtc`, `Attendance`, `CancellationReasonFa` + ایندکس `(SchoolId, Status, FollowUpDueUtc)`. Migration روی Test و Dev اعمال شد (دادهٔ Dev دست‌نخورده).
- ماشین حالت خالص `ParentMeetingWorkflow`: `CanTransition(from,to)`، `IsTerminal`، `IsOpen`، `NextStepFa(status)`.

**جریان کامل (TASK 03)**
- درخواست جلسه توسط والد (گسترش `RequestMeeting` با `mode`/`reasonFa` + Audit)، ثبت درخواست سمت مدرسه (`MeetingsAdminController.Create` با `RequestedByStaff=true`).
- پیشنهاد زمان جایگزین توسط معلم (`MeetingRespond` action=`propose` → TimeProposed؛ الزام زمان شمسی معتبر با `FirstSlot` زیرساخت مشترک تاریخ). `reschedule` قدیمی برای سازگاری حفظ شد.
- تأیید زمان توسط والد (`ParentPortalController.ConfirmMeetingTime` → Accepted؛ `ScheduledStartUtc/EndUtc` از `TeacherProposedSlotsFaCsv` یا `ProposedSlotsFaCsv`؛ همگام‌سازی تقویم با کلید Meeting.Id؛ Audit).
- پیشنهاد زمان جایگزین توسط والد (`ParentProposeTime` → ثبت در `ProposedSlotsFaCsv` و → TimeProposed؛ زمان نامعتبر رد پیام‌دار).
- لغو با ذکر دلیل (`CancelMeeting` با `reasonFa` → `CancellationReasonFa`).
- ثبت نتیجه و خاتمه (`TeacherPortalController.MeetingResult`): حضور (`Attendance`)، نتیجه/صورتجلسه (`OutcomeFa`)، خلاصه قابل انتشار (`SharedSummaryFa`)، اقدام پیگیری (`FollowUpActionsFa`)، مسئول (`FollowUpOwnerStaffId`)، مهلت پیگیری شمسی (`FollowUpDueUtc`)، یادداشت داخلی محرمانه (`InternalNoteFa`) → Completed؛ گذار با `CanTransition` کنترل و Audit ثبت می‌شود.
- گذارهای وضعیت در `MeetingRespond` از ماشین حالت `CanTransition` عبور می‌کنند (گذار نامعتبر رد پیام‌دار). حدّ کنترل تداخل با `TimeProposed` هم‌گام شد.

**میز کار نقش‌ها (TASK 04) و محرمانگی (TASK 05)**
- کنترلر جدید `MeetingsAdminController` (برای کادر با مجوز `ScheduleView`):
  - `GET /MeetingsAdmin` — کارت‌های آماری واقعی و قابل‌کلیک + فیلتر سال تحصیلی، کلاس، معلم، دانش‌آموز، وضعیت، «فقط پیگیری معوق». دامنهٔ دسترسی: نقش معلم فقط جلسات خودش؛ کادر همه.
  - `GET /MeetingsAdmin/Details/{id}` — جزئیات کامل + خط زمانی `AuditLogs` + فرم ثبت نتیجه؛ معلم غیرمرتبط → `AccessDenied`؛ «یادداشت داخلی مدرسه (محرمانه)» فقط برای کادر.
  - `GET/POST /MeetingsAdmin/Create` — ثبت درخواست از سوی مدرسه (دانش‌آموز + معلم + نوع + زمان پیشنهادی شمسی؛ اعتبارسنجی و Audit).
- والد (`ParentPortal/Child`): نوع برگزاری، موضوع، زمان‌های پیشنهادی معلم، گام بعدی، نتیجه/خلاصه/اقدام قابل انتشار، دلیل لغو؛ دکمهٔ «تأیید زمان جلسه»، فرم «پیشنهاد زمان جایگزین» و «لغو با دلیل»؛ فرم درخواست جلسه با «نوع برگزاری» و «موضوع».
- دانش‌آموز (`StudentPortal/Meetings` — صفحهٔ جدید): فقط اطلاعات قابل انتشار (نتیجه/خلاصه/اقدام پس از Completed)؛ `InternalNoteFa`/`ParentNote`/`ResponseNote` واکشی/نمایش نمی‌شوند (پروژکشن جدا).
- معلم (`TeacherPortal/Meetings` — موجود): همان `MeetingRespond` با گذارهای ماشین حالت و دامنهٔ «جلسات خودش».

**تست‌ها:** `ParentMeetingWorkflowTests` (۱۷ تست جدید) → سوئیت فیلترشده **۳۶۸/۳۶۸ سبز**؛ Build تک‌کارگری ۰ خطا.

**شواهد عملیاتی روی SchoolYar_Test (پورت ۵۰۹۹) — TASK 07:**
1. والد (parent24) درخواست جلسه برای S1001 با نوع آنلاین → `status=0` (Requested)، `mode=1`، `HTTP 302`. ✅
2. معلم (teacher1) `propose` با `1405/10/14 17:00` → `status=7` (TimeProposed)، `TeacherProposedSlotsFaCsv` ثبت شد. ✅
3. والد `ConfirmMeetingTime` → `status=2` (Accepted)، `ScheduledStartUtc=2027-01-04T13:30:00Z` (تبدیل درست ۱۴۰۵/۱۰/۱۴ ۱۷:۰۰). ✅
4. تقویم دو طرف: رویداد یکتا با `SourceId=Meeting.Id` (`count=1`, Audience=`Parent,StudentRole,Teacher,Staff`)؛ صفحهٔ `/SchoolCalendar` والد و معلم «جلسه والد–معلم: لنا چمرانی» را در ۱۴۰۵/۱۰/۱۵ نشان می‌دهند. ✅
5. جلسهٔ دوم برای همان دانش‌آموز → `status=2`، `StartUtc=2027-01-07T12:30:00Z`. ✅
6. استقلال: `meeting1 events=1`, `meeting2 events=1`, `distinct SourceIds=2`. ✅
7. تغییر زمان (accept با `1405/10/15 16:00`) → `StartUtc=2027-01-05T12:30:00Z` و **همان 1 رویداد** (بدون تکرار). ✅
8. `MeetingResult` توسط معلم (حاضر، صورتجلسه، خلاصه قابل انتشار، اقدام پیگیری، مسئول=teacher1، مهلت شمسی `1405/10/25 10:00` → `2027-01-15T06:30Z`، یادداشت داخلی محرمانه) → `status=5` (Completed)، `Attendance=1`. ✅
9. مرکز مدیریت `/MeetingsAdmin` برای مدیر: اقدام پیگیری OR071-T7 و کارت‌های آماری نمایش داده می‌شود. ✅
10. دسترسی: `teacher3` (معلم غیرمرتبط) روی `/MeetingsAdmin/Details/{id}` → **AccessDenied**؛ در `/MeetingsAdmin` و `/TeacherPortal/Meetings` لیک نمی‌شود — معلم فقط جلسات خودش را می‌بیند. ✅
11. محرمانگی: صفحهٔ والد و صفحهٔ دانش‌آموز یادداشت محرمانه را نشان نمی‌دهند؛ دانش‌آموز نتیجه/خلاصه/اقدام قابل انتشار را می‌بیند. ✅
12. Regression تکلیف/نمره: `/StudentPortal/Homework` فهرست OR062/OR063 را سالم نشان می‌دهد؛ `/TeacherPortal/Grading/{OR062-Acceptance}` باز می‌شود و دکمهٔ «انتشار نتایج (0)» در هدر مستقل از انتخاب دانش‌آموز است. ✅

**صادقانه — تست‌نشده/محدودیت‌ها:**
- «تغییر/لغو جلسه» از سمت والد با ثبت دلیل در سناریوی پذیرش اجرا نشد؛ `MeetingsAdmin/Create` (ثبت درخواست توسط مدیر/معلم) هم در این سناریو اجرا نشد.
- «تداخل جلسات» در این زیرفاز فقط در Test قبلی (زنگ تدریس) اثبات شد؛ تداخل معلم/دانش‌آموز با جلسهٔ هم‌زمان تست نشد.
- «یادآوری جلسه» (اعلان/پیام) و «حذف رویداد تقویمی هنگام رد شدن جلسه» جداگانه در این سناریو تست نشدند.
- `MeetingsAdmin` صفحه‌بندی (Pagination) ندارد — فهرست کامل لود می‌شود (برای حجم دادهٔ مدرسه کافی است).

## [0.12.31] — ۱۴۰۵/۱۰/۰۴
### OR-07.1 (زیرفاز ۱) — رفع ایرادات تقویم/زمان‌بندی جلسات + چند ایراد تکلیف و DbSeeder

- **TASK 02 — `FirstSlot` با زیرساخت مشترک تاریخ:** `TeacherPortalController.FirstSlot` از `DateTime.TryParse` (میلادی) به `PersianDateHelper.TryJalaliDateTimeToUtc` منتقل شد؛ «زمان‌های پیشنهادی» شمسی درست تفسیر می‌شوند.
- **TASK 02 — کلید همگام‌سازی تقویم جلسه = `Meeting.Id`:** متد مشترک جدید `ICalendarSyncService.SyncParentMeetingAsync` با Dedupe `(Source=ParentMeeting, SourceId=meeting.Id)` اضافه شد. سایر نکات: دو جلسهٔ متفاوت برای یک دانش‌آموز → دو رویداد مستقل؛ تغییر ساعت → به‌روزرسانی همان رویداد بدون تکرار؛ لغو/رد → Cancelled.
- **TASK 02 — کنترل تداخل جلسه:** `MeetingConflictAsync` در `TeacherPortalController` پیش از پذیرش: تداخل با جلسات دیگر همان معلم، جلسات دیگر همان دانش‌آموز، و هم‌پوشانی با زنگ‌های تدریس معلم (از `IBellScheduleService`) را بر اساس `LocalToUtc` بررسی می‌کند (پیام فارسی صریح).
- **TASK 02/05 — Audit عملیات جلسه:** `MeetingRespond` (وضعیت قبلی→جدید در `AuditLogs`) و `ParentPortalController.CancelMeeting` (لغو توسط والد + همگام‌سازی تقویم) به Audit و `SyncParentMeetingAsync` متصل شدند. محدودیت دسترسی معلم به جلسات خودش (نقش Teacher → `Forbid` برای جلسات معلم دیگر).
- **TASK 01 — تکرار رویداد تکلیف در تقویم والد:** `ParentPortalController.Child` اکنون از سیاست مشترک `CalendarRules.IsVisibleTo + CategoryVisibleForRole` استفاده می‌کند؛ `HomeworkDeadline` برای والد حذف می‌شود (چون تکالیف در بخش «Homework» جدا نمایش داده می‌شوند) — منبع مشترک جدید `CalendarRules.CategoryVisibleForRole` در Domain (استفاده در `SchoolCalendarController` و `ParentPortalController` با یک سیاست).
- **TASK 01 — مرتب‌سازی اولویت‌دار تکالیف دانش‌آموز:** قواعد خالص `HomeworkRules.NeedsStudentAction` / `IsSubmittedOrDone` / `StudentOrderingKey` / `SortForStudent` (باز-فوری → باز آینده → انجام‌شده؛ در هر گروه، مهلت نزدیک‌تر اول). اعمال در `StudentPortal/Dashboard` (بخش‌های جدا: «در انتظار اقدام شما» و «تحویل‌شده/تکمیل‌شده») و `StudentPortal/Subject` (مرتب‌سازی).
- **TASK 01 — سیاست یکپارچهٔ پیش‌نویس/تحویل:** `HomeworkRules.CanSaveDraft` در Domain؛ `SubmitHomework` دیگر پیش‌نویس را «همیشه مجاز» نمی‌داند؛ `HomeworkDetails` هم `CanSubmit` و هم `CanSaveDraft` را رندر می‌کند (دکمهٔ «تحویل نهایی» با CanSubmit؛ دکمهٔ «ذخیره پیش‌نویس» با CanSaveDraft + هشدار فارسی برای وضعیت مهلت‌گذشتهٔ بدون مجاز تأخیر).
- **TASK 01 — ابزار شناسایی/اصلاح مهلت‌های نامعتبر:** قواعد `HomeworkRules.IsSuspiciousDueDate`/`SuspiciousDueDateReason` (سال شمسی در میلادی یا سال‌های ناممکن)؛ صفحهٔ `/Homework/DueDateRepair` (فقط `Permissions.SchoolManage`) با پیش‌نمایش و دلیل، و `RepairDueDate` (ورود تاریخ شمسی معتبر یا حذف مهلت؛ بدون حدس‌زدن خودکار؛ Audit با قبل→بعد؛ همگام‌سازی تقویم). لینک برای مدیر در `/Homework` (تست: ۵ تکلیف مشکوک در `SchoolYar_Test` پیدا شد).
- **TASK 01 — جدول تفویض تصحیح:** ستون‌های «صادرکننده» (`DelegatedByUserId` → نام از AspNetUsers) و «تاریخ ابطال» (`UpdatedAtUtc` وقتی `IsActive=false`)، به‌همراه «تاریخ انقضا» و «وضعیت مؤثر».
- **TASK 01 — دکمهٔ انتشار نتایج در میز تصحیح معلم:** از بخش «دانش‌آموز انتخاب‌شده» به هدر صفحه (مستقل از انتخاب دانش‌آموز) منتقل شد؛ شمارش «آمادهٔ انتشار» (`Status=Graded && Score != null`) در دکمه و نمایش داده می‌شود (`ViewData["ReadyToPublishCount"]`).
- **TASK 01 — ریشهٔ DbSeeder (اتصال حساب‌های نمایشی):** به‌جای `OrderBy(FileNumber).Take(12)` با شمارش اندیس (که دانش‌آموز جدید با نام غیراستاندارد می‌توانست `student01` را بدزدد)، شمارهٔ پایدار از `FileNumber` استاندارد `S####` استخراج می‌شود (`S1001 → student01`); دانش‌آموزان با FileNumber غیراستاندارد هرگز حساب نمایشی نمی‌گیرند (`TryStudentNumberFromFileNumber`).
- **تست‌ها:** `HomeworkStudentOrderingTests` — ۱۰ تست جدید (مرتب‌سازی، CanSaveDraft، IsSuspiciousDueDate، SuspiciousDueDateReason)؛ سوئیت کامل فیلترشده **۳۵۲/۳۵۲ سبز**؛ Build تک‌کارگری ۰ خطا (در مجموع با 17 تست اخیر: 352/352).
- **شواهد عملیاتی روی SchoolYar_Test (پورت ۵۰۹۹):**
  - والد (parent24) درخواست جلسه ثبت کرد؛ معلم (teacher1) با زمان شمسی پذیرفت → `ScheduledStartUtc = 2026-12-31T11:00:00Z` (تبدیل درست ۱۴۰۵/۱۰/۱۰ ۱۴:۳۰) و رویداد تقویم با کلید Meeting.Id (`count=1`, `Status=0` Planned) ساخته شد.
  - تغییر ساعت به `1405/10/11 10:00` → `StartUtc = 2027-01-01T06:30:00Z` و **همان یک رویداد** به‌روزرسانی شد (`count=1`، بدون تکرار).
  - لغو توسط والد → `meeting status=6 (Cancelled)` و `calendar event status=1 (Cancelled)` با همان `count=1`.
  - **کنترل تداخل (منفی):** زمان `1405/10/12 09:00` رد شد با پیام «تداخل: این زمان با زنگ تدریس معلم (زنگ 3: 09:20–10:05) هم‌پوشانی دارد.» — اثبات کارکرد control.
  - **استقلال دو جلسه:** دو جلسهٔ متفاوت همان دانش‌آموز (`1405/10/12 16:00` و `1405/10/13 16:00`) → `TOTAL events = 2`, `distinct SourceIds = 2`؛ `StartUtc = 2027-01-02T12:30Z` و `2027-01-03T12:30Z`.
- **صادقانه — تست‌نشده در این زیرفاز:** ابزار `DueDateRepair` فقط پیش‌نمایش ۵ تکلیف مشکوک را دید (اصلاح واقعی روی دادهٔ Test انجام نشد)؛ سناریوهای کنترل دسترسی/محرمانگی جلسات (معلم غیرمرتبط/والد) در این زیرفاز تست نشدند چون طراحی کامل میز کار جلسات (TASK 03/04) در زیرفازهای بعدی است.

## [0.12.30] — ۱۴۰۵/۱۰/۰۳
### OR-06.3 TASK 02 — تکمیل تفویض تصحیح (HomeworkGradingDelegation)

- **مهلت اعتبار تفویض:** در `HomeworkController.DelegateGrading` دو پارامتر اختیاری `expiresJalali` و `expiresTime` افزوده شد که با زیرساخت مشترک تاریخ TASK 01 (`PersianDateHelper.TryJalaliDateTimeToUtc`) به UTC تبدیل می‌شوند — ورودی نامعتبر رد پیام‌دار و مهلت گذشته نیز رد می‌شود («مهلت تفویض باید در آینده باشد»). Audit متنی شامل «دلیل» و «مهلت شمسی» است.
- **UI `/Homework/Delegations/{id}`:** فیلدهای «مهلت (اختیاری، شمسی)» + «ساعت» اضافه شدند (هم‌راستا با زیرساخت تاریخ؛ placeholder 1405/10/15 + 23:59).
- **راستی‌آزمایی عملیاتی (SchoolYar_Test، پورت ۵۰۹۹) روی `OR062-Acceptance` (ریاضی، کلاس 4429F79D) با teacher3 به‌عنوان معلم جانشین:**
  1) پیش از تفویض: `/Homework/Details` و `/TeacherPortal/Grading` → `302 → AccessDenied`؛
  2) مدیر با `homework.grade.delegate` تفویض با دلیل و مهلت `1405/10/15 23:59` ثبت کرد → `ExpiresAtUtc = 2027-01-05T20:29Z` و `IsActive=1`؛
  3) پس از تفویض: teacher3 فقط به همان تکلیف دسترسی `200` (Details و Grading)؛
  4) تکلیف دیگر همان کلاس (`1066b7ce…`) برای teacher3 همچنان `302 → AccessDenied` (تفویض فقط به تکلیف مشخص)؛
  5) Audit ثبت تفویض: `count=1`؛
  6) ابطال (RevokeDelegation) → `IsActive=0`؛
  7) پس از ابطال: دسترسی teacher3 به هر دو مسیر `302 → AccessDenied`؛
  8) Audit ابطال: `count=1`.
- **صادقانه — تست‌نشده:** انقضای زمانی به‌صورت واقعی (صبر تا گذشتن مهلت) اجرا نشد؛ منطق `IsEffective` در تست‌های واحد OR-06.2 (`HomeworkAccessRulesTests` — منقضی/غیرفعال) پوشش داده شده است. تست مجوز «معلم نباید تفویض صادر کند» نیز پیش‌فرض `[HasPermission(HomeworkGradeDelegate)]` است (فقط SchoolAdmin/Principal/DeputyEducation).
- **تست‌ها:** no new unit tests for this sub-phase (rely on existing 18 OR-06.2 `HomeworkAccessRulesTests`); Build تک‌کارگری ۰ خطا؛ سوئیت کامل فیلترنشدهٔ نرمال ۳۲۵/۳۲۵ سبز.

## [0.12.29] — ۱۴۰۵/۱۰/۰۳
### OR-06.3 TASK 01 — یکپارچه‌سازی تاریخ و ساعت (زیرساخت مشترک)

- **ریشه‌یابی و رفع کامل:** `HomeworkForm.DueAtLocal` از نوع `DateTime?` بود؛ مدل‌بایندر ASP.NET تاریخ شمسی «1405/10/03» را به‌عنوان تاریخ میلادی (سال ۱۴۰۵ م.) تفسیر می‌کرد و در نتیجه مهلت قدیمی/اشتباه ساخته می‌شد → تحویل «با تأخیر».
- **زیرساخت مشترک در `PersianDateHelper` (Domain):** چهار متد عمومی جدید قابل تست:
  `TryParseTimeOfDay` (ارقام فارسی/عربی؛ ورودی نامعتبر = success=false)،
  `TryParseJalaliLocalDateTime` (تاریخ شمسی + ساعت → محلی میلادی با اعتبارسنجی روز/کبیسه)،
  `TryJalaliDateTimeToUtc` (→ UTC واقعی با `LocalToUtc`)،
  `UtcToJalaliDay`/`UtcToLocalTime` (برای نمایش فرم ویرایش).
- **`HomeworkController`:** فیلد `HomeworkForm.DueAtLocal` جای خود را به `DueDateJalali` (رشتهٔ شمسی) داد؛ `ResolveDueUtc` جایگزین `CombineDueLocal`/`NormalizeDueTime` شد؛ در `Create`/`Edit` ورودی پرِ نامعتبر (تاریخ/ساعت) **رد پیام‌دار** می‌شود (نه سکوت). در `Edit(GET)` مقدار تاریخ شمسی/ساعت با `UtcToJalaliDay`/`UtcToLocalTime` بازنمایی می‌شود.
- **`VirtualClass/CreateSession`:** پارس ساعت با `TryParseTimeOfDay` (ارقام فارسی + رد صریح نامعتبر) به‌جای `TimeSpan.TryParse` و مقدار ساختگی ۰۸:۰۰.
- **بازبینی موارد دیگر:** امتحانات (`GradingController`)، حضور (`AttendanceController`)، تقویم (`SchoolCalendarController`)، پذیرش/مصاحبه (`AdmissionsAssessmentsController`)، کلاس مجازی، شهریه (`FinanceController`)، گزارش‌های تاریخ‌محور همگی از قبل از فیلد شمسی + `TryParseJalali`/`TryResolveCalendarDay` استفاده می‌کردند و با زیرساخت هم‌سو هستند. جلسات والدین در OR-07 از همین زیرساخت استفاده خواهد کرد.
- **تست‌ها:** `DateAndTimeInfrastructureTests` (۲۱ تست متمرکز) — سوئیت کامل فیلترشده **۳۲۵/۳۲۵ سبز**؛ Build تک‌کارگری ۰ خطا.
- **راستی‌آزمایی عملیاتی (SchoolYar_Test، پورت ۵۰۹۹):**
  - تکلیف `OR063-BeforeDue` با `1405/10/10 23:59` → `DueAtUtc = 2026-12-31T20:29:00` (سال میلادی درست) و تحویل دانش‌آموز → `Status=2 (Submitted)`.
  - تکلیف `OR063-AfterDue` با `1405/10/01 08:00` → `DueAtUtc = 2026-12-22T04:30:00` و تحویل → `Status=3 (Late)`.
  - ورودی نامعتبر `1405/13/45` + `25:99` → HTTP 200 با پیام فارسی و **هیچ رکوردی ساخته نشد**.
- **صادقانه — کشف و رفع ناسازگاری دادهٔ تست:** پس از افزودن دانش‌آموز مصنوعی `OR062-NS` (FileNumber با حرف O) در OR-06.2، اجرای مجدد `DbSeeder` آن را به‌عنوان «اولین دانش‌آموز بدون UserId» به اکانت `student01` متصل کرد و S1001 هم‌زمان همان UserId را داشت (student01 → دو دانش‌آموز). نتیجه: درخواست‌های student01 ممکن بود روی OR062-NS بنشیند. رفع: OR062-NS و Submitهای مرتبطش از `SchoolYar_Test` حذف شد (S1001 سالم؛ `student01` → S1001). این نقص ذاتی Seed است (ترتیب FileNumber) و برای دادهٔ واقعی نیازمند اصلاح `DbSeeder` در فازهای بعد است — در این فاز تغییر داده شد (فقط Test).
- **محدودیت‌ها:** موارد ذکرشده در OR-06.3 TASK 01 شامل فیلد `DateTime?` در ViewModelهای فیلتر (نمایشی) بدون تغییر ماند — ورودی‌های واقعی فرم‌ها شمسی/رشته‌ای هستند.

## [0.12.28] — ۱۴۰۵/۱۰/۰۲
### OR-06.2 — تثبیت نهایی دسترسی و فرآیند آموزشی

- **TASK 01 — ریشه‌یابی و رفع ایراد بحرانی دسترسی (تکلیف `a5d5c397…`):**
  علت: در OR-06.1 سیاست «مالکیت سازندهٔ تکلیف **یا** تدریس جفت (درس، کلاس)» به‌صورت `||` اعمال شد و مالکیت سازنده **به‌تنهایی** مجاز بود؛ سازندهٔ تکلیف (teacher1) در حالی که درس انگلیسی کلاس هفتم الف را **تدریس نمی‌کند** (معلم واقعی: teacher3) اجازهٔ تصحیح/نمره/انتشار می‌گرفت. **اصلاح:** سیاست مشترک `EducationAccessService` اکنون فقط «تدریس واقعی جفت (درس، کلاس)» یا «تفویض صریح مؤثر تصحیح» را مجاز می‌داند — مالکیت/سازنده به‌تنهایی مجوز نیست و صرف حضور در کلاس به معنی تصحیح سایر دروس آن کلاس نیست. قواعد خالص قابل تست `HomeworkAccessRules` (Domain) استخراج شد و سرویس‌های `CanManageHomeworkAsync`/`AccessibleHomeworkIdsAsync` (داشبورد معلم، `/Homework`، `/TeacherPortal/Grading`، `Files`، دفتر نمرات) همگی از همان قواعد تغذیه می‌کنند.
- **TASK 01 — تفویض صریح، محدود، مدیرپذیر و دارای Audit:** موجودیت جدید `HomeworkGradingDelegation` (مدرسه، تکلیف، معلم تفویض‌گیرنده، تفویض‌کننده، دلیل اجباری، مهلت انقضای اختیاری، فعال) + Migration افزایشی `AddHomeworkGradingDelegation` (فقط CreateTable) + مجوز جدید `homework.grade.delegate` (نقش‌های SchoolAdmin/Principal/DeputyEducation) + صفحهٔ `/Homework/Delegations/{id}` (ثبت/ابطال با دلیل + Audit؛ لینک فقط برای دارندهٔ مجوز).
- **TASK 02 — جلوگیری از نهایی‌سازی کارنامهٔ فاقد نمره (UI + سمت سرور):** در `/ReportCards/Card/{id}` پیام هشدار «صدور کارنامهٔ رسمی در حال حاضر ممکن نیست» + دکمهٔ **disabled** + دلیل فارسی نمایش داده می‌شود (`ViewData["CanFinalize"]`/`FinalizeBlockReasonFa`)؛ `FinalizeOfficial` نیز هم‌راستا با سال نمایشی کاربر (`AcademicYearContext.ResolveDisplayYearAsync`) و سمت سرور با `evaluation.Subjects.Count == 0` رد می‌کند (POST مستقیم اسنپ‌شات نمی‌سازد). نسخه‌بندی اسنپ‌شات، تاریخچه و PDF نسخهٔ نهایی بدون تغییر حفظ شد.
- **TASK 03 — آزمون عملیاتی ساعت‌بندی (SchoolYar_Test):** الگوی واقعی (زنگ ۰۷:۳۰–۰۸:۱۵)، کارت «برنامهٔ مؤثر این روز» در تقویم، مقایسهٔ چهار نقش، تعریف استثنای «روز تعطیل» آزمایشی (OR062-HOLIDAY-TEST) و مشاهدهٔ اثر هم‌زمان در تقویم (هشدار تعطیل)، Attendance/Mark حالت جلسه (مسدود)، کلاس مجازی Join (SessionClosed/HolidayNote)، پورتال معلم و دانش‌آموز (status-badge «تعطیل») و داشبورد مدیر — سپس غیرفعال‌سازی و بازگشت به الگوی عادی.
- **TASK 04 — سناریوی پذیرش واقعی تکلیف `OR062-Acceptance` (SchoolYar_Test):** ایجاد توسط معلم مجاز (teacher2 — ریاضی کلاس 4429F79D) با پیوست، انتشار، ارسال پاسخ متنی + فایل توسط student01، ثبت نمرهٔ ۱۷٫۵ و بازخورد، پنهان بودن نمره/بازخورد برای دانش‌آموز و والد پیش از انتشار، رؤیت همان نمره و بازخورد پس از انتشار برای هر دو، رؤیت مدیر، رد معلم غیرمرتبط (teacher3) در Details/Grade/PublishResults → `AccessDenied`، عدم تغییر نمره در تلاش نامجاز، و عدم ثبت Published تکراری (logs=1).
- **TASK 05 — پایداری محیط آزمایشی (پورت ۵۰۹۹):** ریشهٔ Connection Refused: `Start-Process -WindowStyle Hidden` از طریق Job Object نشست والد اجرا می‌شد و با پایان نشست، `dotnet` و فرزند `SchoolYar.Web.exe` کشته می‌شدند. اسکریپت `scripts/switch-env.ps1` اصلاح شد تا با WMI (`Win32_Process.Create`) + فایل لانچر موقت (ست‌کردن env در همان پروسه، بدون تغییر دائمی `appsettings`) اجرا شود؛ نتیجه: Instance پایدار روی ۵۰۹۹ با `SchoolYar_Test` و نشان «محیط آزمایشی» (در `_Layout`). چهار حساب نمایشی و دادهٔ سناریوها برای بررسی مستقل حفظ شد.
- **تست‌ها:** ۱۸ تست واحد متمرکز جدید `HomeworkAccessRulesTests` (مالکیت تنها، تدریس جفت، تفویض مؤثر/منقضی/غیرفعال/حذف‌شده/برای دیگری، فهرست دسترسی) — سوئیت کامل (فیلتر Engine/Benchmark) **۳۰۴/۳۰۴ سبز**؛ Build تک‌کارگری `-m:1` بدون خطا.
- **صادقانه — مشاهدهٔ رصدی (رفع‌نشده، خارج از محدوده):** در `Homework/Create` مقدار `DueAtLocal` (تاریخ شمسیِ DatePicker) با parse مستقیم `DateTime` به‌عنوان میلادی تفسیر می‌شود؛ در سناریوی ما تاریخ ۱۴۰۵/۱۰/۰۳ میلادی شد و تحویل «با تأخیر» (مجاز) ثبت شد. رفع این مورد نیازمند اصلاح مبدل تاریخ/ارسال سرور است و در این فاز تغییر نکرد.

## [0.12.27] — ۱۴۰۵/۱۰/۰۲
### OR-06.1 (آخرین قلم) — تفکیک «حضور روزانه» از «حضور هر جلسه/زنگ»

- **موجودیت جدید `LessonAttendanceRecord`** (مدرسه، دانش‌آموز، کلاس، تاریخ، شمارهٔ زنگ، وضعیت، توضیح، ثبت‌کننده/زمان، RowVersion) + `DbSet` + پیکربندی EF با ایندکس یکتای `(StudentId, Date, PeriodIndex)` — **جدول مستقل از حضور روزانه** تا آمار و درصد حضور رسمی دوباره شمرده نشود.
- **Migration افزایشی `AddLessonAttendanceRecords`** (فقط `CreateTable`؛ `DropTable` تنها در Down).
- **`/Attendance/Mark`:** فیلتر «نوع ثبت» اضافه شد (حضور روزانه یا هر زنگ درس از الگوی مؤثر همان روز با ساعت). در حالت جلسه، وضعیت جلسه نمایش داده می‌شود (`در حال برگزاری/پایان ساعت/برگزارشده/…`) و در **روز تعطیل رسمی** ثبت مسدود و پیام فارسی نمایش داده می‌شود. `Save` نیز در حالت جلسه رکوردها را در جدول جدید upsert و Audit می‌کند و پیام می‌دهد «آمار حضور روزانه دست‌نخورده ماند».
- **راستی‌آزمایی واقعی (SchoolYar_Test، پورت ۵۰۹۹):** با انتخاب `period=2` صفحه `200` و بنر «در حال ثبت حضور جلسهٔ زنگ ۲ — وضعیت جلسه: …» دیده شد؛ ثبت دو دانش‌آموز در جدول `LessonAttendanceRecords` نوشته شد (۲ ردیف) و تعداد رکوردهای حضور روزانه (`AttendanceRecords`) تغییر نکرد.

## [0.12.26] — ۱۴۰۵/۱۰/۰۲
### OR-06.1 (باقی‌مانده‌های نهایی) — برنامهٔ مؤثر در تقویم + شفاف‌سازی مدل حضور

- **TASK 02 — تقویم مدرسه:** `SchoolCalendarController` به `IBellScheduleService` وصل شد؛ در نمای روزانه (`/SchoolCalendar/Day?date=…`) کارت **«برنامهٔ مؤثر این روز»** با ساعت و عنوان و نوع هر زنگ نمایش داده می‌شود، در روز تعطیلی رسمی هشدار «این روز تعطیل رسمی است (عنوان استثنا)؛ برنامهٔ درسی برگزار نمی‌شود» و در نبود ساعت‌بندی پیام «زمان‌بندی نشده — این به معنی لغو کلاس نیست». (فهرست به‌صورت `List<string>` در ViewData پاس داده می‌شود تا مشکل قدیمی `List<dynamic>` تکرار نشود.)
- **TASK 04 — شفاف‌سازی مدل حضور:** در `/Attendance/Mark` یادآوری صریح اضافه شد که این فرم **حضور روزانه** را ثبت می‌کند (یک رکورد برای هر دانش‌آموز در روز) و حضور به‌تفکیک هر زنگ/جلسه در این نسخه پشتیبانی نمی‌شود؛ برای هر جلسه از وضعیت برنامهٔ روز استفاده شود. ایندکس یکتای `(StudentId, Date)` دست‌نخورده باقی ماند.
- **راستی‌آزمایی واقعی (SchoolYar_Test، پورت ۵۰۹۹):** `/SchoolCalendar/Day?date=1405/10/02` → `200` با کارت «برنامهٔ مؤثر این روز» و ساعت `07:30`؛ با فعال‌سازی موقت استثنای تعطیلی، هشدار «این روز تعطیل رسمی است» نمایش داده شد (سپس استثنا غیرفعال شد)؛ `/Attendance/Mark` → `200` با یادداشت مدل روزانه؛ `/EnrollmentIntegrity` → `200`.
- **بدون Migration.**

## [0.12.25] — ۱۴۰۵/۱۰/۰۲
### OR-06.1 (پایانی) — گسترش برنامهٔ مؤثر به پنل والد و کلاس مجازی + راستی‌آزمایی چهار نقش

- **TASK 02 — پنل والدین:** `ParentScheduleRow` ساعت واقعی (`StartFa/EndFa`) و وضعیت امروز (`StatusFa/StatusClass`) گرفت؛ در `/ParentPortal/Child/{id}` ستون‌های «ساعت» و «وضعیت امروز» اضافه شد و «بازهٔ روز آموزشی» و هشدار «امروز تعطیل است» (در روز تعطیل رسمی) نمایش داده می‌شود — از همان `IBellScheduleService` مشترک. همچنین **تگ بستهٔ جاافتادهٔ کارت برنامهٔ هفتگی** در همان صفحه اصلاح شد (کارت‌ها تودرتو می‌شدند).
- **TASK 02 — کلاس مجازی:** `VirtualClassController` به `IBellScheduleService` وصل شد؛ در `Join` هم برای دانش‌آموز و هم برای معلم، اگر تاریخ جلسه در استثنای **تعطیلی رسمی** باشد، جلسه برگزار/وارد نمی‌شود و صفحهٔ بسته با پیام «این روز تعطیل رسمی است؛ جلسهٔ مجازی در روز تعطیل برگزار نمی‌شود» نمایش داده می‌شود (`SessionClosed` + `HolidayNote`).
- **راستی‌آزمایی واقعی روی SchoolYar_Test (پورت ۵۰۹۹):**
  - وضعیت برنامه در نقش‌ها: معلم `status-badge` ✓ · دانش‌آموز `status-badge` + «بازهٔ روز آموزشی» ✓ · والد «ساعت» + «بازهٔ روز آموزشی» + `status-badge` ✓.
  - **چرخهٔ کامل تکلیف OR061-AcademicFlow:** ساخت تکلیف **با پیوست** (`OR061-attachment.txt` در صفحهٔ جزئیات دیده شد) → انتشار (`302`) → دانش‌آموز تکلیف را دید و **پاسخ متنی + فایل** فرستاد (`302`) → معلم نمرهٔ **۱۷٫۵** ثبت کرد → **قبل از انتشار نتیجه:** دانش‌آموز نمره را نمی‌بیند و والد بازخورد را نمی‌بیند ✓ → انتشار نتیجه (`302`) → دانش‌آموز **۱۷٫۵ + بازخورد** و والد **۱۷٫۵ + بازخورد** را می‌بینند ✓ (DB: `HomeworkStatus=2`، `SubmissionStatus=7`، `Score=17.50`).
  - **معلم غیرمرتبط (teacher2):** `/Homework/Details/{id}` → `302` به `AccessDenied` و تلاش ثبت نمره → `400` رد شد.
  - **لغو/تعطیل در چهار نقش:** با فعال‌سازی استثنای تعطیلی، داشبورد مدیر، پنل معلم، داشبورد دانش‌آموز و پنل والد همگی «تعطیل» را نشان دادند و پس از غیرفعال‌سازی، هشدار والد برداشته شد ✓.
- **بدون Migration** — تنها منطق/نمایش/اکشن.

## [0.12.24] — ۱۴۰۵/۱۰/۰۲
### OR-06.1 (ادامه) — تکمیل باقی‌مانده‌ها: کپی الگو، نمایش الگوی مؤثر، برنامهٔ مؤثر دانش‌آموز، حضور کلاس‌های لغوشده

- **TASK 03 — کپی الگوی ساعت‌بندی:** اکشن جدید `POST /Schedules/CopyBells` الگوی یک روز را به چند روز مقصد و/یا سال تحصیلی دیگر کپی می‌کند؛ **دامنه‌های دارای ردیف هرگز بازنویسی نمی‌شوند** (فقط خالی‌ها پر می‌شوند و تعداد رد‌شده‌ها در پیام فارسی اعلام می‌شود). فرم چندگزینی روز مقصد + انتخاب سال مقصد («همهٔ سال‌ها» = پیش‌فرض عمومی) در `/Schedules/Bells`. Audit ثبت می‌شود.
- **TASK 03 — نمایش الگوی مؤثر و اولویت لایه‌ها:** ستون `EffectiveSourceFa` + هشدار رنگی در صفحهٔ زنگ‌ها؛ سلسله‌مراتب به‌صورت متن صریح نمایش داده می‌شود: ۱) استثنای تاریخ‌محور ۲) سال+روز ۳) سال برای همهٔ روزها ۴) عمومی+روز ۵) پیش‌فرض عمومی — و اگر دامنه خالی باشد، گفته می‌شود کدام لایهٔ بالاتر اعمال می‌شود (یا «هنوز هیچ ساعت‌بندی تعریف نشده است»).
- **TASK 03 — پیش‌نمایش یک روز کامل:** جدول پیش‌نمایش (ترتیب، نوع با نشان رنگی «زنگ درس/تفریح»، عنوان، شروع، پایان، **مدت به دقیقه**) از دادهٔ ذخیره‌شده.
- **TASK 02 — گسترش «برنامهٔ مؤثر» به پنل دانش‌آموز:** `SlotRow` فیلدهای `StartFa/EndFa/StatusFa/StatusClass` گرفت؛ داشبورد دانش‌آموز اکنون ساعت واقعی هر زنگ، نشان وضعیت (پیش رو/در حال برگزاری/پایان ساعت/برگزارشده/تعطیل/…)، و «بازهٔ روز آموزشی» را از همان `BellScheduleService` نمایش می‌دهد.
- **TASK 04 — حضور و غیاب و جلسهٔ لغوشده:** فهرست «کلاس‌های نیازمند حضور و غیاب» در پنل معلم اصلاح شد: در **روز تعطیل هیچ‌کلاسی** درخواست ثبت حضور نمی‌شود، هر کلاس **فقط یک‌بار** فهرست می‌شود (حذف ردیف تکراری برای کلاسی که معلم چند زنگ دارد) و ترکیب کلاس‌ها با **یک پرس‌وجو** (بدون N+1) گرفته می‌شود.
- **راستی‌آزمایی واقعی (SchoolYar_Test، پورت ۵۰۹۹):** صفحهٔ زنگ‌ها `200` با متن منبع الگو و جدول پیش‌نمایش؛ کپی یکشنبه→دوشنبه **۷ ردیف** ساخت و اجرای مکرر همان کپی **۷ ردیف را تغییر نداد/تکرار نکرد**؛ داشبورد دانش‌آموز `200` با `status-badge` و «بازهٔ روز آموزشی»؛ داشبورد معلم `200`؛ با فعال‌سازی موقت یک استثنای تعطیلی، تعداد لینک‌های حضور در داشبورد معلم **۸ → ۲** شد و پس از غیرفعال‌سازی به **۸** بازگشت (اثبات حذف جلسات تعطیل از فهرست نیازمند حضور).
- **بررسی کد (بدون تغییر لازم):** معدل رسمی (`AcademicEvaluationService`) فقط از `Scores` آزمون‌های منتشرشده محاسبه می‌شود ⇒ نمرهٔ تکلیف **دوبار در معدل** شمرده نمی‌شود؛ میانگین تکالیف در دفتر نمرات مجزاست. رسید و زمان تحویل در نمای جزئیات تکلیف دانش‌آموز موجود و با تاریخ شمسی نمایش داده می‌شود.
- **بدون Migration** — تنها منطق/نمایش/اکشن.

## [0.12.23] — ۱۴۰۵/۱۰/۰۲
### OR-06.1 — تثبیت و تکمیل فرآیندهای آموزشی (TASK 01، 02، 03-جزئی، 05، 06)

- **TASK 01 — سیاست واحد دسترسی تکلیف:** ریشهٔ ناسازگاری: داشبورد معلم («مالک یا تدریس») با `CanManageHomeworkAsync` («فقط تدریس») و فهرست `/Homework` («فقط تدریس») یکی نبود ⇒ تکلیف انگلیسی Phase32 (ساختهٔ خودِ `teacher1`) در داشبورد بود ولی باز کردنش `AccessDenied` می‌شد. اکنون سرویس `EducationAccessService.AccessibleHomeworkIdsAsync` مرجع یگانه است (مالکیتِ سازنده **یا** تدریس جفت درس/کلاس) و در هر سه مسیر (داشبورد معلم، فهرست `/Homework`، مجوز `CanManageHomeworkAsync`) استفاده می‌شود؛ شمارنده‌های «در انتظار تصحیح/تحویل‌نشده» نیز از همان فهرست مشتق می‌شوند. **راستی‌آزمایی روی Dev:** ۴ تکلیف غیرپیش‌نویس = ۴ تکلیف قابل‌دسترس؛ هر ۴ لینک `/TeacherPortal/Grading/{id}` (از جمله `a5d5c397…`) اکنون `200` می‌شوند (قبلاً AccessDenied).
- **TASK 02 — منبع معتبر برنامهٔ روز (تفکیک وضعیت‌ها):** نبودِ الگوی ساعت‌بندی دیگر «لغوشده» گزارش نمی‌شود. `LessonTimeState` بازتعریف شد به: `NotScheduled` («زمان‌بندی نشده») · `Upcoming` («پیش رو») · `Ongoing` («در حال برگزاری») · `ScheduledEnded` («پایان ساعت (تأییدنشده)») · `ConfirmedHeld` («برگزارشده» — فقط با حضور ثبت‌شدهٔ همان کلاس/روز) · `Cancelled` («لغوشده») · `Holiday` («تعطیل» — استثنای تعطیلی) · `Rescheduled`. `BellScheduleTimingRules.LessonState(dayRows, period, now, isHoliday, attendanceConfirmed, rescheduled)`؛ پنل معلم ثبت حضور امروز هر کلاس را به‌عنوان تأیید برگزاری در نظر می‌گیرد. **راستی‌آزمایی:** در Dev (بدون ساعت‌بندی) حالا «زمان‌بندی نشده» دیده می‌شود و «لغوشده» **وجود ندارد**؛ در Test (با الگو) نشان وضعیت رندر می‌شود.
- **TASK 03 (جزئی) — کاربردپذیری ساعت‌بندی:** اکشن جدید `POST /Schedules/CreateSuggestedPattern` («ایجاد الگوی پیشنهادی»: ۶ زنگ ۴۵ دقیقه‌ای از ۰۷:۳۰ با تفریح ۲۰ دقیقه‌ای پس از زنگ ۴) که **فقط برای دامنهٔ خالی** اجرا می‌شود و الگوی موجود را بازنویسی نمی‌کند (گارد + پیام فارسی)؛ دکمه در `/Schedules/Bells` و پیام هشدار+لینک در **داشبورد مدیر** وقتی ساعت‌بندی تعریف نشده است. **راستی‌آزمایی روی Test:** دامنهٔ پیش‌فرض (دارای داده) رد شد؛ دامنهٔ یکشنبه ساخته شد با ردیف‌های `07:30-08:15 … 11:35-12:20` و تفریح `10:30-10:50`.
- **TASK 05 — فرم تکلیف:** با نبود درس مشترک، علاوه بر پیام، **دکمهٔ ثبت غیرفعال** می‌شود (حالت `noCommon`)، `id="hwForm"` روی فرم و جلوگیری از ارسال دوباره با کلیک مکرر؛ اعتبارسنجی سمت سرور دست‌نخورده باقی ماند.
- **TASK 06 — گارد صدور کارنامه:** `FinalizeOfficial` اکنون اگر سرویس ارزیابی **هیچ نمرهٔ معتبر منتشرشده‌ای** برای آن سال برنگرداند، با پیام فارسی «برای این دانش‌آموز … نمرهٔ معتبری وجود ندارد؛ ابتدا نمرات را ثبت و منتشر کنید» از صدور کارنامهٔ رسمی جلوگیری می‌کند (کارنامهٔ فاقد نمره به‌صورت رسمی نهایی نمی‌شود).
- **تست‌ها:** ۶ تست جدید/به‌روزشده در `BellScheduleTimingRulesTests` (وضعیت‌ها، `NotScheduled` در نبود الگو، `Holiday`، `ConfirmedHeld`، برچسب‌ها) — مجموع فیلتر متمرکز **۵۱/۵۱ سبز**. بدون Migration (تنها منطق/نمایش).
- **صادقانه — انجام‌نشده در این نشست:** کپی الگو بین روزها/سال جدید، پیش‌نمایش کامل یک روز، اتصال یکپارچهٔ «برنامهٔ مؤثر» به داشبورد دانش‌آموز/والد/تقویم/کلاس مجازی (فقط پنل معلم و داشبورد مدیر به‌روزرسانی شدند)، یکپارچه‌سازی حضور با جلسهٔ لغوشده (TASK 04)، و سناریوی کامل چهار نقش OR061-AcademicFlow (TASK 07).


## [0.12.22] — ۱۴۰۵/۱۰/۰۲
### OR-06 زیرفاز F — تکمیل باقی‌مانده‌ها: وضعیت زمانی زنگ‌ها، بازهٔ روز آموزشی و اتصال استثناها به تقویم

- **وضعیت زمانی هر زنگ (`LessonTimeState`)**: `BellScheduleTimingRules.LessonState(dayRows, periodIndex, nowLocal)` با چهار حالت `پیش رو` / `در حال برگزاری` / `برگزارشده` / `لغوشده` (زنگ تعریف‌نشده یا روز تعطیل = لغوشده) + برچسب و کلاس رنگ فارسی `LessonTimeStateFa`؛ در پنل معلم (`TodaySlot.StatusFa/StatusClass`) نمایش داده می‌شود (کنار ساعت واقعی هر زنگ). CSS جدید `.status-neutral` برای وضعیت خاکستری «برگزارشده».
- **بازهٔ روز آموزشی**: `BellScheduleTimingRules.DayWindow(dayRows)` (شروع نخستین ردیف → پایان آخرین ردیف) و نمایش «بازهٔ روز آموزشی: 07:30 تا 10:05» در سربرگ Timeline پنل معلم (از دادهٔ واقعی؛ اگر الگویی تعریف نشده باشد نمایش داده نمی‌شود).
- **اتصال استثناها به تقویم مدرسه**: `CalendarEventSource.BellOverride = 7` و متد `ICalendarSyncService.SyncBellOverrideAsync` (نوع استثنا → دستهٔ تقویم: تعطیلی→Holiday، امتحانات→Exam، تغییر موقت→Administrative؛ بازهٔ روزهای شمسی به UTC؛ مخاطب `All`؛ متن `«نوع: عنوان»`). `SaveOverride` رویداد را ایجاد/به‌روزرسانی و `DisableOverride` آن را **لغو** (Cancelled) می‌کند — بدون رویداد تکراری (Dedupe روی `Source/SourceId`).
- **آزمون‌ها و راستی‌آزمایی روی SchoolYar_Test (پورت ۵۰۹۹):** ۱۰ تست جدید `BellScheduleTimingRulesTests` (مجموع فامیل `BellSchedule` = **۴۵/۴۵ سبز**). سناریوی واقعی: ذخیرهٔ استثنای تعطیلی → **رویداد تقویم ساخته شد** (`Source=7`, `Status=Planned`, `Category=Holiday`, `Audience=All`, متصل به استثنا)؛ **پنل معلم** شامل «بازهٔ روز آموزشی»، `status-badge` و یکی از حالت‌های زنگ؛ غیرفعال‌سازی استثنا → **`Status=Cancelled`** روی همان رویداد (بدون رویداد تازه).
- **بدون Migration** (تنها قاعده/سرویس/نمایش تغییر کرد). ضریب و داده‌های عملیاتی دست‌نخورده.


## [0.12.21] — ۱۴۰۵/۱۰/۰۲
### OR-06 زیرفاز E — نهایی‌سازی کارنامهٔ رسمی با اسنپ‌شات و نسخه‌بندی (TASK 07)

- **موجودیت `ReportCardSnapshot`** (مدرسه، دانش‌آموز، سال تحصیلی، نام/پرونده/کلاس، نسخه، وضعیت `Final/Superseded`، `Gpa`/`WeightedGpa`/`Rank`/`ClassSize`، `PayloadJson` ردیف‌های دروس با ضریب لحظهٔ صدور، `PolicyNoteFa`، صادرکننده/زمان صدور، `CorrectionReasonFa`، `SupersedesSnapshotId`) + Migration افزایشی `AddReportCardSnapshots` (فقط CreateTable) روی **SchoolYar_Test** و **SchoolYar_Dev**.
- **قواعد خالص `ReportCardSnapshotRules`**: `NextVersion`، `RequiresReason` (وجود نسخهٔ نهایی ⇒ دلیل اصلاح الزامی)، `StatusFa`/`VersionFa`، و ردیف JSON `ReportCardSnapshotRow`.
- **سرویس `IReportCardSnapshotService`**: صدور نسخهٔ نهایی از سرویس ارزیابی مرکزی (نمرات، ضرایب، معدل ساده/وزنی، رتبه) + بایگانی نسخهٔ نهایی قبلی (`Superseded`) + Audit.
- **کنترلر `ReportCardsController`**: `POST /ReportCards/FinalizeOfficial/{id}` (مجوز `GradingManage`، ثبت دلیل برای صدور مجدد الزامی)، `GET /ReportCards/Snapshot/{snapshotId}` (نمایش نسخهٔ نهایی + تاریخچه)، `GET /ReportCards/SnapshotPdf/{snapshotId}` (PDF فارسی از دادهٔ اسنپ‌شات، مستقل از ضریب جاری).
- **UI**: در صفحهٔ `/ReportCards/Card/{id}` کارت «کارنامهٔ رسمی» (وضعیت نسخهٔ نهایی، دکمهٔ نهایی‌سازی/صدور مجدد با فیلد دلیل، جدول تاریخچهٔ نسخه‌ها) و نمای جدید `Snapshot.cshtml` برای نسخهٔ نهایی قابل چاپ.
- **آزمون‌ها و راستی‌آزمایی روی SchoolYar_Test (پورت ۵۰۹۹):** ۷ تست متمرکز `ReportCardSnapshotRulesTests` (همه سبز). سناریوی واقعی: نهایی‌سازی نسخهٔ ۱ (معدل ۱۶٫۹۰) → تغییر ضریب یک درس به ۵ → **اسنپ‌شات‌ها دست‌نخورده (۱۶٫۹۰)** → صدور مجدد با دلیل ⇒ نسخهٔ ۲ (۱۶٫۹۰) + بایگانی نسخهٔ ۱ → صدور مجدد ⇒ **نسخهٔ ۳ با ۱۷٫۷۴** (اثر ضریب جدید) → بازگردانی ضریب به ۱ و صدور مجدد ⇒ **نسخهٔ ۴ با ۱۶٫۹۰**. صدور مجدد **بدون دلیل رد شد**. PDF نسخهٔ نهایی `200`، `application/pdf`، ۵۳٬۱۵۳ بایت، امضای `%PDF` و صفحهٔ Snapshot ۲۰۰.
- **صادقانه — باقی‌مانده:** وضعیت هر زنگ در Timeline معلم (برگزارشده/در حال برگزاری/پیش رو/لغوشده)، «ساعت فعالیت روزانهٔ مدرسه» به‌صورت مستقل، و اتصال استثناهای تقویم به رویدادهای تقویم مدرسه.


## [0.12.20] — ۱۴۰۵/۱۰/۰۲
### OR-06 زیرفاز D — استثناهای تاریخ‌محور ساعت‌بندی (تعطیلی / برنامهٔ امتحانات / تغییر موقت)

- **موجودیت `SchoolBellScheduleOverride`** (مدرسه، سال تحصیلی اختیاری، نوع Holiday/Exam/Temporary، عنوان، بازهٔ تاریخ شمسی، توضیح، فعال) + ستون `OverrideId` روی `SchoolBellPeriod`؛ Migration افزایشی `AddBellScheduleOverrides` (AddColumn nullable + CreateTable) که روی **SchoolYar_Test** و **SchoolYar_Dev** اعمال شد.
- **قواعد خالص `BellScheduleOverrideRules`**: اعتبارسنجی عنوان/بازه (`From <= To`)، `Covers` (فعال + بازه + تطبیق سال تحصیلی)، `PickForDate` (از میان پوشاننده‌ها، بزرگ‌ترین FromDate اولویت دارد).
- **`BellScheduleResolver.ResolveForDate`**: ابتدا استثنای تاریخ‌محور (تعطیلی = بدون زنگ و `IsHoliday=true`؛ امتحانات/تغییر موقت = فقط ردیف‌های متصل به همان استثنا) و در نبود استثنا، الگوی عادی. **`ResolveDay` اکنون ردیف‌های استثنا را حذف می‌کند** (تا الگوی عادی آلوده نشود).
- **سرویس تاریخ‌آگاه**: `IBellScheduleService.GetDayPatternAsync/GetNowAsync` پارامتر تاریخ گرفتند و `BellNowInfo` دو فیلد `IsHoliday` و `OverrideTitleFa` یافت؛ همهٔ چهار فراخوان (داشبورد، Portal، TeacherPortal، StudentPortal) تاریخ امروز را پاس می‌دهند.
- **داشبورد:** در روز تعطیل، آیتم «تعطیلی» با عنوان استثنا و متن «امروز تعطیل است؛ برنامهٔ درسی برگزار نمی‌شود» در Timeline روزانه نمایش داده می‌شود؛ در روزهای دیگر زمان بازهٔ هر زنگ («07:30–08:15») در Meta می‌آید.
- **UI (`/Schedules/Bells`)**: کارت «استثناهای تاریخ‌محور» با جدول استثناها (نوع، بازه، وضعیت، غیرفعال‌سازی) + فرم افزودن استثنا (عنوان، نوع، از/تا تاریخ شمسی، توضیح) + «مدیریت ساعت‌ها» برای الگوی امتحانات/تغییر موقت (`?overrideId=`)؛ ذخیرهٔ ردیف‌ها برای استثنا در همان دامنه با حذف منطقی قبلی و Audit؛ **رد ذخیرهٔ ساعت برای نوع «روز تعطیل»** با پیام فارسی.
- **آزمون‌ها و راستی‌آزمایی:** ۱۵ تست جدید `BellScheduleOverrideRulesTests` (مجموع `BellSchedule` = ۳۵/۳۵ سبز). روی `SchoolYar_Test` (پورت ۵۰۹۹): ساخت تعطیلی ۱۴۰۵/۰۱/۰۱ تا ۱۴۰۵/۱۲/۲۹ → ردیف در فهرست، **داشبورد پیام «امروز تعطیل است» و عنوان استثنا را نشان داد**، **پنل معلم دیگر 07:30 را نشان نداد**؛ پس از غیرفعال‌سازی، **07:30 برگشت** (بازگشت خودکار به الگوی عادی).
- **صادقانه — باقی‌ماندهٔ OR-06:** TASK 07 (نهایی‌سازی کارنامه با اسنپ‌شات ضرایب/سیاست/سال و تاریخچهٔ نسخه‌ها) و وضعیت هر زنگ در Timeline معلم (برگزارشده/در حال برگزاری/پیش رو/لغوشده — اکنون فقط زنگ جاری با `currentPeriod` مشخص می‌شود).


## [0.12.19] — ۱۴۰۵/۱۰/۰۲
### OR-06 زیرفاز C — ساعت‌بندی واقعی مدرسه (زنگ‌ها) و زمان‌محور شدن داشبورد/پورتال‌ها

- **موجودیت جدید `SchoolBellPeriod`** (مدرسه + سال تحصیلی اختیاری + روز هفته اختیاری؛ نوع زنگ درس/تفریح/ناهار/نماز، شمارهٔ زنگ، ساعت شروع/پایان، فعال) + Migration افزایشی `AddSchoolBellSchedule` (فقط CreateTable؛ ابتدا روی `SchoolYar_Test` و سپس `SchoolYar_Dev` اعمال شد — هیچ دادهٔ عملیاتی تغییر نکرد).
- **قواعد خالص `BellScheduleRules`/`BellScheduleResolver`** (بدون EF، قابل آزمون): اعتبارسنجی بازهٔ معتبر، عدم هم‌پوشانی (پایان مساوی شروع بعدی مجاز است)، شماره‌گذاری پیوستهٔ زنگ‌های درس، حداقل/حداکثر مدت، رد ردیف بدون عنوان و ردیف استراحت با شمارهٔ زنگ؛ انتخاب خاص‌ترین الگو (سال+روز → سال+همه‌روزها → پیش‌فرض+روز → پیش‌فرض همه‌روزها)؛ `CurrentLessonPeriod`/`NextLessonPeriod`/`LessonWindow`.
- **منبع یگانه `IBellScheduleService`** و **حذف چهار عدد هاردکد «۷ صبح» و «۹۰ دقیقه»**: `DashboardController` (ساعت زنگ‌های امروز + نمایش بازهٔ «07:30–08:15» در Meta)، و `PortalController` / `TeacherPortalController` / `StudentPortalController` (زنگ جاری و بعدی از زمان واقعی و الگوی مدرسه؛ `EstimateCurrentPeriod` و `CurrentPeriodNow` حذف شدند). اگر مدرسه الگویی تعریف نکرده باشد ساعت نمایش داده نمی‌شود (داده ساختگی ساخته نمی‌شود).
- **صفحهٔ مدیریت `/Schedules/Bells`** (مجوز `ScheduleManage`): انتخاب سال/روز، جدول پویا با افزودن/حذف ردیف، ذخیرهٔ مجموعه در همان دامنه (حذف منطقی مجموعهٔ قبلی + درج ردیف‌های تازه)، اعتبارسنجی سمت سرور با پیام‌های فارسی، Audit، پذیرش ارقام فارسی در ساعت؛ لینک «ساعت‌بندی روز آموزشی» در `/Schedules` (فقط برای کاربر مجاز).
- **Timeline معلم:** نمایش ساعت شروع/پایان هر زنگ در داشبورد معلم از الگوی مدرسه.
- **آزمون‌ها و راستی‌آزمایی:** ۲۰ تست متمرکز `BellScheduleRulesTests` (همه سبز). روی `SchoolYar_Test` (پورت ۵۰۹۹) با حساب `schooladmin`: ذخیرهٔ الگوی «زنگ اول 07:30–08:15، زنگ دوم 08:15–09:00، تفریح 09:00–09:20، زنگ سوم 09:20–10:05» → ۴ ردیف واقعی در DB، نمایش «07:30» در پنل معلم (`teacher1`)، و **رد هم‌پوشانی** (07:30–08:40 و 08:30–09:00) با پیام فارسی و **عدم تغییر داده** (تعداد ردیف فعال ثابت ماند).
- **صادقانه — باقی‌ماندهٔ OR-06:** الگوهای «تعطیلات/مناسبت‌ها»، «برنامهٔ ویژهٔ امتحانات» و «تغییرات موقت/اضطراری» (مدل فعلی فقط روز/سال را پوشش می‌دهد) و TASK 07 (نهایی‌سازی کارنامه با اسنپ‌شات ضرایب/سیاست/سال و تاریخچهٔ نسخه‌ها).
- **محیط اجرا:** تنها Instance روی پورت **۵۰۹۹** با `SchoolYar_Test` (نشان «محیط آزمایشی») برای بررسی مستقل مالک فعال است؛ `SchoolYar_Dev` نیز Migration را گرفته و با `scripts\switch-env.ps1 -TargetEnv Dev` روی پورت ۵۰۰۷ بالا می‌آید (بدون اجرای هم‌زمان دو Instance).


## [0.12.18] — ۱۴۰۵/۱۰/۰۲
### OR-06 — زیرفازهای A و B: یکپارچگی دسترسی معلم و تکمیل حلقهٔ حضور و غیاب (+ سناریوی چهار نقش)
> دو زیرفاز مستقل از مأموریت OR-06 تحویل شد؛ **TASK 03/04 (ساعت‌بندی واقعی زنگ‌ها و Timeline روزانه) و TASK 07 (نهایی‌سازی کارنامه) عمداً به زیرفاز بعد موکول شدند** تا هر زیرفاز کامل و قابل استفاده بماند (نه فایل ناقص). یک Migration additive (`AddAttendanceCorrectionFields`) و بدون دست‌زدن به داده عملیاتی.
- **TASK 01 — رفع ریشه‌ای ناسازگاری داشبورد معلم:** `MyHomeworksAsync` دیگر همهٔ تکالیف کلاس‌های معلم را فهرست نمی‌کند؛ فقط تکالیفی که جفت (درس، کلاس) آن‌ها در برنامهٔ هفتگی معلم وجود دارد یا خودِ معلم ساخته است (شمارنده‌ها از همان فهرست مقید مشتق می‌شوند). صفحهٔ کلاس (`/TeacherPortal/Class`) تکالیف/آزمون‌ها را به دروس تدریس‌شده مقید کرد (آزمون قدیمی بدون SubjectId با نام درس). `Files/ListForOwner` متادیتا را از فیلتر `CanAccessDocumentAsync` عبور می‌دهد (قبلاً برای هر مالکی JSON برمی‌گرداند). `ReportsController`: فهرست دانش‌آموز/کلاس برای معلم به کلاس‌های تدریس‌شده مقید + گارد `CanViewStudentInReportsAsync`/`CanViewClassroomInReportsAsync` روی همهٔ اکشن‌های PDF دانش‌آموز/کلاس. **اعتبارسنجی روی SchoolYar_Test با fixture عنوان‌دار OR-06:** تکلیف خارج از محدوده در داشبورد معلم پنهان است (عنوان و شناسه)، `ListForOwner` خالی، جزئیات رد می‌شود، ولی لیست مدیر و تکالیف در محدودهٔ معلم سالم است.
- **TASK 05 — حلقهٔ حضور و غیاب:** وضعیت جدید `EarlyLeave` (خروج زودهنگام) با برچسب/بَج/آیکون فارسی؛ در نرخ حضور به‌عنوان حضور جزئی شمرده می‌شود ولی هرگز غیبت غیرموجه نیست. `AttendanceRecord` سه ستون nullable گرفت (`CorrectedByUserId`, `CorrectionReasonFa`, `CorrectedAtUtc`) + Migration additive. اکشن جدید `POST /Attendance/Correct` با **دلیل اجباری**، کنترل سمت سرور محدودهٔ تدریس، Stamp زمان/کاربر اصلاح و ثبت Audit (از→به + دلیل). فرم اصلاح در صفحهٔ Mark؛ گزارش حضور جدول «پوشش هر کلاس در روز پایان بازه» (فعال/ثبت‌شده/ثبت‌نشده/٪) + یادداشت صریح مدل روزانه (یک رکورد به‌ازای هر دانش‌آموز در روز؛ ایندکس یکتای DB حفظ؛ ثبت تفکیک‌زنگ عمداً پشتیبانی نمی‌شود). ۴ تست واحد متمرکز + بررسی رندر صفحه.
- **TASK 10 — تعیین تکلیف تست `CalendarRules_StaffAlwaysSeesAll`:** بررسی نشان داد **پیاده‌سازی درست و تست غلط بود**: `IsVisibleTo` عمداً نقش `StudentRole` را با توکن مخاطب `Student` تطبیق می‌دهد (یادداشت مستند TASK 06) تا رویدادهای تکلیف/کلاس مجازی خطاب به خودِ دانش‌آموز دیده شود؛ انتظار قبلی(test) معکوس بود و نام نقش ساختگی `ParentRole` به کار برده بود. تست بر اساس سیاست واقعی بازنویسی و **تقویت** شد (رویداد صرفاً والدین برای دانش‌آموز پنهان بماند)؛ هیچ تضعیفی انجام نشد.
- **TASK 09 — سناریوی چهار نقش روی SchoolYar_Test (دادهٔ عنوان‌دار OR-06):** ایجاد تکلیف توسط معلم → پنهان بودن پیش از انتشار → انتشار → مشاهدهٔ دانش‌آموز و ثبت پاسخ متنی → ثبت نمرهٔ ۱۷٫۵ + بازخورد → پنهان بودن نمره پیش از انتشار نتیجه → انتشار نتیجه → مشاهدهٔ دقیق ۱۷٫۵ و بازخورد توسط دانش‌آموز **و** والد (guardian واقعی) → فهرست مدیر و معلم → مسدود بودن جزئیات/نمره/متادیتا برای معلم غیرمرتبط → ثبت EarlyLeave و اصلاح با دلیل + نمایش دلیل در Audit. **موارد degrade شده/موکول:** آپلود multipart پیوست از هارنس PS نتوانست ارسال شود (مسیر سرور از OR-04 قبلاً تأییدشده؛ این run با fallback متنی اجرا شد)؛ مراحل ۲ (ساعات زنگ)، ۱۴ (اثر آزمون بر کارنامه — قاعده در OR-05 A04 تأیید شده) و ۱۵ (پایداری نهایی‌سازی — TASK 07 موکول) اجرا نشدند.
- **محیط اجرا (TASK 11):** تنها Instance روی پورت **5099** با دیتابیس **SchoolYar_Test** و نشان «محیط آزمایشی»؛ اسکریپت `switch-env.ps1` Instanceهای موازی را متوقف می‌کند و تنظیمات اتصال را دائمی تغییر نمی‌دهد؛ اجرای اصلی Dev همچنان پورت 5007/`SchoolYar_Dev`. Build با یک worker (`-m:1`)؛ بدون Load/Stress/Benchmark؛ سوئیت کامل فقط یک بار و به‌صورت متمرکز برای تغییرات اجرا شد.
- **صادقانه — موکول به زیرفاز بعد:** TASK 03+04 (ساعت‌بندی زنگ‌ها، الگوهای روزانه، تعطیلات/مناسبت، برنامهٔ امتحانات، تغییرات اضطراری و Timeline روزانهٔ معلم با زمان واقعی) و TASK 07 (نهایی‌سازی کارنامه با اسنپ‌شات ضرایب/سیاست/سال و تاریخچهٔ نسخه‌ها). تا آن زمان Hours/PeriodIndex صرفاً ordinal هستند و کارنامه نهایی‌سازی پذیرفته نمی‌شود.

## [0.12.17] — ۱۴۰۵/۱۰/۰۲
### OR-05 — تثبیت دفتر نمرات و تکمیل فرآیند یکپارچگی ثبت‌نام (زیرفازهای A و B)
> دو زیرفاز مستقل: **A** رفع نواقص دفتر نمرات/معدل/ضریب (سه Commit) و **B** میز کار یکپارچگی ثبت‌نام و تخصیص کلاس. **یک Migration** (`AddSubjectCoefficient` — ستون additive با پیش‌فرض ۱، بدون تغییر دادهٔ تاریخی). هیچ دادهٔ عملیاتی بدون تأیید مالک اصلاح نشد؛ آزمون‌ها فقط روی `SchoolYar_Test` (پورت 5099) با اسکریپت `switch-env.ps1`.
- **A01 — رفع ۴۰۴ خروجی Excel:** لینک خروجی `$"...GradebookExport/id=...&..."` بدون «؟» مسیر نامعتبر می‌ساخت (route مقدار غلط `id` می‌گرفت). تولید استاندارد URL با Tag Helper (`asp-action/asp-route-*`)؛ مقادیر خالی حذف و فیلترهای سال/نوبت/درس/نوع میانگین در خروجی حفظ می‌شوند؛ حفظ فیلترها در Redirect پس از ذخیرهٔ نمره/وزن (فیلدهای hidden + `GradebookRedirect`). **تست‌شده:** دانلود واقعی از لینک تولیدشده (۲۰۰ + xlsx) برای معلم و مدیر.
- **A02 — فهرست فیلترها:** cast ویو به `List<dynamic>` روی لیست ناشناس همواره null بود ← فیلتر سال فقط «سال جاری» و درس فقط «همهٔ دروس». نوع واقعی `FilterOption`؛ سال‌های تحصیلی مدرسه نمایش داده می‌شوند؛ دروس معلم فقط دروس تدریس‌شده در همان کلاس و مدیر/کادر دروس برنامهٔ هفتگی کلاس (fallback دروس فعال)؛ نوبت معتبر؛ Empty State موجود. **تست‌شده:** ۷ گزینهٔ سال و دروس واقعی در رندر.
- **A03 — کنترل دسترسی دفتر نمرات:** علت ایراد: ستون‌های GET/خروجی همهٔ فعالیت‌های کلاس را نشان می‌داد (POST از قبل با `CanManageExamAsync`/`CanManageHomeworkAsync` کنترل می‌شد). هم‌اکنون **نمایش و خروجی Excel** فقط فعالیت‌های دروس تدریس‌شدهٔ همان معلم در آن کلاس را شامل می‌شود (آزمون قدیمی بدون `SubjectId` با نام درس تطبیق می‌یابد) و نمرات فقط برای ستون‌های مجاز بارگذاری می‌شوند. وزن‌دهی کلاسی فقط مدیر/کادر (معلم: نمای فقط‌خواندنی)؛ رد POST سمت سرور تأیید شد (۳۰۲→AccessDenied، بدون نوشتن داده). سیاست «مشاهدهٔ عمومی نمرات برای معلم راهنما» در پیکربندی مدرسه وجود ندارد — پیاده نشد (N/A)؛ حالت پیش‌فرض، محدودهٔ سخت‌گیرانه است.
- **A04 — یکپارچگی معدل:** پنل والد معدل را مستقل محاسبه می‌کرد و سال بدون نمره «۰ از ۲۰» می‌شد. معدل همهٔ پنل‌ها از `AcademicEvaluationService` مرکزی: فقط نتایج **منتشرشده** در معدل رسمی (پیش‌نویس هرگز)، تفکیک سال تحصیلی (ترکیب ممنوع)، هر ارزشیابی یک بار، قاعدهٔ مشترک `ReportCardRules.WeightedOverallGpaOrNull` (میانگین درس×ضریب ÷ جمع ضرایب؛ نبود نمره ≠ صفر). معدل null → «محاسبه نشده» + علت فارسی (نبود نمره / منتشرنشده / سال دیگر) در پنل والد و کارنامه وب. **تست‌شده:** سناریوی بدون نمره (کارنامه: محاسبه نشده + علت)؛ مقایسهٔ نمرات دانش‌آموز↔والد (۶ نمرهٔ منتشرشده یکسان)؛ معدل والد = میانگین دقیق.
- **A05 — ضریب واقعی درس:** `Subject.Coefficient` (decimal(6,2)، پیش‌فرض ۱) + Migration `AddSubjectCoefficient`؛ تعریف توسط مدیر در `/Subjects` با رد سمت سرور صفر/منفی (پیام فارسی) و Audit/Diff فیلدهای درس؛ تفاوت ضریب درس با وزن انواع ارزشیابی (`GradebookConfig`) حفظ شد. همان ضرایب در کارنامه وب (ستون ضریب + معدل وزنی)، PDF (ضریب پیش‌فرض ۱ جایگزین شد) و معدل وزنی پنل والد/کارنامه استفاده می‌شود. کارنامه‌ها هنگام تولید ساخته می‌شوند و رکورد نهاییِ ذخیره‌شده‌ای وجود ندارد؛ بنابراین تغییر ضریب فقط بر تولیدهای بعدی اثر دارد. **تست‌شده:** ضریب ۲ برای ریاضی → معدل وزنی ۱۲٫۲۲ در برابر ساده ۱۱٫۹۸ (محاسبه دستی صحیح) و بازگشت به ۱ → برابر شدن؛ PDF دوباره تولید شد (۲۰۰).

- **B01 — تحلیل ناسازگاری (فقط خواندن):** اعداد عملیاتی (ظرفیت ۱۸۰ / دانش‌آموزان کلاس ۳۰ / ثبت‌نام قطعی ۳ / ناسازگاری ۲۷) در `SchoolYar_Dev` بازتولید و علت دقیق شناسایی شد: هر ۲۷ مورد «دانش‌آموز فعال با تخصیص کلاس سال جاری» هستند که `Student.AcademicYearId` شان سال قدیمی است **و** هیچ رکورد `StudentEnrollment`ی (نه سال قدیم، نه جاری) ندارند؛ ۳ مورد ثبت‌نام قطعی از مسیر `FinalEnrollmentService` آمده‌اند. موارد تکراری/بدون کلاس/مغایرت پایه در داده فعلی صفر است. هیچ ثبت‌نام خودکار، حذف یا اصلاح گروهی انجام نشد.
- **B02/B03 — میز کار یکپارچگی + ویزارد:** صفحهٔ `/EnrollmentIntegrity` (لینک مستقیم از کارت ناسازگاری `Admissions/Capacity`) با فیلتر سال/پایه/کلاس/نوع، جست‌وجوی دانش‌آموز، شماره پرونده، وضعیت، سوابق ثبت‌نام، سال کلاس، سال پرونده، **علت دقیق**، درجه اهمیت، پیشنهاد اصلاح، لینک پرونده ۳۶۰ و اکشن بررسی/اصلاح. تشخیص کاملاً از دادهٔ واقعی (`EnrollmentIntegrityService.Analyze`). ویزارد ۹ مرحله‌ای: وضعیت موجود ← سوابق سنوات ← انتخاب راهکار (تأیید ثبت‌نام سال جاری / انتخاب کلاس کنترل‌شده) ← پیش‌نمایش ← کنترل ظرفیت و قواعد (✓/✗ سمت سرور) ← دلیل الزامی ← تأیید صریح ← اجرای تراکنشی Serializable با Audit (و Diff فیلدهای Student) ← نتیجه. Idempotent: اجرای مجدد رکورد تکراری نمی‌سازد (مسیر repair)؛ سوابق قبلی هرگز بازنویسی نمی‌شوند. گیت مجوز: مشاهده `admission.view`، اجرا `admission.process`.
- **B04 — منبع معتبر کلاس جاری:** تعیین شد: فیلدهای جاری `Student.ClassroomId/AcademicYearId` = «وضعیت فعلی» (همهٔ فرآیندهای آموزشی — حضور، تکالیف، آزمون، دفتر نمرات، کارنامه، پنل‌ها — از همین می‌خوانند) و `StudentEnrollment` = تاریخچه با نشانِ یکتای `IsCurrent`. سه مسیر نوشتنی همگرا شدند: `FinalEnrollmentService` (موجود)، ویرایش پرونده در `StudentsController` (موجود — بستن رکورد جاری با دلیل + ایجاد جدید) و اصلاحات میز کار (جدید — همان قرارداد بستن با `LeaveDate/ReasonFa`). تغییر کلاس امروز سوابق کلاس قبلی را بازنویسی نمی‌کند.
- **B05 — گزارش مدیریتی:** هشت شاخص در میز کار (دارای ثبت‌نام معتبر / بدون ثبت‌نام سال جاری / ثبت‌نام بدون کلاس / مغایرت سال / مغایرت پایه / تکراری / اصلاح‌شده با نشان `[OR-05]` / نیازمند تصمیم مدیر) + خروجی Excel با بازاستفاده از `ExcelExporter` (RTL، عنوان فارسی، محافظ تزریق) + چاپ.
- **آزمون‌های پذیرش سبک (SchoolYar_Test — port 5099):** لینک Excel از آدرس تولیدشده در صفحه (۲۰۰/xlsx برای معلم و مدیر)؛ فیلترهای دفتر نمرات (۷ سال، دروس واقعی)؛ محدودهٔ مجاز نمره‌دهی معلم (۳ ستون در برابر ۵ ستون مدیر)؛ رد تغییر نمرهٔ درس غیرمرتبط (POST → AccessDenied، بدون نوشتن داده)؛ مقایسهٔ نمرات دانش‌آموز↔والد (یکسان)؛ سناریوی دانش‌آموز بدون نمره («محاسبه نشده» + علت، نه صفر)؛ محاسبهٔ نمونهٔ معدل با ضرایب معتبر (۱۲٫۲۲ وزنی در برابر ۱۱٫۹۸ ساده)؛ تولید PDF کارنامه (۲۰۰/application/pdf)؛ شناسایی ناسازگاری ثبت‌نام و پیش‌نمایش/اصلاح مورد آزمایشی S1012 (ایجاد رکورد، نشان `[OR-05]`، بررسی Audit)؛ تأیید عدم ایجاد ثبت‌نام تکراری (اجرای دوم: هنوز ۱ رکورد)؛ تأیید حفظ سوابق تاریخی (جمع رکوردها فقط به اندازهٔ ایجاد افزایش یافت)؛ هماهنگی اطلاعات کلاس در چهار نقش (دفتر نمرات معلم محدود، داشبورد دانش‌آموز، پنل والد، میز کار/ظرفیت مدیر). Unit: سوئیت کامل ۲۵۰ تست — ۲۴۹ موفق. نشان «محیط آزمایشی» و Build stamp در UI مشاهده شد.
- **صادقانه — محدودیت‌ها:** (۱) تست `CalendarRules_StaffAlwaysSeesAll` **از قبل** (از OR-04 TASK 06) قرمز است: انتظار `Assert.False` آن با تغییر عمدی در `CalendarRules.IsVisibleTo` (دیدن رویدادهای تکلیف/کلاس مجازی توسط دانش‌آموز) در تناقض است؛ OR-05 به این فایل‌ها دست نزده و اصلاح آن نیازمند تصمیم مالک است. (۲) سیاست «مشاهدهٔ عمومی نمرات برای معلم راهنما» در پیکربندی مدرسه وجود ندارد — پیاده نشد. (۳) ضریب درس در سطح «مدرسه×درس» است (نه تفکیک سال/پایه)؛ تفکیک زمانی بیشتر نیازمند موجودیت جدید است. (۴) راستی‌آزمایی این فاز HTTP/DB بود؛ بازبینی بصری مرورگر بر عهدهٔ مالک/ارزیاب است. (۵) محیط Dev (پورت 5007/`SchoolYar_Dev`) دست‌نخورده ماند؛ اجرای Test: `powershell -ExecutionPolicy Bypass -File scripts\switch-env.ps1 -TargetEnv Test` (توقف Instance قبلی، بدون تغییر دائمی تنظیمات اتصال) و بازگشت به Dev با `-TargetEnv Dev`.

## [0.12.16] — ۱۴۰۵/۱۰/۰۲
### تکمیل TASKهای موکول‌شدهٔ OR-03 — دفتر نمرات، کارنامهٔ PDF، پیوست تکلیف و برچسب سال/نمره
> تکمیل چهار TASK باقی‌مانده از Operational Readiness 03. **هیچ Migration جدیدی ایجاد نشد** (همه از زیرساخت موجود: `ExcelExporter`/ClosedXML، `IPdfReportService`/QuestPDF، `IFileStorage`، `Document`/`DocumentOwnerType.Homework`، `AttendanceRules`، `GradingRules`، `PortalRules`). تغییرات additive هستند و سوابق تاریخی دست‌نخورده‌اند.
- **TASK 06 باقی‌مانده — برچسب سال/نوبت هر نمره + پیام «نبود نمره در سال جاری»:** helper مشترک `PortalRules.TermFa(ExamType)` (میان‌ترم←نوبت اول، پایانی←نوبت دوم، سایر←ارزشیابی مستمر؛ مدرسه فیلد جداگانهٔ «ترم» ندارد). برچسب «سال X، نوبت Y» روی هر نمره در داشبورد دانش‌آموز، تب نمرات درس و جدول نمرات پنل والد. پیام خالی‌بودن صادقانه و متمایز: «در سال تحصیلیِ انتخاب‌شده نمره‌ای ثبت نشده است» (با عنوان سال) در برابر «هنوز نمره‌ای ثبت نشده است».
- **TASK 03 باقی‌مانده — پیوست فایل + ساعت دقیق مهلت تکلیف:** فیلد آپلود چندفایلی در فرم ایجاد/ویرایش تکلیف (`multipart/form-data`، `RequestSizeLimit`) با ذخیره از طریق `IFileStorage` زیر `documents/Homework` و ثبت `Document` با `DocumentOwnerType.Homework` (اعتبارسنجی پسوند/حجم مطابق `DocumentRules`، حداکثر ۸ مگابایت). **ساعت دقیق مهلت**: فیلد جدا `DueTime` + `CombineDueLocal`/`NormalizeDueTime` (ارقام فارسی/عربی) و `LocalToUtc` (زمان را حفظ می‌کند؛ `JalaliToUtc` قبلاً نیمه‌شب می‌گرفت و ساعت را دور می‌ریخت). بخش «پیوست‌های تکلیف» در صفحهٔ جزئیات با دانلود. رفع ایراد نهفتهٔ فرم «درخواست اصلاح» (پارامتر `submissionId` به `studentId` اصلاح شد — پیش‌تر با اکشن هم‌نام نبود).
- **TASK 07 — تقویت دفتر نمرات دیجیتال:** فیلترهای **سال/نوبت/درس** (آزمون‌ها بر اساس سال+نوبت+درس، تکالیف بر اساس درس) + **نمای میانگین ساده/وزنی** (وزن آزمون/تکلیف از `GradebookConfig`، نرمال‌سازی بر مجموع وزن‌ها) + **درصد نرمال‌شده** زیر هر نمره (`GradingRules.Percentage`) + **خروجی Excel** (`ExcelExporter`/ClosedXML — ستون‌های خام و درصد هر فعالیت + میانگین، RTL، محافظ تزریق فرمول) + **جدول آمادهٔ چاپ** (`@media print` — حذف دکمه‌ها/فرم‌ها). برچسب نوبت هر ستون آزمون از نوع ارزشیابی.
- **TASK 08 — کارنامهٔ PDF (A4 فارسی راست‌چین):** اکشن `ReportCards/Pdf` از موتور QuestPDF موجود — سربرگ با **لوگو** (`School.LogoPath`)، مشخصات دانش‌آموز/سال/پایه/کلاس، جدول نمرات هر درس (**با ضریب** و تعداد ارزشیابی و توصیف و وضعیت قبولی)، **معدل ساده + معدل وزنی بر اساس ضریب درس‌ها** + رتبه، و **وضعیت حضور و غیاب** (نرخ حضور از `AttendanceRecords` واقعی سال با `AttendanceRules`). دکمهٔ «دانلود PDF» در صفحهٔ کارنامه. **رفع ایراد layout:** ستون‌های جدول با `RelativeColumn` (مقدار `ColumnWeights` در `ComposeTable` به‌عنوان `ConstantColumn` (پوینت) تفسیر می‌شد و باعث `DocumentLayoutException` می‌شد).
- **راستی‌آزمایی عملیاتی ایزوله (SchoolYar_Test — بدون نوشتن داده در Dev):** ورود چهار نقش (مدیر/معلم/دانش‌آموز/والد)؛ TASK 07: فیلترها/نمای وزنی/درصد نرمال‌شده/دکمه‌های Excel و چاپ + **خروجی Excel معتبر** (امضای ZIP، ۶۹۵۴ بایت)؛ TASK 08: **کارنامهٔ PDF معتبر** (امضای `%PDF`، ۵۰٬۴۶۱ بایت) + دکمهٔ PDF در نما؛ TASK 03: فرم ایجاد تکلیف با `Attachments`/`DueTime`/`multipart`؛ TASK 06: برچسب «سال ۱۴۰۵-۱۴۰۶، ارزشیابی مستمر» روی نمرات داشبورد دانش‌آموز و رندر پنل والد. **هیچ داده آزمایشی در SchoolYar_Dev ثبت نشد.**
- **محدودیت‌های صادقانه:** ضریب درس در کارنامه فعلاً **پیش‌فرض ۱** است (مدرسه فیلد ضریب درس ندارد؛ ستون ضریب آمادهٔ اتصال به ضریب واقعی در فاز آتی است). خروجی Excel/کارنامه از راه HTTP و امضای باینری تأیید شد (بازبینی **بصری** فایل‌ها در مرورگر انجام نشد — مرورگر در محیط نبود). فیلد آپلود و ساعت مهلت از راه رندر HTML فرم تأیید شد (آپلود end-to-end نیازمند مرورگر است).

## [0.12.15] — ۱۴۰۵/۱۰/۰۲
### تکمیل کنترل دسترسی آموزشی و یکپارچه‌سازی دفتر نمرات (Operational Readiness 03)
> رفع ایرادات کنترل دسترسی و یکپارچگی اطلاعات آموزشی در چهار نقش مدیر/معلم/دانش‌آموز/والد؛ **با یک Migration** (ستون‌های `SubjectId` و `Status` جدول `Exams`) و بدون بازنویسی دادهٔ تاریخی — آزمون‌های موجود «منتشرشده» backfill شدند تا رفتار فعلی مشاهدهٔ نمرات حفظ شود.
- **سیاست مشترک دسترسی (`EducationAccessService`):** مالکیت تکلیف/آزمون و دسترسی کلاس بر اساس تخصیص واقعی تدریس (`ScheduleSlots`)؛ معلم فقط کلاس/درس خود و مدیر/کادر همهٔ مدرسه. اعمال بر `HomeworkController`، `TeacherPortalController` (میز تصحیح و دفتر نمرات — رفع نشتی دسترسی `/TeacherPortal/Grading`)، `GradingController` و `FilesController` (آپلود/دریافت فایل پیوست تکلیف)؛ کنترل GET و POST (پنهان‌سازی لینک به‌تنهایی کافی نیست).
- **TASK 01 — اشتراک دروس در تکلیف چندکلاسه:** با انتخاب هم‌زمان چند کلاس، فقط دروسی نمایش داده/قابل ثبت می‌شود که در «همهٔ» کلاس‌ها تدریس شود (اشتراک، نه اجتماع)؛ JS وابستگی + پیام فارسی «هیچ درس مشترکی وجود ندارد» + رد سمت سرور (`ValidateHomeworkAssignmentAsync`).
- **TASK 04 — فرم ایجاد آزمون:** فقط کلاس‌های تحت تدریس معلم؛ انتخاب درس از موجودیت واقعی `Subject` (نه متن آزاد) با وابستگی کلاس↔درس؛ سال تحصیلی؛ نوع ارزشیابی؛ تاریخ و ساعت برگزاری؛ نمره کامل؛ وضعیت «پیش‌نویس»؛ رویداد تقویم (`SyncExamAsync` با `CalendarEventSource.Exam`)؛ و اعتبارسنجی سمت سرور تخصیص معتبر تدریس.
- **TASK 05 — ثبت نمرات:** ورود سریع با Enter/جهت‌های صفحه‌کلید، پشتیبانی ارقام فارسی/عربی، تفکیک صفر/ثبت‌نشده/غیبت موجه/غیبت غیرموجه (غیبت موجه از میانگین کنار گذاشته می‌شود)، پیش‌نمایش درصد، ذخیرهٔ پیش‌نویس و ادامهٔ ثبت در زمان دیگر، پاک‌کردن نمره، انتشار نتایج (`PublishExam` + اعلان یکتا) و انتقال وضعیت Draft→ScoreReady→Published؛ محدودهٔ نمره (۰ تا نمره کامل) و مالکیت سمت سرور؛ Audit.
- **TASK 06 — یکپارچگی سال تحصیلی:** پیش‌فرض همهٔ پنل‌ها سال انتخاب‌شده در سربرگ (کوکی `sy-display-year`)؛ فقط نتایج **منتشرشده**ٔ آزمون برای دانش‌آموز/والد (نمرهٔ پیش‌نویس پنهان)؛ معدل والد فقط درون همان سال (ترکیب نمرات سال‌های مختلف ممنوع)؛ سوابق سال‌های قبل حفظ و از طریق انتخاب سال قابل مشاهده.
- **Migration `AddExamSubjectAndStatus`:** `Exams.SubjectId` (Guid?) و `Exams.Status` (آزمون جدید: پیش‌نویس؛ موجودها: منتشرشده).
- **آزمون پذیرش روی SchoolYar_Test (بدون نوشتن داده در Dev):** رد ترکیب نامعتبر درس/چندکلاس؛ پذیرش تکلیف چندکلاسهٔ معتبر؛ چرخهٔ کامل تکلیف (ایجاد→انتشار→پاسخ دانش‌آموز→نمرهٔ پیش‌نویس پنهان→انتشار→مشاهدهٔ دانش‌آموز و والد)؛ چرخهٔ کامل آزمون (ایجاد→ثبت نمره→پنهان→انتشار→مشاهدهٔ دانش‌آموز و والد)؛ رد معلم غیرمرتبط در هر دو مسیر (`/Homework/Details` و `/TeacherPortal/Grading` → AccessDenied) و حذف از فهرست؛ عدم نمایش کلاس خارج از محدوده در فرم آزمون و رد ایجاد آزمون خارج از محدوده؛ یک رویداد تقویم برای آزمون و تکلیف (بدون تکرار)؛ اعلان انتشار یکتا.
- **TASK 10 — اسکریپت جابه‌جایی محیط:** `scripts/switch-env.ps1` (Dev/Test) با توقف Instance قبلی، بررسی نام دیتابیس مقصد پیش از اجرا، بدون تغییر دائمی تنظیمات، نشان «محیط آزمایشی» در رابط کاربری و راهنمای ورود چهار نقش.
- **صادقانه — انجام‌نشده در این زیرفاز (به نشست بعد موکول):** دفتر نمرات یکپارچهٔ کامل (TASK 07: خروجی Excel، نمرهٔ نرمال‌شده/وزنی در نمای دفتر، فیلتر سال/ترم/درس و چاپ)؛ کارنامهٔ PDF کامل (TASK 08)؛ بارگذاری فایل در فرم ایجاد تکلیف و ساعت دقیق مهلت تکلیف (باقی‌ماندهٔ TASK 03)؛ برچسب سال/ترم هر نمره در نما و پیام «نبود نمره در سال جاری» (باقی‌ماندهٔ TASK 06).

## [0.12.14] — ۱۴۰۵/۱۰/۰۲
### تکمیل چرخهٔ تکلیف و تخصیص معلم (Homework Lifecycle)
> رفع ایراد ریشه‌ای «خالی بودن کلاس/درس» در `/Homework/Create` و کامل‌کردن چرخهٔ تکلیف از ایجاد توسط معلم تا مشاهدهٔ نمره توسط والد. **بدون Migration جدید** و با استفاده از زیرساخت موجود (برنامهٔ هفتگی، اعلان‌ها و تقویم).
- **علت ریشه‌ای تخصیص معلم:** ویو `Homework/Form` مقدار `ViewData["Subjects"]/["Classrooms"]` را به `List<dynamic>` cast می‌کرد در حالی که کنترلر `List<anonymous>` ذخیره می‌کرد؛ این cast همواره `null` می‌شد ← فهرست کلاس و درس برای **همهٔ** کاربران خالی بود. با تعریف نوع concrete (`ClassOption`/`SubjectOption`) و بازنویسی `FillFormBagsAsync`: برای معلم، کلاس‌ها و دروس از **تخصیص واقعی تدریس** (برنامهٔ هفتگی `ScheduleSlots`) گرفته می‌شود و برای مدیر/کادر، همهٔ کلاس‌ها و دروس فعال مدرسه از طریق همان صفحهٔ فعلی قابل مدیریت است (نه واگذاری سراسری به معلم).
- **وابستگی کلاس↔درس و پیام راهنما:** هر درس در فرم با کلاس‌های تدریس‌اش (`data-classrooms`) برچسب می‌خورد و با انتخاب کلاس، فقط دروس متناسب فیلتر می‌شوند. اگر محدودهٔ تدریس معلم خالی باشد، پیام فارسی همراه با راهکار (درخواست تخصیص از مدیر) نمایش داده می‌شود. اکشن فرم Create/Edit پویا شد (ویرایش به‌درستی به `/Homework/Edit/{id}` post می‌شود).
- **اعتبارسنجی سمت سرور تخصیص:** `ValidateAssignmentScopeAsync` — معلم فقط می‌تواند به کلاس/درسی که واقعاً آن را تدریس می‌کند تکلیف تخصیص دهد؛ در غیر این صورت رد می‌شود. مدیر/کادر بدون محدودیت.
- **مالکیت تکلیف:** `CanManageHomeworkAsync` — معلم فقط تکالیف کلاس/درس خود را مدیریت می‌کند (جزئیات، ویرایش، نمره، انتشار نتیجه، درخواست اصلاح، تغییر وضعیت)؛ معلم غیرمرتبط رد می‌شود (`Forbid` → AccessDenied). مدیر/کادر همه را مدیریت می‌کنند.
- **آزمون پذیرش ۱۵ مرحله‌ای روی SchoolYar_Test (دادهٔ موجود، بدون ساخت داده در Dev):** معلم (teacher1) تکلیف را با کلاس و درس واقعی خود ایجاد → انتشار → دانش‌آموز (student01) مشاهده و پاسخ متنی ارسال → معلم مشاهدهٔ پاسخ، نمرهٔ ۱۷.۵ از ۲۰ و بازخورد → انتشار نتیجه → دانش‌آموز مشاهدهٔ نمرهٔ ۱۷.۵ → والد همان دانش‌آموز (parent24) مشاهدهٔ همان نمره و بازخورد → ثبت **یک** رویداد تقویم برای مهلت (بدون تکرار) → رد عملیات معلم غیرمرتبط (teacher2). نمرهٔ پیش‌نویس پیش از انتشار برای دانش‌آموز/والد قابل مشاهده نبود.

## [0.12.13] — ۱۴۰۵/۰۹/۳۰
### فاز Operational Readiness 02 — رفع ایرادات باقی‌مانده و تثبیت یکپارچگی
> این فاز ایرادات باقی‌ماندهٔ بررسی مرورگری (چهار نقش) را رفع می‌کند؛ **بدون Migration جدید** و بدون بازنویسی خودکار دادهٔ ناسازگار. سوابق تاریخی دست‌نخورده‌اند.
- **فرم ویرایش دانش‌آموز (TASK 01):** پایه و کلاس واقعی دانش‌آموز در فرم نمایش داده می‌شوند — JS وابستگی سال→پایه→کلاس، کلاس ثبت‌شده را حتی اگر سال کلاس با سال دانش‌آموز نخواند نمایش می‌دهد و پایهٔ واقعی را انتخاب می‌کند (S1001: کلاس هفتم الف متعلق به سال ۱۴۰۵ ولی دانش‌آموز سال ۱۴۰۴ — داده ناسازگار واقعی، بدون بازنویسی). فیلد تاریخ ثبت‌نام: `initialValue` datepicker به `false` تغییر یافت تا فیلدِ بدون مقدار به «امروز» پر نشود (الآن خالی می‌ماند و ذخیره، تاریخ را تغییر نمی‌دهد).
- **منطق ظرفیت (TASK 02):** ریشهٔ ناسازگاری کارت «۳» در برابر جدول «۳۰»: `TotalEnrolled` در انتهای اکشن با `EnrolledStudents.Count` (ثبت‌نام‌های سال جاری) بازنویسی می‌شد در حالی که جدول، تخصیص‌یافته‌ها را می‌شمرد. اکنون شاخص‌ها تفکیک شده‌اند: **ظرفیت مصوب** (۱۸۰)، **دانش‌آموزان کلاس** (تخصیص‌یافته، ۳۰ — مطابق جدول)، **ثبت‌نام قطعی سال جاری** (۳ — مطابق گزارش)، **رزرو فعال** (۰)، **ظرفیت آزاد** (۱۵۰ با فرمول شفاف)، و **ناسازگاری تخصیص/ثبت‌نام** (۲۷ = تخصیص بدون ثبت‌نام جاری؛ فقط نمایش، بدون بازنویسی). فیلتر کلاس از ورود متن شناسه به **ComboBox نام‌دار وابسته به سال** (و پایه با JS) تبدیل شد.
- **خطای Runtime صفحهٔ کلاس معلم (TASK 03):** `TeacherPortal/Class/{id}` و `Gradebook/{classroomId}` خطای ۵۰۰ می‌دادند؛ علت: ویو `@section Styles` تعریف می‌کرد ولی `_TeacherPortalLayout` آن را رندر نمی‌کرد (`InvalidOperationException: section not rendered`). با افزودن `RenderSectionAsync("Styles")` به لایه‌آوت رفع شد — این خطا توسط `ExceptionHandlerMiddleware` مدیریت می‌شد ولی در `ErrorLogs` ثبت نمی‌شد (نمونهٔ «خالی بودن جدول Errors ≠ سلامت»).
- **محدوده دسترسی معلم در حضور و غیاب (TASK 04):** `Attendance/Mark` همهٔ کلاس‌های فعال مدرسه را نشان می‌داد (۶ کلاس برای teacher1 در حالی که پنل ۵ کلاس دارد). اکنون برای نقش معلم، کلاس‌ها به تخصیص واقعی (برنامهٔ هفتگی) محدود شده‌اند **و** `Save` سمت سرور نیز ثبت حضور در کلاس خارج از محدوده را رد می‌کند (نه صرفاً مخفی‌سازی فیلتر). مدیر/کادر بدون محدودیت.
- **تقویم و سال تحصیلی (TASK 06 — جزئی):** ریشهٔ عدم نمایش رویدادهای تکلیف/کلاس مجازی برای دانش‌آموز: ناهماهنگی نام نقش (`AppRoles.Student="StudentRole"`) با مخاطب رویداد (`AudienceCsv="Student,..."`) در `CalendarRules.IsVisibleTo` — اکنون هر دو پذیرفته می‌شوند. نمرات پنل دانش‌آموز به سال تحصیلی جاری محدود شدند (نمرات تاریخی به‌عنوان سال جاری نمایش داده نشوند).
- **صادقانه — انجام‌نشده در این نشست:** یکپارچگی مالکیت/نام معلم تکلیف (TASK 05)، تفکیک قدیم/جدید در صفحهٔ Errors و رفع ردیابی خطاهای view-rendering در `ErrorLogs` (TASK 07)، محدودسازی سال نمرات **پنل والد** و جستجوی عمومی سربرگ (TASK 06 باقی‌مانده)، و آزمون نوشتنی «ذخیره بدون تغییر» در SchoolYar_Test (نیازمند Instance/Test و مرورگر برای JS). این موارد به نشست بعد موکول شدند.

## [0.12.12] — ۱۴۰۵/۰۹/۳۰
### فاز Operational Readiness 01 — عملیاتی‌سازی و رفع ایرادات سامانه
> این فاز بر افزودن امکان جدید تمرکز ندارد؛ بلکه امکانات موجود را کاربردی، صحیح و یکپارچه می‌کند. ایرادات برگرفته از بررسی مرورگری سامانه با چهار نقش مدیر/معلم/دانش‌آموز/والد ریشه‌یابی و اصلاح شدند. **هیچ Migration جدیدی ایجاد نشد** (تغییرات صرفاً در منطق کنترلر، قاعدهٔ دامنه و نمایش هستند) و سوابق تاریخی/داده‌های سال‌های قبل حذف یا بازنویسی نشده‌اند.
- **رفع مسیرهای عملیاتی تکالیف (TASK 01):** اکشن `TeacherPortal/Grading/{id}` به‌سبب تفاوت نام پارامتر (`homeworkId`) با نام مقدار مسیر (`id`) مقداردهی نمی‌شد و به خطا می‌رسید؛ نام پارامتر به `id` اصلاح شد (همچنین `Gradebook/{classroomId}` که ایراد نهفتهٔ یکسانی داشت). `StudentPortal/Homework/{id}` به‌جای جزئیات، فهرست را نشان می‌داد؛ اکنون به `HomeworkDetails` هدایت می‌شود. جزئیات تکلیف کامل شد: نام درس (پیش‌تر `Include` نمی‌شد و خالی بود)، کلاس، معلم، تاریخ انتشار، سیاست تحویل/ارسال مجدد، تاریخ انتشار نتیجه و پیام وضعیت شفاف برای دانش‌آموز. در `HomeworkRules.CanSubmit`: پس از پایان مهلت، چنانچه تحویل با تأخیر مجاز نباشد ارسال/تغییر پاسخ مسدود است (درخواست اصلاح معلم مستثنا).
- **یکپارچگی سال تحصیلی (TASK 02):** ویجت «درخواست‌های پذیرش» در «کارهای امروز» داشبورد مدیر هیچ فیلتر سال تحصیلی نداشت و درخواست‌های سال گذشته را به‌عنوان کار جاری نمایش می‌داد (در حالی که فهرست پذیرش سال جاری خالی بود). سازوکار مرکزی `AcademicYearContext.ResolveCurrentYearAsync` افزوده شد و `ResolveDisplayYearAsync` از آن تغذیه می‌کند (منبع یگانهٔ «سال عملیاتی جاری»). ویجت و شمارش پذیرش داشبورد به سال جاری (IsCurrent) محدود شدند؛ سوابق سال‌های پیشین دست‌نخورده باقی می‌مانند و از فهرست پذیرش (با فیلتر سال) قابل پیمایش‌اند.
- **فرم ویرایش دانش‌آموز (TASK 03 — ایراد بحرانی یکپارچگی داده):** `BuildFormModelAsync` نه `Status` و نه اطلاعات هویتی (نام، نام خانوادگی، شماره پرونده، کد ملی، تاریخ تولد، جنسیت، محل تولد، نشانی) را از رکورد جاری بارگذاری نمی‌کرد. نتیجه: فرم ویرایش همیشه وضعیت «در انتظار پذیرش» (مقدار پیش‌فرض) و فیلدهای هویتی خالی را نشان می‌داد و **ذخیرهٔ فرم بدون تغییر، وضعیت و هویت واقعی دانش‌آموز را خراب می‌کرد**. همهٔ فیلدها از رکورد بارگذاری می‌شوند. تاریخ تولد اکنون به‌صورت «روز تقویمی» ذخیره می‌شود (هم‌راستا با دادهٔ Seed و الگوی `EnrollmentDate`)؛ پیش‌تر `JalaliToUtc` روز را یک روز جابه‌جا می‌کرد. گزینهٔ سال تحصیلی با مقدار مدل هم‌راستا شد (رفع «کلاس انتخاب‌نشده») و اسکریپت وابستگی سال→پایه→کلاس در برابر `yearId` تهی مقاوم‌سازی شد.
- **شفاف‌سازی شاخص‌های ظرفیت (TASK 04 — جزئی):** عنوان شاخص مبهم «ثبت‌نام قطعی» به «دانش‌آموزان کلاس» اصلاح شد با توضیح فرمول (ظرفیت مصوب − دانش‌آموزان کلاس − رزرو فعال) و تمایز صریح از «درخواست‌های پذیرش انجام‌شده»؛ لینک مستقیم «مدیریت ظرفیت» در سربرگ بخش پذیرش قرار گرفت.
- **دسترسی دانش‌آموز/والد به تقویم (TASK 05 — جزئی):** مجوز سطح‌کلاس `CalendarView` روی `SchoolCalendarController` مانع ورود دانش‌آموز و والد می‌شد (منتهی به AccessDenied). هر چهار اکشن نمایشی (Index/Week/Day/List) پیش‌تر با نقش و مخاطب محدود شده‌اند (`CalendarRules.IsVisibleTo` + `CategoryVisibleForRole`)؛ مجوز سطح‌کلاس برداشته شد و اکشن‌های مدیریتی (`CreateEvent`/`CancelEvent`) `CalendarManage` اختصاصی دارند.
- **فرم درخواست جلسهٔ والد (TASK 07 — جزئی):** لیست معلمان و دروس خالی بود؛ ریشه: ویو `as List<dynamic>` می‌کرد ولی کنترلر لیست ناشناس (anonymous) ذخیره می‌کرد؛ cast شکست می‌خورد و لیست تهی می‌شد. با نوع Concrete (`MeetingTeacherRow`/`MeetingSubjectRow`) و هم‌راستاسازی ویو اصلاح شد. دروس اکنون بر اساس برنامهٔ واقعی کلاس فرزند عرضه می‌شوند (نه همهٔ دروس مدرسه).
- **بررسی معماری اتصال مالی (TASK 09 — انجام شد):** ارجاع‌پذیری موجودیت‌ها به‌صورت شواهدمحور بررسی شد؛ `SchoolFinancialSettings` و `TuitionTariff` تنها در تعریف موجودیت، پیکربندی EF، `SchoolYarDbContext`، Migrationها، `FinanceController` (مدیریت) و `TuitionTariffViewModels` ارجاع شده‌اند و `FinalEnrollmentService` هیچ ارجاعی به آن‌ها ندارد. نتیجه‌گیری: این دو امکان به‌شکل CRUD مدیریتی **عملیاتی و قابل استفاده‌اند**، اما هنوز به زنجیرهٔ عملیاتی شهریه (ثبت‌نام ← صورتحساب ← قسط ← پرداخت) **متصل نشده‌اند** — یعنی «تعریف و مدیریت» عملیاتی است ولی «اجرای مالی» واقعی نشده است. مطابق TASK 09 هیچ موتور مالی موازی ایجاد نشد و توسعهٔ گسترده مالی به فاز مستقل بعدی موکول شد.
- **صادقانه — موارد انجام‌نشده در این نشست:** فیلتر ComboBox وابسته به سال/پایه برای کلاس (TASK 04)، ارزیابی کامل محدوده دسترسی معلم (TASK 06)، جزئیات روزمرهٔ زنگ‌ها/برنامه (TASK 08) و یکپارچگی جامع UI (TASK 10) در این فاز انجام نشد و به نشست بعد موکول شد.

## [0.12.11] — ۱۴۰۵/۰۹/۳۰
### فاز ۷.۱.۵.۱.۱ — تنظیمات مالی و تعرفه‌های شهریه (زیرساخت مالی)
> این فاز زیرساخت مالی مدرسه را پایه‌گذاری می‌کند: تنظیمات مالی و تعرفه‌های شهریه. تنها Migration افزایشی `AddFinancialSettingsAndTuitionTariffs` (دو جدول جدید `SchoolFinancialSettings` و `TuitionTariffs`) ایجاد شد؛ `FinanceController`، `FinanceRules`، مجوزهای `FinanceView`/`FinanceManage` و ساختار موجود بازاستفاده شدند (بدون Controller/Service موازی). مبالغ همیشه `decimal(18,2)` به ریال ذخیره می‌شوند؛ تومان فقط واحد نمایش است و تبدیل فقط در `FinanceRules` انجام می‌شود. تغییرات additive هستند و `FinalEnrollmentService` و صورتحساب‌های موجود دست‌نخورده‌اند.
- **تنظیمات مالی مدرسه (`/Finance/Settings`):** چهار بخش — واحد پول و نمایش مبالغ (ریال پایه/تومان نمایش + روش گرد کردن + پیش‌نمایش تبدیل)، سیاست‌های پرداخت (اقساط/تأیید دریافت)، سیاست‌های تخفیف (اعمال/تأیید)، و شرایط مالی ثبت‌نام (ثبت‌نام با بدهی/حداقل پیش‌پرداخت/حداکثر بدهی/تأیید مالی + توضیحات خانواده). ذخیره واقعی + اعتبارسنجی سمت سرور (مبالغ منفی رد) + Audit (ایجاد/تغییر). یک ردیف به ازای هر مدرسه.
- **تعرفه‌های شهریه (`/Finance/Tariffs`):** کارت‌های آماری واقعی (کل/فعال/پایه‌های دارای تعرفه/فاقد)، فیلترهای سال/پایه/نوع/وضعیت/عنوان، جدول با مبلغ (به واحد نمایش) و تاریخ اعتبار شمسی، و عملیات ایجاد/مشاهده/ویرایش/غیرفعال‌سازی. فرم تعرفه: سال تحصیلی، پایه (از ساختار واقعی مدرسه)، نوع درخواست (بازاستفاده از `AdmissionApplicationType` + حالت مشترک)، عنوان، مبلغ (جداکننده هزارگان + ارقام فارسی/انگلیسی)، تاریخ شروع/پایان شمسی، وضعیت فعال، توضیحات.
- **اعتبارسنجی تعرفه:** مبلغ منفی رد (رایگان با صفر مجاز)؛ تاریخ پایان قبل از شروع رد؛ **تعرفه‌های فعال هم‌پوشان برای دامنهٔ یکسان رد** (عام/اختصاصی نتیجهٔ مبهم ایجاد نمی‌کنند)؛ پایه باید از ساختار واقعی مدرسه باشد؛ دسترسی بین‌مدرسه‌ای کنترل می‌شود.
- **Snapshot و یکپارچگی تاریخی:** `TuitionTariff.Version` با هر ویرایش افزایش می‌یابد؛ صورتحساب‌های صادرشده مبلغ (`TotalAmount`) را خود ذخیره می‌کنند، پس تغییر تعرفه تاریخی بر صورتحساب‌های قبلی اثر ندارد. غیرفعال‌سازی = حذف نرم (رکورد حفظ می‌شود). FKها `Restrict` (پرهیز از Multiple Cascade Paths).
- **اتصال داشبورد مالی:** به `Index` موجود (بدون بازنویسی) لینک‌های تنظیمات/تعرفه + تعداد تعرفه‌های فعال + پایه‌های دارای/فاقد تعرفه + وضعیت تکمیل تنظیمات اضافه شد (آمار واقعی، بدون آمار ساختگی). منوی مالی موجود (`_Layout`) با دو میان‌بُر توسعه یافت.
- **راستی‌آزمایی ایزوله (SchoolYar_Test):** سناریوی محدود ۱۱ مرحله‌ای — ذخیره/بازیابی تنظیمات، تبدیل صحیح ریال↔تومان (۱۰٬۰۰۰٬۰۰۰ تومان → ۱۰۰٬۰۰۰٬۰۰۰ ریال ذخیره + پیش‌نمایش ۱۲۳٬۴۵۶٬۷۸۰/۱۲٬۳۴۵٬۶۷۸)، ایجاد تعرفه برای پایهٔ واقعی (۱۵٬۰۰۰٬۰۰۰ تومان → ۱۵۰٬۰۰۰٬۰۰۰ ریال)، رد مبلغ منفی، رد تعرفهٔ هم‌پوشان، غیرفعال‌سازی نرم، Audit و رندر همهٔ صفحات (۲۰۰). **هیچ داده آزمایشی در SchoolYar_Dev ثبت نشد.**
- **محدودیت‌های صادقانه:** خدمات، بسته‌ها، تخفیفات، الگوهای اقساط و صورتحساب/پرداخت عمداً در این فاز پیاده نشد (خارج از محدوده). تست بصری مرورگری UI انجام نشد (مرورگر در محیط نبود)؛ رفتار صفحات و محاسبات از راه HTTP و DB تأیید شد. اتصال عملیاتی تنظیمات به `FinalEnrollmentService` و اعمال روش گرد کردن به صورتحساب، فازهای بعد هستند.
## [0.12.10] — ۱۴۰۵/۰۹/۳۰
### فاز ۷.۱.۴.۴ — مرکز تصمیم‌گیری پذیرش و اسناد رسمی
> این فاز زیرسیستم تصمیم‌گیری پذیرش را کامل می‌کند: مرکز تصمیم‌گیری، فضای کاری جامع هر متقاضی، پذیرش مشروط ساختاریافته، تاریخچه تصمیمات و اسناد رسمی (داخلی/خانواده). تنها Migration افزایشی `AddAdmissionDecisionConditions` (جدول جدید `AdmissionDecisionConditions` + ستون‌های `FamilyNotesFa`/`MinScoreWaived` روی تصمیم + `AllowMinScoreWaiver` روی سیاست) ایجاد شد؛ موجودیت `AdmissionDecision`، `AdmissionAssessmentService`، `FinalEnrollmentService`، سرویس ظرفیت و موتور QuestPDF بازاستفاده شدند (بدون Controller/Service/Entity موازی). تغییرات additive هستند و هیچ امکان قبلی مختل نشده است.
- **مرکز تصمیم‌گیری (`/Admissions/Assessments/Decisions`):** ۶ کارت داده‌محور و قابل کلیک (آماده تصمیم‌گیری، ارزیابی ناقص، پذیرش‌شده، پذیرش مشروط، لیست انتظار، عدم پذیرش) + فیلترهای سال/پایه/سیاست/تصمیم/مدارک/ظرفیت/بازه امتیاز/بازه زمانی/جست‌وجو + جدول قابل مرتب‌سازی (امتیاز/تاریخ/وضعیت) با تصویر، کد رهگیری، امتیاز مصاحبه/آزمون/نهایی، ظرفیت، تصمیم و اقدام بعدی. ارزیابی ناقص امتیاز قطعی نمایش نمی‌دهد و «۰»، «نداشتن نمره» و «ارزیابی غیرضروری» متمایزند؛ امتیاز بالا به‌صورت خودکار به پذیرش منجر نمی‌شود.
- **فضای کاری تصمیم (`.../Decisions/{id}`):** هدر حرفه‌ای + A) وضعیت مدارک (الزامی/تأییدشده/ناقص/ردشده + لینک) B) نتایج مصاحبه (نوع/ارزیاب/امتیاز/پیشنهاد/توضیحات مجاز + لینک) C) نتایج آزمون (دروس/ضرایب/نمرات/حداقل/نهایی‌سازی + امتیاز آزمون) D) جمع‌بندی ارزیابی (مراحل/وزن/امتیاز نرمال‌شده/**سهم هر مرحله در نتیجه نهایی**/امتیاز وزنی نهایی/حداقل سیاست/احراز حداقل‌ها) E) ظرفیت (پایه/باقی‌مانده/رزرو/کلاس‌های قابل تخصیص/لیست انتظار — از سرویس ظرفیت موجود) F) چک‌لیست آمادگی با تمایز «آماده تصمیم‌گیری» و «آماده ثبت‌نام نهایی» + توضیح فارسی و لینک رفع.
- **جمع‌بندی قاعده‌محور تصمیم:** پیام‌های مبتنی بر قواعد واقعی سیستم (تکمیل ارزیابی، امتیاز بالاتر/پایین‌تر از حداقل، مدرک ناقص، ظرفیت تکمیل، رزرو فعال، آزمون نهایی‌نشده، شروط در انتظار) — بدون هوش مصنوعی یا متن ساختگی؛ هشدار بررسی مجدد در صورت تغییر نتایج/سیاست پس از آخرین تصمیم.
- **گردش کار تصمیم:** ۵ نوع تصمیم (پذیرش/مشروط/بررسی مجدد/لیست انتظار/رد) با نوع، تاریخ‌وساعت، تصمیم‌گیرنده، دلیل، توضیحات داخلی و قابل ارائه به خانواده. دلیل برای مشروط/رد/بررسی مجدد/تغییر تصمیم/عدول **الزامی** است. پذیرش هرگز مستقیماً پرونده دانش‌آموز ایجاد نمی‌کند؛ ثبت‌نام قطعی فقط از طریق `FinalEnrollmentService`.
- **پذیرش مشروط ساختاریافته:** موجودیت جدید `AdmissionDecisionCondition` با عنوان، توضیح، مهلت، مسئول پیگیری، الزامی/اختیاری، وضعیت (در انتظار/انجام‌شده/تأییدشده/ردشده/منقضی/لغوشده با دلیل)، تاریخ و کاربر تحقق/تأیید. **شرط الزامیِ تأییدنشده مانع ثبت‌نام نهایی است** (سمت سرور در `CheckReadinessAsync` → `FinalEnrollmentService`)؛ انقضای شرط موجب رد خودکار نمی‌شود؛ پس از تحقق شروط، تصمیم پذیرش نهایی می‌شود.
- **تاریخچه و بررسی مجدد:** همهٔ تصمیمات حفظ می‌شوند (append-only)؛ تغییر تصمیم سابقه را حذف نمی‌کند؛ **اسنپ‌شات امتیاز هنگام تصمیم بازنویسی نمی‌شود**؛ هشدار بررسی مجدد نمایش داده می‌شود؛ برای متقاضی ثبت‌نام‌قطعی‌شده، تغییر تصمیم فرایند ثبت‌نام را مختل نمی‌کند.
- **عدول از حداقل‌ها (Waiver):** تنها در صورت فعال بودن در تنظیمات سیاست (`AllowMinScoreWaiver`) + مجوز مستقل (`admission.decision.waive`) + ثبت دلیل ممکن است و در Audit ثبت می‌شود.
- **پروندهٔ ۳۶۰ متقاضی:** بخش «تصمیم پذیرش» در تب «مصاحبه و ارزیابی» (تصمیم فعلی، تاریخ، مسئول، امتیاز نهایی، دلیل متناسب با مجوز، شروط و وضعیت تحقق، تاریخچه) + نمایش وضعیت تصمیم در Stepper پذیرش + عملیات مرتبط (ورود به مرکز، ثبت/تغییر تصمیم، مدیریت شروط، بررسی مجدد، مستندات، ادامه ثبت‌نام نهایی).
- **اسناد رسمی (۷ سند) از موتور QuestPDF موجود:** دعوت‌نامه مصاحبه، کارت ورود به جلسه آزمون، گزارش نتیجه آزمون، فرم ارزیابی مصاحبه، گزارش جامع ارزیابی، اعلام پذیرش و اعلام پذیرش مشروط — با **قالب جداگانه داخلی و خانواده** (نسخه خانواده فاقد یادداشت محرمانه کارشناس، دلایل داخلی و اطلاعات سایر متقاضیان)، لوگو، فارسی راست‌چین Vazirmatn، A4، شماره سند، تاریخ شمسی، محل امضا و مهر و QR؛ کنترل دسترسی و جلوگیری از IDOR.
- **امنیت و Audit:** تمام تصمیمات و تغییرات شروط در Audit ثبت می‌شوند؛ دسترسی بین‌مدرسه‌ای کنترل می‌شود؛ شناسه متقاضی/تصمیم/سند در URL امکان دسترسی غیرمجاز ایجاد نمی‌کند؛ کنترل‌های سمت سرور با POST مستقیم دور زده نمی‌شوند.
- **راستی‌آزمایی عملیاتی ایزوله (SchoolYar_Test):** سناریوی محدود ۱۲ مرحله‌ای — نمایش متقاضی در مرکز، نتایج واقعی (مصاحبه ۷۰٪ + آزمون ۸۵٪ → نهایی ۷۶٪ با سهم ۴۲+۳۴)، پذیرش مشروط با شرط الزامی، جلوگیری از ثبت‌نام قبل از تحقق شرط، تحقق و تأیید شرط، تصمیم معتبر پذیرش (رد پذیرش بدون دلیل)، تاریخچه (۲ تصمیم)، چک‌لیست ثبت‌نام نهایی، تولید ۳ PDF (با امضای `%PDF`)، Audit (۲ تصمیم + ۲ شرط) و نمایش تصمیم در پرونده. **هیچ داده آزمایشی در SchoolYar_Dev ایجاد نشد.**
- **محدودیت‌های صادقانه:** تست مرورگری کامل UI و کیفیت **بصری** PDF فارسی انجام نشد (مرورگر در محیط نبود)؛ تولید PDFها تأیید شد (امضای `%PDF`، اندازه، نوع محتوا) و رفتار صفحات تصمیم از راه HTTP (رندر و داده صحیح) تأیید شد. اکشن‌های «تصمیم نهایی» و برخی قالب‌های PDF پیشرفته فاز بعد هستند.

## [0.12.9] — ۱۴۰۵/۰۹/۳۰
### فاز ۷.۱.۴.۳ — مدیریت آزمون ورودی و ثبت گروهی نمرات (رابط کاربری حرفه‌ای مشابه Excel)
> این فاز زیرسیستم «آزمون ورودی» را کامل می‌کند: تعریف آزمون و دروس، مدیریت داوطلبان و حضور، و ثبت گروهی نمرات با تجربه‌ای مشابه Excel. تنها Migration افزایشی `AddExamSubjectDecimalPlacesAndExamNumber` (فقط افزودن ستون‌های `DecimalPlaces` و `ExamNumber`) ایجاد شد؛ موتور امتیازدهی، موجودیت‌ها و ۹ مجوز فاز ۷.۱.۴ بازاستفاده شدند (بدون Controller/Service موازی). تغییرات additive هستند و هیچ امکان قبلی مختل نشده است.
- **اصلاح موتور امتیازدهی (`AdmissionAssessmentService.FinalizeExamAsync`):** وزن‌دهی داخلی آزمون از «وزن×ضریب» به «فقط ضریب» اصلاح شد تا از وزن‌دهی دوباره جلوگیری شود. فرمول: `NormalizedScore = Score / MaxScore × 100` و `exam% = Σ(Normalized × Coefficient) / Σ(Coefficient)`. گارد «درس الزامی بدون نمره» اضافه شد (آزمون نهایی نمی‌شود تا همهٔ دروس الزامی نمره داشته باشند).
- **داشبورد آزمون‌ها (`/Admissions/Assessments/Exams`):** ۶ کارت آماری متصل به فیلتر + فیلترهای سال/پایه/وضعیت/بازه/جست‌وجو + جدول آزمون‌ها (دروس، ظرفیت، داوطلبان، حاضر/غایب، درصد تکمیل نمرات، وضعیت) با عملیات مجاز متناسب با وضعیت + Empty State.
- **ویرایشگر آزمون (`.../Exams/Editor`):** اطلاعات عمومی (عنوان، سال، پایه هدف، تاریخ/ساعت شمسی، مدت، محل، ظرفیت) + دروس پویا با افزودن/حذف و شماره‌گذاری مجدد (JS) و محاسبهٔ ساعت پایان + اعتبارسنجی سمت سرور با پیام فارسی + محافظ ساختار (حذف یا کاهش حداکثر نمرهٔ درسِ دارِ نمرهٔ ثبت‌شده ممنوع — حفظ سوابق).
- **مدیریت داوطلبان (`.../Exams/{id}/Candidates`):** فرم افزودن متقاضیان واجد شرایط (تکی/گروهی) با کنترل تکراری/ظرفیت/مدرسه/سال/پایه/مرحلهٔ سیاست + جدول ثبت‌نام‌شدگان با شمارهٔ داوطلبی، وضعیت حضور (ثبت‌نشده/حاضر/غایب/غیبت موجه/انصراف)، تعداد نمرات ثبت‌شده + ثبت گروهی حضور + حذف با دلیل (نمرهٔ ثبت‌شده نیازمند مجوز و دلیل).
- **ثبت گروهی نمرات (`.../Exams/{id}/Scores`):** جدول تمام‌عرض مشابه Excel — سرستون چسبان (sticky)، ستون‌های داوطلب چسبان، ستون‌های درس پویا با ضریب و حداکثر نمره در سرستون، ستون‌های محاسباتی (درصد/کمترین نمره/وضعیت)؛ اعتبارسنجی درجای (محدوده و ارقام اعشار) با پیام فارسی؛ ناوبری صفحه‌کلید (Enter/Shift+Enter برای ستون، Tab، کلیدهای جهت‌نما با رعایت RTL، Ctrl+S، Escape برای بازگردانی)؛ چسباندن از Excel (TSV با پشتیبانی ارقام فارسی/عربی و رد موارد نامعتبر با شمارش)؛ نشانگر سلول‌های تغییر یافته (dirty)؛ ذخیرهٔ دسته‌ای فقط سلول‌های تغییر یافته با کنترل تداخل ویرایش هم‌زمان (originals)؛ هشدار تغییرات ذخیره‌نشده؛ حالت «اصلاح نمرهٔ نهایی» نیازمند مجوز + دلیل + محاسبهٔ مجدد امتیاز.
- **نهایی‌سازی و لغو:** نهایی‌سازی نتایج (محاسبهٔ امتیاز مرحلهٔ آزمون و قفل نمرات) و لغو آزمون با دلیل + لغو رویداد تقویم via `CalendarSyncService`.
- **پروندهٔ ۳۶۰ متقاضی:** تب «مصاحبه و ارزیابی» — بخش «آزمون‌های ورودی» با عنوان، شمارهٔ داوطلبی، تاریخ، حضور، درصد آزمون و وضعیت (نمایش نمره فقط برای کاربران دارای مجوز نتایج).
- **ناوبری مصاحبه:** دکمهٔ «تعیین وقت مصاحبه» بدون انتخاب متقاضی، فرم انتخاب متقاضی را نمایش می‌دهد (یا در نبود سیاست، پیام + لینک «مدیریت سیاست ارزیابی»).
- **محدودیت‌های صادقانه:** راستی‌آزمایی کامل UI (سناریوی E2E چندمرحله‌ای روی SchoolYar_Test) در این نشست اجرا نشد؛ بیلد با موفقیت (۰ خطا) و منطق امتیازدهی با سناریوی مرجع از راه بازبینی کد تأیید شد: ریاضی ۱۸/۲۰ (ضریب ۲) + علوم ۱۵/۲۰ (ضریب ۱) → ۸۵٪ آزمون؛ با مصاحبهٔ ۷۰٪ و وزن مرحله ۶۰٪ → ۷۶٪ ارزیابی نهایی. اکشن‌های «تصمیم نهایی» و «اسناد PDF» همچنان فاز بعد هستند.

## [0.12.8] — ۱۴۰۵/۰۹/۳۰
### فاز ۷.۱.۴.۲ — زمان‌بندی مصاحبه و ارزیابی پویا (رابط کاربری + یکپارچگی)
> این فاز رابط کاربری مصاحبه و ارزیابی را کامل می‌کند و ایرادات فاز قبل را برطرف می‌سازد. تنها Migration افزایشی `AddInterviewAttendanceAndPolicyDetails` (فقط افزودن ستون، بدون بازنویسی) ایجاد شد؛ زیرساخت فاز ۷.۱.۴ بازاستفاده شد (بدون Controller/Service موازی). تغییرات additive هستند.
- **اصلاحات فاز قبل:** کارت ششم «ارزیابی‌های ناقص» (داده‌محور و تفکیک‌شده از «در انتظار»)؛ Empty State بدون پیام تکراری (پنل نبود سیاست + دکمه + تغییر سال)؛ حذف عبارت فنی «هم‌راستا با موتور امتیازدهی»؛ بازتاب حذف مراحل/معیارهای برداشته‌شده در ذخیره‌سازی (soft-delete + ایجاد نسخهٔ جدید با حفظ سوابق تاریخی)؛ افزودن فیلدهای «توضیحات سیاست» و «حداقل امتیاز نهایی قبولی» (مقیاس ۰..۱۰۰؛ سیاست‌های قبلی معتبر می‌مانند).
- **مدیریت مصاحبه‌ها (`/Admissions/Assessments/Interviews`):** ۶ کارت مدیریتی متصل به فهرست، فیلترهای سال/پایه/متقاضی/نوع/وضعیت/بازه/جست‌وجو، نمای فهرست و تقویم (ماهانه با برچسب شمسی)، جدول با ستون‌های درخواستی و عملیات مجاز متناسب با وضعیت.
- **فرم تعیین وقت (`.../Interviews/Schedule`):** اطلاعات متقاضی، مرحله/نوع/مصاحبه‌کننده، تاریخ شمسی + ساعت + مدت (پیش‌فرض ۱۵..۶۰ و سفارشی) + ساعت پایان محاسبه‌شده، حضوری/آنلاین + لینک جلسه، توضیحات داخلی و قابل ارائه به خانواده، و برنامهٔ روز مصاحبه‌کننده (زمان‌های اشغال) با کوئری سبک تک‌درخواستی.
- **قوانین زمان‌بندی (سمت سرور):** تداخل مصاحبه‌کننده/محل/متقاضی؛ لمس مرز (پایان ۱۰:۳۰ = آغاز ۱۰:۳۰) تداخل نیست؛ حذف لغوشده‌ها از محاسبه؛ کنترل مدت و مرحلهٔ معتبر سیاست؛ پیام فارسی شامل علت و زمان متداخل.
- **تقویم:** همگام‌سازی از `CalendarSyncService` موجود — ایجاد/به‌روزرسانی رویداد (بدون تکرار) و لغو؛ مخاطب Staff (حریم خصوصی اطلاعات متقاضی).
- **حضور و غیبت (`.../Interviews/Attendance`):** حاضر/غایب/غیبت موجه/لغوشده/نیازمند تجدید + زمان واقعی شروع/پایان + دلیل غیبت/لغو + یادداشت مسئول؛ غیبت خودکار به صفر تبدیل نمی‌شود؛ همه در Audit.
- **ارزیابی پویا (`.../Evaluate/{id}`):** فرم از معیارهای واقعی سیاست ساخته می‌شود (بدون Hardcode) + امتیاز کلی برای مرحلهٔ بدون معیار؛ ستون جانبی زنده (هم‌راستا با فرمول سرور، محاسبهٔ قطعی سمت سرور)؛ نقاط قوت/نیازهای آموزشی/یادداشت محرمانه (فقط با مجوز)/پیشنهاد ارزیاب (بدون اثر خودکار بر پذیرش)؛ پیش‌نویس/ذخیره و خروج/نهایی/قفل/اصلاح با دلیل + حفظ نتیجهٔ قبلی + Audit؛ جلوگیری از ارزیابی تکراری برای همان جلسه و ارزیاب.
- **پروندهٔ ۳۶۰ متقاضی:** تب «مصاحبه و ارزیابی» — سیاست مرتبط، وضعیت مراحل، مصاحبه‌های برنامه‌ریزی‌شده و قبلی، وضعیت حضور، نتایج و امتیازات، پیشنهاد ارزیاب + عملیات مستقیم (تعیین/تغییر وقت، حضور، ارزیابی).
- **ناوبری و مجوزها:** لینک «مدیریت مصاحبه‌ها» در منوی پذیرش + میز کار ارزیابی؛ کنترل دسترسی سمت سرور با مجوزهای موجود (بدون مجوز تکراری).
- **راستی‌آزمایی ایزوله (SchoolYar_Test):** سناریوی ۱۲ مرحله‌ای با موفقیت انجام شد — زمان‌بندی، ایجاد رویداد تقویم، رد نوبت متداخل، تجدید بدون تکرار رویداد، ثبت حضور، پیش‌نویس، بازیابی، نهایی‌سازی، امتیاز محاسبه‌شده (۱۴ از ۲۰)، Audit و نمایش نتیجه در پرونده. تکمیل مصاحبه موجب تکمیل اشتباه کل ارزیابی نشد (مرحلهٔ الزامی آزمون علمی هنوز ناقص). دادهٔ آزمایشی فقط روی SchoolYar_Test ایجاد شد (SchoolYar_Dev فقط خواندنی).
- **محدودیت‌های صادقانه:** نمای «قفل‌شده فقط‌خواندنی» برای کاربر بدون مجوز انجام مصاحبه است (که عملاً به اکشن ارزیابی دسترسی ندارد)؛ قفل نهایی سمت سرور (بدون `correctFinal`+دلیل، ذخیره رد می‌شود) اعمال‌شده. اکشن‌های آزمون ورودی، تصمیم نهایی و اسناد PDF همچنان فاز بعد هستند.

## [0.12.7] — ۱۴۰۵/۰۹/۳۰
### فاز ۷.۱.۴.۱ — میز کار ارزیابی پذیرش + مدیریت سیاست‌های ارزیابی (رابط کاربری)
> این فاز رابط کاربری زیرسیستم ارزیابی را کامل می‌کند (بر پایهٔ زیرساخت فاز ۷.۱.۴). **هیچ Migration جدیدی ایجاد یا بازنویسی نشد**؛ موجودیت‌ها، `AdmissionAssessmentService` و ۹ مجوز فاز قبل بازاستفاده شدند. تغییرات additive هستند و هیچ امکان قبلی مختل نشده است.
- **میز کار ارزیابی (`/Admissions/Assessments`):** عنوان و توضیح، دکمهٔ «مدیریت سیاست‌های ارزیابی»، انتخاب سال تحصیلی و نمایش زمینهٔ مدرسه؛ ۵ کارت آماری کاملاً مبتنی بر دادهٔ واقعی (در انتظار ارزیابی، مصاحبه‌های امروز، آزمون‌های پیش رو، آماده تصمیم‌گیری، ارزیابی‌های تکمیل‌شده) که با کلیک فیلتر می‌کنند؛ فیلترهای سال/پایه/نوع ارزیابی/ارزیاب/وضعیت/بازهٔ زمانی + جست‌وجو؛ جدول متقاضیان (تصویر، نام، کد رهگیری، پایه، نوع ارزیابی، تاریخ، مسئول ارزیابی، وضعیت، امتیاز، اقدام بعدی) با مرتب‌سازی، صفحه‌بندی، لینک پرونده و حفظ فیلترهای انتخاب‌شده.
- **Empty State حرفه‌ای و متمایز:** «نبود سیاست» (به‌همراه دکمهٔ «تعریف اولین سیاست ارزیابی» که فقط برای کاربران دارای مجوز نمایش داده می‌شود)، «نبود متقاضی واجد شرایط» و «نتیجه‌ای با فیلترهای فعلی» — هر سه پیام متفاوت دارند و با خطای سیستم یکسان نیستند.
- **مدیریت سیاست‌ها (`/Admissions/Assessments/Policies`):** فهرست سیاست‌ها با ستون‌های عنوان، مدرسه، سال، پایه، نوع درخواست، تعداد مراحل، مراحل الزامی، مجموع وزن، حداقل قبولی، وضعیت و نسخه؛ عملیات واقعی و متصل به Backend: ایجاد، ویرایش/مشاهده، کپی تنظیمات در سیاست جدید، و غیرفعال‌سازی (با ثبت Audit).
- **ویرایشگر سیاست (`/Admissions/Assessments/Policy`):** بخش اطلاعات عمومی (عنوان، سال با پیش‌فرض زمینهٔ جاری، پایه از ساختار واقعی مدرسه، نوع درخواست، وضعیت)؛ مراحل ارزیابی پویا با امکان افزودن/حذف/جابه‌جایی و ۸ نوع مرحله + تمام فیلدها (وزن، حداکثر امتیاز، حداقل قبولی، الزامی/اختیاری، تجدید، مسئول، توضیحات)؛ معیارهای ارزیابی پویا؛ و خلاصهٔ زندهٔ جانبی (مراحل فعال/الزامی، مجموع وزن مؤثر، هشدار اعتبارسنجی) هم‌راستا با موتور امتیازدهی (بدون منطق متناقض JS/Backend).
- **اعتبارسنجی سمت سرور با پیام فارسی:** عنوان معتبر، سال تحصیلی معتبر، پایه متعلق به مدرسه، وزن/حداکثر امتیاز مثبت/حداقل امتیاز در محدوده، مجموع وزن مراحل فعال = ۱۰۰، جلوگیری از سیاست‌های فعال متداخل، و جلوگیری از دسترسی به سیاست مدرسهٔ دیگر؛ در خطا ورودی‌های کاربر حفظ و بازگردانده می‌شوند.
- **ناوبری و Design System:** لینک «مدیریت ارزیابی» در منوی «دانش‌آموزان و پذیرش»؛ استفاده از Design System موجود (Navy/Teal/Vazirmatn/RTL/RWD) و جلوگیری از نمایش نام Enum/Entity/Action در UI.
- **مجوزها:** کنترل دسترسی سمت سرور (و نه فقط مخفی‌سازی UI) با همان ۹ مجوز فاز قبل — مشاهدهٔ داشبورد و فهرست/ویرایش/غیرفعال‌سازی سیاست.
- **راستی‌آزمایی ایزوله روی SchoolYar_Test:** Migration موجود `AddAdmissionAssessment` روی دیتابیس تست اعمال شد (۶/۶ جدول)؛ سناریوی ۱۰ مرحله‌ای (ورود به میز کار، فهرست سیاست، ایجاد سیاست، دو مرحله، اعتبارسنجی وزن نامعتبر، ذخیرهٔ معتبر، بازیابی، حفظ مراحل، Audit، داشبورد پس از سیاست) با موفقیت انجام شد. سیاست آزمایشی **فقط** در SchoolYar_Test ایجاد شد؛ SchoolYar_Dev دست‌نخورده و فقط خواندنی باقی ماند (۰ سیاست).
- **محدودیت‌های صادقانه:** فیلدهای «حداقل امتیاز نهایی» و «توضیحات سیاست» در موجودیت `AdmissionAssessmentPolicy` وجود ندارند و مطابق دستور «بازاستفادهٔ موجودیت‌های موجود / عدم بازتوسعهٔ زیرساخت» اضافه نشدند. حذف یک مرحلهٔ موجود از ویرایشگر، آن را از فرم حذف می‌کند اما پاک‌سازی نرم سمت سرور در این فاز پیاده نشده (حذف و افزودن مراحل جدید کاملاً کار می‌کند). اکشن‌های مصاحبه/آزمون/تصمیم، اسناد PDF و تب ارزیابی پرونده متقاضی هنوز در انتظار فازهای بعد هستند.

## [0.12.6] — ۱۴۰۵/۰۹/۳۰
### فاز ۷.۱.۴ — زیرسیستم ارزیابی، مصاحبه و آزمون ورودی (پیاده‌سازی پایه — بخش قابل تحویل)
> **وضعیت صادقانه:** این نسخه «پیاده‌سازی پایه (foundation) زیرسیستم ارزیابی» است. لایهٔ دامنه، پایگاه داده، موتور امتیازدهی و یکپارچگی ثبت‌نام تکمیل و Build شده‌اند؛ اما **رابط کاربری، اکشن‌های آزمون/تصمیم، اسناد PDF و راستی‌آزمایی ایزوله در این نسخه انجام نشده** (موارد pending فهرست شده‌اند). هیچ امکانات قبلی مختل نشده (تغییرات additive هستند).
- **دامنه و پایگاه داده (تکمیل‌شده):** ۱۳ موجودیت جدید ارزیابی پذیرش — سیاست ارزیابی و مراحل/معیارهای آن (`AdmissionAssessmentPolicy/PolicyStage/Criterion`)، نوبت مصاحبه (`AdmissionInterviewSession`)، ارزیابی مصاحبه و امتیاز معیارها (`AdmissionInterviewEvaluation/EvaluationScore`)، آزمون ورودی و دروس/ثبت‌متقاضیان/نمرات (`AdmissionEntranceExam/ExamSubject/ExamRegistration/ExamScore`)، معافیت و نتیجهٔ مرحله (`AdmissionStageExemption/StageResult`) و تصمیم پذیرش (`AdmissionDecision`). Migration ایمن `AddAdmissionAssessment` (فقط جدول جدید، بدون تغییر دادهٔ موجود) + ایندکس‌های یکتای فیلترشده ضدتکرار. **تصمیم معماری:** موجودیت‌های `Exam` (ارزشیابی درسی) و `ParentMeetingRequest` (جلسهٔ اولیای دانش‌آموز مشغول) دامنهٔ متفاوتی دارند؛ زیرسیستم پذیرش موجودیت‌های مستقل خود را دارد و تقویم (`SchoolCalendarEvent`/`CalendarSyncService`) و `FinalEnrollmentService` بازاستفاده شدند (بدون مدل موازی).
- **موتور امتیازدهی مرکزی (تکمیل‌شده):** `AdmissionAssessmentService` — نرمال‌سازی امتیازها به درصد، محاسبهٔ وزنی، کنترل حد قبولی هر مرحله، کنترل مراحل الزامی، تشخیص ارزیابی ناقص، مدیریت معافیت و تجدید ارزیابی. **ارزیابی انجام‌نشده با صفر یکسان نیست** و مراحل معاف/اختیاری از وزن خارج می‌شوند؛ در صورت ناقص بودن مرحلهٔ الزامی نتیجهٔ نهایی قطعی نمایش داده نمی‌شود. مقادیر سیاست کاملاً قابل تنظیم و بدون Hardcode.
- **سیاست قابل تنظیم (پایگاه + اکشن):** سیاست بر اساس مدرسه/سال/پایه/نوع درخواست؛ انتخاب تخصصی‌ترین سیاست معتبر. مجموع وزن مراحل فعال باید ۱۰۰ باشد (اعتبارسنجی فارسی). با هر تغییر `Version` افزایش می‌یابد و **نتایج تاریخی بازنویسی نمی‌شوند** (تصمیم، اسنپ‌شات امتیاز را حفظ می‌کند). اکشن‌های `Policy`/`SavePolicy` پیاده شده‌اند.
- **یکپارچگی ثبت‌نام نهایی (تکمیل‌شده):** شرط «ارزیابی» در چک‌لیست ۱۱شرطی از «غیرضروری» ثابت به **سیاست واقعی** متصل شد: بدون سیاست → غیرضروری؛ سیاست با مراحل الزامی ناقص → «ناقص» (مانع)؛ کامل و معتبر → «تأیید شده»؛ پذیرش مشروط بدون تحقق شروط → مانع. **کنترل سمت سرور** در `ValidateEnrollmentAsync` نیز اضافه شد (دور زدن با POST مستقیم ممکن نیست).
- **مجوزها و Audit (تکمیل‌شده):** ۹ مجوز جدید (`admission.assessment.view/policy`، `interview.schedule/conduct`، `exam.manage/score/approve/correct`، `admission.decision`) + تخصیص additive به نقش‌ها (Seed موجود، بدون تکرار). رویدادهای حساس در Audit ثبت می‌شوند.
- **تقویم (تکمیل‌شده):** دو دستهٔ additive `AdmissionInterview`/`AdmissionExam` + دو منبع رویداد؛ `CalendarSyncService` با دو متد همگام‌سازی مصاحبه/آزمون (Dedupe با `(Source, SourceId)`، مخاطب: کادر).
- **اکشن‌های کنترلر (بخشی):** میز کار ارزیابی (`Index` با کارت‌های آماری لینک‌شده)، ویرایشگر/ذخیرهٔ سیاست، زمان‌بندی مصاحبه (**کنترل تداخل زمانی مصاحبه‌کننده و محل**)، لغو مصاحبه با دلیل، ثبت حضور/غیبت/تجدید، معافیت مرحله، و ذخیره/نهایی‌سازی ارزیابی مصاحبه (پیش‌نویس/نهایی + امتیاز معیارها). یادداشت محرمانهٔ کارشناس هرگز چاپ نمی‌شود.
- **Pending (پیگیری شفاف — در این نسخه انجام نشده):** رابط کاربری صفحات (میز کار، سیاست، آزمون‌ها، ثبت نمرات، تب ارزیابی در پروندهٔ ۳۶۰)؛ اکشن‌های آزمون ورودی (تعریف/دروس/ثبت متقاضیان/ثبت گروهی نمرات/تأیید/اصلاح)؛ اکشن تصمیم پذیرش و تحقق شروط؛ اسناد PDF (دعوت‌نامه، کارت ورود، فرم ارزیابی، گزارش نتایج، جمع‌بندی، فهرست آماده تصمیم)؛ و **راستی‌آزمایی ایزولهٔ سناریو بر روی SchoolYar_Test**. این موارد در گزارش فاز با وضعیت دقیق اعلام شده‌اند.

## [0.12.5] — ۱۴۰۵/۰۹/۲۹
### فاز ۷.۱.۳.۲ — تکمیل امکانات باقی‌ماندهٔ پذیرش و راستی‌آزمایی ایزوله
- **§1 رابط کاربری رزرو ظرفیت:** فرم ایجاد رزرو در تب «ثبت‌نام نهایی» (مودال حرفه‌ای) با انتخاب کلاس (نمایش ظرفیت مصوب و باقی‌مانده، غیرفعال بودن کلاس‌های بدون ظرفیت)، مدت اعتبار رزرو (روز)، توضیحات؛ لغو رزرو همراه با دلیل (مودال)؛ **کنترل ظرفیت سمت سرور** در اکشن `ReserveCapacity` (جلوگیری از رزرو بیش از ظرفیت) و تطبیق سال تحصیلی کلاس با سال درخواست؛ ثبت رزرو و لغو در تاریخچه با دلیل.
- **§2 رابط کاربری لیست انتظار:** فرم «افزودن به لیست انتظار» (پایهٔ مورد نظر + اولویت + دلیل)، فرم «تغییر اولویت» همراه با دلیل الزامی، «خروج از لیست انتظار» (اکشن جدید `RemoveFromWaitlist`)، نمایش **جایگاه** و **مدت انتظار** (`WaitingFa`)، و «انتقال به تخصیص کلاس» برای ورودی‌های پیشنهادشده. همهٔ عملیات در تاریخچهٔ متقاضی ثبت می‌شوند (بدون سرویس موازی — استفاده از اکشن‌های موجود).
- **§3 گزارش‌های ظرفیت تفکیک‌شده:** صفحهٔ `/Admissions/Capacity` — رزروها به چهار گزارش مستقل **فعال/منقضی/لغوشده/تبدیل‌شده** تقسیم شد؛ گزارش **«ثبت‌نام‌های ناقص»** با تعریف روشن (درخواست‌های «آمادهٔ ثبت‌نام» که هنوز ثبت‌نام نهایی نشده‌اند — متقاضی پذیرفته‌شدهٔ در جریان بررسی بدون این مرحله «ناقص» محسوب نمی‌شود)؛ گزارش پذیرفته‌شدگان بدون کلاس و ثبت‌نام‌های قطعی؛ هر گزارش دارای تعداد و جدول واقعی با فیلتر سال/پایه/کلاس؛ **کارت‌های مدیریتی به گزارش مرتبط لینک شدند** و شمارش کارت‌ها با گزارش‌ها هم‌راستا است.
- **§4 رسید ثبت‌نام PDF:** سربرگ مدرسه (نام از موجودیت `School`)، **مسئول ثبت‌نام**، کد رهگیری، شمارهٔ رسید و محل مهر و امضا به رسید اضافه شد؛ **کد ملی از رسید حذف شد** (اطلاعات حساس غیرضروری)؛ دانلود **PDF واقعی فارسی** از طریق `IPdfReportService.Generate` (فونت Vazirmatn، RTL، A4، سربرگ با لوگو) با اکشن `EnrollmentReceiptPdf` و **کنترل دسترسی سمت سرور** (فقط برای درخواست‌های ثبت‌نام‌نهایی‌شدهٔ همان مدرسه).
- **§5/§6 راستی‌آزمایی ایزوله:** ایجاد پایگاه دادهٔ مستقل `SchoolYar_Test` بر SQL Server موجود (بررسی عدم وجود پیش از ایجاد، جدا از محیط عملیاتی، بدون تغییر `SchoolYar_Dev`)؛ اعمال **Migrationهای واقعی پروژه**؛ Seed حداقلی (یک کلاس با ظرفیت محدود ۲ و یک متقاضی پذیرفته‌شده با سرپرست ساختگی) روی Seed استاندارد توسعهٔ پروژه. اجرای سناریوی «رزرو و لیست انتظار» (رزرو→بررسی ظرفیت→لغو→آزاد شدن ظرفیت→افزودن به لیست→تغییر اولویت→بررسی تاریخچه) و سناریوی «ثبت‌نام نهایی» (تخصیص کلاس→ثبت‌نام→پروندهٔ دانش‌آموز→سوابق→ارتباط سرپرست→کاهش ظرفیت→تبدیل رزرو→Audit→**ارسال مجدد و عدم ایجاد رکورد تکراری**→رسید→**دریافت PDF معتبر ۳۹KB با هدر `%PDF`**) روی دیتابیس تست — همه با تأیید SQL.
- **نتیجه:** ۱۱ معیار پذیرش فاز به‌صورت عملیاتی تأیید شد (فرم‌های UI، گزارش‌ها، PDF واقعی، دیتابیس ایزوله، هر دو سناریو، عدم تکراری، Audit). برنامهٔ اصلی روی پورت ۵۰۰۷ با تنظیمات عملیاتی بازگردانده شد. پایگاه `SchoolYar_Test` برای فازهای بعد حفظ می‌شود.

## [0.12.4] — ۱۴۰۵/۰۹/۲۸
### فاز ۷.۱.۳.۱ — تکمیل ثبت‌نام و یکپارچگی داده (هستهٔ یکپارچگی)
- **§4 یکپارچگی هویت سرپرست:** شناسایی سرپرست از «صرفاً شمارهٔ موبایل» به تطبیق ایمن «موبایل + نام دقیق» تغییر یافت؛ ادغام خودکار اشخاص متفاوت با شمارهٔ مشترک (پدر/مادر با تماس مشترک، اشخاص متفاوت با شمارهٔ تکراری) متوقف شد؛ اتصال صریح به سرپرست موجود (انتخاب/تأیید کاربر مجاز) اولویت دارد؛ سوابق و ارتباطات قبلی والدین تغییر نمی‌کنند. (کد ملی سرپرست در ویزارد فعلی جمع‌آوری نمی‌شود — تطبیق بر پایهٔ کد ملی پیگیری بعدی است.)
- **§5 یکتایی دیتابیس:** بررسی Read-only دادهٔ موجود (۰ ناسازگاری) سپس Migration افزایشی ایمن `AddEnrollmentUniqueness` — ایندکس یکتای filtreshold روی StudentEnrollments (StudentId, AcademicYearId) به شرط IsCurrent=1 و IsDeleted=0؛ جلوگیری از ثبت‌نام قطعی تکراری دانش‌آموز در یک سال با سازگاری کامل با سوابق تاریخی. (ارتباط دانش‌آموز/سرپرست قبلاً یکتاست؛ تخصیص کلاسِ جاری یک فیلد FK واحد است؛ شمارهٔ رسید از شمارهٔ پرونده و سال مشتق می‌شود.)
- **§6 قابلیت اطمینان تراکنش و Audit:** Audit و اعلان اکنون هم‌زمان با تراکنش اصلی ثبت‌نام (اتومی — همان DbContext/تراکنش) ثبت می‌شوند؛ ثبت‌نام هرگز بدون سابقهٔ معتبر باقی نمی‌ماند؛ مدیریت Deadlock با یک تلاش مجدد (Idempotency از ثبت تکراری جلوگیری می‌کند)؛ خطای اعلان موجب ثبت‌نام مجدد یا دانش‌آموز تکراری نمی‌شود.
- **§8 پاکسازی کد:** متدهای dead confirmed شدهٔ `LinkGuardiansAsync`، `EnsureGuardianAsync` و `TransferPhotoAsync` در controller (بدون مرجع، پس از یکپارچه‌سازی در `FinalEnrollmentService`) حذف شدند؛ منطق ثبت‌نام یک منبع مرکزی معتبر دارد.
- **بدون Regression:** همهٔ صفحات قبلی (داشبورد پذیرش، ویزارد شش‌مرحله‌ای، پروندهٔ ۳۶۰°، مدیریت ظرفیت) در Runtime بررسی و بدون Regression تأیید شدند.
- **موارد pending (پیگیری شفاف):** فرم ایجاد رزرو ظرفیت، فرم افزودن به لیست انتظار، تغییر اولویت و گزارش‌های ظرفیت (منقضی/ناقص) در UI — اکشن‌های بک‌اند آماده‌اند؛ رسید ثبت‌نام (سربرگ مدرسه، مسئول، محل امضا و PDF) — صفحهٔ EnrollmentResult و زیرساخت PDF فارسی موجود است. راستی‌آزمایی ایزولهٔ end-to-end ثبت‌نام نهایی به‌دلیل نبود پایگاه ایزوله انجام نشد (صریحاً تست‌نشده).

## [0.12.3] — ۱۴۰۵/۰۹/۲۸
### فاز ۷.۱.۳ — مدیریت ظرفیت، تخصیص کلاس و ثبت‌نام نهایی
- **سرویس مرکزی ثبت‌نام نهایی:** `FinalEnrollmentService` — تراکنشی (SQL Server Serializable)، **Idempotent** (کلیک چندباره رکورد تکراری نمی‌سازد) و ایمن در برابر هم‌زمانی (ظرفیت **داخل** تراکنش دوباره بررسی می‌شود)؛ پروندهٔ دانش‌آموز را متصل/ایجاد می‌کند (ثبت‌نام مجدد → اتصال به پروندهٔ موجود)، سرپرستان را بدون تکراری (find-or-create با موبایل) متصل، تصویر متقاضی را کپی، **مدارک تأییدشده را به پروندهٔ دانش‌آموز منتقل**، سابقهٔ ثبت‌نام جاری می‌سازد، رزرو را تبدیل، و Audit و شمارهٔ ثبت‌نام (`ENR-سال-شمارهٔ پرونده`) ثبت می‌کند. منطق قدیمی `Transition` در این سرویس یکپارچه شد (بدون سرویس موازی).
- **یکپارچگی داده و هم‌زمانی:** نگهبان‌های سطح دیتابیس — ایندکس یکتای فیلترشده برای «حداکثر یک رزرو فعال / یک ورود لیست انتظار فعال به‌ازای هر درخواست»؛ جلوگیری از دانش‌آموز تکراری (کد ملی)، ثبت‌نام تکراری (ثبت‌نام جاری در سال)، سرپرست تکراری (موبایل) و رزرو تکراری؛ در تداخل هم‌زمان، عملیات Rollback شده و پیام فارسی مناسب نمایش داده می‌شود. (تست فشار اجرا نشد — مطابق محدودیت‌ها.)
- **مدیریت ظرفیت:** صفحهٔ `/Admissions/Capacity` — فیلتر سال/پایه/کلاس، پنج کارت مدیریتی (ظرفیت کل، ثبت‌نام قطعی، رزرو فعال، باقی‌مانده، لیست انتظار)، جدول ظرفیت هر کلاس با Progress Bar رنگی و وضعیت (دارای ظرفیت/نزدیک به تکمیل/تکمیل/بیش از ظرفیت/بسته/**تعریف نشده** — ظرفیت نامحدود فرض نمی‌شود)؛ گزارش‌های پایه (لیست انتظار، رزروها، پذیرفته‌شدگان بدون کلاس، دانش‌آموزان ثبت‌نام‌شده) با فیلتر سال/پایه.
- **تخصیص کلاس:** در پروندهٔ ۳۶۰°، تب جدید «ثبت‌نام نهایی» — کارت کلاس‌ها (نام، پایه، ظرفیت، ثبت‌نام‌شده، باقی‌مانده، درصد اشغال، مسئول، وضعیت) فیلترشده بر اساس مدرسه/سال درخواست/پایه درخواستی/فعال بودن/ظرفیت، با دکمهٔ «انتخاب این کلاس»؛ در نبود کلاس مناسب، **دلیل دقیق** + لینک مدیریت کلاس‌ها نمایش داده می‌شود.
- **آمادگی ثبت‌نام نهایی:** چک‌لیست ۱۱شرطی (تأیید درخواست، هویت، سرپرست معتبر، مدارک الزامی، سال، پایه، کلاس، ظرفیت، ارزیابی*، مالی*، عدم ثبت‌نام تکراری) با وضعیت (تأیید شده/ناقص/نیازمند بررسی/**غیرضروری**) و برای هر مورد ناقص علت + لینک اصلاح؛ دکمهٔ «ثبت‌نام نهایی» فقط با تأیید همهٔ شروط الزامی فعال می‌شود — و **همهٔ شروط دوباره سمت سرور داخل تراکنش** بررسی می‌شوند. (*ارزیابی/مالی در این فاز غیرضروری — بدهی ساختگی ایجاد نمی‌شود.)
- **رزرو و لیست انتظار:** رزرو اختیاری ظرفیت با انقضا (رزرو منقضی/لغوشده ظرفیت را اشغال نمی‌کند؛ تبدیل به ثبت‌نام ظرفیت را دوبار کاهش نمی‌دهد) و لغو با مجوز؛ لیست انتظار با تاریخ ورود، اولویت، دلیل و جایگاه، «پیشنهاد ارتقا» (بدون ثبت‌نام خودکار — به مسئول پذیرش معرفی می‌شود) و تغییر اولویت با دلیل و تاریخچه.
- **نتیجهٔ ثبت‌نام:** صفحهٔ تأیید حرفه‌ای همراه رسید (شمارهٔ ثبت‌نام، شمارهٔ پرونده، نام، تصویر، سال، پایه، کلاس، تاریخ، وضعیت مدارک) و دکمه‌ها (مشاهدهٔ پروندهٔ دانش‌آموز، چاپ رسید، مشاهدهٔ کلاس، تاریخچه، بازگشت).
- **دیتابیس:** Migration افزایشی و ایمن `AddCapacityAndWaitlist` — دو جدول جدید `CapacityReservations` و `AdmissionWaitlistEntries` با ایندکس و FK؛ بدون تغییر ساختار یا دادهٔ موجود.

## [0.12.2] — ۱۴۰۵/۰۹/۲۸
### فاز ۷.۱.۲ — پروفایل ۳۶۰ متقاضی و تکمیل گردش کار پذیرش
- **تکمیل ویزارد (بخش ۱):** ثبت‌نام مجدد با جست‌وجوی دانش‌آموز موجود (شماره پرونده/نام/کد ملی/نام پدر)، دریافت اطلاعات هویتی از پرونده + سوابق ثبت‌نام واقعی (`StudentEnrollment`) + پایهٔ پیشنهادی سال جدید، اعتبارسنجی سمت سرور اتصال (ثبت‌نام مجدد بدون انتخاب پرونده مجاز نیست)؛ فیلدهای دانش‌آموز انتقالی (مدرسه/استان/شهر/آخرین پایه/سال قبلی/علت انتقال)؛ سرپرستان چندگانه (افزودن/ویرایش/حذف، اتصال به سرپرست ثبت‌شده، اولویت تماس، تماس اضطراری، جلوگیری از تکراری)؛ تصویر متقاضی با ویجت مشترک تصویر (پیش‌نمایش/برش/چرخش/جایگزینی/حذف) که تا ثبت‌نام نهایی به درخواست تعلق دارد؛ ذخیرهٔ پیش‌نویس در تمام مراحل (بدون نیاز به تکمیل مراحل بعد) + ادامه از آخرین مرحلهٔ ذخیره‌شده + ذخیره و خروج؛ پایه‌ها از ساختار واقعی مدرسه (کلاس‌های فعال سال انتخاب‌شده).
- **پروفایل ۳۶۰° متقاضی (بخش‌های ۲–۸):** `/Admissions/Details/{id}` به میز کار کارشناس پذیرش بازطراحی شد — کارت جامع (تصویر/حروف اول، کد رهگیری، نوع درخواست، پایه، سال، مسئول بررسی، وضعیت، درصد تکمیل اطلاعات و مدارک)، Stepper هفت‌مرحله‌ای گردش کار ساخته‌شده از وضعیت واقعی + تاریخچه (انجام‌شده/فعلی/نیازمند اصلاح/ردشده/غیرضروری)، تب‌ها (نمای کلی دو ستونه، مشخصات، سرپرستان، مدارک، یادداشت‌ها، تاریخچه).
- **بررسی حرفه‌ای مدارک (بخش ۶):** چک‌لیست از انواع مدرک مدرسه + فایل‌های بارگذاری‌شدهٔ مالکِ درخواست (`DocumentOwnerType.AdmissionRequest`)، وضعیت‌ها (دریافت‌نشده/در انتظار بررسی/تأیید/رد/نیازمند اصلاح/معاف)، مودال بررسی (تأیید/رد با دلیل/نیازمند اصلاح/معافیت با دلیل)، درصد تکمیل از مدارک الزامیِ قابلِ اعمال (معاف‌ها از مخرج حذف می‌شوند).
- **یادداشت و تاریخچه (بخش‌های ۷–۸):** یادداشت کارشناس با نوع (داخلی/تماس تلفنی/مراجعه حضوری/پیگیری مدارک/توضیح خانواده)، اولویت و پیگیری — یادداشت داخلی هرگز به خانواده نمایش داده نمی‌شود؛ Timeline واقعی از AuditLog (درخواست + مدارک) با تاریخ شمسی و کاربر.
- **ثبت‌نام نهایی و یکپارچگی (بخش‌های ۹/۱۲):** ثبت‌نام نهایی پروندهٔ دانش‌آموز را اتصال/ایجاد می‌کند (ثبت‌نام مجدد → اتصال به پروندهٔ موجود بدون تکرار)، سرپرستان اصلی و اضافی را find-or-create با موبایل (بدون تکراری) متصل، تصویر متقاضی را به پرونده کپی، سابقهٔ ثبت‌نام جاری می‌سازد و مسئول بررسی را هنگام ارسال خودکار منصوب می‌کند؛ تولید کد رهگیری یکتا؛ لینک مستقیم پروندهٔ دانش‌آموز پس از ثبت‌نام.
- **دیتابیس:** Migration ایمن و افزایشی `AddAdmission360Workflow` — جدول‌های جدید `AdmissionGuardians` و `AdmissionNotes` + ستون‌های افزایشی `AdmissionRequest` (کد رهگیری، مسئول بررسی، اتصال پروندهٔ موجود، مرحلهٔ ویزارد، تصویر، فیلدهای انتقالی)؛ بدون تغییر ساختار یا دادهٔ موجود.
- **محدودیت‌های باقی‌مانده:** نمای کانبان، فیلترهای پیشرفته فهرست و خروجی Excel/PDF، مدیریت ظرفیت/لیست انتظار، ارزیابی/مصاحبه، یکپارچگی مالی، تنظیمات پذیرش و اسناد قابل چاپ (رسید/دعوت‌نامه) در این فاز پیاده‌سازی نشده‌اند.

## [0.12.1] — ۱۴۰۵/۰۹/۲۸
### فاز ۷.۱.۱ — ویزارد شش‌مرحله‌ای ثبت درخواست پذیرش
- `/Admissions/Create` از فرم تک‌صفحه‌ای قدیمی به ویزارد تمام‌صفحهٔ شش‌مرحله‌ای با Stepper فارسی تبدیل شد: **نوع درخواست، اطلاعات دانش‌آموز، والدین و سرپرستان، مدارک، اطلاعات تکمیلی، بازبینی و ثبت**.
- مرحلهٔ ۱: سه کارت انتخابی «دانش‌آموز جدید / ثبت‌نام مجدد / دانش‌آموز انتقالی» (enum جدید `AdmissionApplicationType`).
- فیلدهای افزایشی `AdmissionRequest` با Migration ایمن `AddAdmissionWizardFields` (فقط AddColumn، بدون تغییر ساختار موجود): `ApplicationType`، `PreviousSchoolName`، `HowHeardAboutSchool`، `InternalNote` (یادداشت داخلی — هرگز در اسناد قابل ارائه به خانواده نمایش داده نمی‌شود).
- جلوگیری سمت سرور از تکرار: برای نوع «دانش‌آموز جدید»، وجود دانش‌آموز با همان کد ملی در مدرسه جلوی ثبت را می‌گیرد.
- اعتبارسنجی مرحله‌ای سمت کلاینت + سمت سرور، خطا کنار فیلد، پرش خودکار به مرحلهٔ دارای خطای سمت سرور، خلاصهٔ بازبینی (مرحلهٔ ۶)، هشدار خروج با تغییرات ذخیره‌نشده (`data-dirty-guard`) و جلوگیری از ثبت چندباره (غیرفعال‌سازی دکمه + PRG).
- مرحلهٔ ۴: پیش‌نمایش چک‌لیست مدارک از انواع مدرک تعریف‌شدهٔ مدرسه (زیرسیستم مشترک مدارک) + لینک مدیریت انواع مدرک در صورت خالی بودن.
- نمای قدیمی `Form.cshtml` حذف شد (جایگزین شده با `Wizard.cshtml`).

## [0.12.0] — ۱۴۰۵/۰۹/۲۷
### فاز ۷.۱ — سیستم حرفه‌ای پذیرش و ثبت‌نام (Phase 7.1 — بخش اول)
- **§0 رفع ایرادات فاز قبل:** نشت کامنت `<%-- --%>` به UI با کامنت صحیح Razor (`@* *@`) اصلاح شد؛ نام متد توسعه‌دهنده (`ProfileCompleteness.ComputeBreakdown`) از UI پرونده حذف شد؛ منبع مشترک سال نمایشی (`AcademicYearContext`) ایجاد شد تا پروندهٔ دانش‌آموز، کارنامه و پذیرش هم‌راستا با سال انتخاب‌شده کاربر باشند (سال فعال مدرسه دست‌نخورده)؛ مدیریت انواع مدرک (`DocumentTypesController` + view) با الگوی استاندارد بدون رکورد تکراری + لینک مستقیم در تب مدارک اضافه شد.
- **§8 ماشین حالت پذیرش:** `AdmissionStatus` با چرخه عمر کامل گسترش یافت (نقص مدارک، در انتظار ارزیابی، لیست انتظار، آماده ثبت‌نام، انصراف) با حفظ شناسه‌های عددی قبلی (۰ تا ۶) تا دادهٔ دیتابیس بدون تغییر بماند؛ گذارها و برچسب‌های فارسی به‌روزرسانی شدند. هر ۱۵ تست گردش کار سبز.
- **§2 و §3 داشبورد و شبکه حرفه‌ای پذیرش:** چهار کارت مدیریتی کلیک‌پذیر (عدد واقعی بر اساس مدرسه + سال نمایشی، کوئری گروهی بدون N+1)؛ شبکهٔ متقاضیان با آواتار حروف اول، پایهٔ فارسی، badge وضعیت رنگی با آیکن، تاریخ شمسی، اقدام بعدی پیشنهادی و عملیات؛ جستجو + فیلتر + صفحه‌بندی سمت سرور. مغایرت جداسازی داده (اسکوپ به مدرسه) اصلاح شد. راستی‌آزمایی Runtime: ۷ ردیف برای ۱۴۰۴-۱۴۰۵.
- **موارد باقی‌مانده (پیگیری):** ویزارد چندمرحله‌ای، نمای ۳۶۰°، کانبان، فیلترهای پیشرفته و خروجی Excel/PDF، مدیریت ظرفیت، مصاحبه/ارزیابی، یکپارچگی مالی، ثبت‌نام نهایی تراکنشی/Idempotent، تنظیمات پذیرش، اسناد قابل چاپ، کد رهگیری یکتا و اتصال مدارک به درخواست.

## [0.11.2] — ۱۴۰۵/۰۹/۲۷
### فاز ۶.۲ — رفع قطعی باگ‌های اجرایی و راستی‌آزمایی Runtime (Phase 6.2)
- **باگ ۱ — درصد نمره (حیتی)، ریشه‌یابی شد:** علت واقعی، رشتهٔ قالب‌بندی نامعتبر .NET «0.1» بود؛ در .NET رقم غیر از 0/# جایگزین اعشاری نیست، پس `ToString("0.1")` عدد را گرد کرده و یک «1» به انتهای آن می‌چسباند (48.5 → «491»). به «0.#» اصلاح شد در: درصد نمرات و نرخ حضور (TabContent) و PDF کارنامه (ReportsController). **راستی‌آزمایی Runtime:** HTML خروجی اکنون 48.5/97.5/79.5/62.5/100 درصد.
- **باگ ۲ — انتخاب‌گر سال تحصیلی (حیتی):** فرم سال به «/» فرستاده می‌شد و همیشه سال جاری را selected می‌کرد. اکنون سال نمایشی کاربر در کوکی (`sy-display-year`، تأییدشده با سال‌های مدرسه) ذخیره می‌شود، option انتخاب‌شده منعکس می‌شود و تغییر آن صفحهٔ فعلی را نگه می‌دارد (reload). سال فعال مدرسه (IsCurrent) دست‌نخورده.
- **باگ ۳ — بستر سال پرونده:** پروندهٔ دانش‌آموز «سال نمایشی» انتخاب‌شده (کوکی) را بر سال دانش‌آموز اولویت می‌دهد تا معدل/نمودار/جدول با کارنامهٔ رسمی همان سال هم‌راستا باشند.
- **باگ ۴ — چک‌لیست مدارک:** موجودیت‌های `DocumentType`/`Document` به تب مدارک پرونده متصل شدند؛ انواع مدرک (الزامی/اختیاری) حتی در صورت عدم بارگذاری نمایش داده می‌شوند + پیام راهنما وقتی نوعی تعریف نشده.
- **باگ ۵ — جزئیات تکمیل پرونده:** درصد تکمیل اکنون کلیک‌پذیر است و مودال جزئیات (عناصر کامل/ناقص + خلاصهٔ مدارک) را از منبع مشترک `ProfileCompleteness.ComputeBreakdown` نشان می‌دهد (درصد و جزئیات هم‌منبع؛ رفتار ComputePercent عیناً حفظ شد — تست وزن‌دار سبز).
- **تست‌ها:** Build = ۰ خطا؛ تست هدفمند `ProfileCompleteness_Weighted` سبز (بدون اجرای مجموعهٔ سنگین، مطابق §6).

## [0.11.1] — ۱۴۰۵/۰۹/۲۷
### فاز ۶.۱ — یکپارچگی دادهٔ پروندهٔ دانش‌آموز (اصلاحات حیاتی)
- **ثبات سال تحصیلی (حیاتی — §2):** در پروندهٔ دانش‌آموز، «آخرین نمرات» و «روند نمرات» اکنون دقیقاً برای همان سال تحصیلیِ معدل فیلتر می‌شوند (منبع واحد: `AcademicEvaluationService`) تا پروفایل با کارنامهٔ رسمی هم‌راستا باشد؛ عنوان سال تحصیلیِ نمرات صریحاً کنارِ کارت معدل، نمودار روند و جدول آخرین نمرات نمایش داده می‌شود. اطلاعات سال قبل هرگز بی‌اطلاع کاربر جای سال جاری نمی‌نشیند. (ریشهٔ مغایرت S1001: کوئری نمرات فیلتر سال نداشت.)
- **درصد نمره (راستی‌آزمایی — §1):** کل مسیر محاسبه/نمایش درصد (`GradingRules.Percentage`، تب‌های پرونده، پرتال‌ها، داشبورد، گزارش‌ها و PDF) بررسی شد؛ فرمول `Score / Max × 100` صحیح است و درصد با دقت صحیح (یک رقم اعشار) و با پوشش تقسیم بر صفر نمایش داده می‌شود. خطای گزارش‌شدهٔ ۴۹۱٪ از منبع فعلی قابل بازتولید نبود (احتمالاً Build قدیمی — نسخه/شمارهٔ Build به‌روزرسانی شد تا استقرار کد صحیح تضمین شود).
- **نسخه:** `<Version>` از 0.10.0 به 0.11.1 به‌روزرسانی شد (هماهنگ با CHANGELOG فاز ۶).

## [0.11.0] — ۱۴۰۵/۰۹/۲۷
### فاز ۶ — تکمیل پروندهٔ دانش‌آموز: سلامت، انضباط و نمای هوشمند (Phase 6)
- **اطلاعات سلامت (دادهٔ حساس):** موجودیت `StudentHealthRecord` (حساسیت‌ها، محدودیت فعالیت بدنی، شرایط نیازمند توجه، دستورالعمل اضطراری تأییدشده، یادداشت مسئول سلامت) با سطح دسترسی مستقل — مشاهده/ویرایش فقط با مجوز `student.sensitive.view`؛ تب «اطلاعات سلامت» در پرونده با فرم ویرایش و تأیید دستورالعمل اضطراری.
- **سوابق انضباطی/تشویقی:** موجودیت `StudentDisciplineRecord` (تذکر/رویداد انضباطی/تشویق/رویداد مثبت) با وضعیت پیگیری (باز/پیگیری شد/بسته) و گزینهٔ «قابل مشاهدهٔ والدین»؛ دو مجوز جدید `student.discipline.view`/`student.discipline.manage` (مدیر، مدیرمدرسه و معاون انضباطی دسترسی کامل؛ مشاور فقط مشاهده). رویدادهای منفی در تایم‌لاین عمومی فعالیت نمایش داده نمی‌شوند؛ در پرتال والدین فقط موارد صریحاً علامت‌خورده.
- **نمای هوشمند پرونده:** چهار کارت KPI کلیک‌پذیر (معدل با دلیل «محاسبه نشده»، درصد حضور بر اساس جلسات ثبت‌شده، تکالیف باز + معوق، مانده شهریه فقط با مجوز مالی)، نمودار روند نمرات به تفکیک ماه شمسی (Chart.js با ارقام فارسی و بدون صفر مصنوعی)، جدول آخرین نمرات و تایم‌لاین واقعی فعالیت‌ها از چند منبع (نمره، تکلیف، غیبت، پرداخت، ثبت‌نام).
- **پایداری تب‌ها:** تب انتخاب‌شده در URL (`?tab=`) ذخیره و پس از Refresh بازیابی می‌شود؛ تب‌های سلامت و انضباط با Lazy Loading و بررسی مجوز سمت سرور اضافه شدند.
- **جست‌وجوی هوشمند فارسی:** نرمال‌سازی ارقام فارسی/عربی و شکل‌های رایج حروف در جست‌وجوی دانش‌آموزان (`PersianSearchNormalizer`) — نام، شماره پرونده، کد ملی و (برای کاربران مجاز) تماس والدین.
- **فهرست دانش‌آموزان:** فیلترهای پیشرفته (سال تحصیلی، پایه، کلاس، جنسیت، کامل/ناقص بودن پرونده)، KPI تجمیعی در یک کوئری و نام فارسی پایه‌ها.
- **سوابق آموزشی و گسترهٔ وضعیت‌ها:** فیلد «مدرسهٔ قبلی» در فرم و پرونده؛ وضعیت‌های جدید دانش‌آموز (ترک تحصیل، بایگانی‌شده)، نسبت‌های جدید سرپرستی (قیم قانونی، سرپرست) و وضعیت‌های اعتبارسنجی مدرک (نیازمند اصلاح، معاف از ارائه).
- **مایگریشن:** `AddPhase6Student360` (فیلد مدرسهٔ قبلی + دو جدول جدید با ایندکس) — بر روی پایگاه توسعه اعمال شد. Seeding افزایشی است؛ مجوزهای جدید بدون Duplication به پایگاه‌های موجود می‌رسند.
- **ارتقای امنیتی وابستگی:** `SixLabors.ImageSharp` از 3.1.12 به 3.2.1 — رفع آسیب‌پذیری‌های اعلام‌شده در حسابرسی NuGet (NU1903/NU1902، بالاترین شدت High) بدون تغییر API شکننده (Build + ۲۲۳ تست سبز).
- **تست‌ها:** ۲۲۳/۲۲۳ سبز (۱۷ تست جدید: قواعد انضباطی، دسترسی دادهٔ حساس، نگاشت مجوز نقش‌ها، نرمال‌سازی جست‌وجو و رفت‌وبرگشت تاریخ شمسی). Build = ۰ خطا.

## [0.10.0] — ۱۴۰۵/۰۹/۳۰
### فاز ۵ — تثبیت محصول و بازطراحی UI/UX حرفه‌ای (Phase 5)
- **Design System اختصاصی (Navy/Teal):** پالت جدید مطابق هویت بصری مرجع — سرمه‌ای `#10213D`، فیروزه‌ای `#009688`، پس‌زمینه `#F3F6FB` — همه از طریق CSS Variables؛ کامپوننت‌های مشترک (KPI card، quick action، task item، today timeline، finance bar، empty state) در `site.css`؛ تم تاریک هماهنگ و انتخاب کاربر حفظ می‌شود. فونت Vazirmatn و آیکن‌ها محلی (بدون وابستگی اینترنت).
- **بازطراحی Layout:** منوی سمت راست سرمه‌ای با ساختار ۱۱ گروهی (دانش‌آموزان و پذیرش / امور آموزشی / حضور و غیاب / ارزشیابی / آموزش الکترونیکی / تقویم و ارتباطات / مالی / منابع انسانی / گزارش‌ها / مدیریت سیستم) — مبتنی بر مجوز، بدون لینک جعلی؛ سربرگ با نام مدرسه، انتخاب سال تحصیلی (نمایشی — سال فعال مدرسه تغییر نمی‌کند)، تاریخ شمسی، جست‌وجوی سریع، پیام‌ها و منوی حساب.
- **بازطراحی داشبورد «مدیریت امروز»:** چهار کارت KPI (دانش‌آموزان، حضور امروز با تفکیک ثبت‌نشده، غیبت، مطالبات) + عملیات سریع + مرکز عملیات روزانه (کارهای امروز) + تایم‌لاین برنامه امروز (برنامه هفتگی/تقویم/کلاس مجازی/آزمون — بدون تکرار) + نمودار حضور هفتگی (روزهای ثبت‌نشده/تعطیل = gap نه صفر) + خلاصه مالی (وصول‌شده/در انتظار/معوق بدون دوبارشماری) + عملکرد پایه‌ها و هشدارها فقط با داده و مجوز.
- **رفع مرکز گزارش‌ها (/Reports):** ریشهٔ خالی بودن فهرست‌ها — `ViewData as List<dynamic>` با `List<anonymous>` سازگار نبود. ویومدل تایپ‌شده `ReportsIndexViewModel` + فیلتر سال/پایه/کلاس + جست‌وجوی نام/شماره پرونده + دلیل دقیق برای فهرست خالی. (تأیید: ۴۶ گزینهٔ پر شده.)
- **رفع ایجاد کلاس مجازی (/VirtualClass/CreateSession):** همان ریشهٔ List<dynamic> → ویومدل تایپ‌شده؛ فهرست‌های وابسته (پایه→کلاس)، فیلتر معلم به کلاس‌ها/دروس مسئولیتش طبق برنامه هفتگی، تاریخ شمسی (datepicker استاندارد) + ساعت + مدت جلسه، پیام و تمایز سرویس BBB پیکربندی‌نشده با حالت آزمایشی. (تأیید: ۲۶ گزینهٔ پر شده.)
- **چرخه عمر کلاس مجازی:** جلسهٔ پایان‌یافته/لغوشده/ناموفق دیگر دکمهٔ ورود فعال ندارد — صفحهٔ «جزئیات جلسه» (مدت، شرکت‌کنندگان، گزارش حضور، ضبط) + صفحهٔ «جلسه بسته شده» برای ورود تلاش‌شده؛ ورود دانش‌آموز همچنان فقط پس از تأیید حضور معلم (سمت سرور).
- **حضور و غیاب — تفکیک «ثبت نشده» از صفر:** وضعیت null = «ثبت نشده» (نه حاضرِ پیش‌فرض)؛ گزینهٔ «— ثبت نشده —» در فرم، شمارش ثبت‌نشده و درصد پوشش ثبت؛ Save رکورد null نمی‌سازد؛ گزارش: دانش‌آموز بدون رکورد = «— ثبت نشده» نه ۰٪؛ داشبورد: غیبت امروز = «—» تا زمان ثبت.
- **File Storage — جلوگیری از File Lock:** نوشتن اتمیک (فایل موقت + Move با retry)، `FileShare.ReadWrite` برای خواندن، حذف با retry — رفع ریشهٔ `IOException` ویندوز هنگام preview/آنتی‌ویروس.
- **تفکیک پیام‌های داده/مجوز:** «نمره‌ای ثبت نشده یا دسترسی ندارید» حذف شد — «مجوز ندارید» و «داده ثبت نشده» پیام مستقل دارند؛ مالی فقط برای کاربران مجاز.
- **Responsive:** منوی Drawer موبایل، کارت‌ها ۲/۱-stونه، نمودارها بدون سرریز افقی، کنترل‌های لمسی ≥۴۴px.
- **تست‌ها:** ۲۲۹/۲۲۹ سبز. Build = 0 خطا.

## [0.9.0] — ۱۴۰۵/۰۹/۳۰
### فاز ۴ — تثبیت محصول و یکپارچگی داده (Phase 4) — commit `22e85a7`
- **رفع ریشهٔ یکپارچگی معدل/رتبه/کارنامه:** `IAcademicEvaluationService` مرکزی؛ معدل/رتبه nullable (null = «محاسبه نشده»)؛ رتبه فقط میان دانش‌آموزان دارای نمرهٔ معتبر؛ پیام شفاف وقتی نمرات در سال دیگری هستند. کارنامهٔ S1001: معدل ۱۵.۵۲ (مطابق پرتال) و رتبهٔ واقعی ۳ از ۸ — به‌جای «رتبهٔ اول بدون نمره».
- **رفع Dropdownهای فرم دانش‌آموز:** ناسازگاری بزرگ/کوچکی Guidها (option بزرگ‌نویس vs JSON کوچک‌نویس) → مقایسهٔ بدون حساسیت به حروف.
- **استانداردسازی datepicker تکالیف:** `window.persianDatepicker` (تابع ناموجود) → `data-pdatepicker` + site.js؛ نمایش مهلت تکالیف شمسی در پرتال دانش‌آموز و والدین.
- **توضیح حساب دمو والدین:** داده‌محور از `StudentGuardian.Relationship` (بدون Hardcode).
- **مسیریابی پرتال دانش‌آموز:** `/StudentPortal` → redirect به `/StudentPortal/Dashboard`.
- **همگام‌سازی تقویم جلسات مجازی رهاشده:** پایان خودکار → لغو رویداد تقویم (خروج از «رویدادهای آینده»).
- **صفحه‌بندی مالی:** partial مشترک `_Pager` (قبلی/بعدی/شماره صفحه + اندازه صفحه).
- **ماتریس کیفیت:** `Documentation/Quality/Product-Stabilization-Audit.md` (۷ مورد Verified + وضعیت صادقانهٔ بقیه).
- **تست‌ها:** ۲۰۶ سبز (۴ تست جدید nullable GPA/rank).

## [0.8.1] — ۱۴۰۵/۰۹/۲۷
### فاز ۳.۲.۱ — دسترس‌پذیری پرتال‌ها و تأیید کارکردی (Phase 3.2.1)
- **رفع خطای DI پرتال‌ها:** `DevelopmentController` از `UserManager<IdentityUser>`/`SignInManager<IdentityUser>` (ثبت‌نشده) استفاده می‌کرد → اصلاح به `ApplicationUser` مطابق معماری موجود (`AddIdentity<ApplicationUser, IdentityRole<Guid>>`). بدون ثبت Identity موازی.
- **رفع خطای view:** اکشن `Index` صفحهٔ `DemoAccounts` را صریحاً رندر می‌کند (`View("DemoAccounts")`).
- **تکمیل صفحهٔ حساب‌های نمایشی:** چهار کارت مجزا (آواتار نقش، نام نمایشی، نقش، مدرسه، کلاس، توضیح امکانات، مقصد ورود، دکمهٔ ورود)؛ ورود آزمایشی کنترل‌شده + نوار «بازگشت به حساب‌های نمایشی» در هر پرتال (فقط Development).
- **هدایت به داشبورد اختصاصی:** ورود نمایشی و ورود عادی هر نقش مستقیماً به پرتال خودش می‌رسد (معلم → `/TeacherPortal`).
- **یکپارچگی دادهٔ نمایشی:** حساب والد نمایشی به `parent08` (علی چمرانی — ولیِ واقعی دانش‌آموز `student01`) تغییر یافت تا داستان نمایشی سازگار باشد (کلاس/درس/تکلیف/نمره مشترک) — بدون جعل نقش یا تغییر داده.
- **تکمیل تاریخ شمسی:** مهلت/زمان تحویل در `/Homework`، پنل دانش‌آموز و رویدادهای والد از `PersianDateHelper.ToJalaliDateTimeString` (مبنای UTC + منطقهٔ زمانی مدرسه) — رفع نمایش میلادی.
- **آزمون سبک §6:** ۸/۸ گام (باز شدن DemoAccounts، ورود/داشبورد هر سه نقش، بازگشت به مدیر) — `artifacts/phase321_smoke.md`.

## [0.8.0] — ۱۴۰۵/۰۹/۲۷
### فاز ۳.۲ — پرتال‌های حرفه‌ای نقش‌محور و تجربه یادگیری (Phase 3.2)
- **رفع ریشه‌ای زمان:** ستون‌های `*Utc` اکنون UTC واقعی‌اند (`PersianDateHelper.LocalToUtc/UtcToLocal` + `DefaultTimeZoneId` قابل تنظیم از `School:TimeZoneId`)؛ اختلاف ۳:۳۰ بین Sessions/تقویم/پرونده رفع شد (راستی‌آزمایی DB: Diff=0). مایگریشن `AddPhase32Portals` ردیف‌های موجود را با اختلاف مستند ۲۱۰ دقیقه نرمال‌سازی کرد.
- **رفع ریشه‌ای تقویم:** باگ `DistinctBy` که تکالیف مستقل هم‌عنوان/هم‌زمان را ادغام می‌کرد → تفکیک بر اساس `(Id, StartUtc)`.
- **پرتال دانش‌آموز:** کلاس‌های من (کارت درس)، صفحهٔ اختصاصی درس (۷ تب)، تحویل چندفایل، هویت شاد + Bottom Navigation موبایل.
- **پرتال معلم:** داشبورد Timeline، صفحهٔ کلاس، میز تصحیح سه‌ستونه، دفتر نمرات دیجیتال با وزن‌دهی قابل تنظیم (`GradebookConfig`)، حضور و غیاب سریع با تصویر، مدیریت جلسات والدین.
- **پرتال والدین:** حضور امروز، نمودار روند، بازخوردها، **گردش کار کامل جلسهٔ والد–معلم** (`ParentMeetingRequest` با ۷ وضعیت + رویداد تقویم دوطرفه).
- **کلاس مجازی:** شمارش معکوس، گیت ورود، پایان خودکار جلسات رهاشده، تاریخ شمسی/مدت/شرکت‌کنندگان.
- **تقویم نقش‌محور:** فیلتر دسته‌بندی بر اساس نقش (`CategoryVisibleForRole`).
- **ابزار Development:** `/Development/DemoAccounts` — ورود آزمایشی کنترل‌شده به حساب‌های نمایشی (فقط Dev، بدون Backdoor).
- **PDF:** تصویر دانش‌آموز در سند پرونده.
- **تست‌ها:** ۲۰۲/۲۰۲ سبز؛ `artifacts/phase32_smoke.md` (سناریوی پذیرش §11 — ۱۰ گام، همه PASS).

## [0.7.0] — ۱۴۰۵/۰۹/۲۷
### فاز ۳.۱ — تکمیل محصول: Student 360 و اسناد رسمی (Phase 3.1)
- **فرم دانش‌آموز بازنویسی:** هشت بخش (فردی+تصویر، هویتی، تماس، والدین، اضطراری، ثبت‌نام، مدارک، تکمیلی)؛ ویجت تصویر با Drag&Drop/Crop/چرخش/پیش‌نمایش/حذف با تأیید (`photo-widget.js` + `IImageService`)؛ Enumهای فارسی؛ وابستگی سال→پایه→کلاس.
- **Student 360 واقعی:** `/Students/Details/{id}` با هدر (تصویر، درصد تکمیل، عملیات سریع PDF/چاپ)، کارت‌های آماری و ۱۳ تب با Lazy Loading (`/Students/TabContent/{id}/{tab}`) — دادهٔ واقعی هر زیرسیستم.
- **PDFهای جدید:** خلاصهٔ پرونده، فرم ثبت‌نام، گواهی اشتغال به تحصیل، گزارش حضور و غیاب (بازهٔ شمسی)، فهرست دانش‌آموزان کلاس؛ کاتالوگ `/Reports` با انتخابگر؛ اتصال دکمه‌ها به پرونده؛ Print CSS.
- **تأیید محتوای PDF:** آزمون PdfPig — شکل حروف (Presentation Forms) + صفحه‌بندی چندصفحه‌ای + ارقام پانوشت. محدودیت استخراج RTL (ترتیب بصری) مستند شد.
- **تقویم:** رفع ریشه‌ای خالی بودن برای کادر (`CalendarRules.IsStaffRole`)؛ نمای هفتگی؛ لینک رویداد به ماژول اصلی.
- **کلاس مجازی:** الزام معلم/درس؛ کنترل تداخل جلسات؛ پایان خودکار جلسات رهاشده؛ تاریخ شمسی/مدت/شرکت‌کنندگان.
- **پنل‌ها:** داشبورد معلم (`/Portal/Dashboard`)؛ نمرات+ورود مجازی در پنل دانش‌آموز؛ تکالیف/رویدادها/اطلاعیه‌ها در پنل والدین.
- **تست‌ها:** ۱۹۸/۱۹۸ سبز؛ `artifacts/phase31_smoke.md` (سناریوهای پذیرش از مرورگر).

## [0.6.0] — 1405-09-27
### فاز ۳ — بلوغ محصول و توسعه خدمات آموزشی (Phase 3.1–3.10)
- **موجودیت‌های Phase 3 (Migration `AddPhase3ProductMaturity`):** `DocumentType`/`Document` (مدارک با کنترل دسترسی، تأیید/رد، نسخه‌ها، SHA-256)، `Homework`/`HomeworkSubmission`/`HomeworkSubmissionLog` (تکالیف + تاریخچهٔ تغییر نمره/بازخورد)، `LearningContent`، `VirtualClassServer`/`VirtualClassSession`/`VirtualClassAttendance`، `SchoolCalendarEvent` (ایندکس یکتای `(Source,SourceId)` برای Dedupe خودکار)، `StudentCardToken` (QR توکنی)، `StudentEnrollment` (تاریخچهٔ ثبت‌نام). گسترش `School` (پروفایل جامع)، `Student` (هویتی/تماس/اضطراری)، `StudentGuardian` (مجوز تحویل/دسترسی/اولویت)، `StaffMember` (پرونده پرسنلی)، `AppMessage` (۱۰ نوع اعلان جدید).
- **زیرسیستم تصویر/فایل مشترک:** `IFileStorage`/`LocalFileStorage` (ذخیره خارج از wwwroot، نام تصادفی، path-traversal مسدود) + `IImageService`/ImageSharp (نوع واقعی با magic bytes، Thumbnail، حذف Metadata، محدودیت حجم/ابعاد) + `ISecretProtector` (DataProtection برای اسرار BBB). رفع قفل فایل در `SaveAsync` (هش افزایشی حین نوشتن).
- **Student 360:** `/Students/Profile/{id}` — درصد تکمیل پرونده (`ProfileCompleteness`)، والدین، سوابق ثبت‌نام، نمرات، حضور، مدارک، لینک‌های PDF.
- **ماژول تکالیف:** چرخهٔ کامل Draft→Published→Closed→Archived با گارد `HomeworkRules`؛ تصحیح سریع؛ انتشار نتایج (نمره پیش‌نویس تا انتشار)؛ درخواست اصلاح؛ تحویل دانش‌آموز (پیش‌نویس/پیوست/ارسال مجدد/دیرهنگات)؛ اعلان‌های خودکار.
- **کلاس مجازی:** `IVirtualClassProvider` + `BigBlueButtonProvider` (مطابق مستندات API — **اتصال واقعی آزمون نشده**) + `MockVirtualClassProvider` (توسعه)؛ چرخهٔ ورود کنترل‌شده: ورود دانش‌آموز فقط پس از تأیید حضور واقعی معلم (`WaitingForTeacher`→`Live`)؛ idempotency در ایجاد Meeting؛ ثبت حضور (کلیک≠حضور)؛ Polling سبک.
- **تقویم شمسی:** `/SchoolCalendar` (ماهانه ۶×۷ از شنبه، روزانه، فهرست)؛ منعکس‌سازی خودکار مهلت تکالیف و جلسات مجازی (`ICalendarSyncService`)؛ تکرار (`CalendarRules`)؛ فیلتر مخاطب.
- **چاپ/PDF فارسی:** QuestPDF (Community) + Vazirmatn TTF Embed — `IPdfReportService` با سربرگ/لوگو/تاریخ شمسی/شماره صفحه؛ پروندهٔ کامل، کارنامه، برنامهٔ هفتگی (افقی)، کارت دانش‌آموزی با QR (توکن تصادفی بدون اطلاعات شخصی). سند واقعی — نه تصویر صفحهٔ وب.
- **پنل‌ها:** داشبورد دانش‌آموز (برنامهٔ امروز، کلاس فعلی/بعدی، تکالیف، اطلاعیه‌ها)؛ تکالیف/مجازی/تقویم/گزارش در پنل معلم؛ پنل والدین موجود (کنترل فرزند معتبر).
- **منوی نقش‌محور:** گروه‌های «تکالیف و ارزشیابی»، «آموزش مجازی»، «تقویم و رویدادها»، «گزارش‌ها و چاپ» و گروه «مدیریت فنی» (Benchmark/خطاها فقط برای مجاز).
- **۹ مجوز جدید** + به‌روزرسانی نگاشت نقش→مجوز.
- **تست‌ها:** ۱۲ سناریوی E2E واقعی (`artifacts/phase3_smoke.md` — همه سبز)؛ ۱۴ تست unit جدید (قواعد تکلیف/تقویم/مدارک/تکمیل پرونده/تصویر/PDF)؛ **۱۹۶ تست سبک سبز در ۷۵۰ms**؛ تست‌های سنگین موتور با `Category=Engine` از اجرای عادی خارج شدند (قید منابع).
- **مستندات:** `Documentation/ProductMaturity/` (۱۴ سند).

## [0.5.0] — 1405-09-26
### فاز ۲.۱ — پایدارسازی، اعتبارسنجی و آزمون فشار (بازخورد ارزیاب مستقل)
- **رفع 404 جزئیات عملیات بازبرنامه‌ریزی:** لینک‌های تاریخچهٔ `/Emergency` به‌صورت مسیر (`/Emergency/RunDetails/{id}`) بودند ولی اکشن فقط `runId` کوئری را bind می‌کرد → الگوی دوگانهٔ `[HttpGet("Emergency/RunDetails")]` + `[HttpGet("Emergency/RunDetails/{runId:guid}")]`. همهٔ لینک‌های تاریخچه با E2E بررسی شد (path-form: 200).
- **رفع خرابی Encoding متن فارسی رخدادهای اضطراری:** علت اصلی = اسکریپت‌های آزمون PS بدون BOM (متن فارسی با پارس CP1252 خراب و دوبار‌کدگذاری‌شده ذخیره می‌شد). ۷ رکورد `SchoolEvents` خراب بود. پس از پشتیبان (`SchoolEvents_Bak_PhaseFix`) با **اثبات round-trip کامل** (CP1252→UTF-8 و بازتولید دقیق رشتهٔ خراب) ترمیم شد: ۷ اصلاح‌شده + راستی‌آزمایی بازخوانی، ۲ رکورد سالم بدون تغییر، ۰ رکورد نامطمئن ( skippedUnproven=0 ). اسکریپت: `artifacts/fix_event_encoding.ps1`.
- **اصلاح شبیه‌ساز What-If:** فرم همیشه ساعات همهٔ دروس را POST می‌کند؛ شمارش خام کلیدها سبب مثبت کاذب («۸ درس متفاوت») می‌شد. اکنون تشخیص تغییر با **مقایسهٔ مقدار اولیه و جدید** است و برای هر تغییر واقعی، مقدار قبلی/جدید/تأثیر نمایش داده می‌شود؛ ورودی بدون تغییر ⇒ «صفر تغییر».
- **تفکیک وضعیت‌های Solver:** `SolveFailureStage` (InputValidation / Precheck / Solver) افزوده شد. کسری ظرفیت قطعی در **Precheck** ⇒ نتیجهٔ کسب‌وکاری `Infeasible` بدون اجرای solver (ثبت جدا از وضعیت واقعی solver). `NumVariables`/`NumConstraints` و `PrecheckIssuesFa` در جواب موتور ثبت می‌شوند؛ علت شکست برنامه در `TimetablePlanningService` بر حسب مرحله تفکیک شد.
- **باگ رمزگذاری H10 (کشف اساسی):** رمزگذاری قبلی `kSpan·g ≥ before+after−1` **بیش‌محدودکننده** بود — حالت (درس قبل ≥۲، خالی بعد = ۰) یعنی زنگ‌های خالی انتهای روز را ناممکن می‌کرد؛ نتیجه: مسئلهٔ مدرسه با سیاست «ممنوعیت زنگ خالی میانی» سخت، غیرقابل‌حل اثبات می‌شد (اثبات solver در ۱.۵–۲ ثانیه؛ در حالی که داده سالم بود). اصلاح به اندیکاتورهای دودویی دقیق (a⟸B≥1، b⟸A≥1، g=a∧b، at≥g) + آزمون رگرسیون `NoIntermediateGaps_AllowsBlockNotTouchingDayEdge`. نتیجه: مسئله حل‌شدنی شد (اولین جواب ۱.۳ ثانیه، ۴۲ جواب) با **صفر شکاف میانی دانش‌آموز**.
- **تولید مجدد سه برنامه (پیش‌نویس — برنامهٔ فعلی حفظ شد):** سه برنامهٔ A/B/C با سیاست‌های فعلی (NoIntermediateGaps سخت، BalancedDaily، NoSinglePeriodDays، صلاحیت/دسترس‌پذیری معلم، جلوگیری از تداخل منبع): هر سه `Generated` با ۱۵۶ زنگ، `StudentIdleGaps=0`، بدون پوشش=۰، تعارض=۰. KPI با هارنس مستقل (`tools/SchoolYar.KpiHarness`) محاسبه و مقایسه شد.
- **داشبورد آزمایش موتور `/Planning/Benchmark`:** انتخاب مدرسهٔ مصنوعی کوچک/متوسط/بزرگ، سناریوی قابل‌حل/غیرقابل‌حل، محدودیت زمانی/Worker/Seed، اجرا/توقف، نمودار زندهٔ CPU و RAM و Objective/Best Bound، تاریخچه + مقایسهٔ دو اجرا، خروجی JSON و Excel. کاملاً مستقل از دادهٔ عملیاتی (بدون هیچ تماس با دیتابیس؛ تاریخچه در `App_Data/benchmark_history.json`).
- **بازگشت خودکار پس از پایان اعتبار:** `ExpiredEmergencyRunWatcher` هر ۳۰ ثانیه `ProcessExpiredRunsAsync` را اجرا می‌کند (قبلاً فقط در startup یا هنگام ساخت ران جدید — یعنی «خودکار» واقعی نبود).
- **مدیریت نسخه واقعی و خودکار:** `Version=0.5.0` + هدف MSBuild `GenerateBuildInfo` که در هر build فایل `BuildInfo.g.cs` را با Git commit، شمارهٔ Build (تعداد کامیت‌ها) و تاریخ Build تولید می‌کند؛ فوتر سایت هر سه را نمایش می‌دهد.
- **آزمون مقیاس‌پذیری (یافتهٔ صادقانه):** مسئلهٔ متوسط (۶۰۰ دانش‌آموز/۲۴ کلاس/۴۰ معلم/۱۵ درس) با مدل فعلی در ۶۰ ثانیه/۴ worker و ۱۸۰ ثانیه/۸ worker جواب اولیه نیافت (وضعیت `Unknown`؛ ۲۸۹٬۱۵۲ متغیر، ۸۱۳٬۰۵۴ محدودیت، اوج حافظهٔ پروسه ≈۵.۶GB) — گلوگاه: انفجار متغیرهای `y[c,s,t,slot]`. مسئلهٔ غیرقابل‌حل: `Infeasible` از Precheck در ۰.۰۱ ثانیه. محدودیت شناخته‌شدهٔ مدل — بهینه‌سازی مدل (حذف y) به‌عنوان کار بعدی مستند شد.
- **رفع رمزگذاری S11 (توازن روزانه) — کشف آزمون سناریو:** جریمهٔ نرم «انحراف از توزیع متعادل» عملاً قید **سخت** «هر روز ≥ floorAvg زنگ» می‌ساخت: رمزگذاری `dev − daySum ≤ −floorAvg` با `dev ≥ 0` معادل `daySum ≥ floorAvg` است (برخلاف توضیح کد که انحراف دوطرفهٔ نرم را گفته بود). روزهای کم‌زنگ (مثلاً بازبرنامه‌ریزی با زنگ‌های قفل‌شده) را ناممکن می‌کرد. اصلاح به شکل درست `daySum + dev ≥ floorAvg` (انحراف دوطرفهٔ نرم). این ایراد در حالت اضطراری پنهان بود چون سیاست مدرسه اعمال نمی‌شد (بند بعد).
- **اعمال سیاست مدرسه در بازبرنامه‌ریزی اضطراری:** `BuildEmergencyProblemAsync` فراخوانی `ApplyPolicyAsync` را نداشت — سناریوهای اضطراری بی‌سروصدا با سیاست پیش‌فرض Permissive (نه سیاست پیکربندی‌شدهٔ مدرسه: توازن روزانه، منع روز تک‌زنگ، زنگ‌های تفریح، کران زنگ روزانه) حل می‌شدند. اصلاح شد؛ `NoIntermediateGaps` همچنان عمداً به جریمهٔ نرم تنزل می‌یابد (حفظ امکان‌پذیری در کنار قفل‌ها).
- **رفع 500 صفحهٔ بنچمارک:** `View("Planning/Benchmark")` نسبت به نام کنترلر resolve می‌شد (`Views/Benchmark/Planning/...`) → ویو به محل متعارف `Views/Benchmark/Index.cshtml` منتقل شد و اکشن به `View()` متعارف برگشت. صفحهٔ `/Planning/Benchmark` اکنون 200 با نمودارهای Chart.js.
- **تست‌ها:** ۲۰۷ سبز (۲۰۶ + آزمون رگرسیون جدید H10).

## [0.4.1] — 1405-09-26
### رفع ایرادهای اعلامی مشتری (فاز ۳ — سخت‌سازی)
- **باگ تاریخ شمسی در فرم حضور و غیاب (`784-07-03`):** ریشه در کلاینت بود — کتابخانهٔ datepicker مقدار شمسی input را با `initialValueType` پیش‌فرض `gregorian` پارس کرده و بازنویسی می‌کرد (۱۴۰۵ − ۶۲۱ ≈ ۷۸۴). اصلاح init سراسری در `site.js` (`initialValueType: 'persian'`، `persianDigit: false`) + سخت‌سازی سراسری سمت سرور:
  - `PersianDateHelper.NormalizeDigits` (ارقام فارسی/عربی → ASCII)، بازهٔ سال شمسی به ۱۳۰۰–۱۵۰۰، `TryParseGregorianIsoDay` (فقط ISO با سال ۱۹۰۰–۲۱۰۰ میلادی) و `TryResolveCalendarDay` (خالی=امروز، نامعتبر=خطای صریح)
  - حذف fallback خطرناک `DateTime.TryParse` از `AttendanceController`، `ExpensesController`، `FinanceController`، `GradingController` و `StudentsController` (رشتهٔ شمسی به‌عنوان سال میلادی پذیرفته می‌شد!)
- **باگ ۵۰۰ ثبت حضور (کشف‌شده توسط E2E):** کوئری `AttendanceRules.IsUnexcusedAbsent(a.Status)` در `Save` به SQL ترجمه نمی‌شد → شرط `Status == Absent` inline شد.
- **باگ ۲۶۰۱ (کلید تکراری Messages) و گم‌شدن لاگ خطا:**
  - `HttpCurrentUser` پرنسیپال را در سازنده capture می‌کرد؛ اگر پیش از middleware احراز هویت ساخته می‌شد فیلتر سراسری مدرسه بی‌اثر می‌fall → خواندن پرنسیپال در هر دسترسی
  - `MessageService.SendAsync` ایدمپوتن شد: بررسی وجود با `IgnoreQueryFilters` + catch نقض یکتایی (رقابت/tracker باقی‌مانده)
  - `ErrorLogService.RecordAsync` تغییرات معلق tracker را قبل از ثبت خطا detach می‌کند (دیگر لاگ خطا همراه insert ناموفق rollback نمی‌شود)
- **تکرار لینک رستری در پنل معلم:** `.Distinct()` روی موجودیت‌های EF بدون tracking (تساوی مرجعی) → تجمیع سمت سرور با `GroupBy(s => s.Classroom.Id)`؛ عنوان «فهرست دانش‌آموزان» + نمایش درس‌های هر کلاس؛ `Roster` به `[HasPermission(schedule.view)]` مجهز شد + فیلتر هم‌مدرسه/فعال و حذف دانش‌آموزان غیرفعال از رستری.
- **داشبورد:** سه‌وضعیت حضور امروز (ثبت‌نشده/ثبت‌ناقص/ثبت‌کامل) با مبنای محاسبه (پوشش دانش‌آموزان و کلاس‌های فعال)؛ عملکرد آموزشی به پنجرهٔ سال تحصیلی جاری فیلتر شد + نمایش مبنای محاسبه؛ اعلان‌های تکراری حذف/ادغام شدند (اقساط فقط در اقدامات؛ سیگنال غیبت ≥۵ در همان اقدام ادغام)؛ «دستیار هوشمند مدیر» → **«هشدارهای هوشمند»** (قاعده‌محور، نه AI).
- **دادهٔ دمو واقع‌گرایانه + محیط ایزوله (فقط additive — بدون حذف داده):**
  - پروفایل `Seeding:Profile=Realistic`: ساعات هفتگی واقعی دروس (ریاضی/فارسی ۵، علوم/انگلیسی ۴، عربی ۳، قرآن/ورزش ۲، هنر ۱)، معلمان `teacher3…teacher6`، شبکهٔ هفتگی شنبه–پنجشنبه (**بدون جمعه**) بر مبنای ساعات هفتگی با زنگ‌های آزاد و تخصیص معلم بدون تداخل (متخصصین درس در اولویت)
  - محیط E2E ایزوله: دیتابیس `SchoolYar_E2E` روی پورت ۵۰۰۸ (جدا از `SchoolYar_Dev`) + پروژهٔ `phase3` در Playwright با `E2E_BASE_URL`
- **ممیزی داده (read-only):** در `SchoolYar_Dev` هیچ رکورد حضور/هزینه/آزمون با سال غیرممکن یافت نشد (۲۷۰ رکورد حضور، همهٔ ۲۰۲۶) — نیازی به ترمیم داده نیست.
- **تست‌ها:** ۳۴ تست جدید تاریخ (ارقام فارسی/عربی، مرزهای سال، کبیسه، رد سال ۷۸۴، `TryResolveCalendarDay`؛ مجموع **۱۳۶ تست سبز**) + **۷ سناریوی E2E واقعی سبز** (تاریخ، ثبت غیبت→گزارش→داشبورد، پنل معلم+گارد دسترسی، برنامه هفتگی، کارنامه، پرداخت).
## [0.4.0] — 1405-09-25
### افزود
- **فاز ۳ (گام ۱) — برنامه هفتگی و مدیریت دروس**:
  - موجودیت‌های `Subject` (درس) و `ScheduleSlot` (زنگ برنامه: کلاس+درس+آموزش‌دهنده+روز+زنگ) + قواعد خالص `TimetableRules` (اعتبار زنگ/روز، تداخل کلاس و تداخل آموزش‌دهنده، گروه‌بندی هفتگی)
  - Migration `AddPhase3Timetable` + EF config (`TimetableConfigurations`) + ایندکس‌های جستجو
  - مجوزهای جدید `schedule.view` / `schedule.manage` نگاشت‌شده به SchoolAdmin/Principal/DeputyEducation (manage) و Teacher (view)
  - `SubjectsController` + `SchedulesController` (شبکه هفتگی هر کلاس؛ افزودن/ویرایش/حذف زنگ با کنترل تداخل کلاس و آموزش‌دهنده)
  - نماهای RTL: فهرست/فرم دروس + شبکه هفتگی (زنگ×روز با ارقام فارسی) + فرم زنگ
  - آیتم منوی «برنامه‌ریزی آموزشی» (برنامه هفتگی + دروس) در `_Layout`
  - ۱۶ تست واحد جدید `TimetableRules` (مجموع **۹۱ تست سبز**) + smoke واقعی (ورود، ایجاد درس، رندر شبکه هفتگی)
  - **پنل معلم (گام ۲)**: `PortalController` + نمای «پنل من» (برنامه هفتگی تدریس از لینک `StaffMember.UserId`) + آیتم منو
  - **Seed افزایشی برنامه هفتگی**: دروس + شبکه هفتگی هر کلاس با تخصیص معلم بدون تداخل (دمو واقعی) + smoke (grid پر + پنل معلم)
  - **لینک کاربران پنل‌ها (گام ۳)**: `Guardian.UserId` + `Student.UserId` + Migration `AddPortalUserLinks` + Seed حساب‌های `parent01…`/`student01…` با نقش‌های Parent/StudentRole
  - **پنل والدین (گام ۳)**: `ParentPortalController` + «فرزندان من» + صفحه فرزند (تجمیع نمرات/حضور/اقساط معوق/برنامه هفتگی از ماژول‌های ارزشیابی/حضور/مالی/برنامه) + منوی نقش‌محور برای Parent + smoke واقعی
  - **پنل دانش‌آموز + هوشمندی (گام ۴)**: پنل دانش‌آموز (نمرات/حضور/برنامه هفتگی)؛ ورود نقش‌محور (والد→`/ParentPortal`، دانش‌آموز→`/StudentPortal`)؛ اعلان غیبت بدون توجیه به والدین لینک‌شده؛ رستری کلاس معلم با معدل؛ `PortalRules` خالص + تست‌ها؛ کنترل دسترسی (دانش‌آموز غیرلینک‌شده → ۴۰۴). تست: **۹۵ سبز**
  - **مجوزهای برنامه هفتگی تکمیل شد**: `schedule.view/manage` برای `DeputyEducation` افزوده شد + تست ساختار نگاشت نقش→مجوز (`PermissionsTests`؛ مجموع **۱۰۲ تست سبز**).
  - **نسخه‌گذاری و یادداشت انتشار**: نسخه پروژه `0.1.0`→`0.4.0` + فایل `RELEASE-NOTES.md` (customer-facing).
  - **KPI drill-down داشبورد**: کارت‌های شاخص (دانش‌آموز/حضور/غیبت/مطالبات) به‌عنوان لینک به ماژول مربوطه + hover؛ smoke واقعی (۴ لینک drill-down رندر شد).
## [0.3.0] — 1405-09-24
### افزود
- **فاز ۲-B (گام ۱) — کارنامه دانش‌آموز**:
  - قواعد خالص `ReportCardRules` در Domain: تجمیع نمرات به تفکیک درس، معدل درس (از ۲۰)، معدل کل، رتبه در کلاس (رتبه‌بندی استاندارد) و قبولی/توصیف — با ورودی‌های خالص `ScoreEntry`/`SubjectReport` و قابل تست بدون EF
  - `ReportCardsController`: فهرست انتخاب دانش‌آموز (با فیلتر سال تحصیلی) + کارنامه قابل چاپ هر دانش‌آموز
  - نمای کارنامه RTL فارسی با سربرگ مدرسه، مشخصات دانش‌آموز، جدول دروس (معدل/توصیف/قبولی)، معدل کل، رتبه و وضعیت کل + دکمه چاپ و CSS چاپ (`@media print`)
  - Seed ارزشیابی **افزایشی**: هر کلاس تا ۵ درس (برای کارنامه واقعی) — بدون نیاز به Migration
  - مشاهده کارنامه با مجوز موجود `grading.view` (بدون مجوز/هاش جدید)
  - ۱۷ تست واحد جدید `ReportCardRules` (مجموع **۷۵ تست سبز**)
- **فاز ۲-B (گام ۲) — تکمیل CRUD فرم‌ها**:
  - کاربران: فرم **ایجاد** (نام کاربری/نقش/رمز موقت با تولید خودکار و نمایش یک‌بار) و **ویرایش** (نام/ایمیل/تلفن/کد ملی/وضعیت فعال) با اعتبارسنجی یکتایی نام کاربری و محافظت در برابر غیرفعال‌سازی حساب خود
  - کارکنان: اکشن **ویرایش** (GET Form + POST) با کلید فعال/غیرفعال
  - کلاس‌ها: **فرم ایجاد (GET)** + **ویرایش** با گزینه‌های سال تحصیلی و آموزش‌دهنده مسئول — ایجاد کلاس اکنون از UI در دسترس است (قبلاً فقط POST بود و فرم نداشت)
  - سال‌های تحصیلی: اکشن **ویرایش** با کنترل یکتایی سال شروع و حفظ قاعده «تنها سال فعال»
  - الگوی مشترک create/edit در فرم‌ها (اکشن شرطی + فیلد مخفی Id) و افزودن دکمه‌های ایجاد/ویرایش به نمایه‌ها
  - بلوک پیام `Warning` به `_Layout` اضافه شد (نمایش یک‌بار رمز موقت)
- **فونت و ارقام فارسی (سراسری)**:
  - فونت «وزیرمتن» به‌عنوان فونت سراسری اعمال شد؛ متغیرهای `--bs-font-sans-serif` و `--bs-body-font-family` در `site.css` روی وزیرمتن تنظیم شدند تا `body` و اجزای Bootstrap (با specificity بالاتر) هم فونت فارسی بگیرند
  - اسکریپت سراسری `wwwroot/js/persian-digits.js`: تبدیل ارقام لاتین `0-9` به فارسی `۰-۹` **فقط در متن نمایشی**؛ مقدار فیلدهای فرم (`value`)، `textarea`، محتوای اسکریپت/استایل و المان‌های `data-no-convert` دست‌نخورده می‌مانند تا سرور ارقام لاتین را دریافت کند
  - پوشش محتوای پویا (فیلترها، AJAX) با `MutationObserver` و امکان استثنا با ویژگی `data-no-convert`
  - نمودار Chart.js: فونت وزیرمتن + ارقام فارسی در محور Y، tooltip و برچسب‌ها، با re-render پس از `document.fonts.ready`
  - تأیید end-to-end: صفر رقم لاتین در متن مرئی داشبورد و دانش‌آموزان، بارگذاری و اعمال فونت وزیرمتن (`document.fonts.check`)، ۷۵ تست سبز و build بدون خطا

## [0.2.0] — 1405-09-24
### افزود
- **فاز ۲-A — عملیات روزانه**:
  - حضور و غیاب: ثبت/ویرایش حضور کلاسی با ۴ وضعیت (حاضر/تأخیر/غایب/مرخصی)، ایندکس یکتای دانش‌آموز+روز، گزارش دوره‌ای با آمار و Excel، اعلان غیبت به مدیران
  - شهریه و مالی: صورت‌حساب، تقسیم خودکار اقساط، ثبت پرداخت با **تخصیص اتمیک** (تسویه اقساط به ترتیب)، محاسبه معوق و وضعیت، نمایه مالی با KPI
  - هزینه‌ها: ثبت هزینه با گردش کار تأیید (در انتظار تأیید ← تأیید/رد ← پرداخت) و ماشین حالت
  - ارزشیابی: آزمون (انواع مختلف) + ثبت نمره با اعتبارسنجی، کارنامه درصدی و توصیفی
- **داشبورد فرماندهی**: KPI عملیاتی (حضور امروز، مطالبات مالی، عملکرد درسی) + نمودار میله‌ای حضور هفتگی (Chart.js) + هشدارهای هوشمند + اقدامات در انتظار + میان‌بُرهای سریع
- **قواعد تجاری خالص در Domain** (قابل تست بدون EF/HTTP): `AttendanceRules`، `FinanceRules`، `GradingRules` + ماشین حالت `Expense.CanTransition`
- **مجوزهای جدید**: `attendance.view/manage`، `grading.view/manage`، `finance.view/manage`، `expense.approve` نگاشت‌شده به ۸ نقش
- **۷ جدول جدید** + Migration `AddPhase2AOperations` (ایندکس یکتا، دقت اعشاری، RowVersion، رفتار حذف FK)
- **Seed دمو**: ۱۲ روز حضور، صورت‌حساب+اقساط+پرداخت جزئی برای دانش‌آموزان فعال، ۵ هزینه (شامل در انتظار تأیید)، آزمون+نمره با میانگین متنوع
- **۲۵ تست واحد جدید** (مجموع ۵۸ سبز) برای قواعد حضور/مالی/ارزشیابی و ماشین حالت هزینه
- `PersianDateHelper`: `DayOfWeekFa` و `TodayInTimeZone` (روز تقویمی محلی مدرسه)

### اصلاح
- Seed `RolePermissions` از «رد شدن اگر جدول داده دارد» به **افزایشی** تغییر کرد (فقط درج نگاشت‌های نقش→مجوز مفقود) تا مجوزهای فازهای بعد در پایگاه‌داده‌های موجود هم اعمال شوند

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