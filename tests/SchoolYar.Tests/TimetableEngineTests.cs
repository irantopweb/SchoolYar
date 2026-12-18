using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;
using Xunit;

namespace SchoolYar.Tests;

/// <summary>
/// مجموعه‌داده‌های آزمون موتور زمان‌بندی (بند ۱۳ مأموریت):
/// Small / Medium / Large — هرکدام نسخهٔ قابل‌حل و نسخهٔ غیرقابل‌حل (با پارامتر).
/// GUIDها قطعی‌ساز هستند تا تکرارپذیری تضمین شود.
/// </summary>
internal static class TestDatasets
{
    private static Guid G(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");

    // ===================== Small School: 6 کلاس، 12 معلم، 8 درس =====================
    public static TimetableProblem SmallSchool(int timeLimitSeconds = 10, int numWorkers = 4)
    {
        var subjects = new List<SubjectInput>
        {
            new() { Id = G(1), Name = "ریاضی", MorningPreferred = true, IsHeavy = true },
            new() { Id = G(2), Name = "فارسی", MorningPreferred = true, IsHeavy = true },
            new() { Id = G(3), Name = "علوم", MorningPreferred = true, IsHeavy = true, RequiredRoomType = RoomType.Lab },
            new() { Id = G(4), Name = "انگلیسی", IsHeavy = true },
            new() { Id = G(5), Name = "عربی" },
            new() { Id = G(6), Name = "قرآن" },
            new() { Id = G(7), Name = "ورزش", RequiredRoomType = RoomType.Gym },
            new() { Id = G(8), Name = "هنر" },
        };
        var weekly = new[] { 5, 5, 4, 4, 3, 2, 2, 1 }; // ۲۶ زنگ در هر کلاس
        var hours = subjects.Select((s, i) => (s.Id, H: weekly[i])).ToDictionary(x => x.Id, x => x.H);

        var classrooms = new List<ClassroomInput>();
        var names = new[] { "هفتم الف", "هفتم ب", "هفتم ج", "هشتم الف", "هشتم ب", "هشتم ج" };
        for (int i = 0; i < names.Length; i++)
            classrooms.Add(new ClassroomInput { Id = G(100 + i), Name = names[i], RequiredHours = hours });

        var teachers = BuildSmallTeachers(subjects);
        var rooms = new List<RoomInput>
        {
            new() { Id = G(900), Name = "آزمایشگاه علوم", Type = RoomType.Lab, Capacity = 30 },
            new() { Id = G(901), Name = "سالن ورزش", Type = RoomType.Gym, Capacity = 30 },
        };

        return new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays,
            PeriodsPerDay = 6,
            Classrooms = classrooms,
            Subjects = subjects,
            Teachers = teachers,
            Rooms = rooms,
            TimeLimitSeconds = timeLimitSeconds,
            NumWorkers = numWorkers,
            RandomSeed = 1405,
        };
    }

    private static List<TeacherInput> BuildSmallTeachers(List<SubjectInput> subjects)
    {
        // ۱۲ معلم؛ هر درس ≥۲ معلم واجد صلاحیت؛ ظرفیت ۲۴ (موظفی تمام‌وقت)
        var plans = new (int Teacher, string[] Subjects, int Max, (int Day, int Period)[] Unavailable, (string Subject, double Weight)[] Prefs)[]
        {
            (0, ["ریاضی", "علوم"], 24, [], []),
            (1, ["فارسی", "عربی"], 24, [], [("فارسی", 1.0)]),
            (2, ["انگلیسی", "قرآن"], 24, [], []),
            (3, ["هنر", "ورزش"], 24, [(5, 5), (5, 6)], []),
            (4, ["ریاضی"], 24, [], [("ریاضی", 1.0)]),
            (5, ["فارسی"], 24, [], []),
            (6, ["علوم"], 24, [], []),
            (7, ["انگلیسی"], 24, [(2, 6)], []),
            (8, ["عربی"], 24, [], []),
            (9, ["قرآن"], 24, [], []),
            (10, ["ورزش"], 24, [], [("ورزش", 0.8)]),
            (11, ["هنر"], 24, [], [("هنر", 0.5)]),
        };
        var byName = subjects.ToDictionary(s => s.Name);
        var list = new List<TeacherInput>();
        foreach (var plan in plans)
        {
            var quals = new HashSet<Guid>(plan.Subjects.Select(n => byName[n].Id));
            var prefs = plan.Prefs.ToDictionary(p => byName[p.Subject].Id, p => p.Weight);
            list.Add(new TeacherInput
            {
                Id = G(200 + plan.Teacher),
                Name = $"معلم {plan.Teacher}",
                QualifiedSubjectIds = quals,
                MaxWeeklyPeriods = plan.Max,
                UnavailableSlots = new HashSet<(int, int)>(plan.Unavailable),
                PreferenceWeights = prefs,
            });
        }
        return list;
    }
    // ===================== Medium School: 24 کلاس، 40 معلم، 15 درس =====================
    public static TimetableProblem MediumSchool(int timeLimitSeconds = 60, int numWorkers = 8)
    {
        var subjectNames = new[]
        {
            "ریاضی", "فارسی", "علوم", "انگلیسی", "عربی", "قرآن", "ورزش", "هنر",
            "اجتماعی", "کامپیوتر", "اندیشه", "سلامت", "پژوهش", "کارگاه", "رباتیک",
        };
        var weekly = new[] { 5, 5, 4, 4, 3, 2, 2, 1, 2, 1, 1, 1, 1, 1, 1 }; // ۳۴ زنگ/کلاس
        var subjects = subjectNames.Select((n, i) => new SubjectInput
        {
            Id = G(1000 + i),
            Name = n,
            MorningPreferred = i is 0 or 1 or 2,
            IsHeavy = weekly[i] >= 4,
            RequiredRoomType = i == 2 ? RoomType.Lab : (i == 6 ? RoomType.Gym : null),
        }).ToList();
        var hours = subjects.Select((s, i) => (s.Id, H: weekly[i])).ToDictionary(x => x.Id, x => x.H);

        var classrooms = new List<ClassroomInput>();
        for (int g = 0; g < 3; g++)
            for (int c = 0; c < 8; c++)
                classrooms.Add(new ClassroomInput
                {
                    Id = G(2000 + g * 8 + c),
                    Name = $"پایه {7 + g} - کلاس {c + 1}",
                    RequiredHours = hours,
                });

        var teachers = new List<TeacherInput>();
        // بلوک‌های صریح صلاحیت: هر درس ≥ ceil(تقاضا/۲۶) معلم با حاشیه؛
        // ۲ تخصص دوم (واقع‌گرایی) فقط روی دروس با حاشیهٔ کافی؛ ۶ معلم پشتیبان برای دروس تنگ.
        // (طرح قدیمی (j+15k)%40 پیوندچینی tight می‌ساخت و مدل را واقعاً ناممکن می‌کرد.)
        var primary = new (int Subj, int From, int Count)[]
        {
            (0, 0, 5),   // ریاضی: t0–t4 (تقاضا ۱۲۰، ظرفیت ۱۳۰)
            (1, 5, 5),   // فارسی: t5–t9 (۱۲۰/۱۳۰)
            (2, 10, 4),  // علوم: t10–t13 (۹۶/۱۰۴)
            (3, 14, 4),  // انگلیسی: t14–t17 (۹۶/۱۰۴)
            (4, 18, 3),  // عربی: t18–t20 (۷۲/۷۸)
            (5, 21, 2),  // قرآن: t21–t22 (۴۸/۵۲)
            (6, 23, 2),  // ورزش: t23–t24 (۴۸/۵۲)
            (7, 25, 1),  // هنر: t25 (۲۴/۲۶)
            (8, 26, 2),  // اجتماعی: t26–t27 (۴۸/۵۲)
            (9, 28, 1),  // کامپیوتر: t28 (۲۴/۲۶)
            (10, 29, 1), // اندیشه: t29
            (11, 30, 1), // سلامت: t30
            (12, 31, 1), // پژوهش: t31
            (13, 32, 1), // کارگاه: t32
            (14, 33, 1), // رباتیک: t33
        };
        var secondQual = new (int Teacher, int Subj)[] { (0, 2), (5, 4) };      // t0:+علوم، t5:+عربی
        var surplus = new (int Teacher, int Subj)[]
            { (34, 0), (35, 1), (36, 2), (37, 3), (38, 4), (39, 5) };           // پشتیبان دروس تنگ

        for (int t = 0; t < 40; t++)
        {
            var quals = new HashSet<Guid>();
            foreach (var (subj, from, count) in primary)
                if (t >= from && t < from + count) quals.Add(subjects[subj].Id);
            foreach (var (teacher, subj) in secondQual.Concat(surplus))
                if (teacher == t) quals.Add(subjects[subj].Id);
            var unavailable = t >= 36
                ? new HashSet<(int, int)> { (4, 6) } // چهارشنبه زنگ آخر
                : new HashSet<(int, int)>();
            teachers.Add(new TeacherInput
            {
                Id = G(3000 + t),
                Name = $"معلم {t}",
                QualifiedSubjectIds = quals,
                MaxWeeklyPeriods = 26,
                UnavailableSlots = unavailable,
            });
        }

        var rooms = new List<RoomInput>
        {
            new() { Id = G(910), Name = "آزمایشگاه ۱", Type = RoomType.Lab, Capacity = 30 },
            new() { Id = G(911), Name = "آزمایشگاه ۲", Type = RoomType.Lab, Capacity = 30 },
            new() { Id = G(912), Name = "آزمایشگاه ۳", Type = RoomType.Lab, Capacity = 30 },
            new() { Id = G(913), Name = "سالن ورزش ۱", Type = RoomType.Gym, Capacity = 40 },
            new() { Id = G(914), Name = "سالن ورزش ۲", Type = RoomType.Gym, Capacity = 40 },
        };

        return new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays,
            PeriodsPerDay = 6,
            Classrooms = classrooms,
            Subjects = subjects,
            Teachers = teachers,
            Rooms = rooms,
            TimeLimitSeconds = timeLimitSeconds,
            NumWorkers = numWorkers,
            RandomSeed = 1405,
        };
    }
    // ===================== Large School: 60 کلاس، 100 معلم، 25 درس =====================
    public static TimetableProblem LargeSchool(int timeLimitSeconds = 300, int numWorkers = 8)
    {
        var subjectNames = Enumerable.Range(0, 25).Select(i => $"درس {i + 1}").ToList();
        subjectNames[0] = "ریاضی"; subjectNames[1] = "فارسی"; subjectNames[2] = "علوم";
        subjectNames[3] = "انگلیسی"; subjectNames[4] = "عربی"; subjectNames[5] = "قرآن";
        subjectNames[6] = "ورزش"; subjectNames[7] = "هنر";
        var weekly = new[] { 5, 5, 4, 4, 3, 2, 2, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1, 1 };
        var subjects = subjectNames.Select((n, i) => new SubjectInput
        {
            Id = G(10000 + i),
            Name = n,
            MorningPreferred = i is 0 or 1 or 2,
            IsHeavy = weekly[i] >= 4,
            RequiredRoomType = i == 2 ? RoomType.Lab : (i == 6 ? RoomType.Gym : null),
        }).ToList();

        // هر کلاس ۱۲ درس متوالی (چرخشی mod 25) → ساعات ≤ ۳۰ ≤ ۳۶ خانه
        var classrooms = new List<ClassroomInput>();
        for (int c = 0; c < 60; c++)
        {
            var rh = new Dictionary<Guid, int>();
            for (int k = 0; k < 12; k++)
            {
                int j = (c * 12 + k) % 25;
                rh[subjects[j].Id] = weekly[j];
            }
            classrooms.Add(new ClassroomInput { Id = G(20000 + c), Name = $"کلاس {c + 1}", RequiredHours = rh });
        }

        // هر معلم ۳ درس متوالی (چرخشی mod 25) → هر درس ~۱۲ معلم واجد
        var teachers = new List<TeacherInput>();
        for (int t = 0; t < 100; t++)
        {
            var quals = new HashSet<Guid>();
            for (int k = 0; k < 3; k++) quals.Add(subjects[(t * 3 + k) % 25].Id);
            teachers.Add(new TeacherInput
            {
                Id = G(30000 + t),
                Name = $"معلم {t}",
                QualifiedSubjectIds = quals,
                MaxWeeklyPeriods = 24,
            });
        }

        var rooms = new List<RoomInput>
        {
            new() { Id = G(920), Name = "آزمایشگاه ۱", Type = RoomType.Lab, Capacity = 30 },
            new() { Id = G(921), Name = "آزمایشگاه ۲", Type = RoomType.Lab, Capacity = 30 },
            new() { Id = G(922), Name = "آزمایشگاه ۳", Type = RoomType.Lab, Capacity = 30 },
            new() { Id = G(925), Name = "آزمایشگاه ۴", Type = RoomType.Lab, Capacity = 30 },
            new() { Id = G(923), Name = "سالن ورزش ۱", Type = RoomType.Gym, Capacity = 40 },
            new() { Id = G(924), Name = "سالن ورزش ۲", Type = RoomType.Gym, Capacity = 40 },
        };

        return new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays,
            PeriodsPerDay = 6,
            Classrooms = classrooms,
            Subjects = subjects,
            Teachers = teachers,
            Rooms = rooms,
            TimeLimitSeconds = timeLimitSeconds,
            NumWorkers = numWorkers,
            RandomSeed = 1405,
        };
    }
}
/// <summary>
/// آزمون‌های چالشی پذیرش موتور زمان‌بندی (بند ۱۴ مأموریت).
/// هر ادعای موفقیت با اجرای واقعی و Validator مستقل راستی‌آزمایی می‌شود.
/// </summary>
[Trait("Category", "Engine")]public class TimetableEngineTests(Xunit.Abstractions.ITestOutputHelper output)
{
    private static string ViolationReport(IReadOnlyList<Violation> violations) =>
        string.Join("\n", violations.Select(v => $"{v.Code}: {v.MessageFa} ({v.Details})"));

    private static Guid TG(int n) => Guid.Parse($"00000000-0000-0000-0000-{n:D12}");

    // Test 01 — تولید برنامهٔ معتبر با رعایت تمام محدودیت‌های سخت
    [Fact]
    public void SmallSchool_SolveProducesValidTimetable()
    {
        var problem = TestDatasets.SmallSchool();
        var solution = new CpsatTimetableSolver(problem).Solve();

        Assert.True(
            solution.Status is SolveStatus.Optimal or SolveStatus.Feasible,
            $"وضعیت نامنتظر: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        // ۶ کلاس × ۲۶ زنگ = ۱۵۶
        Assert.Equal(156, solution.Slots.Count);

        var violations = IndependentValidator.Validate(problem, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));
    }

    // هدف عملکرد: برنامهٔ معتبر مدرسهٔ کوچک ظرف <۱۰ ثانیه تولید شود.
    // متریک صادقانه: زمان تا «اولین جواب معتبر» — نه زمان اثبات بهینه‌بودن
    // (CP-SAT ممکن است فراتر از آن برای اثبات بهینه جستجو کند).
    [Fact]
    public void SmallSchool_GeneratesValidPlanUnder10Seconds()
    {
        var problem = TestDatasets.SmallSchool();
        var solution = new CpsatTimetableSolver(problem).Solve();

        Assert.True(solution.HasSolution,
            $"جوابی ندارد: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        Assert.NotNull(solution.FirstSolutionAtSeconds);
        Assert.True(solution.FirstSolutionAtSeconds!.Value < 10.0,
            $"اولین جواب معتبر پس از {solution.FirstSolutionAtSeconds:F1}s — هدف مهندسی <۱۰s محقق نشد.");

        var violations = IndependentValidator.Validate(problem, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));
        output.WriteLine($"BENCH-SMALL status={solution.Status} slots={solution.Slots.Count} obj={solution.ObjectiveValue:F0} gap={(solution.GapPercent?.ToString("F1") ?? "-")}% firstSol={solution.FirstSolutionAtSeconds?.ToString("F2") ?? "-"}s");
    }

    // Test 05 (بخش) — زنگ‌های قفل‌شده دست‌نخورده باقی می‌مانند
    [Fact]
    public void LockedSlots_ArePreservedInSolution()
    {
        var problem = TestDatasets.SmallSchool();
        var mathSubject = problem.Subjects[0];   // ریاضی
        var locked = new List<LockedSlot>
        {
            new() { ClassroomId = problem.Classrooms[0].Id, SubjectId = mathSubject.Id, DayOfWeek = 0, PeriodIndex = 1, TeacherId = problem.Teachers[4].Id },
            new() { ClassroomId = problem.Classrooms[1].Id, SubjectId = problem.Subjects[1].Id, DayOfWeek = 1, PeriodIndex = 2, TeacherId = problem.Teachers[5].Id },
            new() { ClassroomId = problem.Classrooms[2].Id, SubjectId = problem.Subjects[2].Id, DayOfWeek = 2, PeriodIndex = 3 },
        };
        var withLocks = problem with { LockedSlots = locked };

        var solution = new CpsatTimetableSolver(withLocks).Solve();
        Assert.True(solution.Status is SolveStatus.Optimal or SolveStatus.Feasible,
            $"وضعیت: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");

        foreach (var lockSlot in locked)
            Assert.Contains(solution.Slots, s =>
                s.ClassroomId == lockSlot.ClassroomId && s.SubjectId == lockSlot.SubjectId &&
                s.DayOfWeek == lockSlot.DayOfWeek && s.PeriodIndex == lockSlot.PeriodIndex);

        var violations = IndependentValidator.Validate(withLocks, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));
    }
    // Test 02 — کاهش ظرفیت معلمان ریاضی زیر نیاز → اثبات ناممکن بودن توسط solver
    [Fact]
    public void Solver_ProvesInfeasible_WhenMathCapacityTooLow()
    {
        var problem = TestDatasets.SmallSchool(timeLimitSeconds: 15);
        var mathId = problem.Subjects[0].Id;
        // معلم ۴ تنها معلم ریاضی می‌ماند اما با ظرفیت ۲۰ (نیاز: ۶ کلاس × ۵ = ۳۰)
        var teachers = problem.Teachers.Select(t =>
            t.Id == problem.Teachers[4].Id
                ? t with { QualifiedSubjectIds = new HashSet<Guid> { mathId }, MaxWeeklyPeriods = 20 }
                : t with { QualifiedSubjectIds = t.QualifiedSubjectIds.Where(x => x != mathId).ToHashSet() })
            .ToList();
        var starved = problem with { Teachers = teachers };

        var solution = new CpsatTimetableSolver(starved).Solve();
        Assert.Equal(SolveStatus.Infeasible, solution.Status);
    }

    // Test 02 (تحلیل‌گر) — مثال مأموریت: ۸۰ زنگ ریاضی در برابر ظرفیت ۶۰ → کسری ۲۰
    [Fact]
    public void FeasibilityAnalyzer_DetectsMathShortfall()
    {
        var mathId = TG(1);
        var subjects = new List<SubjectInput>
        {
            new() { Id = mathId, Name = "ریاضی", IsHeavy = true, MorningPreferred = true },
        };
        var hours = new Dictionary<Guid, int> { [mathId] = 5 };
        var classrooms = Enumerable.Range(0, 16)
            .Select(i => new ClassroomInput { Id = TG(100 + i), Name = $"کلاس {i + 1}", RequiredHours = hours })
            .ToList();
        var teachers = Enumerable.Range(0, 3)
            .Select(i => new TeacherInput
            {
                Id = TG(200 + i),
                Name = $"معلم ریاضی {i + 1}",
                QualifiedSubjectIds = new HashSet<Guid> { mathId },
                MaxWeeklyPeriods = 20, // مجموع ظرفیت ۶۰ < نیازمندی ۸۰
            })
            .ToList();
        var problem = new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays,
            PeriodsPerDay = 6,
            Classrooms = classrooms,
            Subjects = subjects,
            Teachers = teachers,
            TimeLimitSeconds = 15,
        };

        var report = FeasibilityAnalyzer.Analyze(problem);
        Assert.True(report.HasBlockingErrors);
        var shortfall = report.Errors.FirstOrDefault(e => e.MessageFa.Contains("کسری 20"));
        Assert.NotNull(shortfall);
        Assert.Contains("کسری", shortfall!.MessageFa);
        Assert.NotNull(shortfall.SuggestionFa);

        // solver هم باید ناممکن بودن را اثبات کند
        var solution = new CpsatTimetableSolver(problem).Solve();
        Assert.Equal(SolveStatus.Infeasible, solution.Status);
    }

    // گارد تحلیل‌گر: مسئلهٔ خالی (بی‌کلاس/بی‌درس) باید مانع قطعی گزارش شود
    [Fact]
    public void FeasibilityAnalyzer_FlagsEmptyProblemAsBlocking()
    {
        var empty = new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays,
            PeriodsPerDay = 6,
            Classrooms = [],
            Subjects = [],
            Teachers = [],
            TimeLimitSeconds = 5,
        };
        var report = FeasibilityAnalyzer.Analyze(empty);
        Assert.True(report.HasBlockingErrors);
        Assert.Contains(report.Errors, e => e.MessageFa.Contains("کلاس"));
        Assert.Contains(report.Errors, e => e.MessageFa.Contains("درس"));

        // فقط درس بدون کلاس هم باید مانع قطعی باشد (همان مانع «بی‌کلاس» گزارش می‌شود)
        var subjectsOnly = empty with { Subjects = [new SubjectInput { Id = TG(1), Name = "ریاضی" }] };
        var report2 = FeasibilityAnalyzer.Analyze(subjectsOnly);
        Assert.True(report2.HasBlockingErrors);
    }
    // بند ۵ — اتمام زمان حل به‌اشتباه «ناممکن» گزارش نشود
    [Fact]
    public void Timeout_IsNotReportedAsInfeasible()
    {
        var problem = TestDatasets.MediumSchool(timeLimitSeconds: 2);
        var solution = new CpsatTimetableSolver(problem).Solve();

        Assert.NotEqual(SolveStatus.Infeasible, solution.Status);
        Assert.True(solution.Status is SolveStatus.Optimal or SolveStatus.Feasible
            or SolveStatus.Unknown or SolveStatus.ModelInvalid,
            $"وضعیت نامنتظر: {solution.Status}");
        if (solution.HasSolution)
        {
            var violations = IndependentValidator.Validate(problem, solution);
            Assert.True(violations.Count == 0, ViolationReport(violations));
        }
    }

    // Test 10 — لغو عملیات تولید برنامه
    [Fact]
    public void Cancellation_ReturnsCancelledStatus()
    {
        var problem = TestDatasets.SmallSchool();
        using var cts = new CancellationTokenSource();
        cts.Cancel(); // لغو پیش از شروع

        var solution = new CpsatTimetableSolver(problem).Solve(cts.Token);
        Assert.Equal(SolveStatus.Cancelled, solution.Status);
    }

    // Test 15/Validator — اعتبارسنج مستقل، جواب خراب دستی را رد می‌کند
    [Fact]
    public void IndependentValidator_RejectsHandCraftedBadSolution()
    {
        var subjectId = TG(1);
        var teacherA = TG(2);
        var class0 = TG(10);
        var class1 = TG(11);
        var problem = new TimetableProblem
        {
            SchoolDays = [0],
            PeriodsPerDay = 2,
            Classrooms =
            [
                new ClassroomInput { Id = class0, Name = "کلاس ۱", RequiredHours = new Dictionary<Guid, int> { [subjectId] = 1 } },
                new ClassroomInput { Id = class1, Name = "کلاس ۲", RequiredHours = new Dictionary<Guid, int> { [subjectId] = 1 } },
            ],
            Subjects = [new SubjectInput { Id = subjectId, Name = "ریاضی" }],
            Teachers = [new TeacherInput { Id = teacherA, Name = "معلم الف", QualifiedSubjectIds = new HashSet<Guid> { subjectId } }],
        };

        // جواب خراب دستی: معلم A در سه زنگ هم‌زمان + ساعات بیش از نیاز
        var bad = new TimetableSolution
        {
            Status = SolveStatus.Feasible,
            Slots =
            [
                new SlotAssignment { ClassroomId = class0, ClassroomName = "کلاس ۱", SubjectId = subjectId, SubjectName = "ریاضی", TeacherId = teacherA, TeacherName = "معلم الف", DayOfWeek = 0, PeriodIndex = 1 },
                new SlotAssignment { ClassroomId = class0, ClassroomName = "کلاس ۱", SubjectId = subjectId, SubjectName = "ریاضی", TeacherId = teacherA, TeacherName = "معلم الف", DayOfWeek = 0, PeriodIndex = 1 },
                new SlotAssignment { ClassroomId = class1, ClassroomName = "کلاس ۲", SubjectId = subjectId, SubjectName = "ریاضی", TeacherId = teacherA, TeacherName = "معلم الف", DayOfWeek = 0, PeriodIndex = 1 },
            ],
        };

        var violations = IndependentValidator.Validate(problem, bad);
        Assert.Contains(violations, v => v.Code == "H1-EXACT-HOURS");
        Assert.Contains(violations, v => v.Code == "H2-CLASS-SLOT");
        Assert.Contains(violations, v => v.Code == "H6-TEACHER-CONFLICT");
    }
    // Test 09/۶ — سه برنامهٔ پیشنهادی با پروفایل‌های وزن متفاوت، همهٔ معتبر
    [Fact]
    public void AlternativePlans_AreAllValid()
    {
        var problem = TestDatasets.SmallSchool(timeLimitSeconds: 20);
        var plans = CpsatTimetableSolver.GenerateAlternativePlans(problem);

        Assert.Equal(3, plans.Count);
        foreach (var (name, solution) in plans)
        {
            Assert.True(solution.HasSolution, $"برنامهٔ «{name}» جوابی ندارد: {solution.Status}");
            var violations = IndependentValidator.Validate(problem, solution);
            Assert.True(violations.Count == 0, $"برنامهٔ «{name}»: {ViolationReport(violations)}");
        }
        var distinct = CpsatTimetableSolver.CountDistinctPlans(plans.Select(p => p.Solution).ToList());
        Assert.True(distinct >= 1);
        // اگر یکسان بودند، باید صریحاً گزارش شده باشد
        if (distinct < 3)
            Assert.Contains(plans, p => p.Solution.SolverNotes.Any(n => n.Contains("یکسان")));
    }

    // Test 13/۱۵ — بند ۱۵: گزارش عملکرد واقعی (Medium: هدف <۶۰ ثانیه)
    [Fact]
    [Trait("Category", "Benchmark")]
    public void MediumSchool_Benchmark()
    {
        var problem = TestDatasets.MediumSchool(timeLimitSeconds: 60, numWorkers: 8);
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        var cpu0 = proc.TotalProcessorTime;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var solution = new CpsatTimetableSolver(problem).Solve();
        sw.Stop();
        var cpuDelta = proc.TotalProcessorTime - cpu0;

        Assert.True(solution.Status is SolveStatus.Optimal or SolveStatus.Feasible,
            $"وضعیت: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        Assert.Equal(24 * 34, solution.Slots.Count);
        var violations = IndependentValidator.Validate(problem, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));
        Assert.True(sw.Elapsed.TotalSeconds < 75,
            $"زمان {sw.Elapsed.TotalSeconds:F1}s — هدف مهندسی <۶۰s (+۲۵٪ حاشیه) نقض شد.");
        output.WriteLine($"BENCH-MEDIUM status={solution.Status} slots={solution.Slots.Count} obj={solution.ObjectiveValue:F0} bound={solution.BestBound?.ToString("F0") ?? "-"} gap={(solution.GapPercent?.ToString("F1") ?? "-")}% firstSol={solution.FirstSolutionAtSeconds?.ToString("F2") ?? "-"}s total={sw.Elapsed.TotalSeconds:F1}s cpu={cpuDelta.TotalSeconds:F1}s");
        foreach (var n in solution.SolverNotes) output.WriteLine("NOTE: " + n);
    }

    // Large School (۶۰ کلاس) — فقط با ENV صریح (اجرای ~۵ دقیقه‌ای)
    [Fact]
    [Trait("Category", "Benchmark")]
    public void LargeSchool_Benchmark()
    {
        if (!string.Equals(Environment.GetEnvironmentVariable("RUN_LARGE_BENCH"), "1", StringComparison.Ordinal))
            return; // پیش‌فرض اجرا نمی‌شود (زمان‌بر)

        var problem = TestDatasets.LargeSchool(timeLimitSeconds: 300, numWorkers: 8);
        var proc = System.Diagnostics.Process.GetCurrentProcess();
        var cpu0 = proc.TotalProcessorTime;
        var sw = System.Diagnostics.Stopwatch.StartNew();
        var solution = new CpsatTimetableSolver(problem).Solve();
        sw.Stop();
        var cpuDelta = proc.TotalProcessorTime - cpu0;

        Assert.True(solution.Status is SolveStatus.Optimal or SolveStatus.Feasible,
            $"وضعیت: {solution.Status} — {string.Join(" | ", solution.SolverNotes)}");
        var violations = IndependentValidator.Validate(problem, solution);
        Assert.True(violations.Count == 0, ViolationReport(violations));
        Assert.True(sw.Elapsed.TotalSeconds < 330,
            $"زمان {sw.Elapsed.TotalSeconds:F1}s — هدف مهندسی <۵ دقیقه (+۱۰٪ حاشیه) نقض شد.");
        output.WriteLine($"BENCH-LARGE status={solution.Status} slots={solution.Slots.Count} obj={solution.ObjectiveValue:F0} bound={solution.BestBound?.ToString("F0") ?? "-"} gap={(solution.GapPercent?.ToString("F1") ?? "-")}% firstSol={solution.FirstSolutionAtSeconds?.ToString("F2") ?? "-"}s total={sw.Elapsed.TotalSeconds:F1}s cpu={cpuDelta.TotalSeconds:F1}s");
        foreach (var n in solution.SolverNotes) output.WriteLine("NOTE: " + n);
    }
}