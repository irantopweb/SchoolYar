using System.Collections.Concurrent;
using System.Diagnostics;
using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.Web.Services;

/// <summary>
/// اجرای بنچمارک موتور روی مسئلهٔ مصنوعی (Phase 2.1 — بند ۸):
/// فقط دادهٔ مصنوعی در حافظه — هیچ دسترسی‌ای به دیتابیس عملیاتی ندارد.
/// نمونه‌برداری CPU/RAM هر ۵۰۰ms و زنجیرهٔ هدف/کران در هر جواب.
/// </summary>
public sealed class BenchmarkRunner(
    BenchmarkRunStore store,
    ILogger<BenchmarkRunner> logger)
{
    private readonly ConcurrentDictionary<Guid, CancellationTokenSource> _cts = new();

    public BenchmarkRun Start(BenchmarkSpec spec)
    {
        var run = new BenchmarkRun { Spec = spec };
        store.Add(run);
        var cts = new CancellationTokenSource();
        _cts[run.Id] = cts;
        _ = Task.Run(() => ExecuteAsync(run, cts.Token));
        return run;
    }

    public bool Stop(Guid id)
    {
        if (!_cts.TryGetValue(id, out var cts)) return false;
        try { cts.Cancel(); return true; } catch { return false; }
    }

    public bool IsRunning(Guid id) => _cts.ContainsKey(id);

    private async Task ExecuteAsync(BenchmarkRun run, CancellationToken ct)
    {
        try
        {
            run.StageFa = "ساخت مسئلهٔ مصنوعی";
            var problem = BuildProblem(run.Spec);

            run.StageFa = "حل با CP-SAT";
            var proc = Process.GetCurrentProcess();
            GC.Collect(); GC.WaitForPendingFinalizers(); GC.Collect();
            var cpuBefore = proc.TotalProcessorTime;
            var memBefore = GC.GetTotalMemory(true);

            using var linked = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var samplerTask = Task.Run(() => SampleLoopAsync(run, proc, linked.Token));

            var sw = Stopwatch.StartNew();
            var sol = new CpsatTimetableSolver(problem).Solve(ct, (elapsed, obj, bound) =>
            {
                lock (run.ObjectiveSeries)
                    run.ObjectiveSeries.Add(new ObjectiveSample(elapsed, obj, bound > 0 ? bound : 0));
            });
            sw.Stop();

            linked.Cancel();
            try { await samplerTask; } catch { /* لغو شد */ }

            var cpuAfter = proc.TotalProcessorTime;
            var memAfter = GC.GetTotalMemory(false);

            run.StageFa = "تجمیع نتایج و اعتبارسنجی مستقل";
            var violations = sol.HasSolution ? IndependentValidator.Validate(problem, sol) : [];
            var kpis = sol.HasSolution ? PlanKpisCalculator.Compute(problem, sol) : null;

            run.Result = new BenchmarkResult
            {
                SolverStatus = sol.Status.ToString(),
                FailureStage = sol.FailureStage.ToString(),
                PrecheckIssues = [.. sol.PrecheckIssuesFa],
                NumVariables = sol.NumVariables,
                NumConstraints = sol.NumConstraints,
                ObjectiveValue = sol.ObjectiveValue,
                BestBound = sol.BestBound,
                GapPercent = sol.GapPercent,
                FirstSolutionSeconds = sol.FirstSolutionAtSeconds,
                TotalSolveSeconds = Math.Round(sw.Elapsed.TotalSeconds, 2),
                SolutionsFound = sol.SolutionsFound,
                HardViolations = violations.Count,
                CpuSeconds = Math.Round((cpuAfter - cpuBefore).TotalSeconds, 2),
                ManagedHeapDeltaMB = Math.Round((memAfter - memBefore) / 1048576.0, 1),
                ProcessWorkingSetMB = Math.Round(proc.WorkingSet64 / 1048576.0, 1),
                ProcessPeakWorkingSetMB = Math.Round(proc.PeakWorkingSet64 / 1048576.0, 1),
                StudentIdleGaps = kpis?.StudentIdleGaps,
                TeacherIdleGaps = kpis?.TeacherIdleGaps,
                TotalSlots = kpis?.TotalSlots,
                UncoveredSlots = kpis?.UncoveredSlots,
                Notes = [.. sol.SolverNotes],
            };
            run.Status = ct.IsCancellationRequested ? "Stopped" : "Completed";
        }
        catch (Exception ex)
        {
            run.Status = "Failed";
            run.ErrorFa = ex.Message;
            logger.LogError(ex, "اجرای بنچمارک ناموفق بود");
        }
        finally
        {
            run.FinishedAtUtc = DateTime.UtcNow;
            store.MarkFinished(run);
            _cts.TryRemove(run.Id, out _);
        }
    }

    private static async Task SampleLoopAsync(BenchmarkRun run, Process proc, CancellationToken ct)
    {
        var sw = Stopwatch.StartNew();
        while (!ct.IsCancellationRequested)
        {
            try
            {
                proc.Refresh();
                var cpu = proc.TotalProcessorTime.TotalSeconds;
                var ws = proc.WorkingSet64 / 1048576.0;
                lock (run.CpuSamples)
                    run.CpuSamples.Add(new CpuSample(Math.Round(sw.Elapsed.TotalSeconds, 1), cpu, Math.Round(ws, 1)));
            }
            catch { /* پروسه در حال تغییر */ }
            try { await Task.Delay(500, ct); } catch { break; }
        }
    }

    // ===================== مولّد مسئلهٔ مصنوعی =====================

    /// <summary>
    /// مدرسهٔ مصنوعی مستقل: small ≈ ۶ کلاس/۱۵۰ دانش‌آموز، medium = ۶۰۰ دانش‌آموز/۲۴ کلاس/۴۰ معلم/۱۵ درس
    /// + ۲ آزمایشگاه + ۱ سالن + ۲ کارگاه، large ≈ ۱۴۴۰ دانش‌آموز/۴۸ کلاس/۸۰ معلم.
    /// هدف غیرقابل‌حل: درس اول ۲۰ زنگ می‌شود → تقاضای کلاس ۴۶ &gt; ۳۶ خانه (کسری قطعی Precheck).
    /// </summary>
    public static TimetableProblem BuildProblem(BenchmarkSpec spec)
    {
        int classes = spec.Dataset switch { "small" => 6, "medium" => 24, "large" => 48, _ => 24 };
        int studentsPerClass = spec.Dataset == "large" ? 30 : 25;
        int teacherCount = spec.Dataset switch { "small" => 10, "medium" => 40, "large" => 80 };
        int subjectCount = spec.Dataset == "small" ? 8 : 15;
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

        var reqHours = new Dictionary<Guid, int>();
        for (int i = 0; i < subjectCount; i++)
            reqHours[subjects[i].Id] = spec.FeasibleTarget ? hours[i] : (i == 0 ? 20 : hours[i]);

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
            QualifiedSubjectIds = subjects.Where((s, si) => (si + i) % 2 == 0).Select(s => s.Id).ToHashSet(),
            MaxWeeklyPeriods = 28,
        }).ToList();

        var rooms = new List<RoomInput>();
        if (spec.Dataset != "small")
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
            TimeLimitSeconds = Math.Clamp(spec.TimeLimitSeconds, 5, 600),
            NumWorkers = Math.Clamp(spec.NumWorkers, 1, 16),
            RandomSeed = spec.RandomSeed,
        };
    }
}