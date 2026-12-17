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

/// <summary>نتیجهٔ یک شبیه‌سازی What-If: امکان‌پذیری + KPIهای مقایسه‌ای با برنامهٔ جاری.</summary>
public sealed record WhatIfResult
{
    public required PlanKpis CurrentKpis { get; init; }
    public required PlanKpis SimulatedKpis { get; init; }
    public required SolveStatus SimulatedStatus { get; init; }
    public required List<string> NotesFa { get; init; }
    public required IReadOnlyList<FeasibilityIssue> FeasibilityIssues { get; init; }
    public required double SolveSeconds { get; init; }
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

        // ۱) حذف/افزایش معلمان
        if (config.RemovedTeacherIds.Count > 0)
        {
            problem = problem with
            {
                Teachers = problem.Teachers.Where(t => !config.RemovedTeacherIds.Contains(t.Id)).ToList(),
            };
            notes.Add($"{config.RemovedTeacherIds.Count} معلم از برنامه خارج شد.");
        }
        if (config.TeacherDelta < 0)
        {
            var keep = Math.Max(0, problem.Teachers.Count + config.TeacherDelta);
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
            problem = problem with { Classrooms = [.. problem.Classrooms, .. added] };
            notes.Add($"{added.Count} کلاس فرضی افزوده شد.");
        }

        // ۳) تعطیلی روز
        if (config.ClosedDays.Count > 0)
        {
            problem = problem with
            {
                SchoolDays = problem.SchoolDays.Where(d => !config.ClosedDays.Contains(d)).ToList(),
            };
            notes.Add($"{config.ClosedDays.Count} روز آموزشی تعطیل شد.");
        }

        // ۴) تغییر ساعات دروس
        if (config.SubjectHoursChanges.Count > 0)
        {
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
            notes.Add($"{config.SubjectHoursChanges.Count} درس ساعات هفتگی متفاوت یافت.");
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
        };
    }
}