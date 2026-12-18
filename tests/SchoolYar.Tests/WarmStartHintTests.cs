using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;
using Xunit;
using Xunit.Abstractions;

namespace SchoolYar.Tests;

/// <summary>
/// آزمون بازگشت (regression) برای hintهای warm-start:
/// برنامهٔ قبلی که برای یک (کلاس،درس) چند معلم واجد صلاحیت مختلف نشان دهد
/// نباید مدل را ModelInvalid کند (تناقض با H4 «دقیقاً یک معلم»).
/// باگ به‌طور تجربی با OR-Tools 9.15 راستی‌آزمایی شد: hintهای z متناقض →
/// ModelInvalid با صفر متغیر دودویی؛ AddHints اکنون hintهای مبهم را حذف می‌کند.
/// </summary>
[Trait("Category", "Engine")]public class WarmStartHintTests(ITestOutputHelper output)
{
    private static Guid G(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");

    /// <summary>مسئله‌ای به شکل مدرسهٔ دمو: ۶ کلاس، ۸ درس، ۶ معلم و برنامهٔ قبلی ناسازگار (معلمان چرخشی بدون توجه به صلاحیت).</summary>
    private static TimetableProblem BuildProblem(int timeLimitSeconds)
    {
        var subjectNames = new[] { "ریاضی", "علوم", "فارسی", "عربی", "انگلیسی", "قرآن", "هنر", "ورزش" };
        var hoursMap = new Dictionary<string, int> { ["ریاضی"] = 5, ["علوم"] = 4, ["فارسی"] = 5, ["عربی"] = 3, ["انگلیسی"] = 4, ["قرآن"] = 2, ["هنر"] = 1, ["ورزش"] = 2 };
        var heavy = new HashSet<string> { "ریاضی", "علوم" };
        var morning = new HashSet<string> { "فارسی", "قرآن", "عربی" };
        var subjects = subjectNames.Select((n, i) => new SubjectInput
        {
            Id = G(1 + i), Name = n,
            IsHeavy = heavy.Contains(n), MorningPreferred = morning.Contains(n),
        }).ToList();
        var hours = subjects.ToDictionary(s => s.Id, s => hoursMap[s.Name]);

        var classrooms = Enumerable.Range(0, 6)
            .Select(i => new ClassroomInput { Id = G(100 + i), Name = $"کلاس {i + 1}", RequiredHours = hours })
            .ToList();

        var qualsByTeacher = new (int T, string[] Subs, (int Day, int Period)[] Unavail, (string Subj, double W)[] Prefs)[]
        {
            (0, ["ریاضی", "علوم"], [], [("ریاضی", 5.0)]),
            (1, ["فارسی", "عربی"], [(3, 1)], [("فارسی", 4.0)]),
            (2, ["ریاضی", "انگلیسی"], [], []),
            (3, ["علوم", "فارسی"], [], []),
            (4, ["قرآن", "عربی"], [], []),
            (5, ["ورزش", "هنر", "انگلیسی"], [(1, 8)], [("ورزش", 6.0)]),
        };
        var byName = subjects.ToDictionary(s => s.Name);
        var teachers = qualsByTeacher.Select(p => new TeacherInput
        {
            Id = G(200 + p.T),
            Name = $"معلم {p.T}",
            QualifiedSubjectIds = p.Subs.Select(n => byName[n].Id).ToHashSet(),
            MaxWeeklyPeriods = 28,
            UnavailableSlots = p.Unavail.ToHashSet(),
            PreferenceWeights = p.Prefs.ToDictionary(x => byName[x.Subj].Id, x => x.W),
        }).ToList();

        // برنامهٔ قبلی ناسازگار: چرخش درس/معلم بدون توجه به صلاحیت (شبیه ScheduleSlotهای قدیمی)
        var prev = new List<PreviousSlot>();
        int counter = 0;
        foreach (var cl in classrooms)
            for (int d = 0; d < 6; d++)
                for (int p = 1; p <= 6; p++)
                {
                    var sub = subjects[counter % subjects.Count];
                    var teach = teachers[counter % teachers.Count];
                    counter++;
                    prev.Add(new PreviousSlot { ClassroomId = cl.Id, SubjectId = sub.Id, TeacherId = teach.Id, DayOfWeek = d, PeriodIndex = p });
                }

        return new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays.ToList(),
            PeriodsPerDay = TimetableConstants.DefaultPeriodsPerDay,
            Classrooms = classrooms,
            Subjects = subjects,
            Teachers = teachers,
            PreviousPlan = prev,
            TimeLimitSeconds = timeLimitSeconds,
            NumWorkers = 4,
        };
    }

    [Fact]
    public void AlternativePlans_WithAmbiguousPreviousPlan_AreAllValid()
    {
        var problem = BuildProblem(timeLimitSeconds: 3);
        var plans = CpsatTimetableSolver.GenerateAlternativePlans(problem);

        Assert.Equal(3, plans.Count);
        foreach (var (name, solution) in plans)
        {
            Assert.True(solution.HasSolution,
                $"برنامهٔ «{name}» جوابی ندارد: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
            var violations = IndependentValidator.Validate(problem, solution);
            Assert.True(violations.Count == 0,
                $"برنامهٔ «{name}» نقض دارد: {string.Join("؛ ", violations.Select(v => $"{v.Code}: {v.MessageFa}"))}");
        }
        var distinct = CpsatTimetableSolver.CountDistinctPlans(plans.Select(p => p.Solution).ToList());
        output.WriteLine($"WARM-START-REGRESSION distinct={distinct} of 3");
    }
}