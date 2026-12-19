using Microsoft.AspNetCore.Mvc.Rendering;

namespace SchoolYar.Web.ViewModels;

// ===== Phase 7.1.4.4 — مرکز تصمیم‌گیری پذیرش و اسناد رسمی =====

/// <summary>ردیف جدول مرکز تصمیم‌گیری (Phase 7.1.4.4 §2).</summary>
public sealed class DecisionRow
{
    public Guid AdmissionRequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public string? PhotoUrl { get; set; }
    public string Initials { get; set; } = string.Empty;
    public string GradeFa { get; set; } = string.Empty;
    public string ApplicationTypeFa { get; set; } = string.Empty;
    public string PolicyTitleFa { get; set; } = "—";
    public string RequestedAtFa { get; set; } = "—";
    public DateTime RequestedAtUtc { get; set; }
    public string DocStatusFa { get; set; } = "—";
    public string DocStatusClass { get; set; } = "status-muted";
    public bool HasPolicy { get; set; }
    public bool IsComplete { get; set; }
    public bool MinPassOk { get; set; }
    public decimal TotalPercent { get; set; }
    public string InterviewScoreFa { get; set; } = "—";
    public string ExamScoreFa { get; set; } = "—";
    public string FinalScoreFa { get; set; } = "—";
    public string CapacityFa { get; set; } = "—";
    public string CapacityClass { get; set; } = "status-muted";
    public string DecisionFa { get; set; } = "بدون تصمیم";
    public string DecisionClass { get; set; } = "status-muted";
    public bool LegacyAdmitted { get; set; }
    public bool Waitlisted { get; set; }
    public string NextActionFa { get; set; } = string.Empty;
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-muted";
}

/// <summary>داشبورد مرکز تصمیم‌گیری پذیرش (Phase 7.1.4.4 §2).</summary>
public sealed class DecisionDashboardViewModel
{
    public List<AssessmentStatCard> Cards { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];
    public Guid? SelectedYearId { get; set; }
    public List<int> Grades { get; set; } = [];
    public int? SelectedGrade { get; set; }
    public List<SelectListItem> PolicyOptions { get; set; } = [];
    public Guid? SelectedPolicyId { get; set; }
    public string? SelectedDecision { get; set; }
    public string? SelectedDoc { get; set; }
    public string? SelectedCapacity { get; set; }
    public string? Sort { get; set; }
    public string? Search { get; set; }
    public decimal? MinScore { get; set; }
    public decimal? MaxScore { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public bool CanDecide { get; set; }
    public List<DecisionRow> Rows { get; set; } = [];
}

/// <summary>ردیف نتیجهٔ مصاحبه در فضای کاری تصمیم (Phase 7.1.4.4 §3-B).</summary>
public sealed class DecisionInterviewRow
{
    public Guid SessionId { get; set; }
    public string TypeFa { get; set; } = string.Empty;
    public string InterviewerFa { get; set; } = "—";
    public string ScheduledFa { get; set; } = "—";
    public string StatusFa { get; set; } = string.Empty;
    public string ScoreFa { get; set; } = "—";
    public string RecommendationFa { get; set; } = "—";
    public string? FamilyNotesFa { get; set; }
    public bool HasEvaluation { get; set; }
    public bool IsFinalized { get; set; }
}

/// <summary>ردیف درس در بخش آزمون فضای کاری تصمیم (Phase 7.1.4.4 §3-C).</summary>
public sealed class DecisionExamSubjectRow
{
    public string TitleFa { get; set; } = string.Empty;
    public string ScoreFa { get; set; } = "—";
    public string MaxScoreFa { get; set; } = string.Empty;
    public string CoefficientFa { get; set; } = string.Empty;
    public string PassFa { get; set; } = "—";
}

/// <summary>ردیف آزمون در فضای کاری تصمیم (Phase 7.1.4.4 §3-C).</summary>
public sealed class DecisionExamRow
{
    public Guid ExamId { get; set; }
    public string ExamTitleFa { get; set; } = string.Empty;
    public string ExamDateFa { get; set; } = "—";
    public string ExamNumber { get; set; } = "—";
    public string AttendanceFa { get; set; } = string.Empty;
    public string FinalizedFa { get; set; } = string.Empty;
    public string ExamPercentFa { get; set; } = "—";
    public string MinPassFa { get; set; } = "—";
    public List<DecisionExamSubjectRow> Subjects { get; set; } = [];
}

/// <summary>ردیف مرحلهٔ ارزیابی همراه سهم در نتیجهٔ نهایی (Phase 7.1.4.4 §3-D).</summary>
public sealed class DecisionStageRow
{
    public string TitleFa { get; set; } = string.Empty;
    public string WeightFa { get; set; } = string.Empty;
    public string NormalizedFa { get; set; } = "—";
    public string ContributionFa { get; set; } = "—";
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-muted";
    public bool IsRequired { get; set; }
    public bool HasResult { get; set; }
    public bool IsExempt { get; set; }
}

/// <summary>ردیف چک‌لیست آمادگی (Phase 7.1.4.4 §3-F).</summary>
public sealed class DecisionCheckRow
{
    public string Name { get; set; } = string.Empty;
    public string StateFa { get; set; } = string.Empty;
    public string StateClass { get; set; } = "status-muted";
    public string? Reason { get; set; }
    public string? FixUrl { get; set; }
}

/// <summary>ردیف شرط پذیرش مشروط (Phase 7.1.4.4 §6).</summary>
public sealed class DecisionConditionRow
{
    public Guid Id { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public string? DescriptionFa { get; set; }
    public string DeadlineFa { get; set; } = "—";
    public bool IsOverdue { get; set; }
    public string ResponsibleFa { get; set; } = "—";
    public bool IsRequired { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-muted";
    public string FulfilledFa { get; set; } = "—";
    public string VerifiedFa { get; set; } = "—";
    public string? VerifierFa { get; set; }
    public string? NotesFa { get; set; }
}

/// <summary>ردیف تاریخچهٔ تصمیم (Phase 7.1.4.4 §7) — اسنپ‌شات هرگز بازنویسی نمی‌شود.</summary>
public sealed class DecisionHistoryRow
{
    public Guid Id { get; set; }
    public string TypeFa { get; set; } = string.Empty;
    public string TypeClass { get; set; } = "status-muted";
    public string DecidedAtFa { get; set; } = string.Empty;
    public string DecidedByFa { get; set; } = "—";
    public string? ReasonFa { get; set; }
    public string? NotesFa { get; set; }
    public string? FamilyNotesFa { get; set; }
    public string? SnapshotFa { get; set; }
    public bool MinScoreWaived { get; set; }
    public bool IsLatest { get; set; }
    public string? ConditionsSummaryFa { get; set; }
}

/// <summary>گزینهٔ سند رسمی (Phase 7.1.4.4 §9).</summary>
public sealed class DecisionDocOption
{
    public string Key { get; set; } = string.Empty;
    public string TitleFa { get; set; } = string.Empty;
    public string AudienceFa { get; set; } = string.Empty;
    public bool Available { get; set; }
    public string? UnavailableReason { get; set; }
}

/// <summary>صفحهٔ جامع تصمیم‌گیری متقاضی (Phase 7.1.4.4 §3).</summary>
public sealed class DecisionWorkspaceViewModel
{
    public Guid RequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public string? PhotoUrl { get; set; }
    public string Initials { get; set; } = string.Empty;
    public string GradeFa { get; set; } = "—";
    public string YearTitleFa { get; set; } = "—";
    public string ApplicationTypeFa { get; set; } = string.Empty;
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-muted";
    public int DocRequiredCount { get; set; }
    public int DocApprovedCount { get; set; }
    public int DocIncompleteCount { get; set; }
    public int DocRejectedCount { get; set; }
    public string DocumentsUrl { get; set; } = string.Empty;
    public List<DecisionInterviewRow> Interviews { get; set; } = [];
    public List<DecisionExamRow> Exams { get; set; } = [];
    public bool HasPolicy { get; set; }
    public string PolicyTitleFa { get; set; } = "—";
    public decimal? PolicyMinFinalScore { get; set; }
    public bool PolicyAllowWaiver { get; set; }
    public List<DecisionStageRow> Stages { get; set; } = [];
    public decimal TotalPercent { get; set; }
    public bool IsComplete { get; set; }
    public bool MinPassOk { get; set; }
    public List<string> MissingRequiredFa { get; set; } = [];
    public string SummaryFa { get; set; } = string.Empty;
    public string CapacityFa { get; set; } = "—";
    public string CapacityClass { get; set; } = "status-muted";
    public string ReservationFa { get; set; } = "—";
    public string AssignableFa { get; set; } = "—";
    public string WaitlistFa { get; set; } = "—";
    public List<DecisionCheckRow> Checklist { get; set; } = [];
    public bool ReadyToDecide { get; set; }
    public bool ReadyToEnroll { get; set; }
    public List<string> DecisionSupportFa { get; set; } = [];
    public bool NeedsReconsiderWarning { get; set; }
    public DecisionHistoryRow? CurrentDecision { get; set; }
    public List<DecisionHistoryRow> History { get; set; } = [];
    public List<DecisionConditionRow> Conditions { get; set; } = [];
    public List<DecisionDocOption> Docs { get; set; } = [];
    public List<SelectListItem> ResponsibleOptions { get; set; } = [];
    public bool CanDecide { get; set; }
    public bool CanWaive { get; set; }
    public bool CanViewConfidential { get; set; }
    public string? Error { get; set; }
    public string? Success { get; set; }
}