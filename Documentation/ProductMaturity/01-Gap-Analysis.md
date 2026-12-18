# ۰۱ — تحلیل شکاف‌ها (Phase 3.1)

> تاریخ: ۱۴۰۵/۰۹/۲۶ — وضعیت: محصول نسخه 0.5.0 (فاز ۲.۱ تکمیل‌شده). این سند شکاف‌های
> «محصول کامل مدرسه» را در چهار دسته Essential / Professional / Optional / Innovative طبقه‌بندی می‌کند.

## روش تحلیل
بررسی معماری Solution (Domain / Infrastructure / TimetableEngine / Web)، ۳۴ موجودیت EF،
۲۷ کنترلر، ۳۱ پوشه View، سیستم Permission و ۱۱ نقش، منوی _Layout، Design System (site.css)،
کتابخانه‌های موجود (ClosedXML، EF Core 10، Identity، Bootstrap RTL + Vazirmatn، persian-datepicker، Chart.js)
و زیرساخت‌های موجود (صندوق پیام AppMessage با DedupeKey، ممیزی، تاریخ شمسی PersianDateHelper).

## دسته‌بندی شکاف‌ها

### Essential (باید در این مرحله تکمیل شود)
| شکاف | وضعیت فعلی | اقدام |
|---|---|---|
| پروفایل جامع مدرسه (کد مدرسه، لوگو، سربرگ، استان/شهر، شیفت، روزهای کاری، ظرفیت، تنظیمات) | فقط Name/Address/Phone/Email/LogoPath | گسترش `School` + صفحه `/School` |
| تاریخچه ثبت‌نام/انتقال دانش‌آموز | اتصال مستقیم Student→Classroom (بدون تاریخچه) | موجودیت `StudentEnrollment` + نگه‌داری سوابق |
| فیلدهای هویتی/تماس پرونده دانش‌آموز (نام پدر/مادر، شناسنامه، تماس اضطراری، کد پستی…) | ناقص | گسترش `Student` |
| مجوزهای والد (تحویل دانش‌آموز، دسترسی مالی/آموزشی، اولویت تماس) | فقط Relationship/IsPrimary | گسترش `StudentGuardian` |
| زیرسیستم تصویر مشترک (آپلود امن، برش، Thumbnail، حذف Metadata، نام تصادفی) | فقط `PhotoPath` خام | `IFileStorage` + `IImageService` (ImageSharp) |
| مدیریت مدارک و فایل‌ها (نوع مدرک، تأیید/رد، نسخه‌ها، سهمیه) | ندارد | `DocumentType` + `Document` + `DocumentsController` |
| صفحه Student 360 با تب‌ها و درصد تکمیل پرونده | فهرست/ویرایش ساده | `StudentsController.Profile` + تب‌ها |
| پنل دانش‌آموز (تکالیف، نمرات، برنامه امروز، اعلان‌ها) | فقط نمرات/حضور/برنامه | گسترش `StudentPortalController` |
| پنل معلم حرفه‌ای (تکلیف، تصحیح، محتوا، کلاس مجازی) | فقط برنامه هفتگی + رستری (`/Portal`) | گسترش `PortalController` |
| پنل والدین (اعلان، تقویم، درخواست جلسه) | فرزندان + نمرات/حضور/مالی | گسترش `ParentPortalController` |
| ماژول تکالیف (تعریف/تحویل/تصحیح/انتشار + تاریخچه) | ندارد | `Homework` + `HomeworkSubmission` + `HomeworkSubmissionLog` |
| محتوای آموزشی (فصل/جلسه/جزوه/لینک) | ندارد | `LearningContent` |
| کلاس مجازی (Provider انتزاعی + BBB + Mock + چرخه ورود) | ندارد | `IVirtualClassProvider` + `VirtualClassSession/Server/Attendance` |
| تقویم مدرسه شمسی تعاملی + رویدادها | فقط SchoolEvent اضطراری | `SchoolCalendarEvent` + `SchoolCalendarController` |
| مرکز اعلان یکپارچه (انواع پیام، شمارنده، لینک، Dedupe) | AppMessage دارد ولی انواع محدود | گسترش `MessageType` + `NotificationService` |
| چاپ/PDF فارسی (سربرگ، لوگو، شماره صفحه، Embed فونت) | فقط Excel (ClosedXML) | QuestPDF + QRCoder + `ReportsController` |
| کارت دانش‌آموزی (QR، پشت/رو، چاپ گروهی) | ندارد | قالب کارت + `StudentCardToken` |
| منوی نقش‌محور و ابزارهای فنی جدا | منوی فعلی partly role-aware | بازطراحی `_Layout` |
| حساب‌های نمایشی دانش‌آموز/والد برای تست | فقط admin/teacherها | افزودن به DbSeeder |

### Professional (اولویت بعد از Essential، در همین مرحله تا حد امکان)
- فرم‌های Stepper چندبخشی با اعتبارسنجی فارسی و هشدار خروج با تغییرات ذخیره‌نشده.
- فهرست حرفه‌ای: انتخاب ستون، مرتب‌سازی، خروجی Excel/PDF، مشاهده سریع.
- صفحه‌بندی/جستجوی پیشرفته همه فهرست‌ها (الگوی PagedList موجود توسعه یابد).
- جریان سال تحصیلی جدید (ارتقا گروهی، بایگانی سال قبل) — `AcademicYear` موجود؛ ارتقای گروهی در Backlog.
- گزارش غیبت/حضور پیشرفته + لیست‌های چاپی کلاس.
- مدیریت ظرفیت فضا (PhysicalSpace موجود) در تخصیص زنگ‌ها.

### Optional
- تم تاریک کامل (متغیرهای CSS موجود؛ تکمیل تدريجی).
- Pull-to-refresh / PWA برای پنل‌ها.
- تقویم هجری قمری مناسبت‌ها.
- زنگ تفریح پویا و تنظیمات شیفت پیشرفته.

### Innovative (Backlog — خارج از دامنه این مرحله)
- هوش مصنوعی پیشنهاد توضیح کارنامه/تحلیل پیشرفت.
- پرداخت آنلاین شهریه (درگاه).
- پیامک/ایمیل واقعی (زیرساخت `INotificationChannel` آماده، پیاده‌سازی واقعی بعداً).
- تحلیل یادگیری (Learning Analytics) از داده تکالیف.
- اپ موبایل بومی.

## تصمیم‌های معماری (اجتناب از موجودیت تکراری/معماری موازی)
1. **تقویم**: `SchoolCalendarEvent` جدید (نه SchoolEvent که مخصوص گردش‌کار اضطراری است)؛ رویدادهای تکلیف/جلسه مجازی/آزمون به‌صورت خودکار و با DedupeKey `(Source, SourceId)` منعکس می‌شوند.
2. **فایل/تصویر**: یک زیرساخت `IFileStorage` + `Document` برای همه انواع (دانش‌آموز/کارمند/تکلیف/محتوا)؛ ذخیره outside wwwroot با کنترل دسترسی در Controller.
3. **پنل‌ها**: گسترده‌شدن کنترلرهای موجود (StudentPortal/ParentPortal/Portal) — کنترلر موازی ساخته نمی‌شود.
4. **ثبت‌نام**: `StudentEnrollment` تاریخچه را نگه می‌دارد؛ فیلدهای فعلی Student (Classroom/AcademicYear) به‌عنوان «وضعیت جاری» حفظ compatibility می‌شوند.
5. **کلاس مجازی**: `IVirtualClassProvider` + Provider واقعی BBB (مطابق مستندات API) + Mock برای توسعه؛ Secret با DataProtection رمزنگاری و هرگز در Frontend/Git/Log.
6. **PDF**: QuestPDF (مجوز Community رایگان) + فونت Vazirmatn Embed + HarfBuzz/bidi از طریق Skia (تأیید عملی با تست PDF فارسی).
7. **QR**: QRCoder (MIT) —payload فقط توکن تصادفیِ قابل ابطال (`StudentCardToken`)، بدون اطلاعات شخصی.

## وضعیت تست‌های موجود و قید منابع
تست‌های سنگین موتور (Benchmark/مدرسه متوسط) با Category از اجرای عادی خارج هستند؛
در این مرحله فقط تست‌های سبک جدید (قواعد دامنه، تصویر، اعلان، PDF smoke) با داده کوچک اجرا می‌شوند.