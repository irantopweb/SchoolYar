# 10 — معماری سامانه (System Architecture)

## سبک معماری: Modular Monolith
یک Solution با چهار پروژه؛ ماژول‌ها با پوشه/اسپیس‌ها تفکیک شده و در صورت نیاز قابل تفکیک به سرویس‌ها هستند. دلیل انتخاب: بند 02.01 استاندارد — سادگی، سرعت توسعه، عدم پیچیدگی توزیع‌شده بدون ضرورت.

```mermaid
graph TD
    subgraph Web["SchoolYar.Web (MVC + Razor)"]
        C[Controllers] --> VM[ViewModels]
        C --> SEC[Security: HasPermission/Policy]
        L[Views/Shared: Layout, Pager, DesignSystem]
    end
    subgraph Infra["SchoolYar.Infrastructure"]
        DB[(EF Core + SQL Server)]
        ID[Identity]
        SVC[Services: Audit/Message/ErrorLog/Permission/Excel]
        SEED[DbSeeder demo]
    end
    subgraph Domain["SchoolYar.Domain (بدون وابستگی)"]
        ENT[Entities]
        WF[AdmissionWorkflow - logic pure]
        PD[PersianDateHelper]
        SEC2[Roles/Permissions]
    end
    Web --> Infra
    Infra --> Domain
    Web --> Domain
```

## System Context Diagram
```mermaid
graph LR
    U[کاربر مدرسه] -->|HTTP/HTTPS| S[مدرسه‌یار]
    S -->|SQL| DB[(SQL Server)]
    S -.->|فاز ۲| SMS[Provider پیامک - قابل تنظیم]
    S -.->|فاز ۳ اختیاری| AI[سرویس AI - غیراجباری]
    PA[مدیرکل پلتفرم] --> S
```

## جریان درخواست (Request Pipeline)
```mermaid
sequenceDiagram
    participant B as مرورگر
    participant M as Middleware
    participant C as Controller
    participant S as Service
    participant D as SQL Server
    B->>M: درخواست + Cookie
    M->>M: Authentication → Authorization
    M->>C: Action + [HasPermission]
    C->>S: فراخوانی سرویس (Audit/Message/...)
    S->>D: EF Core (فیلتر سراسری SchoolId)
    D-->>S: نتیجه
    S-->>C: موفق/خطا
    C-->>B: View / Redirect (PRG)
```

## لایه‌ها و مسئولیت‌ها
| لایه | پروژه | مسئولیت | ممنوعیت |
|---|---|---|---|
| Domain | SchoolYar.Domain | موجودیت، قواعد خالص، ماشین حالت | وابستگی به EF/ASP.NET |
| Infrastructure | SchoolYar.Infrastructure | DbContext، Identity، سرویس‌ها، Seed | منطق نمایش |
| Web | SchoolYar.Web | Controller، View، ViewModel، Authorization | SQL و منطق تجاری در Controller |

## تصمیمات کلیدی
1. **MVC + Razor** (نه SPA): بند 01.01 استاندارد؛ سادگی استقرار؛ فرم‌محوری با PRG
2. **فیلتر سراسری Tenant** در DbContext به‌جای فیلتر دستی در هر کوئری
3. **Policy پویا برای مجوز** (`Permission:xxx`) به‌جای Hardcode نقش‌ها
4. **Audit با SaveChangesInterceptor-style در سرویس** + Diff ساختاریافته
5. **Bootstrap 5.3 RTL محلی** + وزیرمتن + Chart.js + persian-datepicker (همه MIT/OFL، بدون CDN)
6. **ClosedXML** برای Excel (MIT)
7. **PersianCalendar داخلی .NET** برای تقویم شمسی (بدون وابستگی)

## Deployment Diagram
```mermaid
graph TD
    Client[مرورگر کاربر] -->|HTTPS 443| RV[Reverse Proxy / IIS]
    RV --> App[ASP.NET Core App - SchoolYar.Web]
    App --> SQL[(SQL Server)]
    App --> FS[ذخیره‌سازی فایل - فاز ۲]
```