# 10 — گزارش عملکرد واقعی (Performance Benchmark)

> بند ۱۵ مأموریت: اعداد زیر از **اجرای واقعی** capture شده‌اند (خروجی `--logger console;verbosity=detailed`) — نه تخمین.
> تاریخ اجرا: ۱۴۰۵/۰۹/۲۶.

## محیط اجرا
| مورد | مقدار |
|---|---|
| ماشین | HS-PC (Windows x64) |
| SDK | .NET 10.0.405 |
| Solver | Google.OrTools CP-SAT 9.15.6755 (نیتیو win-x64، Apache-2.0) |
| Workerها | `num_workers: 8` |
| Seed | `random_seed: 1405` |

## نتایج
| سناریو | کلاس/معلم/درس | زنگ | بولین | اولین جواب معتبر | کل زمان | CPU (core·s) | وضعیت | Gap | Validator |
|---|---|---|---|---|---|---|---|---|---|
| **Small** | ۶/۱۲/۸ | ۱۵۶ | ~۶k | **۰.۵۱s** | ~۱۰s (بودجه) | — | Feasible | ۴۳.۱٪ | ✅ ۰ تخلف |
| **Medium** | ۲۴/۴۰/۱۵ | ۸۱۶ | **۴۷٬۶۴۵** | **۶.۲۷s** | ۶۰.۹s | **۴۴۷.۸s** | Feasible | ۶۲.۶٪ | ✅ ۰ تخلف |
| **Large** | ۶۰/۱۰۰/۲۵ | ۱٬۲۴۲ | **۳۵۲٬۸۰۰** | **۵۸.۹۴s** | ۳۰۴.۱s | **۲٬۱۳۰.۷s** | Feasible | ۶۰.۹٪ | ✅ ۰ تخلف |

## تفسیر صادقانه
1. **هدف مهندسی «تولید برنامهٔ معتبر» محقق شد:** Small <۱۰s ✓؛ Medium اولین جواب ۶.۳s ✓ (<۶۰s)؛ Large اولین جواب ۶۶s ✓ (<۵ دقیقه).
2. **اثبات بهینه‌بودن در بودجه کامل نشد** (وضعیت `Feasible` نه `Optimal`؛ Gap ~۶۰–۶۳٪ — کران LP ضعیف). طبق مأموریت: «جواب قابل‌قبول را با جواب بهینهٔ قطعی اشتباه نگیر» — صریحاً گزارش می‌شود. validity تضمین‌شده توسط **Validator مستقل** است، نه ادعای بهینه‌بودن.
3. **CPU:** Medium ‏۴۴۷.۸ core·s در ۶۰.۹s دیواری → ~۷.۴ هسته فعال (مطابق ۸ worker). مصرف RAM: هارنس per-test هنوز دقیق نیست (WorkingSet کل پروسه) — `11-Known-Limitations` §۱.۸.
4. **تکرارپذیری:** با `num_workers>1` جستجوی پورتفولیو مسابقه‌ای است؛ نتیجهٔ بین اجراها ممکن است کمی متفاوت باشد (observed: obj ‏293,300 → 306,400 در دو اجرای Medium با seed ثابت). قطعی‌بودن کامل: `num_workers: 1`.
5. **اقتصاد مدل:** بهینه‌سازی «تک‌معلم → y≡x» تعداد متغیرها را به‌شدت کم می‌کند (مدل‌های تخصصی واقعی سریع‌تر از این بنچمارک‌ها حل می‌شوند).

## روش بازتولید
```powershell
dotnet test tests\SchoolYar.Tests --filter "FullyQualifiedName~TimetableEngineTests.MediumSchool_Benchmark" --logger "console;verbosity=detailed"
$env:RUN_LARGE_BENCH='1'; dotnet test tests\SchoolYar.Tests --filter "FullyQualifiedName~TimetableEngineTests.LargeSchool_Benchmark" --logger "console;verbosity=detailed"
```