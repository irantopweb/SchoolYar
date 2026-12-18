using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>
/// آزمون‌های بازگشتی معناشناسی S1 (بیکاری واقعی معلم):
/// زنگ میانی که خودِ معلم درس دارد بیکاری شمرده نمی‌شود.
/// (این ناهنجاری با bisect کشف و در Phase 2 رفع شد — رگرسیون اینجا تثبیت می‌گردد.)
/// </summary>
[Trait("Category", "Engine")]public class Phase2RegressionTests
{
    private static SoftConstraintWeights OnlyIdle() => new()
    {
        TeacherIdleGap = 3.0, SameDaySubjectCluster = 0, HeavySubjectCluster = 0,
        MorningPreferred = 0, LastPeriodFatigue = 0, TeacherPreference = 0, TeacherContinuity = 0,
    };

    [Fact]
    public void ForcedGap_SingleTeacher_IsPenalized()
    {
        // ۱ کلاس، ۱ درس (۲ زنگ)، ۱ معلم، ۱ روز، ۳ زنگ؛ زنگ ۲ برای معلم ممنوع
        // → زنگ‌ها اجباراً {۱,۳} → دقیقاً ۱ شکاف واقعی → objective = ۳۰۰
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
            Weights = OnlyIdle(),
            TimeLimitSeconds = 5,
        };
        var solution = new CpsatTimetableSolver(problem).Solve();
        Assert.True(solution.HasSolution, string.Join(" | ", solution.SolverNotes));
        Assert.Equal(300, solution.ObjectiveValue); // ۱ شکاف × ۳۰۰
        var audit = ObjectiveAuditor.Audit(problem, solution);
        Assert.True(audit.WithinTolerance, $"اختلاف ممیزی: {audit.Difference}");
    }

    [Fact]
    public void ForcedGap_MultiTeacher_IsPenalized()
    {
        // همان آزمون با ۲ معلم واجد (جفت چندمعلم → متغیرهای y واقعی)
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
            Weights = OnlyIdle(),
            TimeLimitSeconds = 5,
        };
        var solution = new CpsatTimetableSolver(problem).Solve();
        Assert.True(solution.HasSolution, string.Join(" | ", solution.SolverNotes));
        Assert.Equal(300, solution.ObjectiveValue);
        var audit = ObjectiveAuditor.Audit(problem, solution);
        Assert.True(audit.WithinTolerance, $"اختلاف ممیزی: {audit.Difference}");
    }
}
