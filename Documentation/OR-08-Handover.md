# OR-08.1 + OR-08.2 — گزارش انتقال کار نظام مشاوره (Handover)

> **به‌روزرسانی OR-08.2 (۱۴۰۵/۱۰/۰۵):** زیرفاز **OR-08.2.1** تکمیل شد — Commit `a466d81` — نسخه `0.12.43`.
>
> ## ✅ OR-08.2.1 — انجام‌شده (Commit `a466d81`)
> - مدل: `CounselingReferral`, `CounselingCase`, `CounselingSession`, `CounselingRecommendation` + enumها (Domain `CounselingEntities.cs`). Migration `20261224203621_AddCounselingModule` روی **Test** (Dev دست‌نخورده).
> - `CounselorController` (`/Counselor` پنل با کارت آماری + `Referrals`, `ReferralDetails`, `AcceptReferral`, `ReturnReferral`, `CreateCase`, `CaseDetails` تب‌بندی, `UpdateCase`).
> - `CounselingController` (`/Counseling`, `/Counseling/Create` با اعتبارسنجی دامنهٔ نقش — Forbid خارج از حوزه).
> - `CounselingAdminController` (`/CounselingAdmin`, `/Details/{id}`, `Assign`, `Reject` با دلیل).
> - منوها در `_Layout`؛ `counselor1` در `DemoAccounts` (Test/Dev).
> - **آزمون عملیاتی روی Test (curl) — همه سبز:**
>   - `/Counselor` → **200** با پنل/کارت‌ها (رفع ۴۰۴)؛ schooladmin → AccessDenied.
>   - معلم ارجاع ثبت کرد → `CR-0001`, status=New, requester=Teacher.
>   - مدیر تخصیص داد → Assigned, counselor=counselor1 StaffId.
>   - مشاور پذیرفت → AcceptedByCounselor (7)؛ `CreateCase` → پروندهٔ `CN-0001`, referralStatus=CaseOpened (4).
>   - تلاش تکراری `CreateCase` → مسدود (تعداد پرونده=1)؛ `CaseDetails` باز شد.
>   - schooladmin/teacher روی `/Counselor/CaseDetails` → AccessDenied.
>   - **دادهٔ آزمایشی حفظ شد:** ارجاع `17a33c41-3570-4eb7-9765-fea65cea8ed6` (CR-0001), پرونده `163942b6-da0b-4db1-bd92-126f5b6644c4` (CN-0001).
>
> ## ⏳ OR-08.2 باقی‌مانده (زیرفازهای ۲ و ۳ + سناریوی پذیرش)
> - **OR-08.2.2 — TASK 04 جلسات مشاوره:** تعیین/تغییر/لغو جلسه، حضور، زمان واقعی، نتیجه، جلسه بعدی، تداخل مشاور، تقویم بدون تکرار و بدون افشای موضوع در تقویم عمومی (`CounselingSession` موجود است؛ اکشن‌های `CounselorController` ساخته نشده؛ رویداد تقویم برای جلسات مشاوره ساخته نشده).
> - **TASK 05 محرمانگی:** توصیهٔ منتشرشده (`CounselingRecommendation` موجود)记录下来 توسط مشاور/نشان داده به والد/دانش‌آموز/معلم (در پنل والد/دانش‌آموز/معلم) و تصفیهٔ یادداشت محرمانه (`PrivateNoteFa`) — پیاده نشده. ماتریس دسترسی ۵ نقش هنوز کامل مستند نشده.
> - **TASK 06 پیگیری:** اقدامات پیگیری پرونده (اختصاصی مشاوره، جدا از FollowUps عمومی) + هدف/پیشرفت/تکمیل — پیاده نشده.
> - **TASK 07 خاتمه/بازگشایی:** فیلدهای Closure روی `CounselingCase` موجود است؛ اکشن `CloseCase`/`ReopenCase` و قواعد (الزام نتیجه نهایی/دلیل/اقدامات باز) پیاده نشده.
> - **TASK 09 UX:** تکمیل صفحه‌های موجود؛ «نمای تقویم کاری مشاور» به‌صورت تقویم واقعی ساخته نشده (کارت‌ها و فهرست‌ها موجود).
> - **TASK 08 سناریوی پذیرش OR082-Counseling-Lifecycle:** فقط بخش‌های ارجاع/تخصیص/تشکیل پرونده/رد دسترسی اجرا شد (بالا)؛ مراحل جلسه/یادداشت محرمانه OR082-SECRET/توصیه OR082-PUBLIC/عنوان‌گذاری/اقدام/خاتمه/تاریخچه اجرا نشده‌اند.
> - **توجه فنی:** برای ادامه از همان الگوی `CounselorController` استفاده کنید (دامنهٔ `CounselorStaffId == MyStaffId`، `NotFound` برای دیگران، `IsCounselor()`).
> - **نکته:** `ParentPortal/Child`, `StudentPortal`, `TeacherPortal` هنوز بخش «توصیه‌های منتشرشدهٔ مشاور» را ندارند (برای TASK 05 لازم است).
> - **نکتهٔ تقویم:** `CalendarSyncService` روش همگام‌سازی جلسهٔ مشاوره ندارد و `CalendarEventCategory.Counseling` از قبل در `CalendarRules.CategoryVisibleForRole` هست.
>
> ---
>
> # OR-08.1 — گزارش انتقال کار نظام مشاوره (Handover) (سابقه)

> تاریخ: ۱۴۰۵/۱۰/۰۵ — نقطهٔ شروع: `0.12.42` — Commit `5dd01f6` — شاخه `main` — محیط: `SchoolYar_Test` روی پورت `5099`.
>
> ## ✅ انجام‌شده در این نشست — TASK 00 (Commit `5dd01f6`)
> ۱. مسیر اصلی `/` نقش‌محور شد (`DashboardController.Index` → Student→StudentPortal / Parent→ParentPortal / Teacher→TeacherPortal / Counselor→Counselor؛ PlatformAdmin بدون schoolId همچنان داشبورد پلتفرم). اثبات curl: ۳۰۲ برای ۳ نقش و ۲۰۰ برای مدیر.
> ۲. صفحهٔ فارسی «این مورد در دسترس نیست» (`Views/Shared/ResourceNotFound.cshtml`، HTTP 404، لینک بازگشت نقش‌محور) + پیام یکسان بدون افشا در `StudentPortalController.HomeworkDetails`/`SubmitHomework` (جای `NotFound("... تخصیص نیافته")`). اثبات: `/StudentPortal/Homework/82d3ac41…` → final 404 با پیام فارسی.
> ۳. `FollowUps/Index`: دلیل بازگرداندن فقط در `NeedsRevision` به‌عنوان جاری؛ در بقیه وضعیت‌ها «آخرین دلیل بازگرداندن (تاریخچه)». اثبات: OR0722-BROWSER دیگر «دلیل نیازمند اصلاح» جاری ندارد.
> ۴. تبدیل legacy: `POST /MeetingsAdmin/ConvertLegacyFollowUp` + فرم در `MeetingsAdmin/Details`؛ متن قدیمی حفظ، مسئول/مهلت صریح، نشانگر `legacy-convert:{meetingId}` در AuditLog → تبدیل تکراری مسدود، Audit. اثبات: یک اقدام ساخته شد (۱۰۹E55EB…، `OR081-مصوبه ساختاریافته`، والد، `1405/11/05 10:00`)، ۱ Audit؛ تلاش تکراری → خطا.
> ۵. PDF واقعی: تست `Or0724PdfVerificationTests` پاس (فایل‌ها در `artifacts/or0724_pdf/` — خارج از Git). عمومی = PUBLIC و بدون SECRET؛ داخلی = SECRET.
> - تست متمرکز ۴۴/۴۴ سبز؛ Build تک‌کارگری ۰ خطا؛ نسخه ۰.۱۲.۴۲؛ Git Push نشد.

> ## ⏳ OR-08.1 باقی‌مانده برای نشست بعدی (TASK 01–09 — نظام مشاوره)
> پایه‌های موجود: نقش `AppRoles.Counselor` در `Permissions.cs` (سطر ~۱۷۲) با مجوزهای پایه (StudentView, StudentSensitiveView, GuardianView, AttendanceView, DocumentView, CalendarView) — نیازی به نقش جدید نیست؛ احتمالاً مجوزهای `Counseling*` جدید لازم است.
> - **TASK 01:** تحلیل نیاز مشاور + انواع مشاوره (تحصیلی، مهارت مطالعه، هدایت تحصیلی، رفتاری، سازگاری، خانواده، حمایت روانی-اجتماعی، ارجاع بیرون) — بدون تشخیص/امتیاز ریسک خودکار.
> - **TASK 02:** میز کار مشاور، حساب آزمایشی `counselor01` فقط در Test؛ هشدار: مدیر/معلم نباید خودکار به یادداشت‌های محرمانهٔ مشاور دسترسی داشته باشد.
> - **TASK 03:** نظام درخواست/ارجاع (منابع: دانش‌آموز، والد، معلم، مدیر، مشاور) + گردش کار «جدید → بررسی → تخصیص مشاور → تعیین وقت → جلسه → پیگیری → خاتمه» + بازگشت برای تکمیل/لغو با دلیل.
> - **TASK 04:** میز کار مشاور داده‌محور (کارت‌های کلیک‌پذیر، جلسات امروز/آینده، پیگیری معوق، تقویم کاری، فیلتر سال/پایه/کلاس/وضعیت).
> - **TASK 05:** پرونده یکپارچه مشاوره (ارجاعات، جلسات، برنامه حمایتی، اهداف، اقدامات پیگیری، مستندات، پیشرفت، خاتمه، تاریخچه)؛ دسترسی به نمره/حضور فقط با مجوز و دلیل؛ تفکیک محرمانه از Timeline عمومی ۳۶۰.
> - **TASK 06:** جلسات مشاوره (حضوری/آنلاین، وقت، تداخل، حضور، زمان واقعی، فردی/خانوادگی، خلاصه، یادداشت خصوصی، توصیه‌های قابل‌اشتراک، جلسه بعدی)؛ عنوان تقویم/اعلان عمومی نباید محتوای محرمانه را افشا کند؛ در صورت امکان کلاس مجازی خصوصی.
> - **TASK 07:** امنیت (سرورساید، مدرسه/دانش‌آموز، پرونده‌های تخصیص‌یافته، پیش‌فرض عدم دسترسی، IDOR، Audit مشاهده/تغییر، عدم لاگ متن محرمانه، اشتراک صریح، PDF/چاپ) + ماتریس دسترسی پنج نقش.
> - **TASK 08:** UX هماهنگ با مدرسه‌یار (RTL، شمسی، خطای فارسی، Empty State، راهنما، گام بعدی، نسخهٔ چاپی مجاز).
> - **TASK 09:** سناریوی پذیرش `OR081` (۱۲ مرحله) روی Test.
>
> ## نکات فنی
> - `DashboardController` `/` نقش‌محور است — هر نقش به پرتال خودش می‌رود؛ هر صفحهٔ جدید «مشاور» باید در `CounselorController.Index` باشد (الان برای نقش Counselor هدایت به آن است؛ تا ساخت کنترلر، این هدایت خطای 404 می‌دهد).
> - الگوی صفحهٔ «یافت‌نشد»: `StudentPortalController.ResourceNotFoundView` / `Views/Shared/ResourceNotFound.cshtml` (Layout بر اساس نقش).
> - تبدیل legacy با نشانگر `legacy-convert:{meetingId}` در `AuditLog.SummaryFa` مسدود می‌شود — از الگوی مشابه برای «جلوگیری از تبدیل تکراری» در مشاوره استفاده کنید (بدون Migration غیرضروری).
> - تست‌های PDF: `tests/SchoolYar.Tests/Or0724PdfVerificationTests.cs` (`artifacts/or0724_pdf/`).
> - `scripts/switch-env.ps1 -TargetEnv Test` (پورت ۵۰۹۹ / `SchoolYar_Test`) و `-TargetEnv Dev` (۵۰۰۷)؛ Build تک‌کارگری نیازمند توقف Instance فعال است.
