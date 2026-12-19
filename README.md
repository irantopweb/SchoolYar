# مدرسه‌یار (SchoolYar)

> سامانهٔ جامع مدیریت هوشمند مدارس — **Modular Monolith** با ASP.NET Core MVC (.NET 10) + EF Core + SQL Server
> رابط کاملاً فارسی/RTL با تقویم شمسی، پشتیبانی از چندمستأجری (چندمدره‌ای)، مجوزسروری ریزدانه، ممیزی تغییرات و خروجی‌های رسمی فارسی (PDF/Excel).

**نسخهٔ جاری:** `0.12.6` &nbsp;·&nbsp; **.NET:** `10.0` &nbsp;·&nbsp; **پورت توسعه:** `http://localhost:5007`

---

## فهرست مطالب
1. [معرفی](#معرفی)
2. [فناوری‌ها](#فناوری‌ها)
3. [معماری](#معماری)
4. [ماژول‌های کاربردی](#ماژول‌های-کاربردی)
5. [زیرسیستم پذیرش (Admissions)](#زیرسیستم-پذیرش)
6. [سیستم طراحی (Design System)](#سیستم-طراحی)
7. [تصمیمات معماری کلیدی](#تصمیمات-معماری-کلیدی)
8. [پیش‌نیازها](#پیش‌نیازها)
9. [راه‌اندازی و اجرا](#راه‌اندازی-و-اجرا)
10. [پیکربندی](#پیکربندی)
11. [تست‌ها](#تست‌ها)
12. [ساختار پروژه](#ساختار-پروژه)
13. [دیتابیس و Migrationها](#دیتابیس-و-migrationها)
14. [مستندات](#مستندات)
15. [تاریخچهٔ نسخه‌ها](#تاریخچهٔ-نسخه‌ها)
16. [کتابخانه‌های سمت کلاینت](#کتابخانه‌های-سمت-کلاینت)
17. [نکات امنیتی](#نکات-امنیتی)

---

## معرفی

مدرسه‌یار یک سامانهٔ یکپارچهٔ مدیریت مدرسه است که چرخهٔ کامل فعالیت‌های آموزشی و اداری یک مدرسه را پوشش می‌دهد: **پذیرش و ثبت‌نام، مدیریت دانش‌آموزان و سرپرستان، کلاس‌ها و سال‌های تحصیلی، حضور و غیاب، ارزشیابی و کارنامه، مالی و شهریه، برنامهٔ هفتگی و زمان‌بندی، پرتال‌های والدین/دانش‌آموز/معلم، کلاس مجازی، تقویم مدرسه، و گزارش‌های رسمی فارسی.**

ویژگی‌های متمایز:
- **فارسی‌محور و RTL:** کل رابط کاربری، تقویم شمسی، ارقام فارسی، فونت وزیرمتن.
- **چندمستأجری:** جداسازی خودکار دادهٔ هر مدرسه با فیلتر سراسری EF Core.
- **معماری تمیز:** دامنهٔ مستقل (بدون وابستگی)، زیرساخت، وب.
- **اسناد رسمی فارسی:** تولید PDF راست‌چین با سربرگ مدرسه، لوگو، QR و جدول (QuestPDF + فونت جاسازی‌شده).
- **امنیت‌محور:** مجوزسروری ریزدانه، ممیزی (Audit) تغییرات، حذف منطقی (Soft Delete)، کنترل هم‌زمانی (Concurrency).

---

## فناوری‌ها

| لایه | فناوری |
|---|---|
| زمان اجرا | .NET 10 (ASP.NET Core MVC + Razor) |
| ORM | Entity Framework Core (SQL Server Provider) |
| پایگاه داده | SQL Server 2019+ / LocalDB |
| احراز هویت | ASP.NET Core Identity (کاربر Guid، نقش‌ها، Claimها) |
| PDF | QuestPDF + فونت وزیرمتن (جاسازی‌شده، RTL، A4/A5) |
| Excel | ClosedXML |
| فرانت‌اند | Bootstrap 5 (RTL) + jQuery + Chart.js + persian-datepicker |
| تست | xUnit (واحد) + Playwright (E2E) |
| زمان‌بندی | موتور زمان‌بندی اختصاصی (`SchoolYar.TimetableEngine`) |

---

## معماری

مدرسه‌یار یک **Modular Monolith** با معماری تمیز (Clean Architecture) است. این Solution شامل پنج پروژه:

```
SchoolYar.sln
├── src/SchoolYar.Domain          # موجودیت‌ها، Enumها، قواعد خالص، ماشین حالت — بدون وابستگی
├── src/SchoolYar.Infrastructure  # EF Core (DbContext، پیکربندی‌ها، Migrationها)، Identity، سرویس‌ها، Seed
├── src/SchoolYar.TimetableEngine # موتور زمان‌بندی/برنامهٔ هفتگی (الگوریتم‌های خالص)
├── src/SchoolYar.Web             # لایهٔ ارائه: MVC Controllers، Razor Views، Design System، static files
└── tests/SchoolYar.Tests         # تست‌های واحد (xUnit) + تست‌های E2E (Playwright در tests/e2e)
```

**وابستگی‌ها:** `Web → Infrastructure → Domain` و `Web/TimetableEngine → Domain`. دامنه هیچ وابستگی‌ای به لایه‌های بیرونی ندارد (منطق خالص و قابل تست).

### الگوهای کلیدی
- **AuditableEntity:** پایهٔ موجودیت‌ها — `Id`، `CreatedAt/CreatedBy`، `UpdatedAt/UpdatedBy`، `IsDeleted/DeletedAt/DeletedBy` (حذف منطقی) و `RowVersion` (کنترل هم‌زمانی خوش‌برخورد).
- **ISchoolScoped:** هر موجودیت مدرسه‌ای `SchoolId` دارد؛ `SchoolYarDbContext` یک **فیلتر سراسری** بر اساس Claim مدرسهٔ کاربر جاری اعمال می‌کند (چندمستأجری خودکار). مدیرکل پلتفرم (`PlatformAdmin`) محدودیتی ندارد.
- **Query Filter خودکار:** `ApplySchoolFilter` در `OnModelCreating` — نیاز به فیلتر دستی در کوئری‌ها از بین می‌برد (`IgnoreQueryFilters()` فقط برای موارد خاص/اداری).
- **PermissionEvaluator + `[HasPermission]`:** مجوزسروری ریزدانه بر اساس نقش فعال کاربر؛ Attributeهای سطح Action و پرچم‌های UI.

---

## ماژول‌های کاربردی

سامانه از طریق ~۳۵ کنترلر ماژول‌بندی شده است:

| حوزه | ماژول‌ها |
|---|---|
| **هویت و دسترسی** | Account (ورود/نقش فعال)، Users (کاربران)، Staff (کارکنان)، Permissions |
| **آموزش** | Students (دانش‌آموزان + پروندهٔ ۳۶۰°)، Guardians (سرپرستان)، Classrooms (کلاس‌ها)، Subjects (دروس)، AcademicYears (سال‌های تحصیلی) |
| **پذیرش** | Admissions (گردش کار پذیرش + ظرفیت + رزرو + لیست انتظار + ثبت‌نام نهایی)، AdmissionsAssessments (ارزیابی/مصاحبه/آزمون ورودی — پیاده‌سازی پایه) |
| **عملیات روزانه** | Attendance (حضور و غیاب)، Grading (ارزشیابی/نمرات)، ReportCards (کارنامه)، Homework (تکالیف) |
| **مالی** | Finance (شهریه/مالی)، Expenses (هزینه‌ها با گردش کار تأیید) |
| **برنامه‌ریزی** | Schedules (برنامهٔ هفتگی)، Planning (برنامه‌ریزی)، TimetableEngine (موتور)، WhatIf/Benchmark (سناریو) |
| **پرتال‌ها** | ParentPortal، StudentPortal، TeacherPortal، Portal (مشترک) |
| **کلاس مجازی** | VirtualClass (کلاس مجازی با BigBlueButton/Mock)، VirtualClassServer |
| **تقویم و رویدادها** | SchoolCalendar (تقویم مدرسه با دسته‌بندی/تکرار/یادآور) |
| **ارتباطات** | Messages (صندوق پیام)، Emergency (اقدام اضطراری)، NotificationDispatcher |
| **گزارش و اسناد** | Reports (گزارش‌ها + PDF)، DocumentTypes (نوع مدارک)، Files (فایل‌ها)، Audit (ممیزی)، Dashboard (فرماندهی) |

> جزئیات هر ماژول در `Documentation/07-Module-Catalog.md` و `Documentation/17-Implementation-Status.md`.

---

## زیرسیستم پذیرش

پذیرش و ثبت‌نام یکی از کامل‌ترین زیرسیستم‌های سامانه است (فازهای ۷.۱.x):

### گردش کار پذیرش (ماشین حالت)
`AdmissionWorkflow` یک ماشین حالت خالص و قابل تست است:
```
Draft → Submitted → UnderReview → DocumentsVerified → AssessmentPending → Approved → ReadyForEnrollment → Enrolled
                                    (+ Waitlisted / Rejected / Withdrawn / DocumentsIncomplete)
```
هر گذار با `ValidateTransition` بررسی می‌شود و **ثبت‌نام نهایی فقط از وضعیت‌های مجاز** انجام می‌گیرد.

### ویزارد و پروندهٔ ۳۶۰°
- **ویزارد شش‌مرحله‌ای** ثبت متقاضی (اطلاعات، مدارک، سرپرستان، ...) با ذخیرهٔ پیش‌نویس.
- **پروندهٔ ۳۶۰° متقاضی:** تب‌های اطلاعات، مدارک، سرپرستان، تاریخچه (Timeline)، **ظرفیت/تخصیص کلاس**، **لیست انتظار/رزرو**، و **ارزیابی و مصاحبه**.

### مدیریت ظرفیت (`/Admissions/Capacity`)
- ظرفیت مصوب هر کلاس (بدون فرض ظرفیت نامحدود؛ کلاس بدون ظرفیت = «تعریف نشده»).
- کارت‌های مدیریتی لینک‌شده به گزارش‌ها + فیلتر سال/پایه/کلاس.
- گزارش‌های تفکیک‌شده: **رزروهای فعال/منقضی/لغوشده/تبدیل‌شده**، لیست انتظار، پذیرفته‌شدگان بدون کلاس، **ثبت‌نام‌های ناقص** (با تعریف روشن)، ثبت‌نام‌های قطعی.

### رزرو ظرفیت و لیست انتظار
- **رزرو اختیاری** با مدت اعتبار و انقضا؛ رزرو منقضی/لغوشده ظرفیت را اشغال نمی‌کند؛ لغو با دلیل؛ **کنترل ظرفیت سمت سرور**.
- **لیست انتظار** با اولویت، دلیل، جایگاه، مدت انتظار؛ تغییر اولویت با دلیل؛ پیشنهاد ارتقا؛ خروج از لیست انتظار.

### تخصیص کلاس و آمادگی ثبت‌نام
- کارت کلاس‌ها (ظرفیت، ثبت‌نام‌شده، باقی‌مانده، درصد اشغال، وضعیت) فیلترشده بر اساس پایه/سال/فعال بودن/ظرفیت.
- **چک‌لیست ۱۱شرطی آمادگی ثبت‌نام نهایی** (تأیید درخواست، هویت، سرپرست، مدارک الزامی، سال، پایه، کلاس، ظرفیت، **ارزیابی طبق سیاست**، مالی، عدم تکراری) — دکمهٔ ثبت‌نام فقط با تأیید شروط الزامی فعال است و **همهٔ شروط دوباره سمت سرور داخل تراکنش** بررسی می‌شوند.

### سرویس ثبت‌نام نهایی (`FinalEnrollmentService`)
- **تراکنشی** (SQL Server `Serializable`) + **Idempotent** (کلیک چندباره رکورد تکراری نمی‌سازد) + **تلاش مجدد در Deadlock**.
- پروندهٔ دانش‌آموز را ایجاد/اتصال می‌کند، سرپرستان را بدون تکراری متصل می‌سازد، تصویر و مدارک تأییدشده را منتقل می‌کند، سابقهٔ ثبت‌نام جاری می‌سازد، رزرو را تبدیل و لیست انتظار را «ثبت‌نام‌شده» می‌کند، و **Audit و اعلان را هم‌زمان با تراکنش (اتومی)** ثبت می‌کند.
- **یکپارچگی دیتابیس:** ایندکس‌های یکتای فیلترشده (حداکثر یک رزرو/ورودی لیست انتظار فعال به‌ازای هر درخواست؛ حداکثر یک ثبت‌نام جاری دانش‌آموز در سال).

### رسید ثبت‌نام (PDF)
- صفحهٔ نتیجه + **چاپ مستقیم** + **دانلود PDF واقعی فارسی** (`EnrollmentReceiptPdf` از `IPdfReportService`) با سربرگ مدرسه، شمارهٔ رسید، کد رهگیری، مسئول ثبت‌نام و محل مهر/امضا — **بدون کد ملی** (اطلاعات حساس غیرضروری) و با کنترل دسترسی سمت سرور.

### زیرسیستم ارزیابی، مصاحبه و آزمون ورودی (فاز ۷.۱.۴ — پیاده‌سازی پایه)
- **سیاست ارزیابی قابل تنظیم** بر اساس مدرسه/سال/پایه/نوع درخواست (مراحل: مصاحبه دانش‌آموز/والدین، آزمون علمی، ارزیابی مهارت، سوابق تحصیلی، کمیته پذیرش) با وزن، حد قبولی و الزامی/اختیاری — بدون Hardcode.
- **موتور امتیازدهی وزنی** (`AdmissionAssessmentService`): نرمال‌سازی امتیازها، محاسبهٔ وزنی، کنترل حد قبولی و مراحل الزامی، معافیت و تجدید؛ ارزیابی انجام‌نشده با صفر یکسان نیست.
- **زمان‌بندی مصاحبه** با کنترل تداخل زمانی مصاحبه‌کننده/محل + همگام‌سازی تقویم؛ **فرم ارزیابی مصاحبه** پویا با معیارهای تعریف‌شده توسط مدرسه و پیشنهاد ارزیاب (بدون پذیرش/رد خودکار).
- **یکپارچگی با ثبت‌نام:** شرط ارزیابی در چک‌لیست به سیاست واقعی متصل است و **سمت سرور** هم کنترل می‌شود (دور زدن با POST مستقیم ممکن نیست).
- **آزمون ورودی، ثبت گروهی نمرات، تصمیم نهایی پذیرش، اسناد PDF و تب ارزیابی در پروندهٔ ۳۶۰** — دامنه/سرویس پایه پیاده‌سازی شده؛ **رابط کاربری و اکشن‌های این بخش‌ها در حال تکمیل است** (ملاحظه: CHANGELOG 0.12.6).

> تصمیم معماری: موجودیت‌های `Exam` (ارزشیابی درسی دانش‌آموز) و `ParentMeetingRequest` (جلسهٔ اولیا) دامنهٔ متفاوتی دارند؛ زیرسیستم پذیرش موجودیت‌های مستقل دارد و از تقویم و `FinalEnrollmentService` بازاستفاده می‌کند (بدون مدل موازی).

---

## سیستم طراحی

رابط کاربری از **Design System** اختصاصی مدرسه‌یار استفاده می‌کند (RTL، واکنش‌گرا، سازگار با حالت تاریک):

| توکن | مقدار |
|---|---|
| Navy (اصلی) | `#10213D` |
| Teal (تأکیدی) | `#009688` |
| Background | `#F3F6FB` |
| Surface | `#FFFFFF` |
| فونت | وزیرمتن (Vazirmatn) |

- **اجزای استاندارد:** `card-sy`، `table-sy`، `status-badge`، `section-title`، `btn`، مودال/Drawer برای عملیات کوتاه، جدول حرفه‌ای برای ورود گروهی داده.
- **ارقام فارسی:** تبدیل خودکار ارقام لاتین به فارسی (۰-۹) در کل نمایش شامل نمودارها — `wwwroot/js/persian-digits.js`.
- **تقویم شمسی:** `persian-datepicker` + `PersianDateHelper` (تبدیل میلادی/شمسی با منطقهٔ زمانی `Asia/Tehran`).
- **بدون CDN:** همهٔ کتابخانه‌های سمت کلاینت محلی هستند (`wwwroot/lib`).

> جزئیات در `Documentation/13-UI-UX-Design-System.md`.

---

## تصمیمات معماری کلیدی

- **چندمستأجری خودکار:** فیلتر سراسری EF Core بر اساس Claim `school_id`؛ جداسازی کامل دادهٔ مدارس بدون فیلتر دستی.
- **مجوزسروری ریزدانه:** جدول `RolePermission` + Seed **additive** (مجوزهای فازهای بعد بدون تکرار به دیتابیس‌های موجود می‌رسند) + Attribute `[HasPermission]` + `PermissionEvaluator` بر اساس نقش فعال.
- **ممیزی (Audit):** `AuditService` + `AuditLog`؛ در عملیات حساس (مثل ثبت‌نام نهایی) Audit **هم‌زمان با تراکنش اصلی (اتومی)** ثبت می‌شود.
- **حذف منطقی + کنترل هم‌زمانی:** `IsDeleted` (Soft Delete) و `RowVersion` (Concurrency Token) روی همهٔ موجودیت‌ها.
- **تراکنش‌پذیری و Idempotency:** `FinalEnrollmentService` با `Serializable` + نگهبان Idempotency + تلاش مجدد Deadlock؛ ایندکس‌های یکتای فیلترشده به‌عنوان خط آخر (backstop).
- **PDF فارسی رسمی:** QuestPDF + فونت وزیرمتن جاسازی‌شده؛ RTL، A4/A5، سربرگ با لوگو، QR، جدول و خط امضا — بدون تصویربرداری از وب (سند واقعی و قابل ویرایش).
- **تقویم شمسی + منطقهٔ زمانی:** `PersianDateHelper` با `Asia/Tehran`؛ تبدیل خودکار ارقام فارسی.
- **قواعد خالص دامنه (قابل تست):** `AdmissionWorkflow`، `AdmissionAssessmentRules`، `ClassroomCapacityRules`، `CalendarRules`، `ReportCardRules`، `TimetableRules`، `FinanceRules`، `PortalRules` — منطق تجاری جدا از I/O.
- **Migrationهای ایمن و additive:** فقط جدول/ستون جدید، سازگار با دادهٔ موجود (بدون تغییر شککننده).
- **بدون Hardcode سیاست:** سیاست ارزیابی، ظرفیت کلاس، حد نمره و وزن‌ها همگی توسط مدرسه قابل تنظیم‌اند.

---

## پیش‌نیازها

- **.NET 10 SDK**
- **SQL Server 2019+** یا **LocalDB**
- (برای E2E) **Node.js** + مرورگرهای Playwright (`tests/e2e`)
- (برای Migration دستی) ابزار `dotnet-ef`: `dotnet tool install --global dotnet-ef`

---

## راه‌اندازی و اجرا

```powershell
# ۱) دریافت مخزن
git clone https://github.com/irantopweb/SchoolYar.git
cd SchoolYar

# ۲) پیکربندی Connection String (فایل محلی appsettings.Development.json — خارج از Repo)
#    یا متغیر محیطی ConnectionStrings__SchoolYarDb

# ۳) Build
dotnet build SchoolYar.sln

# ۴) اجرا (در Development: Migration خودکار + Seed دمو)
dotnet run --project src/SchoolYar.Web
# → http://localhost:5007
```

در **Development** دیتابیس `SchoolYar_Dev` به‌طور خودکار ساخته، همهٔ Migrationها اعمال و دادهٔ دمو Seed می‌شود (Program.cs: `Migrate()` + `DbSeeder.SeedAsync()`).

### حساب‌های دمو
| کاربر | رمز | نقش |
|---|---|---|
| `schooladmin` | `Demo@12345` | مدیر مدرسه |
| `admin` | `Platform@1234` | مدیرکل پلتفرم |
| `deputy1`, `teacher1`, `counselor1`, `finance1` | `Demo@12345` | نقش‌های مختلف |

> رمزها از `appsettings.Development.json` محلی (بخش `Seeding`) خوانده می‌شوند. اگر فیکرهای Seeding تعریف نشوند، رمز تصادفی تولید و **فقط در لاگ سرور** چاپ می‌شود — هیچ رمز پیش‌فرضی در Repo وجود ندارد.

---

## پیکربندی

| کلید | توضیح |
|---|---|
| `ConnectionStrings:SchoolYarDb` | در `appsettings.json` خالی است؛ در Development از `appsettings.Development.json` (محلی، خارج از Repo) و در Production از متغیر محیطی `ConnectionStrings__SchoolYarDb` |
| `School:TimeZoneId` | منطقهٔ زمانی (پیش‌فرض `Asia/Tehran`) |
| `Seeding:*` | پیکربندی Seed دمو (رمزها، پروفایل داده) — فقط Development |
| `ASPNETCORE_ENVIRONMENT` | `Development` (Migration+Seed) یا `Production` (فقط Migration) |

**Build Stamping:** Target به نام `GenerateBuildInfo` در هر Build، `Version`، `GitCommit` (کوتاه) و `BuildNumber` (شمارهٔ کامیت) را در `BuildInfo.g.cs` ثبت می‌کند (نمایش در فوتر). پس از Commit، یک Build مجدد لازم است تا فوتر کامیت جدید را نشان دهد.

> نکته امنیتی: Connection String عملیاتی و رمزها **هرگز** در Git ثبت نمی‌شوند. برای محیط تست ایزوله می‌توان دیتابیس جدا (مثل `SchoolYar_Test`) با متغیر محیطی جداگانه تعریف کرد.

---

## تست‌ها

- **تست‌های واحد (xUnit):** ~۱۳۱ تست در `tests/SchoolYar.Tests` — پوشش قواعد خالص دامنه (گردش کار پذیرش، قواعد ارزیابی، ظرفیت، تقویم، کارنامه، زمان‌بندی، مالی، پرتال)، مجوزها، تاریخ شمسی و خروجی Excel.
- **تست‌های E2E (Playwright):** در `tests/e2e`.

```powershell
dotnet test tests/SchoolYar.Tests      # تست‌های واحد
```

> در محیط توسعه با منابع محدود، از Build کنترل‌شده تک‌کارگر (`dotnet build -m:1`) و تست‌های هدفمند استفاده شود (بدون Full Suite/Stress/Load).

---

## ساختار پروژه

```
SchoolYar.sln
├── src/
│   ├── SchoolYar.Domain/
│   │   ├── Entities/      # ۳۴ فایل موجودیت (AdmissionRequest، Student، AdmissionAssessment، ...)
│   │   ├── Security/      # Permissions، AppRoles
│   │   ├── Services/      # سرویس‌های دامنه
│   │   └── Common/        # AuditableEntity، ISchoolScoped و ...
│   ├── SchoolYar.Infrastructure/
│   │   ├── Data/          # SchoolYarDbContext، پیکربندی‌ها، Migrations
│   │   ├── Services/      # PdfReportService، AuditService، CalendarSyncService، ... (۱۹ سرویس)
│   │   ├── Seeding/       # DbSeeder
│   │   └── Identity/      # ApplicationUser
│   ├── SchoolYar.TimetableEngine/   # الگوریتم‌های زمان‌بندی/برنامهٔ هفتگی
│   └── SchoolYar.Web/
│       ├── Controllers/   # ~۳۵ کنترلر
│       ├── ViewModels/
│       ├── Services/      # FinalEnrollmentService، AdmissionAssessmentService، ...
│       ├── Views/         # Viewهای Razor
│       └── wwwroot/       # css، js، lib (کتابخانه‌های محلی)، images
├── tests/
│   ├── SchoolYar.Tests/   # تست‌های واحد (xUnit)
│   └── e2e/               # تست‌های E2E (Playwright)
└── Documentation/         # ۲۱+ سند محصول/معماری
```

---

## دیتابیس و Migrationها

- **دیتابیس توسعه:** `SchoolYar_Dev` (ساخت خودکار در Development).
- **دیتابیس تست ایزوله (اختیاری):** `SchoolYar_Test` — برای راستی‌آزمایی امن بدون تأثیر بر دادهٔ عملیاتی.
- Migrationها در `src/SchoolYar.Infrastructure/Migrations` قرار دارند و در Development به‌طور خودکار اعمال می‌شوند.

```powershell
# افزودن Migration
dotnet ef migrations add <Name> -p src/SchoolYar.Infrastructure -s src/SchoolYar.Web

# اعمال Migrationها
dotnet ef database update -p src/SchoolYar.Infrastructure -s src/SchoolYar.Web
```

- Migrationها **additive و ایمن** هستند؛ برای جلوگیری از تکرار از **ایندکس‌های یکتای فیلترشده** استفاده می‌شود.

---

## مستندات

پوشهٔ `Documentation/` شامل اسناد شماره‌گشدهٔ محصول و معماری است (از چشم‌انداز تا وضعیت پیاده‌سازی):

| سند | موضوع |
|---|---|
| `01-Product-Vision` … `06-NonFunctional-Requirements` | چشم‌انداز، تحلیل کسب‌وکار، ذی‌نفعان، فرآیندها، الزامات |
| `07-Module-Catalog`، `08-Use-Cases`، `09-User-Stories` | کاتالوگ ماژول، موارد استفاده، داستان‌های کاربر |
| `10-System-Architecture`، `11-Database-Design`، `12-Permissions-Matrix` | معماری، دیتابیس، ماتریس مجوزها |
| `13-UI-UX-Design-System`، `14-Development-Roadmap`، `15-Test-Strategy` | سیستم طراحی، نقشهٔ راه، استراتژی تست |
| `16-Deployment-Guide`، `17-Implementation-Status`، `18-Architecture-Decisions` | استقرار، وضعیت پیاده‌سازی، تصمیمات معماری |
| `ProductMaturity/`، `Quality/`، `Timetabling/` | بسته‌های تخصصی بلوغ محصول، کیفیت و زمان‌بندی |

---

## تاریخچهٔ نسخه‌ها

تاریخچه در `CHANGELOG.md` (سبک Keep a Changelog) نگهداری می‌شود. **نسخهٔ جاری: `0.12.6`**. خلاصهٔ فازهای اخیر:

- **0.12.x — زیرسیستم پذیرش:** ظرفیت، رزرو، لیست انتظار، ثبت‌نام نهایی تراکنشی، رسید PDF، و پیاده‌سازی پایهٔ ارزیابی/مصاحبه/آزمون ورودی.
- **0.11.x / 0.10.x — بلوغ محصول:** کلاس مجازی، تقویم مدرسه، پرتال‌ها، ارزیابی تحصیلی.
- **0.x — پایه‌گذاری:** هویت، چندمستأجری، عملیات روزانه، کارنامه، مالی، زمان‌بندی.

> جزئیات کامل هر نسخه در `CHANGELOG.md`.

---

## کتابخانه‌های سمت کلاینت

همهٔ کتابخانه‌ها **محلی** هستند (بدون CDN) — `wwwroot/lib`:

| کتابخانه | نسخه | مجوز |
|---|---|---|
| Bootstrap (RTL) | 5.3.9 | MIT |
| Bootstrap Icons | 1.13.2 | MIT |
| jQuery | 3.7.1 | MIT |
| jQuery Validation | (همراه قالب) | MIT |
| Chart.js | 4.6.3 | MIT |
| persian-datepicker | 1.2.0 | MIT |
| وزیرمتن (فونت) | 33.0.3 | OFL |
| ClosedXML (سرور) | 0.105.1 | MIT |

---

## نکات امنیتی

- **بدون رمز/Connection String در Repo:** همهٔ اسرار از فایل محلی یا متغیر محیطی خوانده می‌شوند.
- **Anti-forgery:** همهٔ فرم‌های POST توکن دارند.
- **کنترل دسترسی سمت سرور:** `[HasPermission]` + Scope مدرسه (جلوگیری از دسترسی با تغییر شناسهٔ URL — IDOR).
- **کاهش دادهٔ حساس در اسناد:** مثلاً کد ملی در رسید ثبت‌نام چاپ نمی‌شود؛ یادداشت‌های محرمانهٔ کارشناسان هرگز در اسناد ارائه به خانواده چاپ نمی‌شوند.
- **حذف منطقی + ممیزی:** همهٔ تغییرات حساس قابل ردیابی‌اند (AuditLog).

---

<sub>سامانهٔ مدرسه‌یار — توسعهٔ تدریجی فازبه‌فاز. برای وضعیت پیاده‌سازی و نقشهٔ راه، `Documentation/17-Implementation-Status.md` و `CHANGELOG.md` را ببینید.</sub>
