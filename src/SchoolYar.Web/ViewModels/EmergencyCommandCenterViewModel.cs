using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;
using SchoolYar.Infrastructure.Services;

namespace SchoolYar.Web.ViewModels;

// ===================== Phase 2: مرکز مدیریت برنامه‌ریزی هوشمند =====================

/// <summary>وضعیت لحظه‌ای برنامهٔ فعال (پایه یا اضطراری).</summary>
public sealed class PlanStatusViewModel
{
    public bool HasBasePlan { get; set; }
    public string BasePlanTitle { get; set; } = string.Empty;
    public Guid? BasePlanId { get; set; }
    public bool EmergencyActive { get; set; }
    public Guid? EmergencyRunId { get; set; }
    public string EmergencyScenarioFa { get; set; } = string.Empty;
    public DateTime? EmergencyValidFrom { get; set; }
    public DateTime? EmergencyValidUntil { get; set; }
    public List<SchoolEventRow> OpenEvents { get; set; } = [];
    public List<RunHistoryRow> History { get; set; } = [];
    public Guid SelectedYearId { get; set; }
    public List<SelectListItem> YearOptions { get; set; } = [];
    public SchoolTimetablePolicyViewModel? Policy { get; set; }
    public List<SpaceRow> Spaces { get; set; } = [];
    public List<TeacherLoadRow> TeacherLoads { get; set; } = [];
}

public sealed class SchoolEventRow
{
    public Guid Id { get; set; }
    public string TypeFa { get; set; } = string.Empty;
    public string ReasonFa { get; set; } = string.Empty;
    public DateTime StartAt { get; set; }
    public DateTime? EndAt { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string PriorityFa { get; set; } = string.Empty;
    public SchoolEventStatus Status { get; set; }
}

public sealed class RunHistoryRow
{
    public Guid Id { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public RescheduleRunStatus Status { get; set; }
    public string? SelectedScenarioFa { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime? ValidUntil { get; set; }
    public string? FailureReasonFa { get; set; }
}

public sealed class SchoolTimetablePolicyViewModel
{
    public bool NoIntermediateGaps { get; set; }
    public bool StartFromFirstPeriod { get; set; }
    public int? MaxPeriodsPerDay { get; set; }
    public int? MinPeriodsPerDay { get; set; }
    public bool BalancedDailyHours { get; set; }
    public bool NoSinglePeriodDays { get; set; }
    public string BreakPeriodsCsv { get; set; } = string.Empty;
    public double? SoftGapPenalty { get; set; }
    public double? DailyBalancePenalty { get; set; }
    public double? SinglePeriodDayPenalty { get; set; }
}

public sealed class SpaceRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public SpaceType Type { get; set; }
    public string TypeFa { get; set; } = string.Empty;
    public int Capacity { get; set; }
}

public sealed class TeacherLoadRow
{
    public Guid Id { get; set; }
    public string Name { get; set; } = string.Empty;
    public int CurrentLoad { get; set; }
    public int? MaxTeachingPeriods { get; set; }
}

/// <summary>فرم ثبت رخداد جدید.</summary>
public sealed class SchoolEventFormViewModel
{
    public Guid YearId { get; set; }
    public SchoolEventType Type { get; set; } = SchoolEventType.TeacherAbsence;
    public DateTime StartDate { get; set; } = DateTime.Today;
    public DateTime? EndDate { get; set; }
    public string ReasonFa { get; set; } = string.Empty;
    public SchoolEventPriority Priority { get; set; } = SchoolEventPriority.Normal;
    public string? NotesFa { get; set; }
    /// <summary>دامنه: شناسهٔ معلم/کلاس (چندمقدار) و نوع فضا و بازهٔ زنگ.</summary>
    public List<Guid> TeacherIds { get; set; } = [];
    public List<Guid> ClassroomIds { get; set; } = [];
    public SpaceType? SpaceType { get; set; }
    public int? PeriodFrom { get; set; }
    public int? PeriodTo { get; set; }
    public List<SelectListItem> TeacherOptions { get; set; } = [];
    public List<SelectListItem> ClassroomOptions { get; set; } = [];
}

// ===================== Phase 2: جزئیات اجرای بازبرنامه‌ریزی =====================

/// <summary>صف یک سناریو برای جدول KPI مقایسه.</summary>
public sealed class ScenarioKpiRow
{
    public required string NameFa { get; init; }
    public required SchoolYar.TimetableEngine.PlanKpis Kpis { get; init; }
    public int UncoveredCount { get; init; }
    public List<string> UncoveredDetails { get; init; } = [];
    public bool HasValidSolution { get; init; }
    public int ValidationViolations { get; init; }
    public List<string> ValidationMessages { get; init; } = [];
    public long AuditDiff { get; init; }
    public bool AuditWithinTolerance { get; init; }
}

/// <summary>سلول شبکه هفتگی مقایسه (قرارداد Preview).</summary>
public sealed class EmergencyPreviewCell
{
    public string? SubjectName { get; set; }
    public string? TeacherName { get; set; }
    public RescheduleChangeType ChangeType { get; set; } = RescheduleChangeType.Unchanged;
    public bool HasSlot { get; set; }
}

/// <summary>جزئیات یک اجرای بازبرنامه‌ریزی: دامنهٔ اثر، سناریوها، شبکه‌های مقایسه.</summary>
public sealed class EmergencyRunDetailsViewModel
{
    public Guid RunId { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public SchoolYar.Domain.Entities.RescheduleRunStatus Status { get; set; }
    public string? FailureReasonFa { get; set; }
    public string? SelectedScenarioFa { get; set; }
    public DateTime? ValidFrom { get; set; }
    public DateTime? ValidUntil { get; set; }
    public string BasePlanTitle { get; set; } = string.Empty;
    public bool HasBasePlan { get; set; }

    public ImpactSummary? Impact { get; set; }
    public List<ScenarioKpiRow> Scenarios { get; set; } = [];

    public List<SelectListItem> ClassroomOptions { get; set; } = [];
    public Guid? SelectedClassroomId { get; set; }

    /// <summary>شبکهٔ برنامهٔ پایه: classroomId → day → cell.</summary>
    public Dictionary<Guid, Dictionary<int, List<EmergencyPreviewCell>>> BaseGrids { get; } = new();
    /// <summary>شبکهٔ سناریوی منتخب: classroomId → day → cell.</summary>
    public Dictionary<Guid, Dictionary<int, List<EmergencyPreviewCell>>> ScenarioGrids { get; } = new();
    public List<string> SolverNotes { get; set; } = [];
}