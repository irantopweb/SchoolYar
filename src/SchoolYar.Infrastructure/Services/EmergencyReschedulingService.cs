using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Data;
using SchoolYar.TimetableEngine;
using SchoolYar.TimetableEngine.Model;

namespace SchoolYar.Infrastructure.Services;

/// <summary>درخواست اجرای job بازبرنامه‌ریزی اضطراری.</summary>
public sealed record RescheduleJobRequest(Guid RunId, Guid SchoolId, Guid AcademicYearId);

/// <summary>
/// صف jobهای بازبرنامه‌ریزی اضطراری (singleton) — هم‌راستا با <see cref="TimetableJobQueue"/>.
/// worker تکی هر دو صف را مصرف می‌کند (اولویت: اضطراری) تا CPU اشباع نشود.
/// </summary>
public sealed class EmergencyRescheduleQueue
{
    private readonly System.Threading.Channels.Channel<RescheduleJobRequest> _channel =
        System.Threading.Channels.Channel.CreateUnbounded<RescheduleJobRequest>(
            new System.Threading.Channels.UnboundedChannelOptions { SingleReader = true });

    public ValueTask EnqueueAsync(RescheduleJobRequest request, CancellationToken ct = default)
        => _channel.Writer.WriteAsync(request, ct);

    /// <summary>خواندن غیرمسدودکننده (for worker multiplexing).</summary>
    public bool TryRead(out RescheduleJobRequest request) => _channel.Reader.TryRead(out request);

    public IAsyncEnumerable<RescheduleJobRequest> ReadAllAsync(CancellationToken ct)
        => _channel.Reader.ReadAllAsync(ct);
}

/// <summary>خلاصهٔ دامنهٔ اثر یک رخدادهَا (Phase 2 — بخش ۳) — در ImpactSummaryJson ذخیره می‌شود.</summary>
public sealed class ImpactSummary
{
    public List<ImpactClassroom> AffectedClassrooms { get; set; } = [];
    public List<ImpactTeacher> AffectedTeachers { get; set; } = [];
    /// <summary>دانش‌آموزان متأثر به‌صورت یکتا.</summary>
    public int AffectedStudentCount { get; set; }
    /// <summary>زنگ‌های مختل‌شده در برنامهٔ پایه.</summary>
    public int DisturbedSlotCount { get; set; }
    /// <summary>منابعی که از دسترس خارج شده‌اند (نام فارسی).</summary>
    public List<string> UnavailableResources { get; set; } = [];
    /// <summary>گزینه‌های جایگزینی به تفکیک معلم غایب (Phase 2 — بخش ۴).</summary>
    public List<ReplacementOption> ReplacementOptions { get; set; } = [];
    /// <summary>زنگ‌هایی که قفل می‌مانند (بدون ارتباط با رخداد).</summary>
    public int LockedSlotCount { get; set; }
    /// <summary>زنگ‌هایی که آزادند (بازبرنامه‌ریزی می‌شوند).</summary>
    public int FreeSlotCount { get; set; }
}

public sealed class ImpactClassroom
{
    public required Guid Id { get; set; }
    public required string Name { get; set; }
}

public sealed class ImpactTeacher
{
    public required Guid Id { get; set; }
    public required string Name { get; set; }
    public required string ReasonFa { get; set; }
}

public sealed class ReplacementOption
{
    public required Guid AbsentTeacherId { get; set; }
    public required string AbsentTeacherName { get; set; }
    public List<ReplacementSuggestion> Suggestions { get; set; } = [];
}

/// <summary>
/// Orchestrator زیرسیستم بازبرنامه‌ریزی اضطراری (Phase 2 — بخش‌های ۲، ۳، ۵ و ۸):
/// ثبت رخداد → تحلیل دامنهٔ اثر → بازبرنامه‌ریزی جزئی فقط از اجزای متأثر
/// (قفل‌کردن اجزای بی‌ارتباط) → سه سناریوی جایگزین → تأیید مدیر → انتشار موقت
/// با تاریخ اعتبار → بازگشت خودکار به برنامهٔ پایه. برنامهٔ پایه هرگز
/// بازنویسی نمی‌شود؛ تداخل تغییرات هم‌زمان با RowVersion و «اجرای فعال یگانه» مهار می‌گردد.
/// </summary>
public class EmergencyReschedulingService(
    SchoolYarDbContext db,
    EmergencyRescheduleQueue queue,
    TimetableJobStore store,
    TimetablePlanningService planning,
    IMessageService messageService,
    IAuditService auditService,
    ILogger<EmergencyReschedulingService> logger)
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping, // فارسی خوانا در JSON
    };

    // ===================== ثبت رخداد (بخش ۲) =====================

    /// <summary>ثبت رخداد جدید (غیبت معلم، تعطیلی کلاس/فضا/روز، مراسم، امتحان...).</summary>
    public async Task<SchoolEvent> CreateEventAsync(
        Guid schoolId, Guid academicYearId, SchoolEventType type,
        DateTime startAt, DateTime? endAt, string reasonFa, string scopeJson,
        SchoolEventPriority priority, Guid? reportedByUserId, string? notesFa, CancellationToken ct = default)
    {
        var evt = new SchoolEvent
        {
            SchoolId = schoolId,
            AcademicYearId = academicYearId,
            Type = type,
            StartAt = DateTime.SpecifyKind(startAt, DateTimeKind.Utc),
            EndAt = endAt is null ? null : DateTime.SpecifyKind(endAt.Value, DateTimeKind.Utc),
            ReasonFa = reasonFa,
            ScopeJson = string.IsNullOrWhiteSpace(scopeJson) ? "{}" : scopeJson,
            ReportedByUserId = reportedByUserId,
            Status = SchoolEventStatus.Open,
            Priority = priority,
            NotesFa = notesFa,
        };
        db.SchoolEvents.Add(evt);
        await db.SaveChangesAsync(ct);
        await auditService.LogAsync(nameof(SchoolEvent), evt.Id.ToString(), AuditAction.Create,
            summaryFa: $"رخداد «{EventFaLabel(type)}» ثبت شد.", schoolId: schoolId);
        return evt;
    }

    /// <summary>لغو رخداد (بدون بازبرنامه‌ریزی).</summary>
    public async Task<bool> CancelEventAsync(Guid eventId, Guid schoolId)
    {
        var evt = await db.SchoolEvents.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.Id == eventId && e.SchoolId == schoolId && !e.IsDeleted);
        if (evt is null || evt.Status is SchoolEventStatus.Resolved or SchoolEventStatus.Expired) return false;
        evt.Status = SchoolEventStatus.Cancelled;
        await db.SaveChangesAsync();
        await auditService.LogAsync(nameof(SchoolEvent), eventId.ToString(), AuditAction.Update,
            summaryFa: $"رخداد «{EventFaLabel(evt.Type)}» لغو شد.", schoolId: schoolId);
        return true;
    }

    /// <summary>نام فارسی نوع رخداد.</summary>
    public static string EventFaLabel(SchoolEventType type) => type switch
    {
        SchoolEventType.TeacherAbsence => "غیبت معلم",
        SchoolEventType.TeacherLate => "تأخیر معلم",
        SchoolEventType.TeacherEarlyLeave => "خروج زودهنگام معلم",
        SchoolEventType.ClassCancellation => "تعطیلی کلاس",
        SchoolEventType.EquipmentFailure => "خرابی تجهیزات",
        SchoolEventType.LabClosure => "تعطیلی آزمایشگاه/فضای تخصصی",
        SchoolEventType.PartialSchoolClosure => "تعطیلی بخشی از مدرسه",
        SchoolEventType.DayClosure => "تعطیلی روز آموزشی",
        SchoolEventType.Ceremony => "برگزاری مراسم",
        SchoolEventType.ExamEvent => "برگزاری امتحان",
        SchoolEventType.TemporaryCapacityChange => "تغییر موقت ظرفیت منابع",
        _ => type.ToString(),
    };

    // ===================== دامنهٔ رخداد =====================

    private sealed class EventScope
    {
        public List<Guid> StaffIds { get; } = [];
        public List<Guid> ClassroomIds { get; } = [];
        public string? SpaceType { get; set; }
        public List<int> DaysOfWeek { get; } = [];
        public int? PeriodFrom { get; set; }
        public int? PeriodTo { get; set; }
    }

    /// <summary>روزهای تحت تأثیر رخداد از بازهٔ تاریخ‌ها (مطابق قرارداد روز موتور: شنبه=0 … جمعه=6).</summary>
    private static int ToEngineDay(DayOfWeek d) => ((int)d + 1) % 7;

    private static EventScope ParseScope(SchoolEvent evt)
    {
        var scope = new EventScope();
        try
        {
            using var doc = JsonDocument.Parse(evt.ScopeJson);
            var root = doc.RootElement;
            if (root.TryGetProperty("staffIds", out var staff) && staff.ValueKind == JsonValueKind.Array)
                foreach (var el in staff.EnumerateArray())
                    if (el.ValueKind == JsonValueKind.String && Guid.TryParse(el.GetString(), out var g)) scope.StaffIds.Add(g);
            if (root.TryGetProperty("classroomIds", out var cls) && cls.ValueKind == JsonValueKind.Array)
                foreach (var el in cls.EnumerateArray())
                    if (el.ValueKind == JsonValueKind.String && Guid.TryParse(el.GetString(), out var g)) scope.ClassroomIds.Add(g);
            if (root.TryGetProperty("spaceType", out var st) && st.ValueKind == JsonValueKind.String)
                scope.SpaceType = st.GetString();
            if (root.TryGetProperty("periodFrom", out var pf) && pf.TryGetInt32(out var pfv)) scope.PeriodFrom = pfv;
            if (root.TryGetProperty("periodTo", out var pt) && pt.TryGetInt32(out var ptv)) scope.PeriodTo = ptv;
        }
        catch (JsonException) { /* ScopeJson خراب: دامنهٔ خالی */ }

        var endDate = (evt.EndAt ?? evt.StartAt).Date;
        for (var d = evt.StartAt.Date; d <= endDate; d = d.AddDays(1))
        {
            int engineDay = ToEngineDay(d.DayOfWeek);
            if (engineDay == 6) continue; // جمعه تعطیل است
            if (!scope.DaysOfWeek.Contains(engineDay)) scope.DaysOfWeek.Add(engineDay);
        }
        return scope;
    }

    /// <summary>بازهٔ زنگ‌های تحت تأثیر یک رخداد (پیش‌فرض: همهٔ زنگ‌های روز).</summary>
    private static (int From, int To) PeriodRange(EventScope scope) =>
        (scope.PeriodFrom ?? 1, scope.PeriodTo ?? TimetableConstants.MaxPeriodsPerDay);

    // ===================== صف و اجرای بازبرنامه‌ریزی (بخش ۲ و ۳) =====================

    /// <summary>
    /// ثبت اجرای بازبرنامه‌ریزی: تحلیل دامنهٔ اثر رخدادها، ایجاد run در وضعیت
    /// «در صف» و ارسال به worker. گارد «اجرای فعال یگانه» از تداخل تغییرات
    /// هم‌زمان ناسازگار جلوگیری می‌کند (بخش ۸).
    /// </summary>
    public async Task<(Guid RunId, string? ErrorFa)> CreateRunAsync(
        Guid schoolId, Guid academicYearId, IReadOnlyList<Guid> eventIds,
        Guid? userId, CancellationToken ct = default)
    {
        await ProcessExpiredRunsAsync(ct); // ابتدا بازگشت خودکار اجرای‌های منقضی

        bool hasActive = await db.RescheduleRuns.IgnoreQueryFilters().AnyAsync(r =>
            r.SchoolId == schoolId && !r.IsDeleted &&
            (r.Status == RescheduleRunStatus.Queued || r.Status == RescheduleRunStatus.Solving
                || r.Status == RescheduleRunStatus.Published), ct);
        if (hasActive)
            return (Guid.Empty, "یک اجرای بازبرنامه‌ریزی فعال برای این مدرسه وجود دارد؛ ابتدا نتیجه را منتشر کنید یا به برنامهٔ پایه بازگردید. (جلوگیری از تداخل تغییرات هم‌زمان ناسازگار.)");

        var basePlan = await db.TimetablePlans.IgnoreQueryFilters()
            .Where(p => p.SchoolId == schoolId && p.AcademicYearId == academicYearId &&
                        p.Status == TimetablePlanStatus.Published && !p.IsDeleted)
            .OrderByDescending(p => p.PublishedAt).FirstOrDefaultAsync(ct);
        if (basePlan is null)
            return (Guid.Empty, "هیچ برنامهٔ پایهٔ منتشرشده‌ای برای این سال تحصیلی وجود ندارد؛ ابتدا برنامهٔ هوشمند را منتشر کنید.");

        var events = await db.SchoolEvents.IgnoreQueryFilters()
            .Where(e => eventIds.Contains(e.Id) && e.SchoolId == schoolId && !e.IsDeleted
                && e.Status != SchoolEventStatus.Cancelled)
            .ToListAsync(ct);
        if (events.Count == 0)
            return (Guid.Empty, "رخداد معتبری برای بازبرنامه‌ریزی یافت نشد.");

        // تحلیل دامنهٔ اثر (بخش ۳) — پیش از enqueue تا در UI فوراً نمایش داده شود
        var impact = await AnalyzeImpactAsync(schoolId, academicYearId, events, ct);
        if (impact.FreeSlotCount == 0)
            return (Guid.Empty,
                "رخداد(های) انتخاب‌شده هیچ زنگی از برنامهٔ پایه آزاد نمی‌کنند؛ دامنهٔ اثر رخداد خالی است " +
                "(معلمان/کلاس‌های رخداد را بررسی یا رخداد را اصلاح کنید). اجرای بازبرنامه‌ریزی بی‌اثر آغاز نشد.");

        var run = new RescheduleRun
        {
            SchoolId = schoolId,
            AcademicYearId = academicYearId,
            BasePlanId = basePlan.Id,
            TriggerEventIdsJson = JsonSerializer.Serialize(events.Select(e => e.Id), JsonOptions),
            ImpactSummaryJson = JsonSerializer.Serialize(impact, JsonOptions),
            Status = RescheduleRunStatus.Queued,
        };
        db.RescheduleRuns.Add(run);
        await db.SaveChangesAsync(ct);
        foreach (var evt in events)
        {
            evt.Status = SchoolEventStatus.InReschedule;
            evt.ResolvedByRunId = run.Id;
        }
        await db.SaveChangesAsync(ct);
        await auditService.LogAsync(nameof(RescheduleRun), run.Id.ToString(), AuditAction.Create,
            summaryFa: $"اجرای بازبرنامه‌ریزی اضطراری با {events.Count} رخداد ثبت شد.", schoolId: schoolId);

        store.Register(run.Id, schoolId);
        await queue.EnqueueAsync(new RescheduleJobRequest(run.Id, schoolId, academicYearId), ct);
        return (run.Id, null);
    }

    /// <summary>لغو یک اجرای در صف/در حال حل.</summary>
    public async Task<bool> CancelRunAsync(Guid runId, Guid schoolId)
    {
        store.Cancel(runId);
        var run = await db.RescheduleRuns.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == runId && r.SchoolId == schoolId && !r.IsDeleted);
        if (run is null || run.Status is not (RescheduleRunStatus.Queued or RescheduleRunStatus.Solving))
            return false;
        run.Status = RescheduleRunStatus.Cancelled;
        run.FailureReasonFa = "به درخواست کاربر لغو شد.";
        await db.SaveChangesAsync();
        return true;
    }

    // ===================== نتیجهٔ سناریو =====================

    /// <summary>نتیجهٔ یک سناریوی بازبرنامه‌ریزی (در ScenariosJson ذخیره می‌شود).</summary>
    public sealed class ScenarioResult
    {
        public required string NameFa { get; set; }
        /// <summary>KPIهای مشترک (مبنای مقایسهٔ سناریوها — نه امتیاز تابع هدف).</summary>
        public required PlanKpis Kpis { get; set; }
        /// <summary>زنگ‌های بدون پوشش (هرگز پنهان نمی‌شوند).</summary>
        public List<UncoveredPair> Uncovered { get; set; } = [];
        public double Objective { get; set; }
        public long AuditDiff { get; set; }
        public bool AuditWithinTolerance { get; set; }
        /// <summary>تعداد نقض‌های اعتبارسنج مستقل (باید صفر باشد تا سناریو قابل انتشار باشد).</summary>
        public int ValidationViolations { get; set; }
        public List<string> ValidationMessages { get; set; } = [];
        public List<string> SolverNotes { get; set; } = [];
        public bool HasValidSolution { get; set; }
    }

    // ===================== حلقهٔ worker (بخش ۲ و ۵) =====================

    /// <summary>
    /// اجرای job بازبرنامه‌ریزی: ساخت مسئلهٔ اضطراری (قفل اجزای بی‌ارتباط،
    /// مسدودسازی تعطیلی‌ها، عدم‌دسترسی معلمان غایب، حذف روز تعطیل)، تولید
    /// سه سناریو، محاسبهٔ KPI مشترک + ممیزی مستقل + اعتبارسنجی، و ذخیرهٔ
    /// ردیف‌های هر سناریو. زنگ‌های بدون پوشش صریحاً گزارش می‌شوند.
    /// </summary>
    public async Task RunJobAsync(RescheduleJobRequest request, CancellationToken ct)
    {
        var runId = request.RunId;
        try
        {
            store.Update(runId, "ساخت مسئلهٔ اضطراری از پایگاه‌داده…", 1);
            var (problem, baseSlots, impact) =
                await BuildEmergencyProblemAsync(request.RunId, request.SchoolId, request.AcademicYearId, ct);

            var run = await db.RescheduleRuns.IgnoreQueryFilters()
                .FirstAsync(r => r.Id == runId && r.SchoolId == request.SchoolId, ct);
            run.Status = RescheduleRunStatus.Solving;
            run.ImpactSummaryJson = JsonSerializer.Serialize(impact, JsonOptions);
            await db.SaveChangesAsync(ct);

            store.Update(runId, "حل سه سناریوی جایگزین (A/B/C)…", 2);
            var scenarios = CpsatTimetableSolver.GenerateEmergencyScenarios(problem, ct);
            var results = new List<ScenarioResult>();
            var anyValid = false;

            foreach (var (scenarioFa, solution, scenarioWeights) in scenarios)
            {
                ct.ThrowIfCancellationRequested();
                store.Update(runId, $"اعتبارسنجی مستقل و ذخیرهٔ سناریوی «{scenarioFa}»…", 3);

                var kpis = PlanKpisCalculator.Compute(problem, solution, basePlan: baseSlots);
                // ممیزی با همان وزن‌های حل‌شدهٔ سناریو (نه وزن‌های مسئله) — در غیر اینصورت
                // بازمحاسبهٔ مستقل با پروفایل اضطراری هم‌خوان نیست و «ممیزی تابع هدف»
                // در UI به‌درستی ✗ گزارش می‌شد (واگرایی وزن، با AUDITDIAG ریشه‌یابی شد).
                var audit = ObjectiveAuditor.Audit(problem with { Weights = scenarioWeights }, solution);
                var violations = solution.HasSolution
                    ? IndependentValidator.Validate(problem, solution, allowUncovered: true)
                    : [new Violation { Code = "NO-SOLUTION", MessageFa = "سناریو جوابی ندارد.", Details = solution.Status.ToString() }];
                bool valid = solution.HasSolution && violations.Count == 0;
                if (valid) anyValid = true;

                await PersistScenarioEntriesAsync(run, scenarioFa, solution, baseSlots, ct);

                results.Add(new ScenarioResult
                {
                    NameFa = scenarioFa,
                    Kpis = kpis,
                    Uncovered = [.. solution.UncoveredPairs],
                    Objective = solution.ObjectiveValue,
                    AuditDiff = audit.Difference,
                    AuditWithinTolerance = audit.WithinTolerance,
                    ValidationViolations = violations.Count,
                    ValidationMessages = [.. violations.Select(v => $"{v.Code}: {v.MessageFa}")],
                    SolverNotes = [.. solution.SolverNotes],
                    HasValidSolution = valid,
                });
            }

            run.ScenariosJson = JsonSerializer.Serialize(results, JsonOptions);
            if (anyValid)
            {
                run.Status = RescheduleRunStatus.Completed;
                run.FailureReasonFa = null;
            }
            else
            {
                run.Status = RescheduleRunStatus.Failed;
                run.FailureReasonFa = "هیچ سناریویی جواب معتبر نداشت؛ محدودیت‌های سناریوها و زنگ‌های بدون پوشش را بررسی کنید.";
            }
            await db.SaveChangesAsync(ct);

            store.Update(runId, anyValid
                ? "تکمیل شد — سناریوها آمادهٔ مقایسه و تأیید مدیر است."
                : "تولید ناموفق بود؛ دلایل در جزئیات run ثبت شد.", 4);
            store.Complete(runId);
        }
        catch (OperationCanceledException)
        {
            await MarkRunFailedAsync(runId, "اجرای بازبرنامه‌ریزی لغو یا قطع شد.", ct);
            store.Complete(runId, "لغو شد");
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "خطای غیرمنتظره در job بازبرنامه‌ریزی اضطراری (run {RunId}).", runId);
            await MarkRunFailedAsync(runId, "خطای غیرمنتظره در اجرا؛ جزئیات در پنل خطاها ثبت شد.", ct);
            store.Complete(runId, "خطا در اجرا");
        }
        finally
        {
            store.DisposeCancellation(runId);
        }
    }

    /// <summary>ذخیرهٔ ردیف‌های یک سناریو با دسته‌بندی نوع تغییر نسبت به برنامهٔ پایه.</summary>
    private async Task PersistScenarioEntriesAsync(
        RescheduleRun run, string scenarioFa, TimetableSolution solution,
        IReadOnlyList<PreviousSlot> baseSlots, CancellationToken ct)
    {
        var old = db.RescheduleRunEntries.IgnoreQueryFilters()
            .Where(e => e.RunId == run.Id && e.ScenarioFa == scenarioFa && !e.IsDeleted);
        db.RescheduleRunEntries.RemoveRange(old);

        // ایندکس‌های برنامهٔ پایه برای دسته‌بندی تغییر
        var baseExact = baseSlots
            .Select(p => (p.ClassroomId, p.SubjectId, p.TeacherId ?? Guid.Empty, p.DayOfWeek, p.PeriodIndex)).ToHashSet();
        var baseCells = baseSlots
            .Select(p => (p.ClassroomId, p.SubjectId, p.DayOfWeek, p.PeriodIndex)).ToHashSet();
        var basePairs = baseSlots
            .Select(p => (p.ClassroomId, p.SubjectId)).ToHashSet();

        foreach (var s in solution.Slots)
        {
            RescheduleChangeType change;
            if (baseExact.Contains((s.ClassroomId, s.SubjectId, s.TeacherId, s.DayOfWeek, s.PeriodIndex)))
                change = RescheduleChangeType.Unchanged;
            else if (baseCells.Contains((s.ClassroomId, s.SubjectId, s.DayOfWeek, s.PeriodIndex)))
                change = RescheduleChangeType.TeacherReplaced;
            else if (basePairs.Contains((s.ClassroomId, s.SubjectId)))
                change = RescheduleChangeType.Moved;
            else
                change = RescheduleChangeType.Added;

            db.RescheduleRunEntries.Add(new RescheduleRunEntry
            {
                SchoolId = run.SchoolId,
                RunId = run.Id,
                ScenarioFa = scenarioFa,
                ClassroomId = s.ClassroomId,
                SubjectId = s.SubjectId,
                TeacherStaffId = s.TeacherId == Guid.Empty ? null : s.TeacherId,
                DayOfWeek = s.DayOfWeek,
                PeriodIndex = s.PeriodIndex,
                ChangeType = change,
            });
        }
        await db.SaveChangesAsync(ct);
    }

    private async Task MarkRunFailedAsync(Guid runId, string reasonFa, CancellationToken ct)
    {
        try
        {
            var run = await db.RescheduleRuns.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.Id == runId &&
                    (r.Status == RescheduleRunStatus.Queued || r.Status == RescheduleRunStatus.Solving), ct);
            if (run is null) return;
            run.Status = RescheduleRunStatus.Failed;
            run.FailureReasonFa = reasonFa;
            await db.SaveChangesAsync(ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "ثبت وضعیت شکست برای run {RunId} ناموفق بود.", runId);
        }
    }

    // ===================== تحلیل دامنهٔ اثر (بخش ۳) =====================

    /// <summary>نتیجهٔ تحلیل رخداهَا: خلاصهٔ اثر + نگاشت‌های لازم برای ساخت مسئلهٔ اضطراری.</summary>
    private sealed class EventAnalysis
    {
        public required ImpactSummary Impact { get; set; }
        public HashSet<(int Day, int Period)> AffectedCells { get; } = [];
        public HashSet<Guid> AffectedClassroomIds { get; } = [];
        public HashSet<Guid> AbsentTeacherIds { get; } = [];
        public HashSet<Guid> BlockedSubjectIds { get; } = [];
        public HashSet<int> ClosedDays { get; } = [];
        public Dictionary<Guid, HashSet<(int Day, int Period)>> TeacherUnavail { get; } = [];
        public List<BlockedSlot> BlockedSlots { get; } = [];
    }

    /// <summary>تحلیل رخداهَا: زنگ‌های مختل، کلاس‌ها/معلمان متأثر، منابع خارج از دسترس و اسلات‌های مسدود.</summary>
    private async Task<EventAnalysis> AnalyzeEventsAsync(
        Guid schoolId, Guid academicYearId, IReadOnlyList<SchoolEvent> events,
        IReadOnlyList<PreviousSlot> baseSlots, CancellationToken ct)
    {
        var impact = new ImpactSummary();
        var analysis = new EventAnalysis { Impact = impact };

        var classrooms = await db.Classrooms.IgnoreQueryFilters()
            .Where(c => c.SchoolId == schoolId && c.AcademicYearId == academicYearId && c.IsActive && !c.IsDeleted)
            .Select(c => new { c.Id, c.Name })
            .ToListAsync(ct);
        var studentCounts = await db.Students.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && s.Status == StudentStatus.Active && !s.IsDeleted && s.ClassroomId != null)
            .GroupBy(s => s.ClassroomId!.Value)
            .Select(g => new { Id = g.Key, Count = g.Count() })
            .ToListAsync(ct);
        var teachers = await db.StaffMembers.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && s.IsActive && !s.IsDeleted && s.Position == StaffPosition.Teacher)
            .Select(s => new { s.Id, s.FirstName, s.LastName, s.MaxTeachingPeriods })
            .ToListAsync(ct);
        var subjects = await db.Subjects.IgnoreQueryFilters()
            .Where(s => s.SchoolId == schoolId && s.IsActive && !s.IsDeleted)
            .Select(s => new { s.Id, s.Name, s.RequiredSpaceType })
            .ToListAsync(ct);
        var teacherNames = teachers.ToDictionary(t => t.Id, t => t.FirstName + " " + t.LastName);

        foreach (var evt in events)
        {
            var scope = ParseScope(evt);
            var (pFrom, pTo) = PeriodRange(scope);
            var cells = scope.DaysOfWeek
                .SelectMany(d => Enumerable.Range(pFrom, Math.Max(0, pTo - pFrom + 1)).Select(p => (Day: d, Period: p)))
                .ToList();

            switch (evt.Type)
            {
                case SchoolEventType.TeacherAbsence:
                case SchoolEventType.TeacherLate:
                case SchoolEventType.TeacherEarlyLeave:
                {
                    foreach (var staffId in scope.StaffIds)
                    {
                        if (!teacherNames.ContainsKey(staffId)) continue;
                        analysis.AbsentTeacherIds.Add(staffId);
                        impact.AffectedTeachers.Add(new ImpactTeacher
                        {
                            Id = staffId,
                            Name = teacherNames[staffId],
                            ReasonFa = $"{EventFaLabel(evt.Type)} — {evt.ReasonFa}",
                        });
                        foreach (var (Day, Period) in cells) analysis.AffectedCells.Add((Day, Period));
                        if (!analysis.TeacherUnavail.TryGetValue(staffId, out var set))
                            analysis.TeacherUnavail[staffId] = set = [];
                        foreach (var (Day, Period) in cells) set.Add((Day, Period));
                        foreach (var slot in baseSlots)
                            if (slot.TeacherId == staffId && analysis.AffectedCells.Contains((slot.DayOfWeek, slot.PeriodIndex)))
                                analysis.AffectedClassroomIds.Add(slot.ClassroomId);
                        impact.UnavailableResources.Add($"{teacherNames[staffId]} ({EventFaLabel(evt.Type)})");
                    }
                    break;
                }
                case SchoolEventType.ClassCancellation:
                {
                    foreach (var classId in scope.ClassroomIds)
                    {
                        analysis.AffectedClassroomIds.Add(classId);
                        foreach (var (Day, Period) in cells) analysis.AffectedCells.Add((Day, Period));
                        analysis.BlockedSlots.AddRange(cells.Select(c => new BlockedSlot
                        {
                            DayOfWeek = c.Day, PeriodIndex = c.Period, ClassroomId = classId,
                            ReasonFa = $"تعطیلی کلاس — {evt.ReasonFa}",
                        }));
                        var cn = classrooms.FirstOrDefault(c => c.Id == classId)?.Name ?? classId.ToString("N")[..8];
                        impact.UnavailableResources.Add($"کلاس {cn}");
                    }
                    break;
                }
                case SchoolEventType.LabClosure:
                case SchoolEventType.EquipmentFailure:
                {
                    var spaceType = Enum.TryParse<SpaceType>(scope.SpaceType, out var st) ? st : SpaceType.Lab;
                    var affectedSubjectIds = subjects
                        .Where(s => s.RequiredSpaceType == spaceType).Select(s => s.Id).ToList();
                    foreach (var sid in affectedSubjectIds) analysis.BlockedSubjectIds.Add(sid);
                    foreach (var (Day, Period) in cells) analysis.AffectedCells.Add((Day, Period));
                    foreach (var sid in affectedSubjectIds)
                        analysis.BlockedSlots.AddRange(cells.Select(c => new BlockedSlot
                        {
                            DayOfWeek = c.Day, PeriodIndex = c.Period, SubjectId = sid,
                            ReasonFa = $"{EventFaLabel(evt.Type)} — {evt.ReasonFa}",
                        }));
                    foreach (var slot in baseSlots)
                        if (analysis.BlockedSubjectIds.Contains(slot.SubjectId) &&
                            analysis.AffectedCells.Contains((slot.DayOfWeek, slot.PeriodIndex)))
                            analysis.AffectedClassroomIds.Add(slot.ClassroomId);
                    impact.UnavailableResources.Add($"فضای {spaceType} ({EventFaLabel(evt.Type)})");
                    break;
                }
                case SchoolEventType.PartialSchoolClosure:
                case SchoolEventType.Ceremony:
                case SchoolEventType.ExamEvent:
                {
                    var targets = scope.ClassroomIds.Count > 0
                        ? scope.ClassroomIds : classrooms.Select(c => c.Id).ToList();
                    foreach (var classId in targets) analysis.AffectedClassroomIds.Add(classId);
                    foreach (var (Day, Period) in cells) analysis.AffectedCells.Add((Day, Period));
                    foreach (var classId in targets)
                        analysis.BlockedSlots.AddRange(cells.Select(c => new BlockedSlot
                        {
                            DayOfWeek = c.Day, PeriodIndex = c.Period, ClassroomId = classId,
                            ReasonFa = $"{EventFaLabel(evt.Type)} — {evt.ReasonFa}",
                        }));
                    break;
                }
                case SchoolEventType.DayClosure:
                {
                    foreach (var d in scope.DaysOfWeek) analysis.ClosedDays.Add(d);
                    foreach (var (Day, Period) in cells) analysis.AffectedCells.Add((Day, Period));
                    foreach (var c in classrooms) analysis.AffectedClassroomIds.Add(c.Id);
                    analysis.BlockedSlots.AddRange(cells.Select(c => new BlockedSlot
                    {
                        DayOfWeek = c.Day, PeriodIndex = c.Period,
                        ReasonFa = $"تعطیلی روز آموزشی — {evt.ReasonFa}",
                    }));
                    break;
                }
                case SchoolEventType.TemporaryCapacityChange:
                    // v1: صرفاً اطلاع‌رسانی — اعمال ظرفیت جایگزین در موتور، فاز بعد
                    impact.UnavailableResources.Add($"تغییر موقت ظرفیت — {evt.ReasonFa}");
                    break;
            }
        }

        // ---------- جمع‌بندی دامنهٔ اثر ----------
        impact.DisturbedSlotCount = baseSlots.Count(s =>
            analysis.AffectedCells.Contains((s.DayOfWeek, s.PeriodIndex)) &&
            (analysis.AffectedClassroomIds.Contains(s.ClassroomId) ||
             (s.TeacherId is Guid tid && analysis.AbsentTeacherIds.Contains(tid)) ||
             analysis.BlockedSubjectIds.Contains(s.SubjectId)));
        impact.AffectedStudentCount = classrooms
            .Where(c => analysis.AffectedClassroomIds.Contains(c.Id))
            .Sum(c => studentCounts.FirstOrDefault(sc => sc.Id == c.Id)?.Count ?? 0);
        impact.AffectedClassrooms = classrooms
            .Where(c => analysis.AffectedClassroomIds.Contains(c.Id))
            .Select(c => new ImpactClassroom { Id = c.Id, Name = c.Name })
            .ToList();
        impact.LockedSlotCount = baseSlots.Count(s =>
            !analysis.AffectedCells.Contains((s.DayOfWeek, s.PeriodIndex)) &&
            !analysis.ClosedDays.Contains(s.DayOfWeek));
        impact.FreeSlotCount = baseSlots.Count - impact.LockedSlotCount;

        // ---------- گزینه‌های جایگزینی (بخش ۴) ----------
        if (analysis.AbsentTeacherIds.Count > 0)
        {
            var quals = await db.TeacherQualifications.IgnoreQueryFilters()
                .Where(q => q.SchoolId == schoolId && !q.IsDeleted)
                .Select(q => new { q.StaffMemberId, q.SubjectId }).ToListAsync(ct);
            var prefs = await db.TeacherPreferences.IgnoreQueryFilters()
                .Where(p => p.SchoolId == schoolId && !p.IsDeleted && p.Weight > 0)
                .Select(p => new { p.StaffMemberId, p.SubjectId, p.Weight }).ToListAsync(ct);
            var unavail = await db.TeacherAvailabilities.IgnoreQueryFilters()
                .Where(a => a.SchoolId == schoolId && !a.IsDeleted)
                .Select(a => new { a.StaffMemberId, a.DayOfWeek, a.PeriodIndex }).ToListAsync(ct);
            var prevSubs = await db.RescheduleRunEntries.IgnoreQueryFilters()
                .Where(e => e.SchoolId == schoolId && e.ChangeType == RescheduleChangeType.TeacherReplaced && !e.IsDeleted)
                .Select(e => e.TeacherStaffId).ToListAsync(ct);
            var teacherMax = teachers.ToDictionary(t => t.Id,
                t => t.MaxTeachingPeriods ?? TimetableConstants.DefaultMaxTeachingWeeklyPeriods);

            foreach (var absentId in analysis.AbsentTeacherIds)
            {
                var absentSubjects = baseSlots
                    .Where(s => s.TeacherId == absentId).Select(s => s.SubjectId).Distinct().ToHashSet();
                var candidates = teachers
                    .Where(t => t.Id != absentId)
                    .Select(t => new TeacherReplacementEngine.CandidateInput
                    {
                        TeacherId = t.Id,
                        TeacherName = teacherNames[t.Id],
                        // صلاحیت هارد: تنها معلمان واجد برای دروس مختل‌شده بررسی می‌شوند
                        IsQualified = quals.Any(q => q.StaffMemberId == t.Id && absentSubjects.Contains(q.SubjectId)),
                        IsAvailableAtAffectedSlots =
                            !analysis.AbsentTeacherIds.Contains(t.Id) &&
                            !unavail.Any(a => a.StaffMemberId == t.Id &&
                                analysis.AffectedCells.Contains((a.DayOfWeek, a.PeriodIndex))),
                        CurrentWeeklyLoad = baseSlots.Count(s => s.TeacherId == t.Id),
                        MaxWeeklyPeriods = teacherMax[t.Id],
                        FullTimeBaseline = Math.Min(TimetableConstants.DefaultFullTimeWeeklyPeriods, teacherMax[t.Id]),
                        PreviousSubstitutionsForClass = prevSubs.Count(id => id == t.Id),
                        TaughtThisClassBefore = baseSlots.Any(s =>
                            s.TeacherId == t.Id && analysis.AffectedClassroomIds.Contains(s.ClassroomId)),
                        SubjectPreferenceWeight = prefs
                            .Where(p => p.StaffMemberId == t.Id && absentSubjects.Contains(p.SubjectId))
                            .Select(p => p.Weight).DefaultIfEmpty(0).Max(),
                        TotalQualifications = quals.Count(q => q.StaffMemberId == t.Id),
                    }).ToList();
                var suggestions = TeacherReplacementEngine.Rank(candidates);
                if (suggestions.Count > 0)
                    impact.ReplacementOptions.Add(new ReplacementOption
                    {
                        AbsentTeacherId = absentId,
                        AbsentTeacherName = teacherNames[absentId],
                        Suggestions = [.. suggestions.Take(5)],
                    });
            }
        }

        return analysis;
    }

    /// <summary>تحلیل دامنهٔ اثر رخدادها بدون اجرای بازبرنامه‌ریزی (نمایش فوری در UI).</summary>
    public async Task<ImpactSummary> AnalyzeImpactAsync(
        Guid schoolId, Guid academicYearId, IReadOnlyList<SchoolEvent> events, CancellationToken ct = default)
    {
        var problem = await planning.BuildProblemAsync(schoolId, academicYearId, ct);
        var analysis = await AnalyzeEventsAsync(schoolId, academicYearId, events, [.. problem.PreviousPlan], ct);
        return analysis.Impact;
    }

    // ===================== ساخت مسئلهٔ اضطراری (بخش ۲ و ۳) =====================

    /// <summary>
    /// ساخت مسئلهٔ اضطراری: مسئلهٔ پایه + بازنویسی رخدادها — حذف روزهای
    /// تعطیل، عدم‌دسترسی معلمان غایب در بازهٔ رخداد، مسدودسازی تعطیلی
    /// کلاس/فضا/روز، قفل زنگ‌های بی‌ارتباط (بازبرنامه‌ریزی جزئی) و اجازهٔ
    /// زنگ بدون پوشش با گزارش صریح. در این حالت قید سخت زنگ خالی به جریمهٔ
    /// نرم با ضریب بالا تنزل می‌یابد: قفل‌کردن زنگ‌های منتشرشده (که ممکن
    /// است دارای شکاف باشند) به‌همراه قید سخت شکاف، مسئله را ناممکن
    /// می‌کرد؛ جریمهٔ نرم بی‌شکاف‌بودن را ترجیح می‌دهد اما امکان‌پذیری را نمی‌شکند.
    /// </summary>
    private async Task<(TimetableProblem Problem, List<PreviousSlot> BaseSlots, ImpactSummary Impact)>
        BuildEmergencyProblemAsync(Guid runId, Guid schoolId, Guid academicYearId, CancellationToken ct)
    {
        var problem = await planning.BuildProblemAsync(schoolId, academicYearId, ct);
        // Phase 2.1: سیاست مدرسه (سیاست زنگ خالی + وزن‌های جریمهٔ سیاست) اعمال شود —
        // پیش‌تر این فراخوانی جا افتاده بود و بازبرنامه‌ریزی اضطراری به‌خاطرش
        // بی‌سروصدا با سیاست پیش‌فرض Permissive (نه سیاست پیکربندی‌شدهٔ مدرسه) حل
        // می‌شد. NoIntermediateGaps همچنان عمداً در پایین به جریمهٔ نرم تنزل می‌یابد.
        problem = await planning.ApplyPolicyAsync(schoolId, problem, ct);
        List<PreviousSlot> baseSlots = [.. problem.PreviousPlan];

        var run = await db.RescheduleRuns.IgnoreQueryFilters()
            .FirstAsync(r => r.Id == runId && r.SchoolId == schoolId, ct);
        var eventIds = JsonSerializer.Deserialize<List<Guid>>(run.TriggerEventIdsJson, JsonOptions) ?? [];
        var events = await db.SchoolEvents.IgnoreQueryFilters()
            .Where(e => eventIds.Contains(e.Id) && e.SchoolId == schoolId && !e.IsDeleted
                && e.Status != SchoolEventStatus.Cancelled)
            .ToListAsync(ct);

        var analysis = await AnalyzeEventsAsync(schoolId, academicYearId, events, baseSlots, ct);

        var newDays = problem.SchoolDays.Where(d => !analysis.ClosedDays.Contains(d)).ToList();
        var newTeachers = problem.Teachers.Select(t =>
            analysis.TeacherUnavail.TryGetValue(t.Id, out var extra) && extra.Count > 0
                ? t with { UnavailableSlots = t.UnavailableSlots.Concat(extra).ToHashSet() }
                : t).ToList();
        var locked = baseSlots
            .Where(s => !analysis.AffectedCells.Contains((s.DayOfWeek, s.PeriodIndex))
                && !analysis.ClosedDays.Contains(s.DayOfWeek)
                && (s.TeacherId is null || !analysis.AbsentTeacherIds.Contains(s.TeacherId.Value)))
            .Select(s => new LockedSlot
            {
                ClassroomId = s.ClassroomId,
                SubjectId = s.SubjectId,
                DayOfWeek = s.DayOfWeek,
                PeriodIndex = s.PeriodIndex,
                TeacherId = s.TeacherId,
            }).ToList();

        // تنزل قید سخت شکاف به جریمهٔ نرم بالا (حفظ امکان‌پذیری در کنار قفل‌ها)
        var w = problem.Weights;
        var emergencyWeights = new SoftConstraintWeights
        {
            TeacherIdleGap = w.TeacherIdleGap,
            SameDaySubjectCluster = w.SameDaySubjectCluster,
            HeavySubjectCluster = w.HeavySubjectCluster,
            MorningPreferred = w.MorningPreferred,
            LastPeriodFatigue = w.LastPeriodFatigue,
            TeacherPreference = w.TeacherPreference,
            TeacherContinuity = w.TeacherContinuity,
            PreviousSlotRetention = w.PreviousSlotRetention,
            UncoveredSlotPenalty = w.UncoveredSlotPenalty,
            SoftGapPenalty = Math.Max(w.SoftGapPenalty, 50.0),
            DailyBalancePenalty = w.DailyBalancePenalty,
            SinglePeriodDayPenalty = w.SinglePeriodDayPenalty,
            OvertimePenalty = w.OvertimePenalty,
        };

        var emergency = problem with
        {
            SchoolDays = newDays,
            Teachers = newTeachers,
            LockedSlots = locked,
            BlockedSlots = analysis.BlockedSlots,
            AllowUncoveredSlots = true,
            IdlePolicy = problem.IdlePolicy with { NoIntermediateGaps = false },
            Weights = emergencyWeights,
        };
        return (emergency, baseSlots, analysis.Impact);
    }

    // ===================== تأیید، انتشار موقت و بازگشت (بخش ۸) =====================

    /// <summary>
    /// تأیید سناریوی منتخب و انتشار موقت برنامهٔ اضطراری با تاریخ اعتبار.
    /// گاردها: run باید Completed باشد؛ سناریو باید اعتبارسنجی مستقل تمیز
    /// داشته باشد (هیچ برنامه‌ای بدون تأیید Validator منتشر نمی‌شود)؛ زنگ‌های
    /// بدون پوشش فقط با اذعان صریح منتشر می‌شوند (برنامهٔ ناقص هرگز به‌عنوان
    /// برنامهٔ معتبر کامل منتشر نمی‌شود). برنامهٔ پایه هرگز بازنویسی نمی‌شود.
    /// </summary>
    public async Task<(bool Ok, string MessageFa)> PublishEmergencyAsync(
        Guid runId, Guid schoolId, string scenarioFa, DateTime validUntilUtc,
        bool acknowledgeUncovered, Guid? userId)
    {
        var run = await db.RescheduleRuns.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == runId && r.SchoolId == schoolId && !r.IsDeleted);
        if (run is null) return (false, "اجرای بازبرنامه‌ریزی یافت نشد.");
        if (run.Status != RescheduleRunStatus.Completed)
            return (false, "فقط اجرای «تکمیل‌شده» قابل انتشار است.");

        List<ScenarioResult> scenarios;
        try
        {
            scenarios = JsonSerializer.Deserialize<List<ScenarioResult>>(run.ScenariosJson ?? "[]", JsonOptions) ?? [];
        }
        catch (JsonException) { scenarios = []; }
        var scenario = scenarios.FirstOrDefault(s => s.NameFa == scenarioFa);
        if (scenario is null) return (false, "سناریوی انتخاب‌شده در نتایج این اجرا وجود ندارد.");
        if (!scenario.HasValidSolution || scenario.ValidationViolations > 0)
            return (false, "سناریوی انتخاب‌شده اعتبارسنجی مستقل را پاس نکرده؛ انتشار مجاز نیست.");
        if (scenario.Uncovered.Count > 0 && !acknowledgeUncovered)
            return (false, $"این سناریو {scenario.Uncovered.Sum(u => u.UncoveredCount)} زنگ بدون پوشش دارد؛ برای انتشار، اذعان صریح به پوشش ناقص لازم است (برنامهٔ ناقص هرگز به‌عنوان برنامهٔ معتبر کامل منتشر نمی‌شود).");

        var entries = await db.RescheduleRunEntries.IgnoreQueryFilters()
            .Where(e => e.RunId == runId && e.ScenarioFa == scenarioFa && !e.IsDeleted && !e.IsUncovered)
            .ToListAsync();
        if (entries.Count == 0) return (false, "سناریو هیچ زنگی ندارد؛ قابل انتشار نیست.");

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var classroomIds = entries.Select(e => e.ClassroomId).Distinct().ToList();
            var existing = await db.ScheduleSlots.IgnoreQueryFilters()
                .Where(s => s.SchoolId == schoolId && classroomIds.Contains(s.ClassroomId) && !s.IsDeleted)
                .ToListAsync();
            db.ScheduleSlots.RemoveRange(existing);
            foreach (var e in entries)
                db.ScheduleSlots.Add(new ScheduleSlot
                {
                    SchoolId = schoolId,
                    ClassroomId = e.ClassroomId,
                    SubjectId = e.SubjectId,
                    TeacherStaffId = e.TeacherStaffId,
                    DayOfWeek = e.DayOfWeek,
                    PeriodIndex = e.PeriodIndex,
                });

            run.Status = RescheduleRunStatus.Published;
            run.SelectedScenarioFa = scenarioFa;
            run.ApprovedByUserId = userId;
            run.ApprovedAt = DateTime.UtcNow;
            run.PublishedAt = DateTime.UtcNow;
            run.ValidFrom = DateTime.UtcNow;
            run.ValidUntil = DateTime.SpecifyKind(validUntilUtc, DateTimeKind.Utc);

            var eventIds = JsonSerializer.Deserialize<List<Guid>>(run.TriggerEventIdsJson, JsonOptions) ?? [];
            var events = await db.SchoolEvents.IgnoreQueryFilters()
                .Where(e => eventIds.Contains(e.Id) && e.SchoolId == schoolId && !e.IsDeleted).ToListAsync();
            foreach (var evt in events)
            {
                evt.Status = SchoolEventStatus.Resolved;
                evt.ResolvedAt = DateTime.UtcNow;
            }
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return (false, "تداخل هم‌زمانی: اطلاعات حین انتشار تغییر کرده است. صفحه را تازه‌سازی کنید.");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        await auditService.LogAsync(nameof(RescheduleRun), runId.ToString(), AuditAction.Update,
            summaryFa: $"برنامهٔ اضطراری سناریوی «{scenarioFa}» منتشر شد.", schoolId: schoolId);

        // اطلاع‌رسانی به آموزش‌دهندگان دارای زنگ در سناریو (dedupe به‌ازای هر گیرنده)
        var teacherIds = entries.Where(e => e.TeacherStaffId is not null)
            .Select(e => e.TeacherStaffId!.Value).Distinct().ToList();
        var recipientUserIds = await db.StaffMembers.IgnoreQueryFilters()
            .Where(s => teacherIds.Contains(s.Id) && s.UserId != null && !s.IsDeleted)
            .Select(s => s.UserId!.Value).Distinct().ToListAsync();
        foreach (var recipient in recipientUserIds)
            await messageService.SendAsync(schoolId, recipient,
                "برنامهٔ اضطراری منتشر شد",
                $"بازبرنامه‌ریزی اضطراری (سناریوی «{scenarioFa}») منتشر و در برنامهٔ هفتگی جایگزین شد. بازگشت خودکار پس از پایان اعتبار.",
                MessageType.System, linkUrl: "/Schedules",
                dedupeKey: $"emergency-publish-{runId:N}-{recipient:N}");
        return (true, $"برنامهٔ اضطراری منتشر شد؛ {entries.Count} زنگ جایگزین شد. بازگشت خودکار پس از {run.ValidUntil:yyyy/MM/dd}.");
    }

    /// <summary>بازگرداندن برنامهٔ پایه (Rollback دستی یا خودکار — بخش ۸).</summary>
    public async Task<(bool Ok, string MessageFa)> RestoreBaseAsync(
        Guid runId, Guid schoolId, bool automatic = false)
    {
        var run = await db.RescheduleRuns.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.Id == runId && r.SchoolId == schoolId && !r.IsDeleted);
        if (run is null) return (false, "اجرای بازبرنامه‌ریزی یافت نشد.");
        if (run.Status != RescheduleRunStatus.Published)
            return (false, "فقط اجرای «منتشرشده» قابل بازگشت است.");

        var baseEntries = await db.TimetablePlanEntries.IgnoreQueryFilters()
            .Where(e => e.PlanId == run.BasePlanId && !e.IsDeleted)
            .ToListAsync();
        if (baseEntries.Count == 0)
            return (false, "ردیف‌های برنامهٔ پایه یافت نشد؛ بازگشت ممکن نیست.");

        await using var tx = await db.Database.BeginTransactionAsync();
        try
        {
            var classroomIds = baseEntries.Select(e => e.ClassroomId).Distinct().ToList();
            var existing = await db.ScheduleSlots.IgnoreQueryFilters()
                .Where(s => s.SchoolId == schoolId && classroomIds.Contains(s.ClassroomId) && !s.IsDeleted)
                .ToListAsync();
            db.ScheduleSlots.RemoveRange(existing);
            foreach (var e in baseEntries)
                db.ScheduleSlots.Add(new ScheduleSlot
                {
                    SchoolId = schoolId,
                    ClassroomId = e.ClassroomId,
                    SubjectId = e.SubjectId,
                    TeacherStaffId = e.TeacherStaffId,
                    DayOfWeek = e.DayOfWeek,
                    PeriodIndex = e.PeriodIndex,
                });
            run.Status = automatic ? RescheduleRunStatus.Expired : RescheduleRunStatus.RolledBack;
            await db.SaveChangesAsync();
            await tx.CommitAsync();
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return (false, "تداخل هم‌زمانی حین بازگشت؛ دوباره تلاش کنید.");
        }
        catch
        {
            await tx.RollbackAsync();
            throw;
        }

        await auditService.LogAsync(nameof(RescheduleRun), runId.ToString(), AuditAction.Update,
            summaryFa: automatic
                ? "پایان اعتبار برنامهٔ اضطراری — بازگشت خودکار به برنامهٔ پایه."
                : "بازگشت دستی به برنامهٔ پایه.",
            schoolId: schoolId);
        return (true, automatic
            ? "پایان اعتبار — بازگشت خودکار به برنامهٔ پایه انجام شد."
            : "برنامهٔ پایه بازگردانده شد.");
    }

    /// <summary>
    /// بازگشت خودکار اجرای‌های منقضی (بخش ۸) — در startup، پیش از هر اجرای
    /// جدید و از مرکز فرماندهی صدا زده می‌شود.
    /// </summary>
    public async Task<int> ProcessExpiredRunsAsync(CancellationToken ct = default)
    {
        var expired = await db.RescheduleRuns.IgnoreQueryFilters()
            .Where(r => r.Status == RescheduleRunStatus.Published && r.ValidUntil != null
                && r.ValidUntil < DateTime.UtcNow && !r.IsDeleted)
            .ToListAsync(ct);
        int restored = 0;
        foreach (var run in expired)
        {
            var (ok, _) = await RestoreBaseAsync(run.Id, run.SchoolId, automatic: true);
            if (ok) restored++;
        }
        if (restored > 0)
            logger.LogInformation("{Count} برنامهٔ اضطراری منقضی به‌صورت خودکار به برنامهٔ پایه بازگشتند.", restored);
        return restored;
    }

    /// <summary>بازیابی startup: runهای بلوکه‌ماندهٔ Queued/Solving → ناموفق.</summary>
    public async Task RecoverStaleRunsAsync()
    {
        var stale = await db.RescheduleRuns.IgnoreQueryFilters()
            .Where(r => !r.IsDeleted &&
                (r.Status == RescheduleRunStatus.Queued || r.Status == RescheduleRunStatus.Solving))
            .ToListAsync();
        if (stale.Count == 0) return;
        foreach (var run in stale)
        {
            run.Status = RescheduleRunStatus.Failed;
            run.FailureReasonFa = "اجرا با راه‌اندازی مجدد سرور قطع شد؛ دوباره تلاش کنید.";
        }
        await db.SaveChangesAsync();
        logger.LogWarning("{Count} اجرای بازبرنامه‌ریزی بلوکه‌مانده به وضعیت «ناموفق» بازیابی شد.", stale.Count);
    }
}