# 16 — راهنمای استقرار (Deployment Guide)

## پیش‌نیازها
- .NET 10 SDK/Runtime (LTS)
- SQL Server 2019+ یا LocalDB (توسعه)
- IIS یا Kestrel پشت Reverse Proxy (Production)

## راه‌اندازی توسعه (VS Code / dotnet CLI)
```powershell
# ۱. Restore و Build
dotnet build SchoolYar.slnx

# ۲. Connection String (فایل محلی appsettings.Development.json — خارج از Repo)
# Server=.;Database=SchoolYar_Dev;Trusted_Connection=True;TrustServerCertificate=True

# ۳. اجرا (Migration و Seed خودکار در Development)
dotnet run --project src/SchoolYar.Web

# ۴. تست‌ها
dotnet test tests/SchoolYar.Tests
```

## Migration در Production
```powershell
# تولید اسکریپت SQL برای DBA (بدون اتصال مستقیم برنامه)
dotnet ef migrations script `
  -p src/SchoolYar.Infrastructure -s src/SchoolYar.Web `
  -o publish/schema.sql --idempotent

# یا اعمال مستقیم با پشتیبان‌گیری قبلی
dotnet ef database update -p src/SchoolYar.Infrastructure -s src/SchoolYar.Web
```
⚠️ اجرای خودکار Migration مخرب در startup ممنوع (بند 03.06) — در Production فقط `ApplyMigrationsOnStartup=false`.

## تنظیمات Production (بدون Secret در Repo)
| تنظیم | روش |
|---|---|
| ConnectionStrings__SchoolYarDb | متغیر محیطی / appsettings محلی سرور / Key Vault |
| Seeding:*Password | فقط در محیط demo؛ در Production خاموش |
| ApplyMigrationsOnStartup | false (پیش‌فرض) |
| ASPNETCORE_ENVIRONMENT | Production |

## Publish و استقرار IIS
```powershell
dotnet publish src/SchoolYar.Web -c Release -o publish
# سپس: نصب IIS + ASP.NET Core Module V2 + Application Pool = No Managed Code
# یا: self-hosting با Kestrel پشت nginx/ARR
```

## Health Check
- `GET /healthz` — وضعیت سرویس (JSON؛ بدون جزئیات حساس برای عموم)

## Backup و بازیابی
- Backup روزانه SQL Server (full) + log backup (در صورت Full Recovery)
- فایل‌های پیوست (فاز ۲) هم‌زمان backup شوند
- آزمون Restore فصلی — وجود فایل backup بدون آزمون بازیابی کافی نیست (بند 15.10)
- هدف پیشنهادی: RPO ≤ ۲۴ ساعت، RTO ≤ ۴ ساعت (نیازمند اعتبارسنجی با مشتری)

## چک‌لیست استقرار
- [ ] HTTPS الزامی + HSTS
- [ ] Cookie SecurePolicy=Always
- [ ] Developer Exception Page خاموش
- [ ] لاگ Structured + چرخش لاگ
- [ ] Health Check مانیتور
- [ ] اکانت‌های پیش‌فرض demo حذف/غیرفعال
- [ ] Backup تأییدشده