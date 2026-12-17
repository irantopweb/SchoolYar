using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Services;
using SchoolYar.Web.Security;
using SchoolYar.Web.Services;

namespace SchoolYar.Web.Controllers;

/// <summary>
/// داشبورد آزمایش موتور (Phase 2.1 — بند ۸): ارزیابی عملکرد موتور CP-SAT روی
/// مدرسه‌های مصنوعی کوچک/متوسط/بزرگ — کاملاً مستقل از دادهٔ عملیاتی مدرسه
/// (هیچ کوئری‌ای به دیتابیس زده نمی‌شود). تاریخچه در App_Data/benchmark_history.json.
/// </summary>
[Authorize]
[Route("Planning/Benchmark")]
[HasPermission(Permissions.ScheduleView)]
public class BenchmarkController(BenchmarkRunStore store, BenchmarkRunner runner) : Controller
{
    [HttpGet("")]
    public IActionResult Index() => View();

    public sealed record StartRequest(string Dataset, bool FeasibleTarget, int TimeLimitSeconds, int NumWorkers, int RandomSeed);

    [HttpPost("Start")]
    public IActionResult Start([FromBody] StartRequest req)
    {
        var dataset = req.Dataset is "small" or "medium" or "large" ? req.Dataset : "medium";
        var run = runner.Start(new BenchmarkSpec
        {
            Dataset = dataset,
            FeasibleTarget = req.FeasibleTarget,
            TimeLimitSeconds = Math.Clamp(req.TimeLimitSeconds, 5, 600),
            NumWorkers = Math.Clamp(req.NumWorkers, 1, 16),
            RandomSeed = req.RandomSeed,
        });
        return Json(new { runId = run.Id });
    }

    [HttpPost("Stop/{id:guid}")]
    public IActionResult Stop(Guid id) => Json(new { ok = runner.Stop(id) });

    [HttpGet("Progress/{id:guid}")]
    public IActionResult Progress(Guid id)
    {
        var run = store.Get(id);
        if (run is null) return NotFound();
        return Json(new
        {
            id = run.Id,
            status = run.Status,
            stageFa = run.StageFa,
            startedAtUtc = run.StartedAtUtc,
            finishedAtUtc = run.FinishedAtUtc,
            errorFa = run.ErrorFa,
            spec = run.Spec,
            cpu = run.CpuSnapshot(),
            objective = run.ObjectiveSnapshot(),
            result = run.Result,
        });
    }

    [HttpGet("History")]
    public IActionResult History() => Json(store.List().Select(Summary));

    private static object Summary(BenchmarkRun r) => new
    {
        id = r.Id,
        dataset = r.Spec.Dataset,
        feasibleTarget = r.Spec.FeasibleTarget,
        timeLimit = r.Spec.TimeLimitSeconds,
        workers = r.Spec.NumWorkers,
        seed = r.Spec.RandomSeed,
        status = r.Status,
        startedAtUtc = r.StartedAtUtc,
        finishedAtUtc = r.FinishedAtUtc,
        solverStatus = r.Result?.SolverStatus,
        objective = r.Result?.ObjectiveValue,
        gap = r.Result?.GapPercent,
        firstSolution = r.Result?.FirstSolutionSeconds,
        totalSolve = r.Result?.TotalSolveSeconds,
        vars = r.Result?.NumVariables,
        consts = r.Result?.NumConstraints,
        cpu = r.Result?.CpuSeconds,
        memMB = r.Result?.ProcessWorkingSetMB,
        violations = r.Result?.HardViolations,
    };

    [HttpGet("Compare")]
    public IActionResult Compare(Guid a, Guid b)
    {
        var ra = store.Get(a);
        var rb = store.Get(b);
        if (ra is null || rb is null) return NotFound();
        return Json(new { a = Summary(ra), b = Summary(rb) });
    }

    [HttpGet("Export/{id:guid}")]
    public IActionResult Export(Guid id, string format = "json")
    {
        var run = store.Get(id);
        if (run is null) return NotFound();
        var name = $"benchmark_{run.Spec.Dataset}_{run.StartedAtUtc:yyyyMMdd_HHmmss}";
        if (format == "xlsx")
        {
            var rows = BuildExportRows(run);
            var bytes = ExcelExporter.Export(rows,
            [
                new ExcelColumn("متریک", x => x is KeyValuePair<string, string> kv ? kv.Key : null),
                new ExcelColumn("مقدار", x => x is KeyValuePair<string, string> kv ? kv.Value : null),
            ], "بنچمارک");
            return File(bytes, "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", name + ".xlsx");
        }
        var json = System.Text.Json.JsonSerializer.Serialize(new
        {
            id = run.Id, run.Spec, run.Status, run.StartedAtUtc, run.FinishedAtUtc,
            result = run.Result, cpu = run.CpuSnapshot(), objective = run.ObjectiveSnapshot(),
        }, new System.Text.Json.JsonSerializerOptions
        {
            WriteIndented = true,
            Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
        });
        return File(System.Text.Encoding.UTF8.GetBytes(json), "application/json", name + ".json");
    }

    private static List<KeyValuePair<string, string>> BuildExportRows(BenchmarkRun run)
    {
        var rows = new List<KeyValuePair<string, string>>
        {
            new("شناسه اجرا", run.Id.ToString()),
            new("دستهٔ داده", run.Spec.Dataset),
            new("هدف", run.Spec.FeasibleTarget ? "قابل‌حل" : "غیرقابل‌حل"),
            new("محدودیت زمانی (ثانیه)", run.Spec.TimeLimitSeconds.ToString()),
            new("تعداد Worker", run.Spec.NumWorkers.ToString()),
            new("Random Seed", run.Spec.RandomSeed.ToString()),
            new("وضعیت", run.Status),
            new("شروع (UTC)", run.StartedAtUtc.ToString("yyyy-MM-dd HH:mm:ss")),
            new("پایان (UTC)", run.FinishedAtUtc?.ToString("yyyy-MM-dd HH:mm:ss") ?? "—"),
        };
        if (run.Result is { } r)
        {
            rows.Add(new("وضعیت Solver", r.SolverStatus));
            rows.Add(new("مرحلهٔ شکست", r.FailureStage));
            rows.Add(new("تعداد متغیر", r.NumVariables.ToString()));
            rows.Add(new("تعداد محدودیت", r.NumConstraints.ToString()));
            rows.Add(new("مقدار هدف", r.ObjectiveValue.ToString("F0")));
            rows.Add(new("کران پایین", r.BestBound?.ToString("F0") ?? "—"));
            rows.Add(new("Gap٪", r.GapPercent?.ToString("F1") ?? "—"));
            rows.Add(new("زمان اولین جواب (ثانیه)", r.FirstSolutionSeconds?.ToString("F2") ?? "—"));
            rows.Add(new("زمان کل حل (ثانیه)", r.TotalSolveSeconds.ToString("F2")));
            rows.Add(new("تعداد جواب‌ها", r.SolutionsFound.ToString()));
            rows.Add(new("نقض محدودیت سخت", r.HardViolations.ToString()));
            rows.Add(new("CPU (ثانیه)", r.CpuSeconds.ToString("F2")));
            rows.Add(new("حافظهٔ پروسه (MB)", r.ProcessWorkingSetMB.ToString("F1")));
            rows.Add(new("شکاف خالی دانش‌آموز", r.StudentIdleGaps?.ToString() ?? "—"));
            rows.Add(new("شکاف خالی معلم", r.TeacherIdleGaps?.ToString() ?? "—"));
            rows.Add(new("زنگ‌های Place‌شده", r.TotalSlots?.ToString() ?? "—"));
            rows.Add(new("زنگ بدون پوشش", r.UncoveredSlots?.ToString() ?? "—"));
        }
        foreach (var issue in run.Result?.PrecheckIssues ?? [])
            rows.Add(new("مسئلهٔ پیش‌بررسی", issue));
        return rows;
    }
}