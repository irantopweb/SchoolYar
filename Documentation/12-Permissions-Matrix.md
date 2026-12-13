# 12 — ماتریس مجوزها (Permissions Matrix)

## الگو
مجوزها بر اساس «موجودیت × عملیات» (بند 04.06): `<entity>.<operation>`.
ارزیابی از جدول `RolePermissions` بر اساس **نقش فعال** کاربر — نه نقش‌های Identity صرف.

## فهرست مجوزها
| مجوز | شرح |
|---|---|
| school.manage | مدیریت تنظیمات مدرسه |
| academicYear.manage | مدیریت سال‌های تحصیلی |
| user.manage | مدیریت کاربران (فهرست، فعال/غیرفعال) |
| role.assign | تخصیص نقش |
| errors.view | پنل خطاهای فنی |
| audit.view | تاریخچه تغییرات |
| student.view / create / edit / delete / export | عملیات دانش‌آموز |
| student.sensitive.view | داده حساس (پزشکی/مشاوره‌ای) — مجوز جدا |
| guardian.view / create / edit / delete | عملیات والدین |
| classroom.view / manage | کلاس‌ها |
| admission.view / create / process | گردش کار پذیرش (process = اجرای گذار) |
| staff.view / manage | کارکنان |

## ماتریس نقش×مجوز (مقادیر Seed اولیه — قابل تنظیم از DB)
| مجوز | SchoolAdmin | Principal | DeputyEducation | DeputyDisciplinary | Teacher | Counselor | FinancialOfficer | ExecutiveStaff |
|---|:-:|:-:|:-:|:-:|:-:|:-:|:-:|:-:|
| school.manage | ✅ | ✅ | — | — | — | — | — | — |
| academicYear.manage | ✅ | ✅ | — | — | — | — | — | — |
| user.manage | ✅ | — | — | — | — | — | — | — |
| role.assign | ✅ | — | — | — | — | — | — | — |
| errors.view | ✅ | — | — | — | — | — | — | — |
| audit.view | ✅ | ✅ | — | — | — | — | — | — |
| student.view | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ | ✅ |
| student.create | ✅ | ✅ | ✅ | — | — | — | — | — |
| student.edit | ✅ | ✅ | ✅ | — | — | — | — | — |
| student.delete | ✅ | — | — | — | — | — | — | — |
| student.export | ✅ | ✅ | ✅ | — | — | — | — | — |
| student.sensitive.view | ✅ | ✅ | — | — | — | ✅ | — | — |
| guardian.view | ✅ | ✅ | ✅ | ✅ | — | ✅ | ✅ | ✅ |
| guardian.create/edit | ✅ | ✅ | ✅ | — | — | — | ✅ | — |
| guardian.delete | ✅ | — | — | — | — | — | — | — |
| classroom.view | ✅ | ✅ | ✅ | ✅ | ✅ | — | — | ✅ |
| classroom.manage | ✅ | ✅ | ✅ | — | — | — | — | — |
| admission.view | ✅ | ✅ | ✅ | — | — | — | — | — |
| admission.create | ✅ | ✅ | ✅ | — | — | — | — | — |
| admission.process | ✅ | ✅ | ✅ | — | — | — | — | — |
| staff.view | ✅ | ✅ | — | — | — | — | — | — |
| staff.manage | ✅ | — | — | — | — | — | — | — |

## PlatformAdmin
- خارج از scop مدرسه؛ `*` (همه مجوزها)
- دسترسی به داده هر مدرسه فقط با مسیر صریح + ثبت Audit (بند 04.08)

## اصول enforcement
1. UI: منو/دکمه بر اساس مجوز نقش فعال نمایش داده می‌شود (تجربه کاربری)
2. سرور: `[HasPermission("...")]` روی همه Actionها — منبع حقیقت (بند 04.05)
3. داده: فیلتر سراسری Tenant + مجوز جدا برای داده حساس
4. تغییر نگاشت نقش→مجوز: فاز ۲ از پنل مدیریت (فعلاً Seed + جدول قابل ویرایش مستقیم)