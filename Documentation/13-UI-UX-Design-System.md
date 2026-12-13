# 13 — سیستم طراحی UI/UX

## اصول بصری
- **رنگ برند**: آبی آسمانی `#2e86de` + خاکستری؛ متن سرمه‌ای `#1a2333` (بند 06.04)
- **همه رنگ‌ها از CSS Variables** (`--sy-*`) ← تغییر برند بدون دستکاری پراکنده (بند 06.05)
- **فونت**: وزیرمتن (OFL) با وزن‌های ۱۰۰ تا ۹۰۰، محلی (بدون CDN)
- **آیکون**: Bootstrap Icons (MIT) — آیکون هرگز تنها حامل معنا نیست
- **قالب پایه**: Bootstrap 5.3 RTL (MIT) + پوسته اختصاصی مدرسه‌یار

## Design Tokens
```css
:root {
  --sy-brand: #2e86de;
  --sy-brand-dark: #1b6ec2;
  --sy-brand-light: #e8f1fb;
  --sy-text: #1a2333;
  --sy-text-muted: #5a6a7e;
  --sy-bg: #f4f6f9;
  --sy-surface: #ffffff;
  --sy-border: #dde3ea;
  --sy-sidebar-bg: #1e2a3a;
  --sy-success: #1e8e5a;
  --sy-warning: #b7791f;
  --sy-danger: #c0392b;
  --sy-radius: 10px;
}
[data-bs-theme="dark"] { /* پالت تاریک محلی با کنتراست بررسی‌شده */ }
```

## ساختار پوسته (Layout)
```mermaid
graph LR
    S[سایدبار راست ۲۵۰px] --> M[ناحیه اصلی]
    M --> H[هدر چسبان: breadcrumbs، پیام، تم، پروفایل]
    M --> I[نوار توضیح صفحه - قابل بستن با حفظ]
    M --> C[محتوا]
    M --> F[فوتر: نام محصول + نسخه]
```
- موبایل (کمتر از ۹۹۲px): سایدبار کشویی + backdrop
- Full-width responsive (بدون محدودیت عرض بی‌دلیل)

## الگوهای مشترک (کامپوننت‌ها)
| الگو | فایل/کلاس | کاربرد |
|---|---|---|
| جدول داده | `.table-sy` + `_Pager` | فهرست‌ها با sort/pager یکسان |
| صفحه‌بندی | `_Pager.cshtml` | شماره صفحه، اندازه صفحه (10/25/50/100)، حفظ فیلترها در URL |
| کارت آماری | `.stat-card` | داشبورد |
| Badge وضعیت | `.status-badge` (active/pending/danger/info) | نمایش وضعیت رکوردها |
| Timeline | `.timeline` | تاریخچه تغییرات |
| Empty state | `.empty-state` | نبود داده + راهنمای اقدام |
| Action item | `.action-item` | «اقدامات موردنیاز من» با اولویت |
| مودال تأیید | Bootstrap modal | عملیات مخرب با تأیید تایپی |

## ناوبری
- جستجوی فوری منو (client-side روی data-key)
- گروه‌های باز/بسته با حفظ وضعیت در localStorage
- Breadcrumb + عنوان صفحه + هایلایت آیتم فعال منو (هماهنگ با route)
- دکمه بازگشت در صفحات فرم/جزئیات
- حفظ state فهرست در URL (بازگشت از جزئیات، فیلترها را حفظ می‌کند)

## فرم‌ها
- ستاره قرمز برای فیلد اجباری + پیام خطای فارسی کنار فیلد
- اعتبارسنجی دوطرفه (jquery-validate + DataAnnotations)
- Datepicker شمسی (persian-datepicker MIT) با نمونه `1404-05-10`
- `data-dirty-guard`: هشدار قبل از ترک فرم تغییرات‌یافته
- قفل دکمه ارسال تا ۴ ثانیه (ضد ارسال مجدد)
- حفظ مقادیر پس از خطای اعتبارسنجی (بازگردانی ViewModel با ورودی‌ها)

## دسترس‌پذیری
- `focus-visible` با outline برند
- aria-label روی دکمه‌های آیکونی
- برچسب کامل فرم‌ها (label/for)
- کنتراست هر دو تم (بررسی در فاز آزمون UI)

## تم روشن/تاریک
- دکمه در هدر؛ ذخیره در localStorage + فیلد `ThemePreference` کاربر
- بازاعمال در ورود بعدی از کلیم `theme`
- نمودارها با رنگ متناسب تم (Chart.js)