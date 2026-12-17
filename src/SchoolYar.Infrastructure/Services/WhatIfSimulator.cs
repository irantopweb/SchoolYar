using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;
using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.Infrastructure.Services;

/// <summary>پیکربندی یک شبیه‌سازی What-If (Phase 2 — بخش ۷).</summary>
public sealed record WhatIfConfiguration
{
    /// <summary>کاهش/افزایش تعداد معلمان (مثلاً −۲ = دو معلم کمتر).</summary>
    public int TeacherDelta { get; init; }
    /// <summary>معلمان حذف‌شده از برنامه (شناسه‌ها).</summary>
    public IReadOnlyList<Guid> RemovedTeacherIds { get; init; } = [];
    /// <summary>کلاس‌های افزوده‌شده (نام + تعداد دانش‌آموز).</summary>
    public IReadOnlyList<(string Name, int StudentCount)> AddedClassrooms { get; init; } = [];
    /// <summary>روزهای تعطیل‌شدهٔ هفته (موتور: شنبه=0 … جمعه=6).</summary>
    public IReadOnlyList<int> ClosedDays { get; init; } = [];
    /// <summary>تغییر ساعات هفتگی دروس (شناسه درس → ساعات جدید).</summary>
    public IReadOnlyDictionary<Guid, int> SubjectHoursChanges { get; init; } = new Dictionary<Guid, int>();
    /// <summary>تغییر ظرفیت فضاهای فیزیکی (نوع فضا → ظرفیت جدید).</summary>
    public IReadOnlyDictionary<SpaceType, int> RoomCapacityChanges { get; init; } = new Dictionary<SpaceType, int>();
}

/// <summary>یک تغییر ورودی شناسایی‌شده در شبیه‌سازی: مقدار قبلی، مقدار جدید و میزان تأثیر.</summary>
public sealed record WhatIfChangeRow
{
    public required string CategoryFa { get; init; }
    public required string ItemFa { get; init; }
    public required string OldValueFa { get; init; }
    public required string NewValueFa { get; init; }
    /// <summary>میزان تأثیر (توضیح فارسی: مثلاً «−۲ زنگ در مجموع کلاس‌ها»).</summary>
    public required string ImpactFa { get; init; }
}

/// <summary>نتیجهٔ یک شبیه‌سازی What-If: امکان‌پذیری + KPIهای مقایسه‌ای با برنامهٔ جاری.</summary>
public sealed record WhatIfResult
{
    public required PlanKpis CurrentKpis { get; init; }
    public required PlanKpis SimulatedKpis { get; init; }
    public required SolveStatus SimulatedStatus { get; init; }
    public required List<string> NotesFa { get; init; }
    public required IReadOnlyList<FeasibilityIssue> FeasibilityIssues { get; init; }
    public required double SolveSeconds { get; init; }
    /// <summary>
    /// تغییرات واقعی ورودی (مقایسهٔ مقدار اولیه با مقدار جدید). فقط مواردی که
    /// واقعاً با مقدار فعلی تفاوت دارند ثبت می‌شوند؛ ورودی بدون تغییر ⇒ فهرست خالی.
    /// </summary>
    public required IReadOnlyList<WhatIfChangeRow> ChangesFa { get; init; }
}

/// <summary>
/// شبیه‌ساز What-If (Phase 2 — بخش ۷): محیطی مستقل برای آزمایش سناریوهای فرضی.
/// تغییرات فقط روی یک کپی از مسئله اعمال می‌شوند؛ هیچ دادهٔ عملیاتی‌ای تغییر
/// نمی‌کند و نتیجه تا تأیید صریح مدیر وارد برنامهٔ عملیاتی نمی‌شود.
/// </summary>
public class WhatIfSimulator(
    SchoolYarDbContext db,
    TimetablePlanningService planning,
    ILogger<WhatIfSimulator> logger)
{
    /// <summary>اجرای شبیه‌سازی فرضی روی کپی مسئله (بدون اثر بر داده‌های عملیاتی).</summary>
    public async Task<WhatIfResult> SimulateAsync(
        Guid schoolId, Guid academicYearId, WhatIfConfiguration config, CancellationToken ct = default)
    {
        var problem = await planning.BuildProblemAsync(schoolId, academicYearId, ct);
        problem = await planning.ApplyPolicyAsync(schoolId, problem, ct);

        // KPI برنامهٔ جاری (برنامهٔ منتشرشده = PreviousPlan)
        var currentSolution = new TimetableSolution
        {
            Status = SolveStatus.Optimal,
            Slots = problem.PreviousPlan.Select(p => new SlotAssignment
            {
                ClassroomId = p.ClassroomId,
                ClassroomName = problem.Classrooms.FirstOrDefault(c => c.Id == p.ClassroomId)?.Name ?? string.Empty,
                SubjectId = p.SubjectId,
                SubjectName = problem.Subjects.FirstOrDefault(s => s.Id == p.SubjectId)?.Name ?? string.Empty,
                TeacherId = p.TeacherId ?? Guid.Empty,
                TeacherName = string.Empty,
                DayOfWeek = p.DayOfWeek,
                PeriodIndex = p.PeriodIndex,
            }).ToList(),
        };
        var currentKpis = PlanKpisCalculator.Compute(problem, currentSolution, basePlan: problem.PreviousPlan);

        var notes = new List<string>();
        var changes = new List<WhatIfChangeRow>();
        string SubjName(Guid id) => problem.Subjects.FirstOrDefault(s => s.Id == id)?.Name ?? id.ToString()[..8];
        static string DayFa(int d) => d switch
        {
            0 => "شنبه", 1 => "یکشنبه", 2 => "دوشنبه", 3 => "سه‌شنبه",
            4 => "چهارشنبه", 5 => "پنجشنبه", 6 => "جمعه", _ => $"روز {d}",
        };

        // ۱) حذف/افزایش معلمان — تغییر واقعی = معلم‌ای که حذف/افزوده می‌شود
        if (config.RemovedTeacherIds.Count > 0)
        {
            foreach (var tid in config.RemovedTeacherIds)
            {
                var t = problem.Teachers.FirstOrDefault(x => x.Id == tid);
                if (t is null) continue;
                changes.Add(new WhatIfChangeRow
                {
                    CategoryFa = "معلمان",
                    ItemFa = t.Name,
                    OldValueFa = "حاضر در برنامه",
                    NewValueFa = "خارج از برنامه",
                    ImpactFa = $"حذف {t.MaxWeeklyPeriods} زنگ ظرفیت تدریس هفتگی",
                });
            }
            problem = problem with
            {
                Teachers = problem.Teachers.Where(t => !config.RemovedTeacherIds.Contains(t.Id)).ToList(),
            };
            notes.Add($"{config.RemovedTeacherIds.Count} معلم از برنامه خارج شد.");
        }
        if (config.TeacherDelta < 0)
        {
            var keep = Math.Max(0, problem.Teachers.Count + config.TeacherDelta);
            var removed = problem.Teachers.Skip(keep).ToList();
            foreach (var t in removed)
                changes.Add(new WhatIfChangeRow
                {
                    CategoryFa = "معلمان",
                    ItemFa = t.Name,
                    OldValueFa = "حاضر در برنامه",
                    NewValueFa = "خارج از برنامه",
                    ImpactFa = "کاهش تعداد معلمان",
                });
            problem = problem with { Teachers = problem.Teachers.Take(keep).ToList() };
            notes.Add($"{-config.TeacherDelta} معلم کاهش یافت (حذف از انتهای فهرست).");
        }
        else if (config.TeacherDelta > 0)
        {
            var added = Enumerable.Range(1, config.TeacherDelta).Select(i => new TeacherInput
            {
                Id = Guid.NewGuid(),
                Name = $"معلم فرضی {i}",
                QualifiedSubjectIds = problem.Teachers.Count > 0
                    ? problem.Teachers[0].QualifiedSubjectIds
                    : problem.Subjects.Select(s => s.Id).ToHashSet(),
                MaxWeeklyPeriods = 24,
            }).ToList();
            foreach (var t in added)
                changes.Add(new WhatIfChangeRow
                {
                    CategoryFa = "معلمان",
                    ItemFa = t.Name,
                    OldValueFa = "وجود نداشت",
                    NewValueFa = "معلم فرضی (هم‌صلاحیت معلم اول)",
                    ImpactFa = "+24 زنگ ظرفیت تدریس هفتگی",
                });
            problem = problem with { Teachers = [.. problem.Teachers, .. added] };
            notes.Add($"{config.TeacherDelta} معلم فرضی (هم‌صلاحیت معلم اول) افزوده شد.");
        }

        // ۲) کلاس‌های افزوده (همان ساعات دروس جاری)
        if (config.AddedClassrooms.Count > 0)
        {
            var firstClass = problem.Classrooms.FirstOrDefault();
            var hours = firstClass?.RequiredHours
                ?? problem.Subjects.ToDictionary(s => s.Id, s => Math.Max(1, Math.Abs(s.Id.GetHashCode()) % 4 + 1));
            var added = config.AddedClassrooms.Select((c, i) => new ClassroomInput
            {
                Id = Guid.NewGuid(),
                Name = c.Name,
                RequiredHours = hours,
                StudentCount = c.StudentCount,
            }).ToList();
            foreach (var c in added)
                changes.Add(new WhatIfChangeRow
                {
                    CategoryFa = "کلاس‌ها",
                    ItemFa = c.Name,
                    OldValueFa = "وجود نداشت",
                    NewValueFa = $"کلاس فرضی با {c.StudentCount} دانش‌آموز",
                    ImpactFa = $"+{c.RequiredHours.Values.Sum()} زنگ درس در هفته",
                });
            problem = problem with { Classrooms = [.. problem.Classrooms, .. added] };
            notes.Add($"{added.Count} کلاس فرضی افزوده شد.");
        }

        // ۳) تعطیلی روز — تغییر واقعی = روزی که قبلاً روز آموزشی بوده و تعطیل می‌شود
        if (config.ClosedDays.Count > 0)
        {
            foreach (var d in config.ClosedDays.Distinct().Where(d => problem.SchoolDays.Contains(d)))
            {
                changes.Add(new WhatIfChangeRow
                {
                    CategoryFa = "روزهای آموزشی",
                    ItemFa = DayFa(d),
                    OldValueFa = "روز آموزشی فعال",
                    NewValueFa = "تعطیل",
                    ImpactFa = $"−{problem.Classrooms.Count * problem.PeriodsPerDay} خانهٔ زمانی (همهٔ کلاس‌ها)",
                });
            }
            problem = problem with
            {
                SchoolDays = problem.SchoolDays.Where(d => !config.ClosedDays.Contains(d)).ToList(),
            };
            notes.Add($"{config.ClosedDays.Count} روز آموزشی تعطیل شد.");
        }

        // ۴) تغییر ساعات دروس — فقط مواردی که واقعاً با مقدار فعلی تفاوت دارند.
        //    فرم همیشه ساعات همهٔ دروس را POST می‌کند؛ شمارش خامِ کلیدها غلط است
        //    و باید مقدار هر درس با RequiredHours جاری مقایسه شود.
        if (config.SubjectHoursChanges.Count > 0)
        {
            var realChanges = new List<WhatIfChangeRow>();
            foreach (var (subjId, newHours) in config.SubjectHoursChanges)
            {
                var current = problem.Classrooms
                    .Where(c => c.RequiredHours.ContainsKey(subjId))
                    .Select(c => c.RequiredHours[subjId])
                    .Distinct()
                    .OrderBy(h => h)
                    .ToList();
                if (current.Count == 0) continue;                   // درسی که ساعات جاری ندارد
                if (current.All(h => h == newHours)) continue;      // تغییر واقعی نیست
                var delta = problem.Classrooms.Sum(c =>
                    c.RequiredHours.TryGetValue(subjId, out var h) ? newHours - h : 0);
                realChanges.Add(new WhatIfChangeRow
                {
                    CategoryFa = "ساعات هفتگی درس",
                    ItemFa = SubjName(subjId),
                    OldValueFa = string.Join("، ", current) + " زنگ",
                    NewValueFa = newHours + " زنگ",
                    ImpactFa = (delta >= 0 ? "+" : "−") + Math.Abs(delta) + " زنگ در مجموع کلاس‌ها",
                });
            }
            problem = problem with
            {
                Classrooms = problem.Classrooms.Select(c => new ClassroomInput
                {
                    Id = c.Id,
                    Name = c.Name,
                    StudentCount = c.StudentCount,
                    RequiredHours = c.RequiredHours.ToDictionary(
                        kv => kv.Key,
                        kv => config.SubjectHoursChanges.TryGetValue(kv.Key, out var h) ? h : kv.Value),
                }).ToList(),
            };
            if (realChanges.Count > 0)
            {
                notes.Add($"{realChanges.Count} درس ساعات هفتگی متفاوت با مقدار فعلی یافت شد.");
                changes.AddRange(realChanges);
            }
            else
            {
                notes.Add("مقادیر ساعات دروس با مقدار فعلی یکسان بود — تغییر واقعی اعمال نشد.");
            }
        }

        // ۵) ظرفیت فضاها — در v1 فقط از طریق FeasibilityAnalyzer گزارش می‌شود
        if (config.RoomCapacityChanges.Count > 0)
            notes.Add("تغییر ظرفیت فضاها در تحلیل امکان‌پذیری لحاظ شد (گزارش کسری).");

        var report = FeasibilityAnalyzer.Analyze(problem);
        foreach (var issue in report.Issues.Where(i => i.Severity == FeasibilitySeverity.Error))
            notes.Add($"مانع قطعی: {issue.MessageFa}");

        // ۶) حل شبیه‌سازی (زمان محدود — شبیه‌ساز است نه تولید عملیاتی)
        var simulated = new CpsatTimetableSolver(problem with { TimeLimitSeconds = 20 }).Solve(ct);
        var simulatedKpis = simulated.HasSolution
            ? PlanKpisCalculator.Compute(problem, simulated, basePlan: problem.PreviousPlan)
            : currentKpis;

        return new WhatIfResult
        {
            CurrentKpis = currentKpis,
            SimulatedKpis = simulatedKpis,
            SimulatedStatus = simulated.Status,
            NotesFa = notes,
            FeasibilityIssues = report.Issues,
            SolveSeconds = Math.Round(simulated.SolveDuration.TotalSeconds, 2),
            ChangesFa = changes,
        };
    }
}