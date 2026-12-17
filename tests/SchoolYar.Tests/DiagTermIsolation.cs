using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>آزمون موقت تشخیصی: جداسازی جمله‌به‌جملهٔ اختلاف ممیزی با solver (پس از تشخیص حذف می‌شود).</summary>
public class DiagTermIsolationTests
{
    [Fact]
    public void Isolate_BySingleActiveWeight()
    {
        var baseProblem = TestDatasets.SmallSchool(timeLimitSeconds: 10);
        // همهٔ وزن‌ها صریحاً تعیین می‌شوند (کلاس SoftConstraintWeights مقدار اولیه دارد)
        static SoftConstraintWeights Only(double s1 = 0, double s2 = 0, double s3 = 0, double s4 = 0, double s5 = 0, double s6 = 0, double s7 = 0)
            => new()
            {
                TeacherIdleGap = s1, SameDaySubjectCluster = s2, HeavySubjectCluster = s3,
                MorningPreferred = s4, LastPeriodFatigue = s5, TeacherPreference = s6, TeacherContinuity = s7,
            };
        var configs = new (string Code, SoftConstraintWeights W)[]
        {
            ("S1", Only(s1: 3.0)),
            ("S1x0.03", Only(s1: 0.03)),
            ("S1x1", Only(s1: 1.0)),
            ("S2", Only(s2: 2.0)),
            ("S3", Only(s3: 2.0)),
            ("S4", Only(s4: 1.5)),
            ("S5", Only(s5: 1.0)),
            ("S6", Only(s6: 2.0)),
            ("S7", Only(s7: 1.0)),
        };
        foreach (var (code, w) in configs)
        {
            var problem = baseProblem with { Weights = w };
            var solution = new CpsatTimetableSolver(problem).Solve();
            var audit = ObjectiveAuditor.Audit(problem, solution);
            var term = audit.Terms.FirstOrDefault(t => t.Code == code);
            Console.WriteLine($"DIAG {code}: solver={solution.ObjectiveValue} audit={audit.RecomputedObjective} " +
                $"diff={audit.Difference} termContribution={term?.Contribution.ToString() ?? "ABSENT"} termViolation={term?.Violation.ToString() ?? "-"}");
            if (code.StartsWith("S1"))
            {
                int totalGaps = 0;
                var gapLines = new List<string>();
                foreach (var tg in solution.Slots.GroupBy(s => s.TeacherId))
                    foreach (var dg in tg.GroupBy(s => s.DayOfWeek))
                    {
                        var periods = dg.Select(s => s.PeriodIndex).ToList();
                        int lo = periods.Min(), hi = periods.Max();
                        int gaps = 0;
                        for (int p = lo + 1; p < hi; p++)
                            if (!periods.Contains(p)) gaps++;
                        totalGaps += gaps;
                        if (gaps > 0)
                            gapLines.Add($"  teacher={tg.Key:N} day={dg.Key} periods=[{string.Join(",", periods.OrderBy(x => x))}] gaps={gaps}");
                    }
                Console.WriteLine($"DIAG S1 totalSlots={solution.Slots.Count} extractedGaps={totalGaps}");
                foreach (var line in gapLines) Console.WriteLine("DIAG GAPLINE" + line);
            }
        }
    }

    [Fact]
    public void Diag_ForcedGap_ModelCountsIt()
    {
        // ۱ کلاس، ۱ درس (۲ زنگ)، ۱ معلم، ۱ روز، ۳ زنگ؛ زنگ ۲ برای معلم ممنوع
        // → زنگ‌ها اجباراً {۱,۳} → دقیقاً ۱ شکاف → objective باید ۳۰۰ باشد (wi=300)
        var subjectId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var classId = Guid.Parse("00000000-0000-0000-0000-000000000100");
        var teacherId = Guid.Parse("00000000-0000-0000-0000-000000000200");
        var problem = new TimetableProblem
        {
            SchoolDays = [0],
            PeriodsPerDay = 3,
            Classrooms = [new ClassroomInput
            {
                Id = classId, Name = "کلاس ۱",
                RequiredHours = new Dictionary<Guid, int> { [subjectId] = 2 },
            }],
            Subjects = [new SubjectInput { Id = subjectId, Name = "ریاضی" }],
            Teachers =
            [
                new TeacherInput
                {
                    Id = teacherId, Name = "معلم",
                    QualifiedSubjectIds = new HashSet<Guid> { subjectId },
                    UnavailableSlots = new HashSet<(int, int)> { (0, 2) },
                },
            ],
            Weights = new SoftConstraintWeights
            {
                TeacherIdleGap = 3.0, SameDaySubjectCluster = 0, HeavySubjectCluster = 0,
                MorningPreferred = 0, LastPeriodFatigue = 0, TeacherPreference = 0, TeacherContinuity = 0,
            },
            TimeLimitSeconds = 5,
        };
        var solution = new CpsatTimetableSolver(problem).Solve();
        Console.WriteLine($"DIAG-FORCED status={solution.Status} objective={solution.ObjectiveValue} slots={solution.Slots.Count} " +
            $"periods=[{string.Join(",", solution.Slots.Select(s => s.PeriodIndex))}]");
        var audit = ObjectiveAuditor.Audit(problem, solution);
        Console.WriteLine($"DIAG-FORCED audit={audit.RecomputedObjective} diff={audit.Difference}");
    }

    [Fact]
    public void Diag_ForcedGap_MultiTeacher()
    {
        // همان آزمون بالا اما با ۲ معلم واجد (جفت چندمعلم → متغیرهای y واقعی)
        var subjectId = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var classId = Guid.Parse("00000000-0000-0000-0000-000000000100");
        var t1 = Guid.Parse("00000000-0000-0000-0000-000000000200");
        var t2 = Guid.Parse("00000000-0000-0000-0000-000000000201");
        var unavail = new HashSet<(int, int)> { (0, 2) };
        var problem = new TimetableProblem
        {
            SchoolDays = [0],
            PeriodsPerDay = 3,
            Classrooms = [new ClassroomInput
            {
                Id = classId, Name = "کلاس ۱",
                RequiredHours = new Dictionary<Guid, int> { [subjectId] = 2 },
            }],
            Subjects = [new SubjectInput { Id = subjectId, Name = "ریاضی" }],
            Teachers =
            [
                new TeacherInput { Id = t1, Name = "معلم ۱", QualifiedSubjectIds = new HashSet<Guid> { subjectId }, UnavailableSlots = unavail },
                new TeacherInput { Id = t2, Name = "معلم ۲", QualifiedSubjectIds = new HashSet<Guid> { subjectId }, UnavailableSlots = unavail },
            ],
            Weights = new SoftConstraintWeights
            {
                TeacherIdleGap = 3.0, SameDaySubjectCluster = 0, HeavySubjectCluster = 0,
                MorningPreferred = 0, LastPeriodFatigue = 0, TeacherPreference = 0, TeacherContinuity = 0,
            },
            TimeLimitSeconds = 5,
        };
        var solution = new CpsatTimetableSolver(problem).Solve();
        Console.WriteLine($"DIAG-MULTI status={solution.Status} objective={solution.ObjectiveValue} slots={solution.Slots.Count} " +
            $"periods=[{string.Join(",", solution.Slots.Select(s => s.PeriodIndex))}] teacher=[{string.Join(",", solution.Slots.Select(s => s.TeacherName))}]");
        var audit = ObjectiveAuditor.Audit(problem, solution);
        Console.WriteLine($"DIAG-MULTI audit={audit.RecomputedObjective} diff={audit.Difference}");
    }

    [Fact]
    public void Diag_SmallSchool_ZConsistency()
    {
        // بررسی سازگاری جواب SmallSchool: zهای استخراج‌شده و زنگ‌های بی‌معلم
        var problem = TestDatasets.SmallSchool(timeLimitSeconds: 10) with
        {
            Weights = new SoftConstraintWeights
            {
                TeacherIdleGap = 3.0, SameDaySubjectCluster = 0, HeavySubjectCluster = 0,
                MorningPreferred = 0, LastPeriodFatigue = 0, TeacherPreference = 0, TeacherContinuity = 0,
            },
        };
        var solution = new CpsatTimetableSolver(problem).Solve();
        int emptyTeacherSlots = solution.Slots.Count(s => s.TeacherId == Guid.Empty);
        // الگوی مشغولیت استخراج‌شده: برای هر معلم/روز/زنگ — و شمارش شکاف به سبک مدل
        int modelStyleIdle = 0;
        foreach (var tg in solution.Slots.GroupBy(s => s.TeacherId))
            foreach (var dg in tg.GroupBy(s => s.DayOfWeek))
            {
                var busy = new HashSet<int>(dg.Select(s => s.PeriodIndex));
                for (int p = 1; p <= problem.PeriodsPerDay; p++)
                {
                    bool before = busy.Any(q => q < p);
                    bool after = busy.Any(q => q > p);
                    if (before && after && !busy.Contains(p)) modelStyleIdle++;
                }
            }
        Console.WriteLine($"DIAG-Z objective={solution.ObjectiveValue} slots={solution.Slots.Count} emptyTeacherSlots={emptyTeacherSlots} modelStyleIdle={modelStyleIdle}");
    }

    [Fact]
    public void Diag_Bisect_ByClassCount()
    {
        // بیسکت: کوچک‌ترین تعداد کلاس که ناهنجاری S1 (objective ≠ extracted idle) را نشان می‌دهد
        foreach (int nClasses in new[] { 1, 2, 3, 4, 6 })
        {
            var full = TestDatasets.SmallSchool(timeLimitSeconds: 10);
            var problem = full with
            {
                Classrooms = full.Classrooms.Take(nClasses).ToList(),
                Weights = new SoftConstraintWeights
                {
                    TeacherIdleGap = 3.0, SameDaySubjectCluster = 0, HeavySubjectCluster = 0,
                    MorningPreferred = 0, LastPeriodFatigue = 0, TeacherPreference = 0, TeacherContinuity = 0,
                },
            };
            var solution = new CpsatTimetableSolver(problem).Solve();
            int modelStyleIdle = 0;
            foreach (var tg in solution.Slots.GroupBy(s => s.TeacherId))
                foreach (var dg in tg.GroupBy(s => s.DayOfWeek))
                {
                    var busy = new HashSet<int>(dg.Select(s => s.PeriodIndex));
                    for (int p = 1; p <= problem.PeriodsPerDay; p++)
                        if (busy.Any(q => q < p) && busy.Any(q => q > p) && !busy.Contains(p))
                            modelStyleIdle++;
                }
            int expected = (int)(solution.ObjectiveValue / 300);
            var debugNote = solution.SolverNotes.FirstOrDefault(n => n.StartsWith("DEBUG"));
            Console.WriteLine($"DIAG-BISET n={nClasses} status={solution.Status} slots={solution.Slots.Count} objective={solution.ObjectiveValue} modelIdle={expected} extractedIdle={modelStyleIdle} match={expected == modelStyleIdle} {debugNote}");
        }
    }
}