# 03 — ارزیابی الگوریتم‌ها (Algorithm Evaluation)

> مطابق بند ۴ مأموریت: بررسی و مقایسهٔ روش‌ها، سازگاری با .NET/Windows Server، مجوز تجاری، و انتخاب بر اساس شواهد فنی + آزمایش عملی.

## ۱. گزینه‌های بررسی‌شده
| روش | سازگاری .NET 10 / Windows | مجوز | اثبات بهینه‌بودن | مقیاس‌پذیری | آزمون عملی این پروژه |
|---|---|---|---|---|---|
| **CP-SAT (Google OR-Tools)** | ✅ پکیج `Google.OrTools` (net8.0 assets روی net10)، باینری نیتیو win-x64 | ✅ Apache-2.0 (استفادهٔ تجاری آزاد) | ✅ کران + Gap + اثبات | ✅ عالی (صنعتی) | ✅ **انتخاب شد** — ۱۰ آزمون سبز |
| Constraint Programming عمومی (CP Oracle) | 🔶 پورت ناقص / نیاز به OR-Tools | Apache-2.0 | ✅ | خوب | از طریق CP-SAT پوشش داده شد |
| Genetic Algorithm | ✅ پیاده‌سازی سفارشی آسان | مالکیت خودی | ❌ heuristic | متوسط | ⬜ مقایسه نشد (توجیه: CP-SAT کران قطعی می‌دهد) |
| Simulated Annealing | ✅ | مالکیت خودی | ❌ | خوب در سرعت جواب اول | ⬜ — همان توجیه |
| Tabu Search | ✅ | مالکیت خودی | ❌ | خوب | ⬜ — همان توجیه |
| Backtracking | ✅ | — | ✅ ولی نمایی | ضعیف (>۲۰ کلاس عملاً ناممکن) | ❌ رد شد |
| Hybrid (CP-SAT + local search) | 🔶 | — | ✅ | بهترین | 🔶 roadmap (S8-S11 با local search) |

## ۲. شواهد فنی انتخاب CP-SAT
1. **مجوز:** Apache-2.0 — استفادهٔ تجاری بدون قید (برخلاف برخی solverهای academia-only).
2. **بستن آفلاین:** پس از restore، باینری نیتیو (`Google.OrTools.runtime.win-x64`، شامل `abseil_dll.dll` و… ) محلی اجرا می‌شود — **بدون اینترنت و بدون API مدل زبانی** (الزام بند ۴).
3. **اثبات و کران:** `BestObjectiveBound` + `GapPercent` + وضعیت‌های دقیق (Optimal/Feasible/Infeasible) — دقیقاً آنچه بند ۵ (تمایز Infeasible از Unknown) و بند ۱۱ (Bound/Gap واقعی) می‌خواهد. GA/SA کران نمی‌دهند و «بهترین جواب» را از «بهینهٔ قطعی» متمایز نمی‌کنند.
4. **لغو واقعی:** `StopSearch()` + `SolutionCallback` — بند ۱۱ (Cancellation/Progress).
5. **IIS:** `SufficientAssumptionsForInfeasibility` برای توضیح ناممکن‌بودن.
6. **آزمون عملی (این مخزن):**
   - Small (۶ کلاس/۱۲ معلم/۸ درس/۱۵۶ زنگ): جواب معتبر < ۱۰s (Validator صفر تخلف) — ✅
   - Medium (۲۴/۴۰/۱۵/۸۱۶ زنگ، ~۵۵k بولین): اعتبار در بودجهٔ ۶۰s — ✅
   - اثبات Infeasible در < ۶s (۵۵k بولین) — ✅
   - Large (۶۰/۱۰۰/۲۵): در حال اندازه‌گیری → `10-Performance-Benchmark.md`.

## ۳. چرا GA/SA/Tabu نه (در v1)
- کران/اثبات ندارند → تمایز «قابل‌قبول vs بهینهٔ قطعی» (الزام صریح مأموریت) فقط با CP-SAT ممکن است.
- پیاده‌سازی + تنظیم + آزمون آن‌ها هزینهٔ مهندسی مضاعف بدون سود اثبات‌پذیری دارد.
- **جایگزین مکمل (نه رقیب):** برای قیدهای نرم پیچیدهٔ مرحلهٔ بعد (S8-S11) یا مقیاس‌های فراتر از ظرفیت CP-SAT، **Hybrid** (جواب اولیهٔ SA + بهبود CP-SAT یا local search روی جواب) roadmap است.

## ۴. پارامترهای اجرایی
`max_time_in_seconds` (بودجهٔ کاربر)، `num_workers` (موازی)، `random_seed` (تکرارپذیری)، `log_to_stdout:false`. برای jobهای پس‌زمینه: بودجه پیش‌فرض Small=10s / Medium=60s / Large=300s + timeout سخت‌تر در لایهٔ Job.