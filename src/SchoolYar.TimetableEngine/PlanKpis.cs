using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.TimetableEngine;

/// <summary>
/// مجموعهٔ KPI مشترک برای مقایسهٔ برنامه‌ها و سناریوها (Phase 2 — بخش ۳).
/// این KPI‌ها مستقل از تابع هدف هر سناریو محاسبه می‌شوند؛ مقایسهٔ مستقیم
/// امتیاز توابع هدف با وزن‌های متفاوت بی‌معناست و عمداً انجام نمی‌شود.
/// </summary>
public sealed class PlanKpis
{
    /// <summary>تعداد زنگ Place‌شده.</summary>
    public required int TotalSlots { get; init; }
    /// <summary>مجموع ساعات الزامی (مخرج پوشش).</summary>
    public required int RequiredSlots { get; init; }
    /// <summary>زنگ‌های بدون پوشش (صریح — هرگز پنهان نمی‌شود).</summary>
    public required int UncoveredSlots { get; init; }
    /// <summary>درصد پوشش (0..100).</summary>
    public required double CoveragePercent { get; init; }
    /// <summary>تعداد تعارض‌ها (نقض‌های محدودیت سخت — باید صفر باشد).</summary>
    public required int Conflicts { get; init; }
    /// <summary>زنگ‌های خالی میانی معلمان.</summary>
    public required int TeacherIdleGaps { get; init; }
    /// <summary>زنگ‌های خالی میانی دانش‌آموزان (بین درس‌های یک کلاس در یک روز).</summary>
    public required int StudentIdleGaps { get; init; }
    /// <summary>تجمع‌های درس در یک روز (مازاد بیش از ۱).</summary>
    public required int SameDayClusters { get; init; }
    /// <summary>جریمهٔ دروس تمرکزی در زنگ دیرهنگام (Σ زنگ−۱).</summary>
    public required int MorningPenalty { get; init; }
    /// <summary>تعداد زنگ آخر روز.</summary>
    public required int LastPeriodCount { get; init; }
    /// <summary>ساعات اضافه‌کاری (فراتر از موظفی).</summary>
    public required int OvertimePeriods { get; init; }
    /// <summary>هزینهٔ تخمینی = OvertimePeriods × overtimeUnitCost (فرمول صریح و مستند).</summary>
    public required long EstimatedCost { get; init; }
    /// <summary>بیشینهٔ بار هفتگی معلمان.</summary>
    public required int MaxTeacherLoad { get; init; }
    /// <summary>انحراف معیار بار معلمان (شاخص توزیع/عدالت).</summary>
    public required double LoadStdDev { get; init; }
    /// <summary>زنگ‌های تغییر یافته نسبت به برنامهٔ پایه (تفاضل متقارن).</summary>
    public required int ChangedSlots { get; init; }
    /// <summary>تعداد جابه‌جایی معلم (زوج‌هایی که معلمشان عوض شده).</summary>
    public required int TeacherReplacements { get; init; }
    /// <summary>تعداد کلاس‌هایی که حداقل یک زنگشان جابه‌جا شده.</summary>
    public required int MovedClassrooms { get; init; }
    /// <summary>دانش‌آموزان متأثر به‌صورت یکتا (جمع ظرفیت کلاس‌های دارای زنگ تغییر یافته).</summary>
    public required int AffectedStudentsUnique { get; init; }
    /// <summary>درصد حفظ برنامهٔ پایه (0..100).</summary>
    public required double RetentionPercent { get; init; }
    /// <summary>زمان محاسبه (ثانیه).</summary>
    public required double SolveSeconds { get; init; }
    /// <summary>زمان تا اولین جواب معتبر (ثانیه) — هدف مهندسی «بازبرنامه‌ریزی اضطراری &lt;۱۰ ثانیه» روی این متریک سنجیده می‌شود.</summary>
    public required double? FirstSolutionSeconds { get; init; }
}

/// <summary>
/// محاسبهٔ KPI مشترک از (مسئله، جواب، برنامهٔ پایهٔ اختیاری).
/// هزینهٔ تخمینی: <c>EstimatedCost = OvertimePeriods × overtimeUnitCost</c> —
/// واحد هزینه را فراخوان تعیین می‌کند (پیش‌فرض ۱ = «واحد هزینهٔ انتزاعی به‌ازای هر زنگ اضافه»).
/// </summary>
public static class PlanKpisCalculator
{
    public static PlanKpis Compute(
        TimetableProblem problem,
        TimetableSolution solution,
        IReadOnlyList<PreviousSlot>? basePlan = null,
        int overtimeUnitCost = 1)
    {
        var slots = solution.Slots;
        var breakPeriods = problem.IdlePolicy.BreakPeriods;

        int required = problem.Classrooms.Sum(c => c.RequiredHours.Values.Sum());
        int uncovered = problem.AllowUncoveredSlots
            ? solution.UncoveredPairs.Sum(u => u.UncoveredCount)
            : Math.Max(0, required - slots.Count);

        // تعارض‌ها: اعتبارسنج مستقل (در حالت اضطراری، کسری پوشش تعارض محسوب نمی‌شود)
        var violations = IndependentValidator.Validate(problem, solution, allowUncovered: problem.AllowUncoveredSlots);

        int teacherGaps = CountIntermediateGaps(slots.Select(s => (s.TeacherId, s.DayOfWeek, s.PeriodIndex)), breakPeriods);
        int studentGaps = CountIntermediateGaps(slots.Select(s => (s.ClassroomId, s.DayOfWeek, s.PeriodIndex)), breakPeriods);

        int clusters = slots
            .GroupBy(s => new { s.ClassroomId, s.SubjectId, s.DayOfWeek })
            .Sum(g => Math.Max(0, g.Count() - 1));

        var morningIds = new HashSet<Guid>(problem.Subjects.Where(s => s.MorningPreferred).Select(s => s.Id));
        int morningPenalty = slots.Where(s => morningIds.Contains(s.SubjectId)).Sum(s => s.PeriodIndex - 1);
        int lastCount = slots.Count(s => s.PeriodIndex == problem.PeriodsPerDay);

        int overtime = 0, maxLoad = 0;
        var loads = new List<int>();
        foreach (var teacher in problem.Teachers)
        {
            int load = slots.Count(s => s.TeacherId == teacher.Id);
            loads.Add(load);
            maxLoad = Math.Max(maxLoad, load);
            int baseline = Math.Min(TimetableConstants.DefaultFullTimeWeeklyPeriods, teacher.MaxWeeklyPeriods);
            if (load > baseline) overtime += load - baseline;
        }
        double mean = loads.Count > 0 ? loads.Average() : 0;
        double stdDev = loads.Count > 0
            ? Math.Sqrt(loads.Sum(l => (l - mean) * (l - mean)) / loads.Count)
            : 0;

        // تغییرات نسبت به برنامهٔ پایه (تفاضل متقارن روی کلید کامل زنگ)
        var baseKeys = basePlan is { Count: > 0 }
            ? basePlan.Select(p => (p.ClassroomId, p.SubjectId, p.TeacherId ?? Guid.Empty, p.DayOfWeek, p.PeriodIndex)).ToHashSet()
            : [];
        var newKeys = slots
            .Select(s => (s.ClassroomId, s.SubjectId, s.TeacherId, s.DayOfWeek, s.PeriodIndex))
            .ToHashSet();
        int changed = baseKeys.Count > 0
            ? baseKeys.Except(newKeys).Count() + newKeys.Except(baseKeys).Count()
            : 0;

        int replacements = 0;
        var movedClassrooms = new HashSet<Guid>();
        if (baseKeys.Count > 0)
        {
            var baseTeacherByPair = basePlan!
                .GroupBy(p => (p.ClassroomId, p.SubjectId))
                .ToDictionary(g => g.Key, g => g.First().TeacherId ?? Guid.Empty);
            var newTeacherByPair = slots
                .GroupBy(s => (s.ClassroomId, s.SubjectId))
                .ToDictionary(g => g.Key, g => g.First().TeacherId);
            foreach (var (pair, newTeacher) in newTeacherByPair)
                if (baseTeacherByPair.TryGetValue(pair, out var baseTeacher) && baseTeacher != newTeacher)
                    replacements++;
            var baseSlotCells = basePlan!
                .Select(p => (p.ClassroomId, p.SubjectId, p.DayOfWeek, p.PeriodIndex))
                .ToHashSet();
            foreach (var s in slots)
                if (!baseSlotCells.Contains((s.ClassroomId, s.SubjectId, s.DayOfWeek, s.PeriodIndex)))
                    movedClassrooms.Add(s.ClassroomId);
        }

        int affectedStudents = problem.Classrooms
            .Where(c => movedClassrooms.Contains(c.Id))
            .Sum(c => c.StudentCount);

        double retention = baseKeys.Count > 0
            ? (double)(baseKeys.Count - baseKeys.Except(newKeys).Count()) / baseKeys.Count * 100.0
            : 100.0;

        return new PlanKpis
        {
            TotalSlots = slots.Count,
            RequiredSlots = required,
            UncoveredSlots = uncovered,
            CoveragePercent = required > 0 ? Math.Round((double)(required - uncovered) / required * 100.0, 1) : 100.0,
            Conflicts = violations.Count,
            TeacherIdleGaps = teacherGaps,
            StudentIdleGaps = studentGaps,
            SameDayClusters = clusters,
            MorningPenalty = morningPenalty,
            LastPeriodCount = lastCount,
            OvertimePeriods = overtime,
            EstimatedCost = (long)overtime * overtimeUnitCost,
            MaxTeacherLoad = maxLoad,
            LoadStdDev = Math.Round(stdDev, 2),
            ChangedSlots = changed,
            TeacherReplacements = replacements,
            MovedClassrooms = movedClassrooms.Count,
            AffectedStudentsUnique = affectedStudents,
            RetentionPercent = Math.Round(retention, 1),
            SolveSeconds = Math.Round(solution.SolveDuration.TotalSeconds, 2),
            FirstSolutionSeconds = solution.FirstSolutionAtSeconds,
        };
    }

    /// <summary>شمارش زنگ‌های خالی میانی بین اولین و آخرین عضو هر گروه در هر روز (بدون زنگ تفریح رسمی).</summary>
    private static int CountIntermediateGaps(
        IEnumerable<(Guid Id, int Day, int Period)> items,
        IReadOnlySet<int> breakPeriods)
    {
        int gaps = 0;
        foreach (var grp in items.GroupBy(i => (i.Id, i.Day)))
        {
            var periods = grp.Select(i => i.Period).ToList();
            int lo = periods.Min(), hi = periods.Max();
            var set = new HashSet<int>(periods);
            for (int p = lo + 1; p < hi; p++)
            {
                if (breakPeriods.Contains(p)) continue; // استثنای استراحت رسمی
                if (!set.Contains(p)) gaps++;
            }
        }
        return gaps;
    }
}