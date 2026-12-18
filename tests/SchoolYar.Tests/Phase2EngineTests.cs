using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>
/// آزمون‌های Phase 2 موتور (بخش‌های ۱، ۲، ۳، ۵ و ۱۰): سیاست زنگ خالی،
/// ممیزی مستقل تابع هدف، حالت بدون‌پوشش اضطراری و KPI مشترک.
/// هر ادعای موفقیت با Validator مستقل راستی‌آزمایی می‌شود.
/// </summary>
[Trait("Category", "Engine")]public class Phase2EngineTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static string ViolationReport(IReadOnlyList<Violation> violations) =>
        string.Join("\n", violations.Select(v => $"{v.Code}: {v.MessageFa} ({v.Details})"));

    // بخش ۲ — ممیزی مستقل: امتیاز بازمحاسبه‌شده باید دقیقاً با solver یکی باشد
    [Fact]
    public void ObjectiveAuditor_MatchesSolverObjective()
    {
        var problem = TestDatasets.SmallSchool();
        var solution = new CpsatTimetableSolver(problem).Solve();
        Assert.True(solution.HasSolution, string.Join(" | ", solution.SolverNotes));

        var report = ObjectiveAuditor.Audit(problem, solution);
        Assert.True(report.WithinTolerance,
            $"اختلاف {report.Difference} خارج از خطای مجاز ±{report.Tolerance}؛ solver={report.SolverObjective} بازمحاسبه={report.RecomputedObjective}");
        Assert.Equal(0, report.Difference);
        output.WriteLine($"AUDIT solver={report.SolverObjective} recomputed={report.RecomputedObjective} diff={report.Difference}");
        foreach (var t in report.Terms)
            output.WriteLine($"TERM {t.Code} violation={t.Violation} weight={t.Weight} coeff={t.ScaledCoefficient} contribution={t.Contribution}");
    }

    // بخش ۱ — سیاست سخت زنگ خالی: برنامهٔ بدون شکاف میانی + اعتبارسنجی تمیز
    [Fact]
    public void NoIntermediateGaps_HardPolicy_ProducesGapFreePlan()
    {
        var problem = TestDatasets.SmallSchool(timeLimitSeconds: 20);
        var withPolicy = problem with { IdlePolicy = StudentIdlePolicy.DemoSchool };
        var solution = new CpsatTimetableSolver(withPolicy).Solve();

        Assert.True(solution.Status is SolveStatus.Optimal or SolveStatus.Feasible,
            $"وضعیت: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        var violations = IndependentValidator.Validate(withPolicy, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));

        var kpis = PlanKpisCalculator.Compute(withPolicy, solution);
        Assert.Equal(0, kpis.StudentIdleGaps);
        output.WriteLine($"GAPFREE slots={kpis.TotalSlots} clusters={kpis.SameDayClusters} coverage={kpis.CoveragePercent}");
    }

    // بخش ۱ — H10 فقط «شکاف میان درس‌ها» را ممنوع می‌کند: زنگ‌های خالی ابتدا/انتها
    // روز (بلوک درس که به دیوارهٔ روز نمی‌رسد) مجازند. رمزگذاری قبلی
    // (kSpan·g ≥ before+after−۱) الگوی (before≥۲ ∧ after=۰) را ناممکن می‌کرد و
    // ۳ زنگ در ۴ اسلات را بی‌جواب می‌گذارد؛ این آزمون مستقیماً همان را می‌سنجد.
    [Fact]
    public void NoIntermediateGaps_AllowsBlockNotTouchingDayEdge()
    {
        var subjA = Guid.NewGuid();
        var subjB = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var problem = new TimetableProblem
        {
            SchoolDays = [0],
            PeriodsPerDay = 4,
            Classrooms =
            [
                new ClassroomInput
                {
                    Id = classId,
                    Name = "کلاس آزمون H10",
                    RequiredHours = new Dictionary<Guid, int> { [subjA] = 2, [subjB] = 1 },
                },
            ],
            Subjects =
            [
                new SubjectInput { Id = subjA, Name = "درس الف" },
                new SubjectInput { Id = subjB, Name = "درس ب" },
            ],
            Teachers =
            [
                new TeacherInput
                {
                    Id = teacherId,
                    Name = "معلم آزمون",
                    QualifiedSubjectIds = new HashSet<Guid> { subjA, subjB },
                    MaxWeeklyPeriods = 10,
                },
            ],
            IdlePolicy = new StudentIdlePolicy { NoIntermediateGaps = true },
            TimeLimitSeconds = 20,
        };
        var solution = new CpsatTimetableSolver(problem).Solve();
        Assert.True(solution.Status is SolveStatus.Optimal or SolveStatus.Feasible,
            $"وضعیت: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        Assert.Equal(3, solution.Slots.Count);

        // هیچ شکاف میانی نباید وجود داشته باشد: بین اولین و آخرین زنگ درس‌دار،
        // همهٔ زنگ‌ها درس‌دار باشند (اعتبارسنج مستقل H10 را هم راستی‌آزمایی می‌کند).
        var violations = IndependentValidator.Validate(problem, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));
        var periods = solution.Slots.Select(s => s.PeriodIndex).OrderBy(p => p).ToList();
        for (int p = periods[0]; p <= periods[^1]; p++)
            Assert.Contains(p, periods);
        output.WriteLine($"BLOCK slots=[{string.Join(",", periods)}] violations={violations.Count}");
    }

    // بخش ۱ — حداقل/حداکثر زنگ روزانه اعمال می‌شود
    [Fact]
    public void DailyPeriodBounds_AreEnforced()
    {
        var problem = TestDatasets.SmallSchool(timeLimitSeconds: 20);
        var withPolicy = problem with
        {
            IdlePolicy = new StudentIdlePolicy { MinPeriodsPerDay = 2, MaxPeriodsPerDay = 5 },
        };
        var solution = new CpsatTimetableSolver(withPolicy).Solve();
        Assert.True(solution.Status is SolveStatus.Optimal or SolveStatus.Feasible,
            $"وضعیت: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        var violations = IndependentValidator.Validate(withPolicy, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));
        Assert.DoesNotContain(violations, v => v.Code.StartsWith("H12"));
    }

    // بخش ۱ — استثنای استراحت رسمی: در زنگ تفریح درس گذاشته نمی‌شود
    [Fact]
    public void BreakPeriods_NeverReceiveLessons()
    {
        var problem = TestDatasets.SmallSchool(timeLimitSeconds: 20);
        var withPolicy = problem with
        {
            IdlePolicy = new StudentIdlePolicy { BreakPeriods = new HashSet<int> { 4 } },
        };
        var solution = new CpsatTimetableSolver(withPolicy).Solve();
        Assert.True(solution.Status is SolveStatus.Optimal or SolveStatus.Feasible,
            $"وضعیت: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        Assert.DoesNotContain(solution.Slots, s => s.PeriodIndex == 4);
        var violations = IndependentValidator.Validate(withPolicy, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));
    }

    // بخش ۵ — حالت بدون‌پوشش: زنگ‌های بدون پوشش صریح گزارش می‌شوند، نه پنهان
    [Fact]
    public void UncoveredMode_ReportsUncoveredSlotsExplicitly()
    {
        var problem = TestDatasets.SmallSchool(timeLimitSeconds: 20);
        var mathId = problem.Subjects[0].Id;
        // ریاضی را به معلم ۴ (ظرفیت ۲۰) تنها بده؛ نیاز ۳۰ زنگ → حداقل ۱۰ زنگ بدون پوشش
        var teachers = problem.Teachers.Select(t =>
            t.Id == problem.Teachers[4].Id
                ? t with { QualifiedSubjectIds = new HashSet<Guid> { mathId }, MaxWeeklyPeriods = 20 }
                : t with { QualifiedSubjectIds = t.QualifiedSubjectIds.Where(x => x != mathId).ToHashSet() })
            .ToList();
        var starved = problem with
        {
            Teachers = teachers,
            AllowUncoveredSlots = true,
            Weights = PlanProfiles.EmergencyMinimumDisruption,
        };

        var solution = new CpsatTimetableSolver(starved).Solve();
        Assert.True(solution.HasSolution,
            $"در حالت اضطراری باید جواب جزئی تولید شود: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        Assert.False(solution.FullyCovered);
        int uncoveredTotal = solution.UncoveredPairs.Sum(u => u.UncoveredCount);
        Assert.True(uncoveredTotal >= 10, $"بدون‌پوشش گزارش‌شده: {uncoveredTotal} (حداقل ۱۰ مورد انتظار)");

        var violations = IndependentValidator.Validate(starved, solution, allowUncovered: true);
        Assert.True(violations.Count == 0, ViolationReport(violations));

        // ممیزی مستقل هم در حالت بدون‌پوشش باید با solver یکی باشد (جملهٔ UNC)
        var audit = ObjectiveAuditor.Audit(starved, solution);
        Assert.True(audit.WithinTolerance, $"اختلاف ممیزی: {audit.Difference}");
        Assert.Contains(audit.Terms, t => t.Code == "UNC");
        output.WriteLine($"UNCOVERED total={uncoveredTotal} pairs={solution.UncoveredPairs.Count} auditDiff={audit.Difference}");
    }

    // بخش ۵ — سه سناریوی اضطراری با KPI مشترک و برنامهٔ پایه
    [Fact]
    public void EmergencyScenarios_ProduceThreeValidPlans()
    {
        var problem = TestDatasets.SmallSchool(timeLimitSeconds: 15);
        var baseline = new CpsatTimetableSolver(problem).Solve();
        Assert.True(baseline.HasSolution, string.Join(" | ", baseline.SolverNotes));

        var prevSlots = baseline.Slots.Select(s => new PreviousSlot
        {
            ClassroomId = s.ClassroomId,
            SubjectId = s.SubjectId,
            TeacherId = s.TeacherId,
            DayOfWeek = s.DayOfWeek,
            PeriodIndex = s.PeriodIndex,
        }).ToList();

        var emergencyProblem = problem with
        {
            AllowUncoveredSlots = true,
            PreviousPlan = prevSlots,
            IdlePolicy = StudentIdlePolicy.DemoSchool, // مدرسهٔ نمایشی: زنگ خالی میانی سخت
        };

        var scenarios = CpsatTimetableSolver.GenerateEmergencyScenarios(emergencyProblem);
        Assert.Equal(3, scenarios.Count);
        foreach (var (name, solution, _) in scenarios)
        {
            Assert.True(solution.HasSolution, $"سناریوی «{name}» جوابی ندارد: {solution.Status}");
            var violations = IndependentValidator.Validate(emergencyProblem, solution, allowUncovered: true);
            Assert.True(violations.Count == 0, $"سناریوی «{name}»: {ViolationReport(violations)}");

            var kpis = PlanKpisCalculator.Compute(emergencyProblem, solution, basePlan: prevSlots);
            Assert.Equal(0, kpis.StudentIdleGaps);
            Assert.True(kpis.RetentionPercent >= 0 && kpis.RetentionPercent <= 100);
            output.WriteLine($"SCENARIO {name}: retention={kpis.RetentionPercent}% changed={kpis.ChangedSlots} " +
                $"replacements={kpis.TeacherReplacements} uncovered={kpis.UncoveredSlots} firstSol={kpis.FirstSolutionSeconds?.ToString("F2") ?? "-"}s");
        }
    }

    // بخش ۵ — رگرسیون S10: برنامهٔ کاملاً قفل‌شده باید با SoftGapPenalty فعال هم
    // قابل حل بماند. رمزگذاری قدیمی (جمع خام before+after−at−g ≤ 1 با g بولین)
    // عملاً یک قید سخت بود: وقتی روزِ یک کلاس ≥۲ زنگ قبل و بعد از یک زنگ خالی
    // داشت، مدل در presolve ناممکن می‌شد (با DIAG حالت اضطراری کشف شد — هر سه
    // سناریو Infeasible با صفر متغیر بولین). رمزگذاری اصلاح‌شده از اندیکاتورها
    // (hasBefore/hasAfter/atInd) استفاده می‌کند و g را فقط در شکاف واقعی مجبور می‌کند.
    [Fact]
    public void EmergencyLockedPlan_WithSoftGapPenalty_StaysFeasible()
    {
        Guid classId = Guid.Parse("00000000-0000-0000-0000-000000000101");
        Guid mathId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        Guid teacherId = Guid.Parse("00000000-0000-0000-0000-000000000201");

        // یک کلاس × یک روز × ۵ زنگ؛ ریاضی ۴ زنگ لازم دارد — زنگ‌های ۱، ۲، ۴، ۵ قفل‌اند
        // و زنگ ۳ تنها زنگ خالیِ میان دو درس است (شکاف واقعی). H1' (Σx + بدون‌پوشش
        // == ۴) با قفل‌ها ⇒ همهٔ xها تثبیت ⇒ رمزگذاری قدیمی در زنگ ۳ ناممکن بود
        // (۲+۲−۰−g ≤ 1 یعنی g ≥ 3 در حالی که g بولین است).
        var problem = new TimetableProblem
        {
            SchoolDays = [1],
            PeriodsPerDay = 5,
            Classrooms =
            [
                new ClassroomInput
                {
                    Id = classId,
                    Name = "کلاس آزمون",
                    RequiredHours = new Dictionary<Guid, int> { [mathId] = 4 },
                },
            ],
            Subjects = [new SubjectInput { Id = mathId, Name = "ریاضی" }],
            Teachers =
            [
                new TeacherInput
                {
                    Id = teacherId,
                    Name = "معلم آزمون",
                    QualifiedSubjectIds = new HashSet<Guid> { mathId },
                    MaxWeeklyPeriods = 10,
                },
            ],
            AllowUncoveredSlots = true,
            LockedSlots = new[] { 1, 2, 4, 5 }.Select(p => new LockedSlot
            {
                ClassroomId = classId,
                SubjectId = mathId,
                TeacherId = teacherId,
                DayOfWeek = 1,
                PeriodIndex = p,
            }).ToList(),
            Weights = new SoftConstraintWeights { SoftGapPenalty = 50 },
            TimeLimitSeconds = 20,
            NumWorkers = 1,
        };

        var solution = new CpsatTimetableSolver(problem).Solve();
        Assert.True(solution.HasSolution,
            $"قفل کامل برنامه باید با SoftGapPenalty فعال هم قابل حل باشد: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");

        // برنامهٔ قفل‌شده تنها جواب است: هر ۴ زنگ حفظ و بدون‌پوشش صفر است.
        Assert.Equal(4, solution.Slots.Count);
        foreach (int p in new[] { 1, 2, 4, 5 })
            Assert.Contains(solution.Slots, s => s.DayOfWeek == 1 && s.PeriodIndex == p);
        Assert.Equal(0, solution.UncoveredPairs.Sum(u => u.UncoveredCount));

        var violations = IndependentValidator.Validate(problem, solution, allowUncovered: true);
        Assert.True(violations.Count == 0, ViolationReport(violations));
        output.WriteLine($"GAPTRAP status={solution.Status} slots={solution.Slots.Count}");
    }
}