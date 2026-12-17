using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>
/// آزمون‌های Phase 2 موتور (بخش‌های ۱، ۲، ۳، ۵ و ۱۰): سیاست زنگ خالی،
/// ممیزی مستقل تابع هدف، حالت بدون‌پوشش اضطراری و KPI مشترک.
/// هر ادعای موفقیت با Validator مستقل راستی‌آزمایی می‌شود.
/// </summary>
public class Phase2EngineTests(Xunit.Abstractions.ITestOutputHelper output)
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
        foreach (var (name, solution) in scenarios)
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
}