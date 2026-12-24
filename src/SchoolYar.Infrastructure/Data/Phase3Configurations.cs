using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

// ===================== Phase 3.2: پیکربندی پرتال‌های نقش‌محور =====================

public class ParentMeetingRequestConfiguration : IEntityTypeConfiguration<ParentMeetingRequest>
{
    public void Configure(EntityTypeBuilder<ParentMeetingRequest> b)
    {
        b.ToTable("ParentMeetingRequests");
        b.Property(x => x.ProposedSlotsFaCsv).HasMaxLength(600);
        b.Property(x => x.TeacherProposedSlotsFaCsv).HasMaxLength(600);
        b.Property(x => x.ParentNote).HasMaxLength(1000);
        b.Property(x => x.ResponseNote).HasMaxLength(1000);
        // OR-07.1 TASK 03: طول فیلدهای افزودهٔ گردش کار کامل
        b.Property(x => x.ReasonFa).HasMaxLength(500);
        b.Property(x => x.InternalNoteFa).HasMaxLength(4000);
        b.Property(x => x.SharedSummaryFa).HasMaxLength(2000);
        b.Property(x => x.OutcomeFa).HasMaxLength(4000);
        b.Property(x => x.FollowUpActionsFa).HasMaxLength(2000);
        b.Property(x => x.CancellationReasonFa).HasMaxLength(1000);
        // OR-07.2.1 TASK 01/03: صورت‌جلسه ساخت‌یافته و زمان واقعی برگزاری
        b.Property(x => x.TitleFa).HasMaxLength(300);
        b.Property(x => x.MinutesTopicsFa).HasMaxLength(4000);
        b.Property(x => x.MinutesDecisionsFa).HasMaxLength(4000);
        b.Property(x => x.MinutesSuggestionsFa).HasMaxLength(4000);
        b.Property(x => x.MinutesAgreementsFa).HasMaxLength(4000);
        b.Property(x => x.MinutesIssuesFa).HasMaxLength(4000);
        b.Property(x => x.MinutesLastRevisionReasonFa).HasMaxLength(1000);
        b.HasOne(x => x.FollowUpOwnerStaff).WithMany().HasForeignKey(x => x.FollowUpOwnerStaffId).OnDelete(DeleteBehavior.NoAction);
        b.HasIndex(x => new { x.SchoolId, x.StudentId, x.Status });
        b.HasIndex(x => new { x.SchoolId, x.Status, x.FollowUpDueUtc });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Guardian).WithMany().HasForeignKey(x => x.GuardianId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.TeacherStaff).WithMany().HasForeignKey(x => x.TeacherStaffId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.SetNull);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

/// <summary>OR-07.2.1 TASK 04: پیکربندی اقدام پیگیری جلسه (چند اقدام مستقل برای هر جلسه).</summary>
public class MeetingFollowUpActionConfiguration : IEntityTypeConfiguration<MeetingFollowUpAction>
{
    public void Configure(EntityTypeBuilder<MeetingFollowUpAction> b)
    {
        b.ToTable("MeetingFollowUpActions");
        b.Property(x => x.TitleFa).HasMaxLength(300).IsRequired();
        b.Property(x => x.DescriptionFa).HasMaxLength(2000);
        b.Property(x => x.ResultFa).HasMaxLength(4000);
        b.Property(x => x.EvidenceFa).HasMaxLength(1000);
        b.Property(x => x.ReviewNoteFa).HasMaxLength(1000);
        b.Property(x => x.RevisionReasonFa).HasMaxLength(1000);
        b.Property(x => x.CancellationReasonFa).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.MeetingId, x.Status });
        b.HasIndex(x => new { x.SchoolId, x.Status, x.DueAtUtc });
        b.HasOne(x => x.Meeting).WithMany().HasForeignKey(x => x.MeetingId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.OwnerStaff).WithMany().HasForeignKey(x => x.OwnerStaffId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.OwnerGuardian).WithMany().HasForeignKey(x => x.OwnerGuardianId).OnDelete(DeleteBehavior.NoAction);
        b.HasOne(x => x.OwnerStudent).WithMany().HasForeignKey(x => x.OwnerStudentId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class GradebookConfigConfiguration : IEntityTypeConfiguration<GradebookConfig>
{
    public void Configure(EntityTypeBuilder<GradebookConfig> b)
    {
        b.ToTable("GradebookConfigs");
        b.HasIndex(x => new { x.SchoolId, x.ClassroomId }).IsUnique();
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

// ===================== Phase 3: پیکربندی موجودیت‌های بلوغ محصول =====================

public class DocumentTypeConfiguration : IEntityTypeConfiguration<DocumentType>
{
    public void Configure(EntityTypeBuilder<DocumentType> b)
    {
        b.ToTable("DocumentTypes");
        b.Property(x => x.Name).HasMaxLength(150).IsRequired();
        b.Property(x => x.Code).HasMaxLength(50);
        b.Property(x => x.Description).HasMaxLength(500);
        b.Property(x => x.AllowedExtensionsCsv).HasMaxLength(300);
        b.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class DocumentConfiguration : IEntityTypeConfiguration<Document>
{
    public void Configure(EntityTypeBuilder<Document> b)
    {
        b.ToTable("Documents");
        b.Property(x => x.Title).HasMaxLength(250).IsRequired();
        b.Property(x => x.StoredFileName).HasMaxLength(120).IsRequired();
        b.Property(x => x.OriginalFileName).HasMaxLength(250).IsRequired();
        b.Property(x => x.ContentType).HasMaxLength(120);
        b.Property(x => x.Sha256).HasMaxLength(64);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.RejectedReason).HasMaxLength(500);
        b.HasIndex(x => x.StoredFileName).IsUnique();
        b.HasIndex(x => new { x.OwnerType, x.OwnerId });
        b.HasOne(x => x.DocumentType).WithMany().HasForeignKey(x => x.DocumentTypeId).OnDelete(DeleteBehavior.SetNull);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class HomeworkConfiguration : IEntityTypeConfiguration<Homework>
{
    public void Configure(EntityTypeBuilder<Homework> b)
    {
        b.ToTable("Homeworks");
        b.Property(x => x.Title).HasMaxLength(250).IsRequired();
        b.Property(x => x.Description).HasMaxLength(4000);
        b.Property(x => x.ClassroomIdsCsv).HasMaxLength(1000).IsRequired();
        b.Property(x => x.SelectedStudentIdsCsv).HasMaxLength(2000);
        b.Property(x => x.Rubric).HasMaxLength(2000);
        b.Property(x => x.ResourceLinksCsv).HasMaxLength(2000);
        b.Property(x => x.PublicFeedback).HasMaxLength(2000);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class HomeworkSubmissionConfiguration : IEntityTypeConfiguration<HomeworkSubmission>
{
    public void Configure(EntityTypeBuilder<HomeworkSubmission> b)
    {
        b.ToTable("HomeworkSubmissions");
        b.Property(x => x.TextAnswer).HasMaxLength(8000);
        b.Property(x => x.DraftAnswer).HasMaxLength(8000);
        b.Property(x => x.FeedbackPrivate).HasMaxLength(2000);
        b.Property(x => x.RevisionRequestReason).HasMaxLength(1000);
        b.HasOne(x => x.Homework).WithMany(x => x.Submissions).HasForeignKey(x => x.HomeworkId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Restrict);
        // یکتایی: به‌ازای هر تکلیف حداکثر یک ارسال به‌ازای هر دانش‌آموز
        b.HasIndex(x => new { x.HomeworkId, x.StudentId }).IsUnique();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

/// <summary>
/// OR-06.2 TASK 01: تفویض صریح تصحیح تکلیف. ایندکس فیلترشده فقط برای رکوردهای فعال؛
/// پیکربندی، بی‌اثر بودن در Authorization را تضمین نمی‌کند — لایهٔ سرویس نیز اعتبار می‌سنجد.
/// </summary>
public class HomeworkGradingDelegationConfiguration : IEntityTypeConfiguration<HomeworkGradingDelegation>
{
    public void Configure(EntityTypeBuilder<HomeworkGradingDelegation> b)
    {
        b.ToTable("HomeworkGradingDelegations");
        b.Property(x => x.ReasonFa).HasMaxLength(1000).IsRequired();
        b.HasIndex(x => new { x.SchoolId, x.HomeworkId, x.DelegateStaffId, x.IsActive });
        b.HasOne(x => x.Homework).WithMany().HasForeignKey(x => x.HomeworkId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.DelegateStaff).WithMany().HasForeignKey(x => x.DelegateStaffId).OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class HomeworkSubmissionLogConfiguration : IEntityTypeConfiguration<HomeworkSubmissionLog>
{
    public void Configure(EntityTypeBuilder<HomeworkSubmissionLog> b)
    {
        b.ToTable("HomeworkSubmissionLogs");
        b.Property(x => x.Action).HasMaxLength(50).IsRequired();
        b.Property(x => x.FromStatus).HasMaxLength(40);
        b.Property(x => x.ToStatus).HasMaxLength(40);
        b.Property(x => x.Note).HasMaxLength(2000);
        b.HasIndex(x => new { x.HomeworkId, x.StudentId });
    }
}

public class LearningContentConfiguration : IEntityTypeConfiguration<LearningContent>
{
    public void Configure(EntityTypeBuilder<LearningContent> b)
    {
        b.ToTable("LearningContents");
        b.Property(x => x.Title).HasMaxLength(250).IsRequired();
        b.Property(x => x.Description).HasMaxLength(4000);
        b.Property(x => x.Chapter).HasMaxLength(150);
        b.Property(x => x.ClassroomIdsCsv).HasMaxLength(1000);
        b.Property(x => x.MaterialLinksCsv).HasMaxLength(2000);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId).OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
public class VirtualClassServerConfiguration : IEntityTypeConfiguration<VirtualClassServer>
{
    public void Configure(EntityTypeBuilder<VirtualClassServer> b)
    {
        b.ToTable("VirtualClassServers");
        b.Property(x => x.Title).HasMaxLength(150).IsRequired();
        b.Property(x => x.ServerUrl).HasMaxLength(300).IsRequired();
        b.Property(x => x.ApiEndpoint).HasMaxLength(300);
        // Secret رمزنگاری‌شده (DataProtection) — طول آوانت‌آرین بر پایه خروجی رمزنگاری
        b.Property(x => x.SharedSecretProtected).HasMaxLength(2000);
        b.Property(x => x.LastTestMessage).HasMaxLength(500);
        b.HasIndex(x => new { x.SchoolId, x.IsActive });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class VirtualClassSessionConfiguration : IEntityTypeConfiguration<VirtualClassSession>
{
    public void Configure(EntityTypeBuilder<VirtualClassSession> b)
    {
        b.ToTable("VirtualClassSessions");
        b.Property(x => x.Title).HasMaxLength(250);
        b.Property(x => x.ProviderMeetingId).HasMaxLength(120);
        b.Property(x => x.ModeratorUrl).HasMaxLength(600);
        b.Property(x => x.CancelledReason).HasMaxLength(500);
        b.Property(x => x.FailureReason).HasMaxLength(500);
        b.HasOne(x => x.Server).WithMany().HasForeignKey(x => x.ServerId).OnDelete(DeleteBehavior.SetNull);
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.TeacherStaff).WithMany().HasForeignKey(x => x.TeacherStaffId).OnDelete(DeleteBehavior.SetNull);
        b.HasIndex(x => new { x.ClassroomId, x.ScheduledStartUtc });
        b.HasIndex(x => x.Status);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class VirtualClassAttendanceConfiguration : IEntityTypeConfiguration<VirtualClassAttendance>
{
    public void Configure(EntityTypeBuilder<VirtualClassAttendance> b)
    {
        b.ToTable("VirtualClassAttendances");
        b.Property(x => x.Source).HasMaxLength(40);
        b.HasIndex(x => new { x.SessionId, x.UserId });
    }
}

public class SchoolCalendarEventConfiguration : IEntityTypeConfiguration<SchoolCalendarEvent>
{
    public void Configure(EntityTypeBuilder<SchoolCalendarEvent> b)
    {
        b.ToTable("SchoolCalendarEvents");
        b.Property(x => x.Title).HasMaxLength(250).IsRequired();
        b.Property(x => x.Description).HasMaxLength(2000);
        b.Property(x => x.Location).HasMaxLength(200);
        b.Property(x => x.Organizer).HasMaxLength(200);
        b.Property(x => x.AudienceCsv).HasMaxLength(300);
        b.Property(x => x.ColorHex).HasMaxLength(9);
        // همگام‌سازی خودکار: هر منبع حداکثر یک رویداد (جلوگیری از تولید تکراری)
        b.HasIndex(x => new { x.Source, x.SourceId }).IsUnique()
            .HasFilter("[Source] <> 0 AND [SourceId] IS NOT NULL");
        b.HasIndex(x => new { x.SchoolId, x.StartUtc });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class StudentCardTokenConfiguration : IEntityTypeConfiguration<StudentCardToken>
{
    public void Configure(EntityTypeBuilder<StudentCardToken> b)
    {
        b.ToTable("StudentCardTokens");
        b.Property(x => x.Token).HasMaxLength(64).IsRequired();
        b.HasIndex(x => x.Token).IsUnique();
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class StudentEnrollmentConfiguration : IEntityTypeConfiguration<StudentEnrollment>
{
    public void Configure(EntityTypeBuilder<StudentEnrollment> b)
    {
        b.ToTable("StudentEnrollments");
        b.Property(x => x.ReasonFa).HasMaxLength(500);
        b.Property(x => x.PreviousSchoolName).HasMaxLength(200);
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId).OnDelete(DeleteBehavior.SetNull);
        // Phase 7.1.3.1 §5 — جلوگیری از ثبت‌نام قطعی تکراری دانش‌آموز در یک سال تحصیلی (ایندکس یکتای filtreshold؛ سازگار با سوابق تاریخی IsCurrent=0 و رکوردهای حذف‌شده)
        b.HasIndex(x => new { x.StudentId, x.AcademicYearId }).IsUnique()
            .HasFilter("[IsCurrent] = 1 AND [IsDeleted] = 0")
            .HasDatabaseName("UX_StudentEnrollments_CurrentPerStudentYear");
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
// ===================== Phase 6: سلامت و انضباط (داده حساس) =====================

public class StudentHealthRecordConfiguration : IEntityTypeConfiguration<StudentHealthRecord>
{
    public void Configure(EntityTypeBuilder<StudentHealthRecord> b)
    {
        b.ToTable("StudentHealthRecords");
        b.Property(x => x.AllergiesOrSensitivities).HasMaxLength(1000);
        b.Property(x => x.PhysicalActivityLimitations).HasMaxLength(1000);
        b.Property(x => x.ConditionsRequiringAttention).HasMaxLength(2000);
        b.Property(x => x.EmergencyInstructions).HasMaxLength(2000);
        b.Property(x => x.HealthOfficerNotes).HasMaxLength(2000);
        b.HasIndex(x => new { x.SchoolId, x.StudentId });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class StudentDisciplineRecordConfiguration : IEntityTypeConfiguration<StudentDisciplineRecord>
{
    public void Configure(EntityTypeBuilder<StudentDisciplineRecord> b)
    {
        b.ToTable("StudentDisciplineRecords");
        b.Property(x => x.Title).HasMaxLength(250).IsRequired();
        b.Property(x => x.Description).HasMaxLength(2000);
        b.Property(x => x.ActionTaken).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.StudentId, x.Date });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
