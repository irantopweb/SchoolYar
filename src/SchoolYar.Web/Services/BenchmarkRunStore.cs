using System.Collections.Concurrent;
using System.Text.Json;

namespace SchoolYar.Web.Services;

/// <summary>مشخصات یک اجرای بنچمارک مصنوعی (Phase 2.1 — بند ۸).</summary>
public sealed record BenchmarkSpec
{
    /// <summary>dataset: small | medium | large (مدرسهٔ مصنوعی — مستقل از دادهٔ عملیاتی).</summary>
    public string Dataset { get; init; } = "medium";
    /// <summary>هدف قابل‌حل یا غیرقابل‌حل (کسری ظرفیت قطعی).</summary>
    public bool FeasibleTarget { get; init; } = true;
    public int TimeLimitSeconds { get; init; } = 60;
    public int NumWorkers { get; init; } = 4;
    public int RandomSeed { get; init; } = 1405;
}

/// <summary>یک نمونهٔ مصرف CPU/RAM در حین اجرا.</summary>
public sealed record CpuSample(double ElapsedSeconds, double CpuSeconds, double WorkingSetMB);

/// <summary>یک نمونهٔ زنجیرهٔ هدف/کران در لحظهٔ یافتن جواب.</summary>
public sealed record ObjectiveSample(double ElapsedSeconds, double ObjectiveValue, double BestBound);

/// <summary>نتایج نهایی یک اجرای بنچمارک.</summary>
public sealed class BenchmarkResult
{
    public string SolverStatus { get; set; } = string.Empty;
    public string FailureStage { get; set; } = string.Empty;
    public List<string> PrecheckIssues { get; set; } = [];
    public int NumVariables { get; set; }
    public int NumConstraints { get; set; }
    public double ObjectiveValue { get; set; }
    public double? BestBound { get; set; }
    public double? GapPercent { get; set; }
    public double? FirstSolutionSeconds { get; set; }
    public double TotalSolveSeconds { get; set; }
    public int SolutionsFound { get; set; }
    public int HardViolations { get; set; }
    public double CpuSeconds { get; set; }
    public double ManagedHeapDeltaMB { get; set; }
    public double ProcessWorkingSetMB { get; set; }
    public double ProcessPeakWorkingSetMB { get; set; }
    public int? StudentIdleGaps { get; set; }
    public int? TeacherIdleGaps { get; set; }
    public int? TotalSlots { get; set; }
    public int? UncoveredSlots { get; set; }
    public List<string> Notes { get; set; } = [];
}

/// <summary>یک اجرای بنچمارک (اجرای زندهٔ فعال یا تاریخچهٔ بارگذاری‌شده).</summary>
public sealed class BenchmarkRun
{
    public Guid Id { get; init; } = Guid.NewGuid();
    public required BenchmarkSpec Spec { get; init; }
    /// <summary>Running | Completed | Stopped | Failed</summary>
    public string Status { get; set; } = "Running";
    public string? StageFa { get; set; }
    public DateTime StartedAtUtc { get; init; } = DateTime.UtcNow;
    public DateTime? FinishedAtUtc { get; set; }
    public string? ErrorFa { get; set; }
    public List<CpuSample> CpuSamples { get; } = [];
    public List<ObjectiveSample> ObjectiveSeries { get; } = [];
    public BenchmarkResult? Result { get; set; }

    public List<CpuSample> CpuSnapshot() { lock (CpuSamples) return [.. CpuSamples]; }
    public List<ObjectiveSample> ObjectiveSnapshot() { lock (ObjectiveSeries) return [.. ObjectiveSeries]; }
}

/// <summary>
/// انبار اجرای‌های بنچمارک: زنده در حافظه + تاریخچهٔ پایدار در
/// App_Data/benchmark_history.json (بدون هیچ تماس با دیتابیس عملیاتی).
/// </summary>
public sealed class BenchmarkRunStore
{
    private const int HistoryCap = 50;
    private readonly ConcurrentDictionary<Guid, BenchmarkRun> _runs = new();
    private readonly string _historyPath;
    private readonly object _persistLock = new();
    private readonly ILogger<BenchmarkRunStore> _logger;

    public BenchmarkRunStore(IHostEnvironment env, ILogger<BenchmarkRunStore> logger)
    {
        _logger = logger;
        _historyPath = Path.Combine(env.ContentRootPath, "App_Data", "benchmark_history.json");
        LoadHistory();
    }

    private void LoadHistory()
    {
        try
        {
            if (!File.Exists(_historyPath)) return;
            var json = File.ReadAllText(_historyPath);
            var loaded = JsonSerializer.Deserialize<List<BenchmarkRun>>(json);
            if (loaded is null) return;
            foreach (var run in loaded)
                _runs[run.Id] = run;
            _logger.LogInformation("Benchmark history loaded: {Count} runs", loaded.Count);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "بارگذاری تاریخچهٔ بنچمارک ناموفق بود");
        }
    }

    public void Add(BenchmarkRun run) => _runs[run.Id] = run;

    public BenchmarkRun? Get(Guid id) => _runs.GetValueOrDefault(id);

    /// <summary>اجراهای بارگذاری‌شده/تکمیل‌شده، تازه‌ترین اول.</summary>
    public IReadOnlyList<BenchmarkRun> List() =>
        _runs.Values.OrderByDescending(r => r.StartedAtUtc).ToList();

    public void MarkFinished(BenchmarkRun run)
    {
        run.FinishedAtUtc ??= DateTime.UtcNow;
        Persist();
    }

    private void Persist()
    {
        lock (_persistLock)
        {
            try
            {
                var dir = Path.GetDirectoryName(_historyPath);
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                var completed = List()
                    .Where(r => r.Status is "Completed" or "Stopped" or "Failed")
                    .Take(HistoryCap)
                    .ToList();
                var json = JsonSerializer.Serialize(completed, new JsonSerializerOptions
                {
                    WriteIndented = true,
                    Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
                });
                File.WriteAllText(_historyPath, json);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ذخیرهٔ تاریخچهٔ بنچمارک ناموفق بود");
            }
        }
    }
}