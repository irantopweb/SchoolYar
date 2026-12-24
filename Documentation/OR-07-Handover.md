# OR-07 — گزارش انتقال کار (Handover) برای نشست بعدی

> ## OR-07.2.3 — وضعیت (۱۴۰۵/۱۰/۰۴، نسخه ۰.۱۲.۴۰، commits `2b91668` + `ae1e590`)
>
> ### ✅ تحویل‌شده در این نشست
> - **SF-A `2b91668` (TASK 01/02/03):**
>   - اعتبارسنجی زمان گذشته (سمت سرور): `PersianDateHelper.ParseSlotsCsvToUtc`/`FirstSlotUtc` (تک‌منبع مشترک؛ `FirstSlot` تکراری سه کنترلر حذف شد)؛ `ParentMeetingTimingRules.IsSlotPast`/`ValidateProposedSlotsFa`/`ValidateAcceptableSlotFa`؛ اعمال در `ParentPortal.RequestMeeting/ParentProposeTime/ConfirmMeetingTime`, `TeacherPortal.MeetingRespond (accept/propose)`, `MeetingsAdmin.Create`.
>   - فرآیند مستقل `GET/POST /MeetingsAdmin/RecordHeld` (+ ویو `MeetingsAdmin/RecordHeld.cshtml`، لینک در هدر `/MeetingsAdmin`): ثبت جلسهٔ برگزارشدهٔ گذشته با دلیل تأخیر الزامی، زمان واقعی (گذشته)، حضور فردی/کلی، صورت‌جلسه، ثبت‌کننده، تقویم، Audit.
>   - سیاست تفصیلی وضعیت: `ParentMeetingCompleteness` با `AwaitingConfirmation`, `PastNoOutcome`, `NotHeld`, `OpenActions`, `ActionsCompleted`؛ «کامل» حالا نیازمند `HasActualTiming` + `HasIndividualAttendance` (اصلاح ناسازگاری OR071-T7)؛ `Classify(m, now, actions)`؛ اعمال در `MeetingsAdmin Index/Details`, `ParentPortal/MeetingDetails`, `TeacherPortal/Meetings`.
>   - پیام‌ها/گام بعدی داده-محور: `ParentMeetingWorkflow.NextStepFa(m, now, actions)` (به‌جای پیام ثابت Completed) در `MeetingsAdmin/Details`, `ParentPortal/MeetingDetails`, `ParentPortal/Child`.
>   - تست متمرکز: **۶۴/۶۴ سبز**.
> - **SF-B `ae1e590` (TASK 04):** `MeetingMinutesReportBuilder` + `IPdfReportService`: `GET /MeetingsAdmin/MinutesPdf/{id}?internalVersion=true|false` (کادر + معلم فقط جلسات خودش) و `GET /ParentPortal/MeetingMinutesPdf/{id}` (فقط جلسات والد خودش، همیشه عمومی). تفکیک محرمانگی در خود تولید سند (`internalVersion=false` بدون `InternalNoteFa`/`ResponseNote`/ثبت‌کننده). لینک‌ها در `MeetingsAdmin/Details` و `ParentPortal/MeetingDetails`. Build 0 خطا.
>
> ### ⏳ باقی‌ماندهٔ OR-07.2.3 (نشست بعدی)
> - **TASK 05:** تبدیل مصوبات تاریخی متنی (`FollowUpActionsFa`) به `MeetingFollowUpAction` (الگو: `MeetingsAdmin`، Audit، عدم تبدیل تکراری، عدم حذف سوابق)؛ نمایش «دلیل بازگرداندن برای اصلاح» در تاریخچه نه وضعیت جاری؛ دسترسی مدیر به اصلاح نتیجه فقط با مجوز صریح + ثبت هویت/دلیل.
> - **TASK 06:** بررسی read-only تاریخ‌های تاریخی `StudentPortal/Dashboard` (مثل OR062-Acceptance → سال شمسی ۰۷۸۴ پس از تفسیر اشتباه)؛ ابزار اصلاح با Preview/Audit؛ علامت‌گذاری «نیازمند بررسی دستی»؛ **هیچ تغییری روی Dev**.
> - **TASK 07:** رفع لینک شکسته اعلان `OR063-AfterDue` (ID `82d3ac41-f19d-48e5-9d0c-3f482d9536fa` → `/StudentPortal/HomeworkDetails/...` → 404): سیاست «اعلان تاریخی حفظ شود، لینک شکسته نمایش داده نشود» برای تکالیف/آزمون‌ها/مصوبات/جلسات/کلاس‌های مجازی؛ از پاکسازی انبوه و درج شناسه فنی در عنوان پرهیز شود.
> - **TASK 08:** سناریوی پذیرش سبک روی Test (داده‌های OR0722-BROWSER/MINUTES/PUBLIC/SECRET حفظ شوند): رد درخواست گذشته؛ ثبت `RecordHeld`؛ صورت‌جلسه با نشانگر عمومی/محرمانه؛ PDF عمومی/داخلی؛ رد دسترسی غیرمجاز؛ بررسی وضعیت ناقص؛ لینک اعلان فاقد منبع؛ عدم Regression چرخه مصوبات.
> - **تست‌نشده در این نشست (صادقانه):** هیچ‌یک از تغییرات SF-A (اعتبارسنجی زمان گذشته، RecordHeld) و SF-B (تولید PDF) در مرورگر/curl روی Test اجرا نشد — فقط Build و تست واحد. «نسخهٔ چاپ HTML» جداگانه پیاده نشد.
> - نکته: پس از تغییر «کامل بودن» (نیاز به زمان واقعی و حضور فردی)، بعضی جلسات Completed قدیمی (مثل OR071-T7) حالا «برگزارشده — صورت‌جلسه ناقص» نمایش داده می‌شوند — این عمداً مطابق TASK 02 است؛ رکوردها دست‌کاری نشدند.

> ## OR-07.2.2 — وضعیت (۱۴۰۵/۱۰/۰۴، نسخه ۰.۱۲.۳۸، commits `29ee2f4` + `8276290`)
>
> ### ✅ تحویل‌شده در این نشست
> - **SF-A `29ee2f4` (TASK 01 + 02 + 03):**
>   - مسیرهای نقش‌ها: `_Layout` (والد/دانش‌آموز → /FollowUps)، `_ParentPortalLayout` و `_TeacherPortalLayout` (اقدامات پیگیری من)؛ `ParentPortal/Index` کارت شمارنده (باز/معوق/نیازمند اصلاح/در انتظار تأیید)؛ داشبورد معلم بخش اقدامات (باز/معوق + فهرست)؛ `MeetingsAdmin` لینک صف تأیید و کارت‌های awaiting-review/needs-revision؛ داشبورد مدیر ردیف «مرکز جلسات / در انتظار تأیید / معوق»؛ `ParentPortal/Child` جدول مصوبات فرزند + لینک «جزئیات و مصوبات این جلسه».
>   - `ParentPortalController.MeetingDetails(Guid)` + `ParentPortal/MeetingDetails.cshtml` (نمای والد، فقط اطلاعات قابل انتشار، بدون یادداشت محرمانه؛ جلسهٔ غیرمرتبط → 404). لینک نقش‌آگاه در `FollowUps/Index` (والد→ParentPortal/MeetingDetails، دانش‌آموز→StudentPortal/Meetings، کادر→MeetingsAdmin/Details) — **روی Test تأیید شد**.
>   - `ParentMeetingCompletenessRules` (Domain) سیاست واحد کامل بودن: Scheduled/HeldIncomplete/HeldComplete/Cancelled/InProgress؛ `IsIncomplete` به آن واگذار شد؛ نمایش در MeetingsAdmin Index/Details، TeacherPortal/Meetings، ParentPortal/MeetingDetails؛ تست `ParentMeetingCompletenessRulesTests` (۱۱).
> - **SF-B `8276290` (TASK 05):**
>   - محرمانگی تقویم جلسه: `SyncParentMeetingAsync(..., bool studentInvited=false)` → audience پیش‌فرض `Parent,Teacher,Staff`؛ `StudentRole` فقط با `StudentAttendance == Present` (دعوت صریح). در Test ۶ رویداد جلسه (Source=4) به `Parent,Teacher,Staff` به‌روز شد و **تأیید عملیاتی شد**: `/SchoolCalendar` دانش‌آموز دیگر «جلسه والد…» ندارد.
>   - رویدادهای یتیم تکلیف: `SchoolCalendarController.ExcludeOrphanHomeworkEventsAsync` در ۴ نمای تقویم — رویداد Homework برای تکلیف حذف‌شده از نمایش حذف می‌شود (بدون حذف رکورد).
>
> ### ⏳ باقی‌ماندهٔ OR-07.2.2 (نشست بعدی)
> - **TASK 04 — تبدیل مصوبات تاریخی متنی (`ParentMeetingRequest.FollowUpActionsFa`) به اقدام‌های ساخت‌یافته `MeetingFollowUpAction`** (اجرا با تأیید مدیر، با تعیین مسئول/مهلت از سوی کاربر مجاز، بدون جعل، عدم تبدیل تکراری، Audit، تفکیک «مصوبهٔ تاریخی» از «اقدام ساخت‌یافته» در گزارش‌ها).
> - **TASK 06 — تکمیل گردش مصوبات:** دلیل اجباری بازگرداندن برای اصلاح + نمایش دلیل به مسئول + ارسال مجدد (بخش زیادی از قبل در `FollowUpsController` هست؛ باید بررسی/تکمیل Ticket)، تاریخچهٔ تغییرات در UI (Audit موجود است)، جلوگیری از عملیات تکراری، پیوست فایل مستندات با `Document`/`IFileStorage`.
> - **TASK 07 — PDF/چاپ صورت‌جلسه** (نسخهٔ عمومی família و نسخهٔ داخلی) با `IPdfReportService`؛ کنترل محرمانگی در PDF و دانلود.
> - **TASK 08 — کیفیت UX:** بررسی همهٔ صفحات، حذف GUID، دکمه‌های بی‌عمل، گام بعدی، دلیل غیرفعال‌بودن.
> - **TASK 09 — سناریوی OR0721-Acceptance** (۱۵ مرحله؛ فقط بخش‌هایی از آن از طریق این نشست به‌صورت غیرمستقیم دیده شد — سناریوی کامل اجرا نشد).
> - **تست‌نشده:** اثر تکراری‌نبودن رویداد یتیم در `/SchoolCalendar` روی Test با curl (کد اضافه شده؛ فقط Build). وضعیت `Completed` رویداد جلسه در تقویم هنوز باز است. وضعیت نمایش وضعیت کامل بودن در `TeacherPortal/Meetings`/`MeetingsAdmin` از سمت UI مرورگر دیده نشد.

> ## OR-07.2.1 — وضعیت (۱۴۰۵/۱۰/۰۴، نسخه ۰.۱۲.۳۶، commits `e44e6b5` + `f168c12` + `989a085`)
>
> ### ✅ تحویل‌شده در این نشست
> - **SF-A `e44e6b5` (TASK 01 + بخشی از TASK 03):** `IParentMeetingWorkflowService` سرویس مرکزی انتقال وضعیت؛ `ParentMeetingTimingRules` خالص؛ `MeetingRespond` دیگر `action=complete` را نمی‌پذیرد؛ `MeetingResult` الزام زمان‌سپری‌شده + نتیجه/حضور + زمان واقعی + حضور هر شرکت‌کننده + صورت‌جلسه ساخت‌یافته + اصلاح با دلیل + شمارندهٔ اصلاح + Audit + پیام صادقانه؛ صفحهٔ `GET /TeacherPortal/MeetingComplete/{id}` (فرم ثبت برگزاری)؛ لینک «ثبت برگزاری و صورت‌جلسه» در `TeacherPortal/Meetings`؛ فیلدهای `ActualStartUtc/ActualEndUtc`+`Teacher/Parent/StudentAttendance`+`TitleFa`+`Minutes*`+`IsIncomplete` (migration `20261224143335_AddMeetingLifecycleDetails`)؛ تست `ParentMeetingTimingTests` (۵).
> - **SF-B `f168c12` (TASK 02):** لینک منوی «مرکز جلسات اولیا و مربیان»؛ `schooladmin` در TeacherPortal → ریدایرکت به `MeetingsAdmin`؛ کارت‌های آماری جدید (درخواست‌های جدید، در انتظار پاسخ، در انتظار تأیید طرفین، تأییدشده، امروز، هفتهٔ آینده، برگزارشده، لغو/رد، ناقص، پیگیری باز، معوق)؛ فیلتر نوع جلسه؛ برچسب ناقص؛ سابقهٔ جلسات در پروندهٔ ۳۶۰ (`Students/Profile`).
> - **SF-C `989a085` (TASK 04):** موجودیت `MeetingFollowUpAction` + `FollowUpWorkflow` + Migration `20261224145221_AddMeetingFollowUpActions`؛ `FollowUpsController` (`/FollowUps` Index + Start/Submit + Approve/RequestRevision/Cancel — همه با کنترل مالکیت/نقش، ماشین حالت و Audit)؛ `MeetingsAdmin.AddFollowUpAction` + فرم/فهرست اقدامات در `MeetingsAdmin/Details`؛ ویو `FollowUps/Index`؛ تست `FollowUpWorkflowTests` (۱۹). مجموع سوئیت فیلترشده **۳۹۴/۳۹۴**.
>
> ### ⏳ باقی‌ماندهٔ OR-07.2.1 (نشست بعدی)
> - **TASK 05 — یکپارچگی/محرمانگی تقویم:**
>   - رویدادهای یتیم تکلیف: در Test ۴ رویداد برای تکالیف حذف‌شده/ناموجود پیدا شد (`Source=1`، `SourceId`های تکالیف `82D3AC41…`, `3C3B068A…`, `0078073E…`, `5A…`) — یکی همان `82d3ac41-f19d-48e5-9d0c-3f482d9536fa` است که تکلیفش `IsDeleted=1` است (`OR-06 HW CYCLE` و `OR063-AfterDue (82D3AC)`). باید پاک‌سازی کنترل‌شده (Cancel/SoftDelete + Audit) یا ابزار مدیر (مثل `Homework/DueDateRepair` یک ابزار `CalendarIntegrityRepair`) اضافه شود؛ **رکوردها بدون تأیید مدیر حذف نشوند.**
>   - نمایش دانش‌آموز برای رویداد جلسات: باید وابسته به سیاست دسترسی/مخاطبان جلسه (فعلاً `AudienceCsv = "Parent,StudentRole,Teacher,Staff"` همه‌ی دانش‌آموزان مدرسه را شامل می‌شود — باید بررسی شود که باید فقط دانش‌آموزِ همان جلسه ببیند یا فقط رویدادهای «مجاز»؛ این مورد «دانشآموز فقط رویدادهایی که صریحاً برای او مجاز است» را باید در `SchoolCalendarController` اعمال کند).
>   - وضعیت رویداد جلسهٔ Completed (فعلاً `Planned` می‌ماند — باید به `Completed` تقویم یا بازتاب صحیح برسد) — `CalendarEventStatus.Completed` وجود دارد.
>   - یک رویداد per `Meeting.Id` (موجود)، تغییر زمان بدون تکرار (موجود).
> - **TASK 06 — سناریوی OR0721-Acceptance** (پاراگراف ۱۵ مرحله) روی Test — هنوز اجرا نشده.
> - **تکمیل TASK 03:** چاپ/خروجی PDF فارسی صورت‌جلسه از `IPdfReportService` (موجود زیرساخت؛ هنوز endpoint و ویو چاپ اضافه نشده)، پیوست‌های صورت‌جلسه (`Document OwnerType=...`)، نمایش خلاصه/صورت‌جلسه به والد منتشرشده (اکنون `ParentPortal/Child` `OutcomeFa`/`SharedSummaryFa` را نشان می‌دهد).
> - **لینک‌های نقش‌ها به `/FollowUps`:** در layout/پنل معلم/والد/دانش‌آموز هنوز اضافه نشده (فقط از مسیر مستقیم و از `MeetingsAdmin/Details`).
> - **تست‌های عملیاتی (اجرای واقعی سناریوها)** برای خاتمهٔ جلسهٔ آینده (رد)، ثبت برگزاری، صورت‌جلسه، و گردش اقدامات (تعریف/شروع/ارسال/تأیید/بازگرداندن) در Test انجام نشده — در TASK 06 پوشش داده می‌شود.
> - **نکته:** `FollowUpWorkflow` و `MeetingRow` بدون تست سریع UI در مرورگر دیده نشدند؛ Build و تست واحد سبز.
>
> ## (ادامه) OR-07.2/OR-07.1 — پیش‌زمینهٔ تاریخی

> ## OR-07.2 — وضعیت تا اینجا (۱۴۰۵/۱۰/۰۴، نسخه ۰.۱۲.۳۳، Commit `8b330cf`)
>
> ### ✅ زیرفاز ۱ (تکمیل‌شده) — TASK 07
> - **قفل پاسخ Submitted/Late:** `HomeworkRules.CanSubmit` برای Late → false (تحویل اولیه با تأخیر هنوز `NotSubmitted → true`)، `CanSaveDraft` برای Late → false، `isResubmit` فقط ReturnedForRevision، پیام قفل در `HomeworkDetails` برای Late. (**روی Test اثبات شد**: ارسال مجدد و پیش‌نویس بعد از Late مسدود شد و DB تغییر نکرد.)
> - **Late = انجام‌شده:** `NeedsStudentAction` دیگر Late ندارد؛ `IsSubmittedOrDone` دارد. داشبورد دانش‌آموز Late را در «تحویل‌شده/تکمیل‌شده» نشان می‌دهد (در Test: «در انتظار اقدام» خالی شد).
> - **تمایز تکالیف هم‌نام:** `HomeworkRules.ShortCode(Guid)` در عنوان رویداد تقویم (`CalendarSyncService.SyncHomeworkDeadlineAsync`) و متن اعلان انتشار؛ رکورد حذف/ادغام نشد (طبق دستور). در Test عناوین رویدادهای تکلیف یک‌بار با کد کوتاه به‌روزرسانی شدند. دو/سه تکلیف هم‌نام در Test واقعی‌اند نه باگ.
> - **DueDateRepair:** پارامتر `confirmed` (چک‌باکس تأیید صریح مدیر در `DueDateRepair.cshtml`).
> - **هشدار زنگ بدون ساعت:** `SchedulesController.Bells` (GET) + `Bells.cshtml` — «زنگ‌های برنامه هفتگی بدون ساعت در الگوی روز» را از `ScheduleSlots`/`SchoolBellPeriods` می‌یابد (`ViewData["MissingBellPeriods"]` از نوع `List<MissingBellRow>`). در Test: شنبه/سه‌شنبه زنگ‌های ۴–۶ بدون الگوی ساعت.
>
> ### ⏳ باقی‌ماندهٔ OR-07.2 برای نشست بعدی
> - **TASK 01 (ریشهٔ بحرانی، SF2):** جلوگیری از «انجام شد» جلسهٔ آینده (نباید `MeetingRespond action=complete` مطلق باشد؛ جلسه باید در گذشته باشد و باید از فرم خاتمه با حضور/صورتجلسه انجام شود)؛ `ActualStartUtc/ActualEndUtc`؛ حضور/عدم حضور هر شرکت‌کننده؛ لغو/تعویق/عدم‌حضور با دلیل؛ منع تغییر وضعیت جلسهٔ خاتمه‌یافته مگر با اصلاح دلیل‌دار + Audit؛ دکمهٔ «انجام شد» در `TeacherPortal/Meetings.cshtml` باید به فرم خاتمه هدایت کند نه مستقیم POST `complete`.
>   - محل‌های فعلی: `TeacherPortalController.MeetingRespond` (switch `complete` خط ~791)، `MeetingResult` (خط ~824)، `Meetings.cshtml` دکمهٔ `action=complete` (خط 60).
> - **TASK 02 (SF3):** میز کار مدیر — لینک منوی اصلی/داشبورد به `/MeetingsAdmin`، نماهای فهرست و تقویم، ایجاد جلسه توسط مدیر (موجود `MeetingsAdmin/Create`)، مشاهدهٔ سابقه جلسات در پروندهٔ ۳۶۰ (`/Students/Profile`)؛ **باگ ایندپروبیندشده:** `schooladmin` در `/TeacherPortal/Meetings` پیام «درخواست جلسه‌ای ثبت نشده» می‌گیرد چون `staff` null است و فیلتر `m.TeacherStaffId == null` می‌زند — باید برای کادر غیرمعلم کانال به `MeetingsAdmin` داشته باشد یا فیلتر برای آن‌ها همه را نشان دهد.
> - **TASK 03 (SF4):** صورت‌جلسهٔ حرفه‌ای: موضوعات مطرح‌شده، مسائل، تصمیمات، پیشنهادهای معلم، توافقات، خلاصه قابل انتشار، یادداشت محرمانه، پیوست مستندات، مسئول ثبت و تاریخ ثبت، تاریخچه اصلاحات + PDF فارسی حرفه‌ای از `IPdfReportService.Generate(PersianReportInput)` (نسخهٔ خانواده بدون محرمانه). الان فیلدهای جلسه فقط `OutcomeFa`/`SharedSummaryFa`/`InternalNoteFa`/`FollowUpActionsFa`/`FollowUpOwnerStaffId`/`FollowUpDueUtc`/`Attendance` را دارند.
> - **TASK 04 (SF5):** موجودیت جدید `MeetingFollowUpAction` (چند اقدام مستقل هر جلسه) + گردش خالص (ایجادشده→در انتظار انجام→در حال انجام→انجام‌شده→در انتظار تأیید→تأیید نهایی؛ + معوق/لغوشده/نیازمند اصلاح) + پنل شخصی مسئول + میز مدیر (معوق/ارجاع مجدد/بررسی نتیجه) + تاریخ‌چه تغییرات + اعلان‌ها.
> - **TASK 05 (SF6):** مدت جلسه معتبر، کنترل تداخل بازه/ساعات کاری/برنامه تدریس (موجود `MeetingConflictAsync`)، یک رویداد per Meeting.Id (موجود `SyncParentMeetingAsync`)، لغو در تقویم (موجود)، نمایش جلسهٔ برگزارشده (بررسی که Completed در تقویم چه وضعیتی دارد)، دانش‌آموز فقط رویدادهای مجاز، کنترل دسترسی GET/POST/فایل/PDF.
> - **TASK 06 (SF2 همراه):** اعلان هدفمند رویدادهای جلسه با `INotificationDispatcher`/`IMessageService` + `DedupeKey`: درخواست جلسه، پیشنهاد زمان، تأیید زمان، تغییر زمان، لغو، نزدیک‌شدن موعد، انتشار صورت‌جلسه، واگذاری اقدام، نزدیک‌شدن سررسید اقدام، معوق‌شدن، تأیید/رد نتیجه اقدام. هنوز هیچ اعلانی برای جلسات ارسال نمی‌شود (فقط Audit).
> - **TASK 08:** UX حرفه‌ای (کارت‌های آماری داده‌محور در `MeetingsAdmin` هست ولی تکمیل نشده؛ نمایش مراحل گردش و Timeline جلسه — Timeline Audit در `MeetingsAdmin/Details` هست؛ تفکیک درخواست/آینده/سوابق؛ گام بعدی + مسئول؛ جستجو/فیلتر/صفحه‌بندی).
> - **TASK 09 (SF8):** سناریوی OR072-Acceptance روی Test.
> - **نکتهٔ فنی:** در `Schedules/Bells` و `MeetingsAdmin`، گرفتن Instance فعال برای Build لازم است (قفل فایل exe). `sqlcmd` برای UPDATE روی `SchoolCalendarEvents` نیاز به `SET QUOTED_IDENTIFIER ON;`.
>
> ---
>
> ---
> (ادامهٔ سند OR-07.1 برای مرجع تاریخی)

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
