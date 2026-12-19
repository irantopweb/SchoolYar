using Microsoft.AspNetCore.Mvc.Rendering;
using SchoolYar.Domain.Entities;
using SchoolYar.Web.Services;

namespace SchoolYar.Web.ViewModels;

// ===================== Phase 7.1.4 — میز کار ارزیابی، سیاست، آزمون و تصمیم =====================

/// <summary>کارت آماری میز کار ارزیابی (Phase 7.1.4 §3) — به فهرست فیلترشدهٔ مرتبط متصل است.</summary>
public sealed class AssessmentStatCard
{
    public string LabelFa { get; set; } = string.Empty;
    public int Count { get; set; }
    public string FilterKey { get; set; } = string.Empty;
    public string ColorClass { get; set; } = "text-primary";
}

/// <summary>ردیف جدول میز کار ارزیابی — از دادهٔ واقعی (Phase 7.1.4 §3).</summary>
public sealed class AssessmentRow
{
    public Guid AdmissionRequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public string? PhotoUrl { get; set; }
    public string Initials { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
    public string GradeFa { get; set; } = string.Empty;
    public string AssessmentTypeFa { get; set; } = "—";
    public string? NextEventJalali { get; set; }
    public string? EvaluatorName { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-muted";
    public decimal? ScorePercent { get; set; }
    public string NextActionFa { get; set; } = string.Empty;
    public string NextActionUrl { get; set; } = string.Empty;
    public bool HasPolicy { get; set; }
    public bool IsComplete { get; set; }
    /// <summary>آیا حداقل یک مرحله نتیجه/معافیت دارد؟ (تفکیک «در انتظار» از «ناقص» — Phase 7.1.4.2)</summary>
    public bool HasAnyResult { get; set; }
}

/// <summary>میز کار ارزیابی پذیرش (Phase 7.1.4 §3 / 7.1.4.1 §2).</summary>
public sealed class AssessmentDashboardViewModel
{
    public List<AssessmentStatCard> Cards { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];
    public Guid? SelectedYearId { get; set; }
    public List<int> Grades { get; set; } = [];
    public int? SelectedGrade { get; set; }
    public string? SelectedStageType { get; set; }
    public string? SelectedStageTypeFa { get; set; }
    public Guid? SelectedEvaluator { get; set; }
    public string? SelectedStatus { get; set; }
    public List<AssessmentRow> Rows { get; set; } = [];
    // ===== Phase 7.1.4.1 — فیلترها، جست‌وجو، مرتب‌سازی و صفحه‌بندی =====
    public string? Search { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string SortBy { get; set; } = string.Empty;
    public bool SortDescending { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public int TotalCount { get; set; }
    public int TotalPages => PageSize <= 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public List<SelectListItem> StageTypeOptions { get; set; } = [];
    public List<SelectListItem> EvaluatorOptions { get; set; } = [];
    /// <summary>آیا برای سال جاری هیچ سیاست ارزیابی تعریف شده؟ (Empty State)</summary>
    public bool HasPolicyForYear { get; set; }
    /// <summary>تعداد کل متقاضیان واجد شرایط در سال/مدرسه (برای تفکیک Empty State).</summary>
    public int TotalApplicants { get; set; }
    public bool CanManage { get; set; }
    public bool CanSchedule { get; set; }
    public bool CanConduct { get; set; }
    public bool CanDecide { get; set; }
    public bool CanPolicy { get; set; }
}

/// <summary>ویرایشگر معیار ارزیابی (Phase 7.1.4 §5).</summary>
public sealed class CriterionEditor
{
    public Guid? Id { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public string? GuidanceFa { get; set; }
    public decimal MaxScore { get; set; } = 20m;
    public decimal Weight { get; set; } = 1m;
    public string? DescriptionFa { get; set; }
    public bool IsRequired { get; set; } = true;
}

/// <summary>ویرایشگر مرحلهٔ سیاست ارزیابی (Phase 7.1.4 §2).</summary>
public sealed class PolicyStageEditor
{
    public Guid? Id { get; set; }
    public AdmissionAssessmentStageType StageType { get; set; }
    public string StageTypeFa { get; set; } = string.Empty;
    public string TitleFa { get; set; } = string.Empty;
    public int OrderNo { get; set; }
    public bool IsActive { get; set; } = true;
    public bool IsRequired { get; set; }
    public decimal MaxScore { get; set; } = 20m;
    public decimal Weight { get; set; }
    public decimal? MinPassScore { get; set; }
    public bool AllowsRetake { get; set; }
    public string? ResponsibleRoleFa { get; set; }
    public string? DescriptionFa { get; set; }
    public List<CriterionEditor> Criteria { get; set; } = [];
}

/// <summary>ویرایشگر سیاست ارزیابی پذیرش (Phase 7.1.4 §2).</summary>
public sealed class AssessmentPolicyEditorViewModel
{
    public Guid? PolicyId { get; set; }
    public Guid? AcademicYearId { get; set; }
    public int? GradeLevel { get; set; }
    public AdmissionApplicationType? ApplicationType { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    public int Version { get; set; }
    /// <summary>توضیحات سیاست (Phase 7.1.4.2).</summary>
    public string? DescriptionFa { get; set; }
    /// <summary>حداقل امتیاز نهایی قبولی (مقیاس ۰..۱۰۰) — Phase 7.1.4.2.</summary>
    public decimal? MinFinalScore { get; set; }
    public List<PolicyStageEditor> Stages { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];
    public List<SelectListItem> PolicyOptions { get; set; } = [];
    public List<SelectListItem> GradeOptions { get; set; } = [];
    public List<SelectListItem> ApplicationTypeOptions { get; set; } = [];
    public List<SelectListItem> StageTypeOptions { get; set; } = [];
    /// <summary>پیام‌های اعتبارسنجی فارسی — در صورت خطا، ورودی‌های کاربر حفظ و همراه پیام‌ها بازگردانده می‌شوند.</summary>
    public List<string> Errors { get; set; } = [];
}

/// <summary>ردیف فهرست سیاست‌های ارزیابی (Phase 7.1.4.1 §4).</summary>
public sealed class AssessmentPolicyRow
{
    public Guid PolicyId { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public string SchoolName { get; set; } = string.Empty;
    public string YearTitle { get; set; } = string.Empty;
    public string GradeFa { get; set; } = "—";
    public string ApplicationTypeFa { get; set; } = "—";
    public int StageCount { get; set; }
    public int RequiredStageCount { get; set; }
    public decimal WeightSum { get; set; }
    public string MinPassFa { get; set; } = "—";
    public bool IsActive { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public int Version { get; set; }
}

/// <summary>صفحهٔ فهرست و مدیریت سیاست‌های ارزیابی (Phase 7.1.4.1 §4).</summary>
public sealed class AssessmentPolicyListViewModel
{
    public List<AssessmentPolicyRow> Policies { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];
    public Guid? SelectedYearId { get; set; }
    public string? SchoolName { get; set; }
    public bool CanManage { get; set; }
}

// ===================== آزمون ورودی (Phase 7.1.4 §6/§7) =====================

/// <summary>ردیف فهرست آزمون‌های ورودی.</summary>
public sealed class EntranceExamRow
{
    public Guid Id { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public string? YearTitle { get; set; }
    public int? TargetGradeLevel { get; set; }
    public string? GradeFa { get; set; }
    public string? ExamDateJalali { get; set; }
    public string? ExamTimeFa { get; set; }
    public string? LocationFa { get; set; }
    public int? SeatCapacity { get; set; }
    public int RegisteredCount { get; set; }
    public int SubjectCount { get; set; }
    public int PresentCount { get; set; }
    public int AbsentCount { get; set; }
    public decimal ScoreCompletionPercent { get; set; }
    public AdmissionExamStatus Status { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-muted";
}

/// <summary>فهرست آزمون‌های ورودی (Phase 7.1.4.3 §3).</summary>
public sealed class EntranceExamListViewModel
{
    public List<AssessmentStatCard> Cards { get; set; } = [];
    public List<EntranceExamRow> Exams { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];
    public Guid? SelectedYearId { get; set; }
    public List<int> Grades { get; set; } = [];
    public int? SelectedGrade { get; set; }
    public string? SelectedStatus { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string? Search { get; set; }
    public bool CanManage { get; set; }
    public bool CanScore { get; set; }
    public bool CanFinalize { get; set; }
    public bool CanCorrect { get; set; }
}

/// <summary>ویرایشگر درس/بخش آزمون (Phase 7.1.4 §6).</summary>
public sealed class ExamSubjectEditor
{
    public Guid? Id { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public decimal MaxScore { get; set; } = 20m;
    public decimal? MinPassScore { get; set; }
    public decimal Coefficient { get; set; } = 1m;
    public decimal Weight { get; set; }
    public byte DecimalPlaces { get; set; } = 2;
    public bool IsRequired { get; set; } = true;
    public int OrderNo { get; set; }
}

/// <summary>ویرایشگر آزمون ورودی (Phase 7.1.4 §6).</summary>
public sealed class EntranceExamEditorViewModel
{
    public Guid? ExamId { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public Guid? AcademicYearId { get; set; }
    public int? TargetGradeLevel { get; set; }
    public DateTime? ExamAtUtc { get; set; }
    public string? DateJalali { get; set; }
    public string? StartTime { get; set; }
    public int DurationMinutes { get; set; } = 90;
    public string? LocationFa { get; set; }
    public int? SeatCapacity { get; set; }
    public Guid? ResponsibleUserId { get; set; }
    public AdmissionExamStatus Status { get; set; } = AdmissionExamStatus.Draft;
    public string StatusFa { get; set; } = string.Empty;
    public string? DescriptionFa { get; set; }
    public Guid? PolicyStageId { get; set; }
    public List<ExamSubjectEditor> Subjects { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];
    public List<SelectListItem> GradeOptions { get; set; } = [];
    public List<SelectListItem> UserOptions { get; set; } = [];
    public List<SelectListItem> ExamStageOptions { get; set; } = [];
    public string? Error { get; set; }
}

/// <summary>سرستون درس در جدول ثبت نمرات.</summary>
public sealed class ExamSubjectHead
{
    public Guid SubjectId { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public decimal MaxScore { get; set; }
    public decimal Coefficient { get; set; }
    public byte DecimalPlaces { get; set; }
}

/// <summary>خانهٔ نمرهٔ یک درس برای یک داوطلب.</summary>
public sealed class ExamScoreCell
{
    public Guid SubjectId { get; set; }
    public string SubjectTitleFa { get; set; } = string.Empty;
    public decimal MaxScore { get; set; }
    public byte DecimalPlaces { get; set; }
    public decimal? Score { get; set; }
    public bool IsLocked { get; set; }
}

/// <summary>ردیف جدول ثبت گروهی نمرات (Phase 7.1.4 §7).</summary>
public sealed class ExamScoreRow
{
    public Guid RegistrationId { get; set; }
    public string ExamNumber { get; set; } = string.Empty;
    public string ApplicantName { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public AdmissionExamAttendance Attendance { get; set; }
    public string AttendanceFa { get; set; } = string.Empty;
    public string AttendanceClass { get; set; } = "status-muted";
    public List<ExamScoreCell> Cells { get; set; } = [];
    public decimal? TotalPercent { get; set; }
    public string ResultFa { get; set; } = string.Empty;
    public string ResultClass { get; set; } = "status-muted";
    public string? CommentFa { get; set; }
}

/// <summary>صفحهٔ ثبت گروهی نمرات آزمون (Phase 7.1.4 §7).</summary>
public sealed class ExamScoreGridViewModel
{
    public Guid ExamId { get; set; }
    public string ExamTitleFa { get; set; } = string.Empty;
    public string GradeFa { get; set; } = "—";
    public string? ExamDateJalali { get; set; }
    public string? ExamTimeFa { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public bool IsFinalized { get; set; }
    public int CandidateCount { get; set; }
    public int PresentCount { get; set; }
    public int EnteredScoreCount { get; set; }
    public int MissingScoreCount { get; set; }
    public decimal ProgressPercent { get; set; }
    public bool CanEnter { get; set; }
    public bool CanApprove { get; set; }
    public bool CanCorrect { get; set; }
    public List<ExamSubjectHead> SubjectHeads { get; set; } = [];
    public List<ExamScoreRow> Rows { get; set; } = [];
}

// ===================== تب «ارزیابی و مصاحبه» در پروندهٔ ۳۶۰ (Phase 7.1.4 §9) =====================

/// <summary>ردیف نوبت مصاحبه در تب ارزیابی.</summary>
public sealed class InterviewSessionRow
{
    public Guid Id { get; set; }
    public string TypeFa { get; set; } = string.Empty;
    public string ModeFa { get; set; } = string.Empty;
    public string? ScheduledJalali { get; set; }
    public int DurationMinutes { get; set; }
    public string? LocationFa { get; set; }
    public string? OnlineLink { get; set; }
    public string? InterviewerName { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-muted";
    public Guid? PolicyStageId { get; set; }
    public string? StageTitleFa { get; set; }
}

/// <summary>ردیف ثبت‌متقاضی در آزمون‌ها.</summary>
public sealed class ExamRegistrationRow
{
    public Guid RegistrationId { get; set; }
    public Guid ExamId { get; set; }
    public string ExamTitleFa { get; set; } = string.Empty;
    public string? ExamDateJalali { get; set; }
    public string? ExamNumber { get; set; }
    public string AttendanceFa { get; set; } = string.Empty;
    public string AttendanceClass { get; set; } = "status-muted";
    public decimal? TotalPercent { get; set; }
    public string? ResultFa { get; set; }
}

/// <summary>ردیف ارزیابی مصاحبه‌کننده.</summary>
public sealed class EvaluationRow
{
    public Guid Id { get; set; }
    public string? EvaluatorName { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string? RecommendationFa { get; set; }
    public string? StrengthsFa { get; set; }
    public string? EducationalNeedsFa { get; set; }
    public string? ExpertNotesFa { get; set; }
    public string? FinalizedJalali { get; set; }
    public decimal? ScorePercent { get; set; }
    public Guid? SessionId { get; set; }
}

/// <summary>تصمیم ثبت‌شدهٔ پذیرش.</summary>
public sealed class AssessmentDecisionRow
{
    public Guid Id { get; set; }
    public string TypeFa { get; set; } = string.Empty;
    public string TypeClass { get; set; } = "status-muted";
    public string? ConditionsFa { get; set; }
    public string? ReasonFa { get; set; }
    public string? DecidedBy { get; set; }
    public string DecidedJalali { get; set; } = string.Empty;
    public string? AssessmentSnapshotFa { get; set; }
    public bool ConditionsMet { get; set; }
    public string? ConditionsMetJalali { get; set; }
}

/// <summary>مدل تب «ارزیابی و مصاحبه» — به سرویس‌های واقعی متصل (Phase 7.1.4 §9).</summary>
public sealed class AssessmentTabViewModel
{
    public bool HasPolicy { get; set; }
    public string? PolicyTitleFa { get; set; }
    public int PolicyVersion { get; set; }
    public AssessmentScoreResult? Score { get; set; }
    public List<InterviewSessionRow> Interviews { get; set; } = [];
    public List<ExamRegistrationRow> Exams { get; set; } = [];
    public List<EvaluationRow> Evaluations { get; set; } = [];
    public AssessmentDecisionRow? Decision { get; set; }
    // ===== Phase 7.1.4.4 — تصمیم پذیرش در تب ارزیابی (TASK 08) =====
    public string? DecisionFa { get; set; }
    public string DecisionClass { get; set; } = "status-muted";
    public string? DecisionDateFa { get; set; }
    public string? DecisionByFa { get; set; }
    public string? DecisionReasonFa { get; set; }
    public string? DecisionFamilyNotesFa { get; set; }
    public string? ConditionsSummaryFa { get; set; }
    public int ConditionsUnmetCount { get; set; }
    public int HistoryCount { get; set; }
    public string WorkspaceUrl { get; set; } = string.Empty;
    public List<SelectListItem> InterviewerOptions { get; set; } = [];
    public List<SelectListItem> StageOptions { get; set; } = [];
    public List<SelectListItem> ExamOptions { get; set; } = [];
    public bool CanSchedule { get; set; }
    public bool CanConduct { get; set; }
    public bool CanDecide { get; set; }
    public bool CanExempt { get; set; }
    public bool CanSeeExpertNotes { get; set; }
    public bool CanPolicy { get; set; }
}

// ===================== Phase 7.1.4.3 — مدیریت داوطلبان آزمون ورودی =====================

/// <summary>ردیف داوطلب آزمون ورودی در صفحهٔ مدیریت داوطلبان (Phase 7.1.4.3 §5/§6).</summary>
public sealed class ExamCandidateRow
{
    public Guid AdmissionRequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public string? PhotoUrl { get; set; }
    public string Initials { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
    public string GradeFa { get; set; } = string.Empty;
    public string AdmissionStatusFa { get; set; } = string.Empty;
    public bool IsRegistered { get; set; }
    public Guid? RegistrationId { get; set; }
    public string? ExamNumber { get; set; }
    public AdmissionExamAttendance Attendance { get; set; }
    public string AttendanceFa { get; set; } = string.Empty;
    public string AttendanceClass { get; set; } = "status-muted";
    public int ScoredSubjectCount { get; set; }
    public int TotalSubjects { get; set; }
    public bool Eligible { get; set; }
    public string? IneligibilityReason { get; set; }
}

/// <summary>صفحهٔ مدیریت داوطلبان آزمون ورودی (Phase 7.1.4.3 §5/§6).</summary>
public sealed class ExamCandidatesViewModel
{
    public Guid ExamId { get; set; }
    public string ExamTitleFa { get; set; } = string.Empty;
    public string GradeFa { get; set; } = "—";
    public string? ExamDateJalali { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public bool IsFinalized { get; set; }
    public bool IsCancelled { get; set; }
    public int SeatCapacity { get; set; }
    public int RegisteredCount { get; set; }
    public List<ExamCandidateRow> Candidates { get; set; } = [];
    public List<int> Grades { get; set; } = [];
    public int? SelectedGrade { get; set; }
    public string? Search { get; set; }
    public bool CanManage { get; set; }
    public bool CanMarkAttendance { get; set; }
    public bool CanRemoveScored { get; set; }
    public string? Error { get; set; }
}

// ===================== Phase 7.1.4.2 — مدیریت مصاحبه، زمان‌بندی، حضور و ارزیابی =====================

/// <summary>ردیف مصاحبه در فهرست مدیریت مصاحبه‌ها (Phase 7.1.4.2 §2).</summary>
public sealed class InterviewRow
{
    public Guid SessionId { get; set; }
    public Guid AdmissionRequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public string? PhotoUrl { get; set; }
    public string Initials { get; set; } = string.Empty;
    public int GradeLevel { get; set; }
    public string GradeFa { get; set; } = string.Empty;
    public string TypeFa { get; set; } = string.Empty;
    public string ModeFa { get; set; } = string.Empty;
    public string? DateJalali { get; set; }
    public string? TimeFa { get; set; }
    public string? InterviewerName { get; set; }
    public string? LocationFa { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string StatusClass { get; set; } = "status-muted";
    public string ResultFa { get; set; } = "—";
    public AdmissionInterviewStatus Status { get; set; }
    public bool HasFinalEvaluation { get; set; }
    public Guid? PolicyStageId { get; set; }
}

/// <summary>یک روز در نمای تقویم مصاحبه‌ها (Phase 7.1.4.2 §2).</summary>
public sealed class InterviewCalendarDay
{
    public int DayOfMonth { get; set; }
    public string JalaliLabel { get; set; } = string.Empty;
    public bool IsToday { get; set; }
    public bool IsBlank { get; set; }
    public List<InterviewRow> Rows { get; set; } = [];
}

/// <summary>صفحهٔ مدیریت مصاحبه‌های پذیرش (Phase 7.1.4.2 §2) — فهرست یا تقویم.</summary>
public sealed class InterviewManagementViewModel
{
    public List<AssessmentStatCard> Cards { get; set; } = [];
    public List<InterviewRow> Rows { get; set; } = [];
    public List<SelectListItem> YearOptions { get; set; } = [];
    public Guid? SelectedYearId { get; set; }
    public List<int> Grades { get; set; } = [];
    public int? SelectedGrade { get; set; }
    public List<SelectListItem> InterviewerOptions { get; set; } = [];
    public Guid? SelectedInterviewer { get; set; }
    public string? SelectedType { get; set; }
    public string? SelectedStatus { get; set; }
    public DateTime? From { get; set; }
    public DateTime? To { get; set; }
    public string? Search { get; set; }
    public string Card { get; set; } = string.Empty;
    public string ViewMode { get; set; } = "list";
    public DateTime MonthStartUtc { get; set; } = new DateTime(DateTime.UtcNow.Year, DateTime.UtcNow.Month, 1, 0, 0, 0, DateTimeKind.Utc);
    public string MonthTitleFa { get; set; } = string.Empty;
    public List<InterviewCalendarDay> CalendarDays { get; set; } = [];
    public bool CanSchedule { get; set; }
    public bool CanConduct { get; set; }
}

/// <summary>فرم تعیین/تغییر وقت مصاحبه (Phase 7.1.4.2 §3) — تاریخ شمسی + ساعت محلی.</summary>
public sealed class InterviewScheduleViewModel
{
    public Guid RequestId { get; set; }
    public Guid? SessionId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string? PhotoUrl { get; set; }
    public string Initials { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public string GradeFa { get; set; } = "—";
    public string YearTitle { get; set; } = "—";
    public string PolicyTitleFa { get; set; } = "—";
    public AdmissionInterviewType InterviewType { get; set; } = AdmissionInterviewType.Student;
    public AdmissionInterviewMode Mode { get; set; } = AdmissionInterviewMode.InPerson;
    public Guid? InterviewerUserId { get; set; }
    public Guid? PolicyStageId { get; set; }
    public string DateJalali { get; set; } = string.Empty;
    public string StartTime { get; set; } = string.Empty;
    public int DurationMinutes { get; set; } = 30;
    public string? LocationFa { get; set; }
    public string? OnlineLink { get; set; }
    public string? NotesFa { get; set; }
    public string? FamilyNotesFa { get; set; }
    public List<SelectListItem> StageOptions { get; set; } = [];
    public List<SelectListItem> InterviewerOptions { get; set; } = [];
    /// <summary>گزینه‌های انتخاب متقاضی وقتی شناسهٔ درخواست ارائه نشده (Phase 7.1.4.3 §TASK 01).</summary>
    public List<SelectListItem> ApplicantOptions { get; set; } = [];
    public string? NoPolicyMessage { get; set; }
    public string? PolicyManageUrl { get; set; }
    public bool IsEdit { get; set; }
    public string? Error { get; set; }
}
/// <summary>فرم ثبت حضور و غیبت مصاحبه (Phase 7.1.4.2 §6).</summary>
public sealed class InterviewAttendanceViewModel
{
    public Guid RequestId { get; set; }
    public Guid SessionId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string TrackingCode { get; set; } = "—";
    public string TypeFa { get; set; } = string.Empty;
    public string? ScheduledJalali { get; set; }
    public string? ScheduledTime { get; set; }
    public string StatusFa { get; set; } = string.Empty;
    public string PresetAttendance { get; set; } = string.Empty;
    public string? ActualStart { get; set; }
    public string? ActualEnd { get; set; }
    public string? AbsenceReasonFa { get; set; }
    public string? CancellationReasonFa { get; set; }
    public string? StaffNotesFa { get; set; }
    public bool CanReschedule { get; set; }
    public string? Error { get; set; }
}

/// <summary>ردیف معیار در فرم ارزیابی مصاحبه (Phase 7.1.4.2 §7) — از معیارهای واقعی سیاست ساخته می‌شود.</summary>
public sealed class EvaluationCriterionRow
{
    public Guid CriterionId { get; set; }
    public string TitleFa { get; set; } = string.Empty;
    public string? GuidanceFa { get; set; }
    public decimal MaxScore { get; set; }
    public decimal Weight { get; set; }
    public bool IsRequired { get; set; }
    public decimal? Score { get; set; }
    public string? CommentFa { get; set; }
}

/// <summary>فرم ارزیابی مصاحبه — پویا از معیارهای سیاست ارزیابی (Phase 7.1.4.2 §7/§8/§9). محاسبهٔ قطعی فقط سمت سرور.</summary>
public sealed class InterviewEvaluationViewModel
{
    public Guid SessionId { get; set; }
    public Guid? EvaluationId { get; set; }
    public Guid RequestId { get; set; }
    public string ApplicantName { get; set; } = string.Empty;
    public string? PhotoUrl { get; set; }
    public string Initials { get; set; } = string.Empty;
    public string GradeFa { get; set; } = "—";
    public string TrackingCode { get; set; } = "—";
    public string TypeFa { get; set; } = string.Empty;
    public string? EvaluatorName { get; set; }
    public bool IsFinal { get; set; }
    public string StatusFa { get; set; } = "پیش‌نویس";
    public bool CanEdit { get; set; }
    public bool CanCorrect { get; set; }
    public Guid? PolicyStageId { get; set; }
    public string StageTitleFa { get; set; } = string.Empty;
    public decimal StageMaxScore { get; set; } = 20m;
    public decimal? StageMinPassScore { get; set; }
    public decimal? PolicyMinFinalScore { get; set; }
    public bool HasCriteria { get; set; }
    public decimal? OverallScore { get; set; }
    public List<EvaluationCriterionRow> Criteria { get; set; } = [];
    public string? StrengthsFa { get; set; }
    public string? EducationalNeedsFa { get; set; }
    public string? ExpertNotesFa { get; set; }
    public bool ShowExpertNotes { get; set; }
    public AssessmentRecommendation Recommendation { get; set; }
    public List<SelectListItem> RecommendationOptions { get; set; } = [];
    public string? Error { get; set; }
}