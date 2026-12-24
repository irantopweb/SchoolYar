using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

// OR-08.2 — پیکربندی جدول‌های نظام مشاوره (ارجاع، پرونده، جلسه، توصیهٔ منتشرشده)

public class CounselingReferralConfiguration : IEntityTypeConfiguration<CounselingReferral>
{
    public void Configure(EntityTypeBuilder<CounselingReferral> b)
    {
        b.ToTable("CounselingReferrals");
        b.Property(x => x.ReferenceNumber).HasMaxLength(40).IsRequired();
        b.Property(x => x.TitleFa).HasMaxLength(300).IsRequired();
        b.Property(x => x.DescriptionFa).HasMaxLength(3000);
        b.Property(x => x.ReturnReasonFa).HasMaxLength(1000);
        b.Property(x => x.ReviewNoteFa).HasMaxLength(1000);
        // شمارهٔ یکتا در هر مدرسه
        b.HasIndex(x => new { x.SchoolId, x.ReferenceNumber }).IsUnique();
        b.HasIndex(x => new { x.SchoolId, x.StudentId, x.Status });
        b.HasIndex(x => new { x.SchoolId, x.AssignedCounselorStaffId, x.Status });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.AssignedCounselorStaff).WithMany().HasForeignKey(x => x.AssignedCounselorStaffId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class CounselingCaseConfiguration : IEntityTypeConfiguration<CounselingCase>
{
    public void Configure(EntityTypeBuilder<CounselingCase> b)
    {
        b.ToTable("CounselingCases");
        b.Property(x => x.CaseNumber).HasMaxLength(40).IsRequired();
        b.Property(x => x.TitleFa).HasMaxLength(300).IsRequired();
        b.Property(x => x.SupportGoalsFa).HasMaxLength(4000);
        b.Property(x => x.SharedSummaryFa).HasMaxLength(4000);
        b.Property(x => x.ClosureReasonFa).HasMaxLength(2000);
        b.Property(x => x.FinalOutcomeFa).HasMaxLength(4000);
        b.Property(x => x.ReopenReasonFa).HasMaxLength(2000);
        b.HasIndex(x => new { x.SchoolId, x.CaseNumber }).IsUnique();
        // «از تشکیل پروندهٔ تکراری برای یک ارجاع جلوگیری کن»: ارجاع منبع یکتاست
        b.HasIndex(x => x.ReferralId).IsUnique();
        b.HasIndex(x => new { x.SchoolId, x.CounselorStaffId, x.Status });
        b.HasIndex(x => new { x.SchoolId, x.StudentId, x.Status });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Referral).WithMany().HasForeignKey(x => x.ReferralId).OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.CounselorStaff).WithMany().HasForeignKey(x => x.CounselorStaffId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class CounselingSessionConfiguration : IEntityTypeConfiguration<CounselingSession>
{
    public void Configure(EntityTypeBuilder<CounselingSession> b)
    {
        b.ToTable("CounselingSessions");
        b.Property(x => x.SessionSummaryFa).HasMaxLength(4000);
        b.Property(x => x.PrivateNoteFa).HasMaxLength(8000);
        b.Property(x => x.PublicRecommendationFa).HasMaxLength(4000);
        b.Property(x => x.CancelReasonFa).HasMaxLength(1000);
        b.Property(x => x.NextSessionNoteFa).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.CounselorStaffId, x.Status, x.ScheduledStartUtc });
        b.HasIndex(x => new { x.SchoolId, x.CaseId });
        b.HasOne(x => x.Case).WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.CounselorStaff).WithMany().HasForeignKey(x => x.CounselorStaffId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class CounselingActionConfiguration : IEntityTypeConfiguration<CounselingAction>
{
    public void Configure(EntityTypeBuilder<CounselingAction> b)
    {
        b.ToTable("CounselingActions");
        b.Property(x => x.TitleFa).HasMaxLength(300).IsRequired();
        b.Property(x => x.DescriptionFa).HasMaxLength(2000);
        b.Property(x => x.ProgressNoteFa).HasMaxLength(2000);
        b.Property(x => x.ResultFa).HasMaxLength(4000);
        b.HasIndex(x => new { x.SchoolId, x.CaseId, x.Status });
        b.HasIndex(x => new { x.SchoolId, x.Status, x.DueAtUtc });
        b.HasOne(x => x.Case).WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class CounselingRecommendationConfiguration : IEntityTypeConfiguration<CounselingRecommendation>
{
    public void Configure(EntityTypeBuilder<CounselingRecommendation> b)
    {
        b.ToTable("CounselingRecommendations");
        b.Property(x => x.TextFa).HasMaxLength(4000).IsRequired();
        b.HasIndex(x => new { x.SchoolId, x.CaseId, x.Audience, x.IsRevoked });
        b.HasOne(x => x.Case).WithMany().HasForeignKey(x => x.CaseId).OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.PublishedByStaff).WithMany().HasForeignKey(x => x.PublishedByStaffId).OnDelete(DeleteBehavior.NoAction);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
