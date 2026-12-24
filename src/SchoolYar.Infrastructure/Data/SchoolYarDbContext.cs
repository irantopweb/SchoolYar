using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using SchoolYar.Domain.Common;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;
using SchoolYar.Infrastructure.Identity;

namespace SchoolYar.Infrastructure.Data;

/// <summary>
/// سیاق EF Core سامانه. فیلترهای سراسری: جداسازی مدرسه (اجاره‌نشین) و حذف منطقی.
/// </summary>
public class SchoolYarDbContext(
    DbContextOptions<SchoolYarDbContext> options,
    ICurrentUser currentUser) : IdentityDbContext<ApplicationUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<School> Schools => Set<School>();
    public DbSet<AcademicYear> AcademicYears => Set<AcademicYear>();
    public DbSet<Classroom> Classrooms => Set<Classroom>();
    public DbSet<Student> Students => Set<Student>();
    public DbSet<Guardian> Guardians => Set<Guardian>();
    public DbSet<StudentGuardian> StudentGuardians => Set<StudentGuardian>();
    public DbSet<StaffMember> StaffMembers => Set<StaffMember>();
    public DbSet<AdmissionRequest> AdmissionRequests => Set<AdmissionRequest>();
    public DbSet<AdmissionGuardian> AdmissionGuardians => Set<AdmissionGuardian>();
    public DbSet<AdmissionNote> AdmissionNotes => Set<AdmissionNote>();
    public DbSet<CapacityReservation> CapacityReservations => Set<CapacityReservation>();
    public DbSet<AdmissionWaitlistEntry> AdmissionWaitlistEntries => Set<AdmissionWaitlistEntry>();
    // ===== Phase 7.1.4 — ارزیابی، مصاحبه و آزمون ورودی =====
    public DbSet<AdmissionAssessmentPolicy> AdmissionAssessmentPolicies => Set<AdmissionAssessmentPolicy>();
    public DbSet<AdmissionAssessmentPolicyStage> AdmissionAssessmentPolicyStages => Set<AdmissionAssessmentPolicyStage>();
    public DbSet<AdmissionAssessmentCriterion> AdmissionAssessmentCriteria => Set<AdmissionAssessmentCriterion>();
    public DbSet<AdmissionInterviewSession> AdmissionInterviewSessions => Set<AdmissionInterviewSession>();
    public DbSet<AdmissionInterviewEvaluation> AdmissionInterviewEvaluations => Set<AdmissionInterviewEvaluation>();
    public DbSet<AdmissionEvaluationScore> AdmissionEvaluationScores => Set<AdmissionEvaluationScore>();
    public DbSet<AdmissionEntranceExam> AdmissionEntranceExams => Set<AdmissionEntranceExam>();
    public DbSet<AdmissionExamSubject> AdmissionExamSubjects => Set<AdmissionExamSubject>();
    public DbSet<AdmissionExamRegistration> AdmissionExamRegistrations => Set<AdmissionExamRegistration>();
    public DbSet<AdmissionExamScore> AdmissionExamScores => Set<AdmissionExamScore>();
    public DbSet<AdmissionStageExemption> AdmissionStageExemptions => Set<AdmissionStageExemption>();
    public DbSet<AdmissionStageResult> AdmissionStageResults => Set<AdmissionStageResult>();
    public DbSet<AdmissionDecision> AdmissionDecisions => Set<AdmissionDecision>();
    public DbSet<AdmissionDecisionCondition> AdmissionDecisionConditions => Set<AdmissionDecisionCondition>();
    public DbSet<AppMessage> Messages => Set<AppMessage>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<ErrorLog> ErrorLogs => Set<ErrorLog>();
    public DbSet<UserSchoolRole> UserSchoolRoles => Set<UserSchoolRole>();
    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    // فاز ۲-A: عملیات روزانه
    public DbSet<AttendanceRecord> AttendanceRecords => Set<AttendanceRecord>();
    /// <summary>OR-06.1 TASK 04: حضور به‌تفکیک هر جلسه/زنگ (مستقل از حضور روزانه).</summary>
    public DbSet<LessonAttendanceRecord> LessonAttendanceRecords => Set<LessonAttendanceRecord>();
    public DbSet<TuitionInvoice> TuitionInvoices => Set<TuitionInvoice>();
    public DbSet<Installment> Installments => Set<Installment>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<Expense> Expenses => Set<Expense>();
    // ===== Phase 7.1.5.1.1 — تنظیمات مالی و تعرفه‌های شهریه =====
    public DbSet<SchoolFinancialSettings> SchoolFinancialSettings => Set<SchoolFinancialSettings>();
    public DbSet<TuitionTariff> TuitionTariffs => Set<TuitionTariff>();
    public DbSet<Exam> Exams => Set<Exam>();
    public DbSet<Score> Scores => Set<Score>();
    // OR-06 TASK 07: اسنپ‌شات کارنامهٔ رسمی نهایی‌شده (نسخه‌بندی + تاریخچه)
    public DbSet<ReportCardSnapshot> ReportCardSnapshots => Set<ReportCardSnapshot>();

    // فاز ۳: برنامه هفتگی و دروس
    public DbSet<Subject> Subjects => Set<Subject>();
    public DbSet<ScheduleSlot> ScheduleSlots => Set<ScheduleSlot>();
    // OR-06 TASK 03: ساعت‌بندی واقعی مدرسه (زنگ درس/تفریح/ناهار/نماز)
    public DbSet<SchoolBellPeriod> SchoolBellPeriods => Set<SchoolBellPeriod>();
    public DbSet<SchoolBellScheduleOverride> SchoolBellScheduleOverrides => Set<SchoolBellScheduleOverride>();

    // مأموریت هوشمند برنامه‌ریزی: برنامه‌های تولیدشده + ورودی‌های موتور
    public DbSet<TimetablePlan> TimetablePlans => Set<TimetablePlan>();
    public DbSet<TimetablePlanEntry> TimetablePlanEntries => Set<TimetablePlanEntry>();
    public DbSet<TeacherQualification> TeacherQualifications => Set<TeacherQualification>();
    public DbSet<TeacherAvailability> TeacherAvailabilities => Set<TeacherAvailability>();
    public DbSet<TeacherPreference> TeacherPreferences => Set<TeacherPreference>();

    // Phase 2: بازبرنامه‌ریزی اضطراری، رخدادهَا، سیاست‌ها و فضاهای فیزیکی
    public DbSet<SchoolEvent> SchoolEvents => Set<SchoolEvent>();
    public DbSet<RescheduleRun> RescheduleRuns => Set<RescheduleRun>();
    public DbSet<RescheduleRunEntry> RescheduleRunEntries => Set<RescheduleRunEntry>();
    public DbSet<SchoolTimetablePolicy> SchoolTimetablePolicies => Set<SchoolTimetablePolicy>();
    public DbSet<PhysicalSpace> PhysicalSpaces => Set<PhysicalSpace>();

    // Phase 3: بلوغ محصول — مدارک، تکالیف، محتوا، کلاس مجازی، تقویم، سوابق و کارت
    public DbSet<DocumentType> DocumentTypes => Set<DocumentType>();
    public DbSet<Document> Documents => Set<Document>();
    public DbSet<Homework> Homeworks => Set<Homework>();
    public DbSet<HomeworkSubmission> HomeworkSubmissions => Set<HomeworkSubmission>();
    public DbSet<HomeworkGradingDelegation> HomeworkGradingDelegations => Set<HomeworkGradingDelegation>();
    public DbSet<HomeworkSubmissionLog> HomeworkSubmissionLogs => Set<HomeworkSubmissionLog>();
    public DbSet<LearningContent> LearningContents => Set<LearningContent>();
    public DbSet<VirtualClassServer> VirtualClassServers => Set<VirtualClassServer>();
    public DbSet<VirtualClassSession> VirtualClassSessions => Set<VirtualClassSession>();
    public DbSet<VirtualClassAttendance> VirtualClassAttendances => Set<VirtualClassAttendance>();
    public DbSet<SchoolCalendarEvent> SchoolCalendarEvents => Set<SchoolCalendarEvent>();
    public DbSet<StudentCardToken> StudentCardTokens => Set<StudentCardToken>();
    public DbSet<StudentEnrollment> StudentEnrollments => Set<StudentEnrollment>();

    // Phase 3.2: پرتال‌های نقش‌محور
    public DbSet<ParentMeetingRequest> ParentMeetingRequests => Set<ParentMeetingRequest>();
    public DbSet<MeetingFollowUpAction> MeetingFollowUpActions => Set<MeetingFollowUpAction>();
    public DbSet<GradebookConfig> GradebookConfigs => Set<GradebookConfig>();

    // OR-08.2: نظام مشاوره مدرسه (ارجاع، پرونده، جلسه، توصیه‌های منتشرشده)
    public DbSet<CounselingReferral> CounselingReferrals => Set<CounselingReferral>();
    public DbSet<CounselingCase> CounselingCases => Set<CounselingCase>();
    public DbSet<CounselingSession> CounselingSessions => Set<CounselingSession>();
    public DbSet<CounselingRecommendation> CounselingRecommendations => Set<CounselingRecommendation>();
    public DbSet<CounselingAction> CounselingActions => Set<CounselingAction>();

    // Phase 6: سلامت و انضباط (داده حساس — دسترسی مستقل)
    public DbSet<StudentHealthRecord> StudentHealthRecords => Set<StudentHealthRecord>();
    public DbSet<StudentDisciplineRecord> StudentDisciplineRecords => Set<StudentDisciplineRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.ApplyConfigurationsFromAssembly(typeof(SchoolYarDbContext).Assembly);

        // فیلتر سراسری جداسازی مدرسه: کاربر عادی فقط داده مدرسه فعال خود را می‌بیند.
        // مدیرکل پلتفرم (SchoolId == null و IsPlatformAdmin) محدودیتی ندارد.
        foreach (var entityType in builder.Model.GetEntityTypes())
        {
            if (typeof(ISchoolScoped).IsAssignableFrom(entityType.ClrType))
            {
                var method = typeof(SchoolYarDbContext)
                    .GetMethod(nameof(ApplySchoolFilter), System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!
                    .MakeGenericMethod(entityType.ClrType);
                method.Invoke(this, new object[] { builder });
            }

            if (typeof(ISoftDeletable).IsAssignableFrom(entityType.ClrType))
            {
                var param = System.Linq.Expressions.Expression.Parameter(entityType.ClrType, "e");
                var body = System.Linq.Expressions.Expression.Equal(
                    System.Linq.Expressions.Expression.Property(param, nameof(ISoftDeletable.IsDeleted)),
                    System.Linq.Expressions.Expression.Constant(false));
                builder.Entity(entityType.ClrType).HasQueryFilter(
                    System.Linq.Expressions.Expression.Lambda(body, param));
            }
        }
    }

    private void ApplySchoolFilter<TEntity>(ModelBuilder builder) where TEntity : class, ISchoolScoped
    {
        builder.Entity<TEntity>().HasQueryFilter(e =>
            (currentUser.IsPlatformAdmin && currentUser.SchoolId == null) ||
            e.SchoolId == currentUser.SchoolId);
    }

    public override int SaveChanges()
    {
        ApplyAuditFields();
        return base.SaveChanges();
    }

    public override Task<int> SaveChangesAsync(CancellationToken cancellationToken = default)
    {
        ApplyAuditFields();
        return base.SaveChangesAsync(cancellationToken);
    }

    private void ApplyAuditFields()
    {
        var now = DateTime.UtcNow;
        foreach (var entry in ChangeTracker.Entries<AuditableEntity>())
        {
            switch (entry.State)
            {
                case EntityState.Added:
                    entry.Entity.CreatedAt = now;
                    entry.Entity.CreatedBy = currentUser.UserId;
                    break;
                case EntityState.Modified:
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = currentUser.UserId;
                    break;
                case EntityState.Deleted when entry.Entity is ISoftDeletable sd:
                    entry.State = EntityState.Modified;
                    sd.IsDeleted = true;
                    sd.DeletedAt = now;
                    sd.DeletedBy = currentUser.UserId;
                    entry.Entity.UpdatedAt = now;
                    entry.Entity.UpdatedBy = currentUser.UserId;
                    break;
            }
        }
    }
}

/// <summary>مجوز تعریف‌شده برای یک نقش (قابل تنظیم per نقش).</summary>
public class RolePermission
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public string Role { get; set; } = string.Empty;
    public string Permission { get; set; } = string.Empty;
}