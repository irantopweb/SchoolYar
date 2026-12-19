using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

// ===================== Phase 7.1.4: پیکربندی ارزیابی، مصاحبه و آزمون ورودی =====================
// الگو مطابق Phase3Configurations: ToTable، ایندکس‌ها، روابط و RowVersion.
// ایندکس‌های یکتای filtreshold روی ردیف‌های فعال (IsDeleted=0) برای جلوگیری از تکرار.

public class AdmissionAssessmentPolicyConfiguration : IEntityTypeConfiguration<AdmissionAssessmentPolicy>
{
    public void Configure(EntityTypeBuilder<AdmissionAssessmentPolicy> b)
    {
        b.ToTable("AdmissionAssessmentPolicies");
        b.Property(x => x.TitleFa).HasMaxLength(200).IsRequired();
        b.Property(x => x.DescriptionFa).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.IsActive });
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionAssessmentPolicyStageConfiguration : IEntityTypeConfiguration<AdmissionAssessmentPolicyStage>
{
    public void Configure(EntityTypeBuilder<AdmissionAssessmentPolicyStage> b)
    {
        b.ToTable("AdmissionAssessmentPolicyStages");
        b.Property(x => x.TitleFa).HasMaxLength(200).IsRequired();
        b.Property(x => x.ResponsibleRoleFa).HasMaxLength(150);
        b.Property(x => x.DescriptionFa).HasMaxLength(600);
        b.HasIndex(x => new { x.PolicyId, x.OrderNo });
        b.HasIndex(x => new { x.SchoolId, x.StageType });
        b.HasOne(x => x.Policy).WithMany(x => x.Stages).HasForeignKey(x => x.PolicyId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionAssessmentCriterionConfiguration : IEntityTypeConfiguration<AdmissionAssessmentCriterion>
{
    public void Configure(EntityTypeBuilder<AdmissionAssessmentCriterion> b)
    {
        b.ToTable("AdmissionAssessmentCriteria");
        b.Property(x => x.TitleFa).HasMaxLength(200).IsRequired();
        b.Property(x => x.GuidanceFa).HasMaxLength(600);
        b.Property(x => x.DescriptionFa).HasMaxLength(600);
        b.HasOne(x => x.PolicyStage).WithMany(x => x.Criteria).HasForeignKey(x => x.PolicyStageId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionInterviewSessionConfiguration : IEntityTypeConfiguration<AdmissionInterviewSession>
{
    public void Configure(EntityTypeBuilder<AdmissionInterviewSession> b)
    {
        b.ToTable("AdmissionInterviewSessions");
        b.Property(x => x.LocationFa).HasMaxLength(200);
        b.Property(x => x.OnlineMeetingLink).HasMaxLength(500);
        b.Property(x => x.CancellationReasonFa).HasMaxLength(500);
        b.Property(x => x.NotesFa).HasMaxLength(1000);
        b.Property(x => x.AbsenceReasonFa).HasMaxLength(500);
        b.Property(x => x.StaffNotesFa).HasMaxLength(1000);
        b.Property(x => x.FamilyNotesFa).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.AdmissionRequestId, x.Status });
        b.HasIndex(x => new { x.InterviewerUserId, x.ScheduledAtUtc });
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.PolicyStage).WithMany().HasForeignKey(x => x.PolicyStageId).OnDelete(DeleteBehavior.SetNull);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionInterviewEvaluationConfiguration : IEntityTypeConfiguration<AdmissionInterviewEvaluation>
{
    public void Configure(EntityTypeBuilder<AdmissionInterviewEvaluation> b)
    {
        b.ToTable("AdmissionInterviewEvaluations");
        b.Property(x => x.StrengthsFa).HasMaxLength(1000);
        b.Property(x => x.EducationalNeedsFa).HasMaxLength(1000);
        b.Property(x => x.ExpertNotesFa).HasMaxLength(2000);
        b.HasIndex(x => new { x.AdmissionRequestId, x.PolicyStageId, x.Status });
        b.HasIndex(x => x.SessionId);
        // Restrict (نه Cascade) — جلوگیری از «مسیرهای آبشاری چندگانه» در SQL Server (خطای 1785)،
        // زیرا AdmissionInterviewSessions نیز از AdmissionRequests آبشاری است. اپلیکیشن Soft-delete دارد.
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Session).WithMany().HasForeignKey(x => x.SessionId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.PolicyStage).WithMany().HasForeignKey(x => x.PolicyStageId).OnDelete(DeleteBehavior.SetNull);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionEvaluationScoreConfiguration : IEntityTypeConfiguration<AdmissionEvaluationScore>
{
    public void Configure(EntityTypeBuilder<AdmissionEvaluationScore> b)
    {
        b.ToTable("AdmissionEvaluationScores");
        b.Property(x => x.CommentFa).HasMaxLength(500);
        b.HasIndex(x => new { x.EvaluationId, x.CriterionId }).IsUnique().HasFilter("IsDeleted = 0");
        b.HasOne(x => x.Evaluation).WithMany(x => x.Scores).HasForeignKey(x => x.EvaluationId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Criterion).WithMany().HasForeignKey(x => x.CriterionId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionEntranceExamConfiguration : IEntityTypeConfiguration<AdmissionEntranceExam>
{
    public void Configure(EntityTypeBuilder<AdmissionEntranceExam> b)
    {
        b.ToTable("AdmissionEntranceExams");
        b.Property(x => x.TitleFa).HasMaxLength(200).IsRequired();
        b.Property(x => x.LocationFa).HasMaxLength(200);
        b.Property(x => x.DescriptionFa).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.Status });
        b.HasIndex(x => x.ExamAtUtc);
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.PolicyStage).WithMany().HasForeignKey(x => x.PolicyStageId).OnDelete(DeleteBehavior.SetNull);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionExamSubjectConfiguration : IEntityTypeConfiguration<AdmissionExamSubject>
{
    public void Configure(EntityTypeBuilder<AdmissionExamSubject> b)
    {
        b.ToTable("AdmissionExamSubjects");
        b.Property(x => x.TitleFa).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.ExamId, x.OrderNo });
        b.HasOne(x => x.Exam).WithMany(x => x.Subjects).HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionExamRegistrationConfiguration : IEntityTypeConfiguration<AdmissionExamRegistration>
{
    public void Configure(EntityTypeBuilder<AdmissionExamRegistration> b)
    {
        b.ToTable("AdmissionExamRegistrations");
        b.Property(x => x.NotesFa).HasMaxLength(500);
        b.HasIndex(x => new { x.ExamId, x.AdmissionRequestId }).IsUnique().HasFilter("IsDeleted = 0");
        b.HasIndex(x => x.AdmissionRequestId);
        b.HasOne(x => x.Exam).WithMany(x => x.Registrations).HasForeignKey(x => x.ExamId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionExamScoreConfiguration : IEntityTypeConfiguration<AdmissionExamScore>
{
    public void Configure(EntityTypeBuilder<AdmissionExamScore> b)
    {
        b.ToTable("AdmissionExamScores");
        b.Property(x => x.CommentFa).HasMaxLength(500);
        b.HasIndex(x => new { x.RegistrationId, x.SubjectId }).IsUnique().HasFilter("IsDeleted = 0");
        b.HasOne(x => x.Registration).WithMany(x => x.Scores).HasForeignKey(x => x.RegistrationId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionStageExemptionConfiguration : IEntityTypeConfiguration<AdmissionStageExemption>
{
    public void Configure(EntityTypeBuilder<AdmissionStageExemption> b)
    {
        b.ToTable("AdmissionStageExemptions");
        b.Property(x => x.ReasonFa).HasMaxLength(500).IsRequired();
        b.HasIndex(x => new { x.AdmissionRequestId, x.PolicyStageId }).IsUnique().HasFilter("IsDeleted = 0");
        b.HasOne<AdmissionRequest>().WithMany().HasForeignKey(x => x.AdmissionRequestId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AdmissionAssessmentPolicyStage>().WithMany().HasForeignKey(x => x.PolicyStageId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionStageResultConfiguration : IEntityTypeConfiguration<AdmissionStageResult>
{
    public void Configure(EntityTypeBuilder<AdmissionStageResult> b)
    {
        b.ToTable("AdmissionStageResults");
        b.Property(x => x.SourceFa).HasMaxLength(100);
        b.Property(x => x.NoteFa).HasMaxLength(500);
        b.HasIndex(x => new { x.AdmissionRequestId, x.PolicyStageId });
        b.HasOne<AdmissionRequest>().WithMany().HasForeignKey(x => x.AdmissionRequestId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne<AdmissionAssessmentPolicyStage>().WithMany().HasForeignKey(x => x.PolicyStageId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionDecisionConfiguration : IEntityTypeConfiguration<AdmissionDecision>
{
    public void Configure(EntityTypeBuilder<AdmissionDecision> b)
    {
        b.ToTable("AdmissionDecisions");
        b.Property(x => x.ConditionsFa).HasMaxLength(1000);
        b.Property(x => x.ReasonFa).HasMaxLength(1000);
        b.Property(x => x.NotesFa).HasMaxLength(1000);
        b.Property(x => x.FamilyNotesFa).HasMaxLength(1000);
        b.Property(x => x.AssessmentSnapshotFa).HasMaxLength(2000);
        b.HasIndex(x => x.AdmissionRequestId);
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionDecisionConditionConfiguration : IEntityTypeConfiguration<AdmissionDecisionCondition>
{
    public void Configure(EntityTypeBuilder<AdmissionDecisionCondition> b)
    {
        b.ToTable("AdmissionDecisionConditions");
        b.Property(x => x.TitleFa).IsRequired().HasMaxLength(200);
        b.Property(x => x.DescriptionFa).HasMaxLength(1000);
        b.Property(x => x.VerificationNotesFa).HasMaxLength(1000);
        b.HasIndex(x => x.AdmissionRequestId);
        b.HasIndex(x => x.AdmissionDecisionId);
        b.HasOne(x => x.AdmissionDecision).WithMany().HasForeignKey(x => x.AdmissionDecisionId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}