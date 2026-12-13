# 11 — طراحی پایگاه داده (Database Design)

## ERD (هسته فاز ۱)
```mermaid
erDiagram
    Schools ||--o{ AcademicYears : has
    Schools ||--o{ Classrooms : has
    AcademicYears ||--o{ Classrooms : contains
    Schools ||--o{ Students : enrolls
    Classrooms ||--o{ Students : assigns
    AcademicYears ||--o{ Students : year
    Schools ||--o{ Guardians : has
    Students ||--o{ StudentGuardians : linked
    Guardians ||--o{ StudentGuardians : linked
    Schools ||--o{ AdmissionRequests : has
    AdmissionRequests |o--o| Students : creates
    Schools ||--o{ StaffMembers : employs
    Schools ||--o{ UserSchoolRoles : assigns
    Users ||--o{ UserSchoolRoles : holds
    Schools ||--o{ Messages : notifies
    Schools ||--o{ AuditLogs : tracks
```

## جداول
### Tables هویت (ASP.NET Core Identity)
AspNetUsers (+ ستون‌های تجاری: FirstName, LastName, NationalId, IsActiveAccount, ActiveRole, ThemePreference, ProfilePhotoPath, CreatedAtUtc), AspNetRoles, AspNetUserRoles, AspNetUserClaims, ...

### جداول تجاری
| جدول | کلید | نکات |
|---|---|---|
| Schools | Id (=SchoolId), Unique Name | Tenant اصلی؛ Currency, TimeZoneId, LogoPath |
| AcademicYears | Unique (SchoolId, StartJalaliYear) | StartDate/EndDate میلادی UTC؛ IsCurrent |
| Classrooms | Unique (SchoolId, AcademicYearId, Name) | GradeLevel 1..12، Capacity، TeacherUserId |
| Students | Unique (SchoolId, FileNumber) | Index روی NationalId؛ Status enum؛ FK به Classroom/AcademicYear (Restrict) |
| Guardians | Index (SchoolId, Mobile) | NationalId اختیاری |
| StudentGuardians | Unique (StudentId, GuardianId) | Relationship enum، IsPrimary |
| StaffMembers | Index (SchoolId, Mobile) | Position enum؛ UserId اختیاری |
| AdmissionRequests | Index (SchoolId, Status) | ماشین حالت در Domain؛ StatusChangedAt/By؛ AssignedClassroomId؛ StudentId |
| Messages | Unique (RecipientUserId, DedupeKey)؛ Index (RecipientUserId, IsRead) | DedupeKey ضد اعلان تکراری |
| AuditLogs | Index (EntityType, EntityId)، Index OccurredAt | ChangesJson ساختاریافته؛ فقط‌افزودنی |
| ErrorLogs | Unique ErrorId (Guid رهگیری) | Index OccurredAt؛ Status رسیدگی |
| UserSchoolRoles | Unique (SchoolId, UserId, Role) | چندنقشی برای هر مدرسه |
| RolePermissions | Unique (Role, Permission) | نگاشت نقش→مجوز قابل تنظیم |

## قواعد عمومی
- همه جداول تجاری: `Id` Guid (کلید اصلی)، ستون‌های CreatedAt/CreatedBy/UpdatedAt/UpdatedBy/IsDeleted/DeletedAt/DeletedBy و `RowVersion` (concurrency token)
- تاریخ‌ها: `datetime2` UTC — نمایش شمسی فقط در لایه UI (بند 03.12)
- مقادیر مالی (فاز ۲): `decimal(18,0)` ریال — هرگز float (بند 03.14)
- حذف: منطقی (IsDeleted) با فیلتر سراسری؛ Cascade فقط برای جداول کمکی؛ Restrict برای سوابق ارزشمند
- ایندکس‌ها بر اساس الگوی Query واقعی صفحات فهرست

## Migrations
- `InitialCreate` — ساخت کامل schema
- `FixMessageDedupeIndex` — اصلاح یکتاسازی DedupeKey به per-گیرنده
- اعمال در Development: خودکار هنگام startup (فقط Migrationهای pending)؛ در Production: `dotnet ef database update` با پیش‌نمایش و پشتیبان

## سیاست نگهداری
- داده‌های دانش‌آموز: تا پایان قرارداد + مدت قانونی (قابل تنظیم)
- AuditLogs: حداقل ۵ سال؛ آرشیو فاز ۲
- ErrorLogs: ۱۲ ماه