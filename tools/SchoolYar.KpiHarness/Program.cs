using System.Diagnostics;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;
using SchoolYar.Infrastructure.Services;
using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.KpiHarness;

/// <summary>
/// هارنس KPI و بنچمارک صادقانه (Phase 2.1):
/// ۱) حالت DB — خواندن برنامه‌ها و ران‌های اضطراری از پایگاه داده و محاسبهٔ مستقل
///    PlanKpis (بدون scraping رابط کاربری).
/// ۲) حالت Bench — مسئلهٔ مصنوعی (مدرسهٔ کوچک/متوسط/بزرگ، قابل‌حل/غیرقابل‌حل)
///    بدون هیچ اثر بر داده‌های عملیاتی، با متریک‌های CPU/حافظه/مدل/حل.
/// </summary>
public static class Program
{
    private const string DefaultConn =
        "Server=.;Database=SchoolYar_Dev;Trusted_Connection=True;TrustServerCertificate=True";

    private sealed class Options
    {
        public string Db { get; set; } = DefaultConn;
        public List<Guid> Plans { get; } = [];
        public bool Published { get; set; }
        public int Runs { get; set; }
        public string? Bench { get; set; }       // small | medium | large
        public bool BenchFeasible { get; set; } = true;
        public bool SolveDev { get; set; }       // حل مسئلهٔ واقعی مدرسه (تشخیص infeasibility)
        public bool DevNoGaps { get; set; } = true;
        public int Limit { get; set; } = 60;
        public int Workers { get; set; } = 4;
        public int Seed { get; set; } = 1405;
        public string? Out { get; set; }
    }

    private static Options ParseArgs(string[] args)
    {
        var o = new Options();
        for (int i = 0; i < args.Length; i++)
        {
            switch (args[i])
            {
                case "--db": o.Db = args[++i]; break;
                case "--plan": o.Plans.Add(Guid.Parse(args[++i])); break;
                case "--published": o.Published = true; break;
                case "--runs": o.Runs = int.Parse(args[++i]); break;
                case "--bench":
                    o.Bench = args[++i];
                    if (o.Bench.EndsWith(":infeasible")) { o.BenchFeasible = false; o.Bench = o.Bench.Split(':')[0]; }
                    break;
                case "--solvedev": o.SolveDev = true; break;
                case "--devgaps": o.DevNoGaps = bool.Parse(args[++i]); break;
                case "--limit": o.Limit = int.Parse(args[++i]); break;
                case "--workers": o.Workers = int.Parse(args[++i]); break;
                case "--seed": o.Seed = int.Parse(args[++i]); break;
                case "--out": o.Out = args[++i]; break;
            }
        }
        return o;
    }

    public static async Task<int> Main(string[] args)
    {
        var opts = ParseArgs(args);
        var jsonOpts = new JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        };
        object result = opts.Bench is not null ? RunBench(opts)
            : opts.SolveDev ? await SolveDevAsync(opts)
            : await RunDbAsync(opts);
        var json = JsonSerializer.Serialize(result, jsonOpts);
        if (opts.Out is not null)
        {
            await File.WriteAllTextAsync(opts.Out, json);
            Console.WriteLine("WROTE " + opts.Out);
        }
        else
        {
            Console.WriteLine(json);
        }
        return 0;
    }

    // ===================== حالت DB =====================

    private static async Task<object> RunDbAsync(Options o)
    {
        var options = new DbContextOptionsBuilder<SchoolYarDbContext>()
            .UseSqlServer(o.Db).Options;
        await using var db = new SchoolYarDbContext(options, new NullCurrentUser());

        var year = await db.AcademicYears.IgnoreQueryFilters()
            .OrderByDescending(y => y.IsCurrent).ThenByDescending(y => y.StartJalaliYear)
            .FirstAsync();
        var problem = await BuildProblemAsync(db, year.SchoolId, year.Id);
        problem = await ApplyPolicyAsync(db, year.SchoolId, problem);

        var output = new Dictionary<string, object>
        {
            ["schoolId"] = year.SchoolId,
            ["yearId"] = year.Id,
            ["yearTitle"] = year.Title,
            ["periodsPerDay"] = problem.PeriodsPerDay,
            ["schoolDays"] = problem.SchoolDays.Count,
            ["classrooms"] = problem.Classrooms.Count,
            ["teachers"] = problem.Teachers.Count,
        };

        var planIds = o.Plans.ToList();
        if (o.Published)
        {
            var pub = await db.TimetablePlans.IgnoreQueryFilters()
                .Where(p => p.SchoolId == year.SchoolId && p.Status == TimetablePlanStatus.Published && !p.IsDeleted)
                .OrderByDescending(p => p.PublishedAt).Select(p => p.Id).FirstOrDefaultAsync();
            if (pub != Guid.Empty) planIds.Add(pub);
        }
        var planResults = new List<object>();
        foreach (var planId in planIds.Distinct())
        {
            var plan = await db.TimetablePlans.IgnoreQueryFilters()
                .FirstOrDefaultAsync(p => p.Id == planId);
            if (plan is null) { planResults.Add(new { planId, error = "یافت نشد" }); continue; }
            var rows = await db.TimetablePlanEntries.IgnoreQueryFilters()
                .Where(e => e.PlanId == planId && !e.IsDeleted)
                .Select(e => new
                {
                    e.ClassroomId,
                    ClassroomName = e.Classroom!.Name,
                    e.SubjectId,
                    SubjectName = e.Subject!.Name,
                    TeacherId = e.TeacherStaffId,
                    TeacherName = e.TeacherStaff == null ? string.Empty : e.TeacherStaff.FirstName + " " + e.TeacherStaff.LastName,
                    e.DayOfWeek,
                    e.PeriodIndex,
                }).ToListAsync();
            var solution = new TimetableSolution
            {
                Status = SolveStatus.Optimal,
                Slots = rows.Select(r => new SlotAssignment
                {
                    ClassroomId = r.ClassroomId,
                    ClassroomName = r.ClassroomName,
                    SubjectId = r.SubjectId,
                    SubjectName = r.SubjectName,
                    TeacherId = r.TeacherId ?? Guid.Empty,
                    TeacherName = r.TeacherName,
                    DayOfWeek = r.DayOfWeek,
                    PeriodIndex = r.PeriodIndex,
                }).ToList(),
            };
            var kpis = PlanKpisCalculator.Compute(problem, solution, basePlan: problem.PreviousPlan);
            planResults.Add(new
            {
                planId = plan.Id,
                title = plan.Title,
                profileFa = plan.ProfileNameFa,
                status = plan.Status.ToString(),
                publishedAt = plan.PublishedAt,
                objectiveValue = plan.ObjectiveValue,
                solveSeconds = plan.SolveDurationSeconds,
                kpis,
            });
        }
        output["plans"] = planResults;
        await AppendRunsAsync(db, o, output);
        return output;
    }

    private static async Task AppendRunsAsync(SchoolYarDbContext db, Options o, Dictionary<string, object> output)
    {
        if (o.Runs <= 0) return;
        var runs = await db.RescheduleRuns.IgnoreQueryFilters()
            .Where(r => !r.IsDeleted)
            .OrderByDescending(r => r.CreatedAt).Take(o.Runs).ToListAsync();
        var runResults = new List<object>();
        foreach (var run in runs)
        {
            object? scenarios = null;
            if (!string.IsNullOrWhiteSpace(run.ScenariosJson))
            {
                try
                {
                    var list = JsonSerializer.Deserialize<List<EmergencyReschedulingService.ScenarioResult>>(run.ScenariosJson);
                    scenarios = list?.Select(s => new
                    {
                        nameFa = s.NameFa,
                        hasValidSolution = s.HasValidSolution,
                        auditDiff = s.AuditDiff,
                        auditWithinTolerance = s.AuditWithinTolerance,
                        uncoveredCount = s.Uncovered.Sum(u => u.UncoveredCount),
                        validationViolations = s.ValidationViolations,
                        kpis = s.Kpis,
                    });
                }
                catch (JsonException) { scenarios = "JSON خراب"; }
            }
            runResults.Add(new
            {
                runId = run.Id,
                status = run.Status.ToString(),
                selectedScenarioFa = run.SelectedScenarioFa,
                failureReasonFa = run.FailureReasonFa,
                validFrom = run.ValidFrom,
                validUntil = run.ValidUntil,
                scenarios,
            });
        }
        output["runs"] = runResults;
    }

    // بازسازی دقیق BuildProblemAsync سرویس برنامه‌ریزی (همان کوئری‌ها)
    private static async Task<TimetableProblem> BuildProblemAsync(SchoolYarDbContext db, Guid schoolId, Guid academicYearId)
    {
        var classrooms = await db.Classrooms.IgnoreQueryFilters()
            .Where(c => c.SchoolId == schoolId && c.AcademicYearId == academicYearId && c.IsActive && !c.IsDeleted)
            .OrderBy(c => c.GradeLevel).ThenBy(c => c.Name)
            .Select(c => new { c.Id, c.Name }).ToListAsync();
        var classroomIds = classrooms.Select(c => c.Id).ToList();
        var subjects = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && s.IsActive && !s.IsDeleted)
            .OrderBy(s => s.Name)
            .Select(s => new { s.Id, s.Name, s.WeeklyHours, s.IsHeavy, s.MorningPreferred }).ToListAsync();
        var teachers = await db.StaffMembers.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && s.IsActive && !s.IsDeleted && s.Position == StaffPosition.Teacher)
            .OrderBy(s => s.FirstName).ThenBy(s => s.LastName)
            .Select(s => new { s.Id, s.FirstName, s.LastName, s.MaxTeachingPeriods }).ToListAsync();
        var quals = await db.TeacherQualifications.IgnoreQueryFilters()
            .Where(q => q.SchoolId == schoolId && !q.IsDeleted)
            .Select(q => new { q.StaffMemberId, q.SubjectId }).ToListAsync();
        var unavail = await db.TeacherAvailabilities.IgnoreQueryFilters()
            .Where(a => a.SchoolId == schoolId && !a.IsDeleted)
            .Select(a => new { a.StaffMemberId, a.DayOfWeek, a.PeriodIndex }).ToListAsync();
        var prefs = await db.TeacherPreferences.IgnoreQueryFilters()
            .Where(p => p.SchoolId == schoolId && !p.IsDeleted && p.Weight > 0)
            .Select(p => new { p.StaffMemberId, p.SubjectId, p.Weight }).ToListAsync();
        var prevSlots = await db.ScheduleSlots.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && !s.IsDeleted && classroomIds.Contains(s.ClassroomId))
            .Select(s => new { s.ClassroomId, s.SubjectId, s.TeacherStaffId, s.DayOfWeek, s.PeriodIndex }).ToListAsync();

        var hoursBySubject = subjects.ToDictionary(s => s.Id, s => Math.Max(0, s.WeeklyHours));
        return new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays.ToList(),
            PeriodsPerDay = TimetableConstants.DefaultPeriodsPerDay,
            Classrooms = classrooms.Select(c => new ClassroomInput
            {
                Id = c.Id, Name = c.Name, RequiredHours = hoursBySubject,
            }).ToList(),
            Subjects = subjects.Select(s => new SubjectInput
            {
                Id = s.Id, Name = s.Name, IsHeavy = s.IsHeavy, MorningPreferred = s.MorningPreferred,
            }).ToList(),
            Teachers = teachers.Select(t => new TeacherInput
            {
                Id = t.Id,
                Name = t.FirstName + " " + t.LastName,
                QualifiedSubjectIds = quals.Where(q => q.StaffMemberId == t.Id).Select(q => q.SubjectId).ToHashSet(),
                MaxWeeklyPeriods = t.MaxTeachingPeriods ?? TimetableConstants.DefaultMaxTeachingWeeklyPeriods,
                UnavailableSlots = unavail.Where(a => a.StaffMemberId == t.Id)
                    .Select(a => (a.DayOfWeek, a.PeriodIndex)).ToHashSet(),
                PreferenceWeights = prefs.Where(p => p.StaffMemberId == t.Id)
                    .GroupBy(p => p.SubjectId).ToDictionary(g => g.Key, g => g.Sum(x => x.Weight)),
            }).ToList(),
            PreviousPlan = prevSlots.Select(s => new PreviousSlot
            {
                ClassroomId = s.ClassroomId, SubjectId = s.SubjectId, TeacherId = s.TeacherStaffId,
                DayOfWeek = s.DayOfWeek, PeriodIndex = s.PeriodIndex,
            }).ToList(),
            TimeLimitSeconds = 60,
            NumWorkers = 4,
        };
    }

    // بازسازی دقیق ApplyPolicyAsync سرویس برنامه‌ریزی
    private static async Task<TimetableProblem> ApplyPolicyAsync(SchoolYarDbContext db, Guid schoolId, TimetableProblem problem)
    {
        var policy = await db.SchoolTimetablePolicies.IgnoreQueryFilters()
            .FirstOrDefaultAsync(p => p.SchoolId == schoolId && !p.IsDeleted);
        if (policy is null) return problem;
        var withIdle = problem with
        {
            IdlePolicy = new StudentIdlePolicy
            {
                NoIntermediateGaps = policy.NoIntermediateGaps,
                StartFromFirstPeriod = policy.StartFromFirstPeriod,
                MaxPeriodsPerDay = policy.MaxPeriodsPerDay,
                MinPeriodsPerDay = policy.MinPeriodsPerDay,
                BalancedDailyHours = policy.BalancedDailyHours,
                NoSinglePeriodDays = policy.NoSinglePeriodDays,
                BreakPeriods = policy.BreakPeriodsCsv
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Select(p => int.TryParse(p, out var v) ? v : 0)
                    .Where(v => v is > 0 and <= 8)
                    .ToHashSet(),
            },
        };
        var baseWeights = new SoftConstraintWeights();
        return withIdle with
        {
            Weights = new SoftConstraintWeights
            {
                SoftGapPenalty = policy.SoftGapPenalty ?? baseWeights.SoftGapPenalty,
                DailyBalancePenalty = policy.DailyBalancePenalty ?? baseWeights.DailyBalancePenalty,
                SinglePeriodDayPenalty = policy.SinglePeriodDayPenalty ?? baseWeights.SinglePeriodDayPenalty,
            },
        };
    }

    // ===================== حالت Bench (مدرسهٔ مصنوعی — بدون DB) =====================

    private static TimetableProblem BuildSynthetic(Options o)
    {
        int classes = o.Bench switch { "small" => 6, "medium" => 24, "large" => 48, _ => throw new ArgumentException(o.Bench) };
        int studentsPerClass = o.Bench == "large" ? 30 : 25;
        int teacherCount = o.Bench switch { "small" => 10, "medium" => 40, "large" => 80 };
        int subjectCount = o.Bench == "small" ? 8 : 15;
        var names = new[] { "فارسی", "ریاضی", "علوم", "انگلیسی", "عربی", "قرآن", "ورزش", "هنر", "اجتماعی", "کامپیوتر", "تفکر", "سواد رسانه‌ای", "مهارت زندگی", "روش تحقیق", "سلامت" };
        int[] hours = { 5, 4, 3, 3, 2, 2, 2, 1, 2, 2, 1, 1, 1, 1, 1 };

        var subjects = new List<SubjectInput>();
        for (int i = 0; i < subjectCount; i++)
            subjects.Add(new SubjectInput
            {
                Id = Guid.NewGuid(),
                Name = names[i],
                IsHeavy = hours[i] >= 4,
                MorningPreferred = i is 0 or 1 or 2,
                RequiredRoomType = names[i] == "علوم" ? RoomType.Lab : names[i] == "ورزش" ? RoomType.Gym : null,
            });

        // مسئلهٔ غیرقابل‌حل: درس اول ۲۰ زنگ می‌شود → تقاضای کلاس ۴۵ > ۳۶ خانه (کسری قطعی)
        var reqHours = new Dictionary<Guid, int>();
        for (int i = 0; i < subjectCount; i++)
            reqHours[subjects[i].Id] = o.BenchFeasible ? hours[i] : (i == 0 ? 20 : hours[i]);

        var classrooms = Enumerable.Range(1, classes).Select(i => new ClassroomInput
        {
            Id = Guid.NewGuid(),
            Name = $"کلاس {i:D2}",
            RequiredHours = reqHours,
            StudentCount = studentsPerClass,
        }).ToList();

        var teachers = Enumerable.Range(1, teacherCount).Select(i => new TeacherInput
        {
            Id = Guid.NewGuid(),
            Name = $"معلم {i:D2}",
            // الگوی قطعی: هر معلم نیمی از دروس (بر حسب ایندکس) را تدریس می‌کند
            QualifiedSubjectIds = subjects.Where((s, si) => (si + i) % 2 == 0).Select(s => s.Id).ToHashSet(),
            MaxWeeklyPeriods = 28,
        }).ToList();

        var rooms = new List<RoomInput>();
        if (o.Bench != "small")
        {
            rooms.Add(new RoomInput { Id = Guid.NewGuid(), Name = "آزمایشگاه ۱", Type = RoomType.Lab, Capacity = 30 });
            rooms.Add(new RoomInput { Id = Guid.NewGuid(), Name = "آزمایشگاه ۲", Type = RoomType.Lab, Capacity = 30 });
            rooms.Add(new RoomInput { Id = Guid.NewGuid(), Name = "سالن ورزش", Type = RoomType.Gym, Capacity = 60 });
            rooms.Add(new RoomInput { Id = Guid.NewGuid(), Name = "کارگاه ۱", Type = RoomType.Workshop, Capacity = 25 });
            rooms.Add(new RoomInput { Id = Guid.NewGuid(), Name = "کارگاه ۲", Type = RoomType.Workshop, Capacity = 25 });
        }

        return new TimetableProblem
        {
            SchoolDays = TimetableConstants.IranianSchoolDays.ToList(),
            PeriodsPerDay = 6,
            Classrooms = classrooms,
            Subjects = subjects,
            Teachers = teachers,
            Rooms = rooms,
            IdlePolicy = new StudentIdlePolicy { NoIntermediateGaps = true },
            TimeLimitSeconds = o.Limit,
            NumWorkers = o.Workers,
            RandomSeed = o.Seed,
        };
    }

    private static object RunBench(Options o)
    {
        var problem = BuildSynthetic(o);
        var proc = Process.GetCurrentProcess();
        GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
        var cpuBefore = proc.TotalProcessorTime;
        var memBefore = GC.GetTotalMemory(true);

        var report = FeasibilityAnalyzer.Analyze(problem);
        var sw = Stopwatch.StartNew();
        var sol = new CpsatTimetableSolver(problem).Solve();
        sw.Stop();

        var cpuAfter = proc.TotalProcessorTime;
        var memAfter = GC.GetTotalMemory(false);
        var violations = sol.HasSolution ? IndependentValidator.Validate(problem, sol) : [];
        var kpis = sol.HasSolution ? PlanKpisCalculator.Compute(problem, sol) : null;

        return new
        {
            dataset = o.Bench,
            feasibleTarget = o.BenchFeasible,
            scale = new
            {
                classrooms = problem.Classrooms.Count,
                students = problem.Classrooms.Sum(c => c.StudentCount),
                teachers = problem.Teachers.Count,
                subjects = problem.Subjects.Count,
                rooms = problem.Rooms.Count,
                cellsPerWeek = problem.SchoolDays.Count * problem.PeriodsPerDay,
            },
            precheckErrors = report.Errors.Select(e => e.MessageFa).ToList(),
            solver = new
            {
                status = sol.Status.ToString(),
                failureStage = sol.FailureStage.ToString(),
                precheckIssues = sol.PrecheckIssuesFa,
                numVariables = sol.NumVariables,
                numConstraints = sol.NumConstraints,
                objectiveValue = sol.ObjectiveValue,
                bestBound = sol.BestBound,
                gapPercent = sol.GapPercent,
                firstSolutionSeconds = sol.FirstSolutionAtSeconds,
                totalSolveSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                solutionsFound = sol.SolutionsFound,
                hardViolations = violations.Count,
                notes = sol.SolverNotes,
            },
            resources = new
            {
                cpuSeconds = Math.Round((cpuAfter - cpuBefore).TotalSeconds, 2),
                managedHeapDeltaMB = Math.Round((memAfter - memBefore) / 1048576.0, 1),
                processWorkingSetMB = Math.Round(proc.WorkingSet64 / 1048576.0, 1),
                processPeakWorkingSetMB = Math.Round(proc.PeakWorkingSet64 / 1048576.0, 1),
            },
            kpis,
        };
    }

    // ===================== تشخیص infeasibility مسئلهٔ واقعی مدرسه =====================

    private static async Task<object> SolveDevAsync(Options o)
    {
        var options = new DbContextOptionsBuilder<SchoolYarDbContext>()
            .UseSqlServer(o.Db).Options;
        await using var db = new SchoolYarDbContext(options, new NullCurrentUser());
        var year = await db.AcademicYears.IgnoreQueryFilters()
            .OrderByDescending(y => y.IsCurrent).ThenByDescending(y => y.StartJalaliYear)
            .FirstAsync();
        var problem = await BuildProblemAsync(db, year.SchoolId, year.Id);
        problem = await ApplyPolicyAsync(db, year.SchoolId, problem);
        // سیاست زنگ خالی میانی را به‌صورت دستی تنظیم می‌کنیم (مستقل از DB)
        problem = problem with
        {
            IdlePolicy = problem.IdlePolicy with { NoIntermediateGaps = o.DevNoGaps },
            TimeLimitSeconds = o.Limit,
            NumWorkers = o.Workers,
            RandomSeed = o.Seed,
        };
        var report = FeasibilityAnalyzer.Analyze(problem);
        var sw = Stopwatch.StartNew();
        var sol = new CpsatTimetableSolver(problem).Solve();
        sw.Stop();
        var violations = sol.HasSolution ? IndependentValidator.Validate(problem, sol) : [];
        var kpis = sol.HasSolution ? PlanKpisCalculator.Compute(problem, sol, basePlan: problem.PreviousPlan) : null;
        return new
        {
            noIntermediateGaps = o.DevNoGaps,
            timeLimit = o.Limit,
            workers = o.Workers,
            seed = o.Seed,
            analyzerErrors = report.Errors.Select(e => e.MessageFa).ToList(),
            status = sol.Status.ToString(),
            failureStage = sol.FailureStage.ToString(),
            precheckIssues = sol.PrecheckIssuesFa,
            numVariables = sol.NumVariables,
            numConstraints = sol.NumConstraints,
            objectiveValue = sol.ObjectiveValue,
            bestBound = sol.BestBound,
            gapPercent = sol.GapPercent,
            firstSolutionSeconds = sol.FirstSolutionAtSeconds,
            totalSolveSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
            solutionsFound = sol.SolutionsFound,
            hardViolations = violations.Count,
            notes = sol.SolverNotes,
            kpis,
        };
    }
}

/// <summary>کاربر خنثی برای حالت‌های بدون HTTP (هارنس) — همهٔ مقادیر null/false.</summary>
file sealed class NullCurrentUser : SchoolYar.Domain.Common.ICurrentUser
{
    public Guid? UserId => null;
    public string? UserName => "kpi-harness";
    public string? FullName => "هارنس KPI";
    public string? ActiveRole => null;
    public Guid? SchoolId => null;
    public bool IsPlatformAdmin => true;
    public bool IsAuthenticated => false;
}