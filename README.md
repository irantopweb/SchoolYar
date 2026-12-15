# مدرسه‌یار (SchoolYar)

سامانه جامع مدیریت هوشمند مدارس — Modular Monolith با ASP.NET Core MVC (.NET 10) + EF Core + SQL Server

## امکانات
- هویت و مجوز: نقش‌های چندنقشی، نقش فعال، مجوزسروری ریزدانه
- چندمستأجری: جداسازی داده مدارس با فیلتر سراسری EF Core
- دانش‌آموز، والدین، کلاس، سال تحصیلی، کارکنان
- گردش کار پذیرش/ثبت‌نام با ماشین حالت ۷ وضعیتی
- صندوق پیام، ممیزی تغییرات، پنل خطاها با کد رهگیری
- رابط فارسی RTL با تقویم شمسی، تم روشن/تاریک، خروجی Excel
- **عملیات روزانه (فاز ۲-A)**: حضور و غیاب، شهریه/مالی با تخصیص اتمیک اقساط، هزینه‌ها با گردش کار تأیید، ارزشیابی و کارنامه درصدی/توصیفی
- **داشبورد فرماندهی**: KPI عملیاتی + نمودار میله‌ای حضور هفتگی (Chart.js) + هشدارهای هوشمند + اقدامات در انتظار
- **کارنامه دانش‌آموز (فاز ۲-B)**: قواعد خالص معدل/رتبه/قبولی در Domain + کارنامه قابل چاپ RTL
- **تکمیل CRUD**: ایجاد/ویرایش کاربران، کارکنان، کلاس‌ها و سال‌های تحصیلی از UI
- **فونت و ارقام فارسی**: وزیرمتن سراسری + تبدیل خودکار ارقام لاتین به فارسی (۰-۹) در کل نمایش (شامل نمودارها) — `wwwroot/js/persian-digits.js`
- **تست‌ها**: ۷۵ تست واحد (xUnit) + تست‌های E2E با Playwright (`tests/e2e`)

## پیش‌نیازها
- .NET 10 SDK
- SQL Server 2019+ یا LocalDB

## راه‌اندازی توسعه
```powershell
dotnet build SchoolYar.sln
dotnet run --project src/SchoolYar.Web
```
در Development دیتابیس `SchoolYar_Dev` خودکار ساخته، Migration و Seed دمو اعمال می‌شود.
Connection String در `src/SchoolYar.Web/appsettings.Development.json` (فایل محلی، خارج از Repo).

### حساب‌های دمو
| کاربر | رمز | نقش |
|---|---|---|
| schooladmin | Demo@12345 | مدیر مدرسه |
| admin | Platform@1234 | مدیرکل پلتفرم |
| deputy1, teacher1, counselor1, finance1 | Demo@12345 | نقش‌های مختلف |

> رمزها در `appsettings.Development.json` محلی تعریف شده‌اند؛ اگر فیکرهای Seeding تعریف نشود، رمز تصادفی تولید و فقط در لاگ سرور چاپ می‌شود (هیچ رمز پیش‌فرضی در Repo نیست).

## تست‌ها
```powershell
dotnet test tests/SchoolYar.Tests
```

## Migration
```powershell
dotnet ef migrations add <Name> -p src/SchoolYar.Infrastructure -s src/SchoolYar.Web -o Migrations
dotnet ef database update -p src/SchoolYar.Infrastructure -s src/SchoolYar.Web
```

## مستندات
پوشه `Documentation/` — از چشم‌انداز محصول (01) تا وضعیت پیاده‌سازی (17) و تصمیمات معماری (18).

## ساختار Solution
```
src/SchoolYar.Domain          # موجودیت‌ها و منطق خالص (بدون وابستگی)
src/SchoolYar.Infrastructure  # EF Core، Identity، سرویس‌ها، Seed
src/SchoolYar.Web             # MVC + Razor + Design System
tests/SchoolYar.Tests         # تست‌های واحد
```

## کتابخانه‌های سمت کلاینت (همه محلی، بدون CDN)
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