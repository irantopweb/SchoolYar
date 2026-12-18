using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

/// <summary>Phase 7.1.3 — پیکربندی رزرو ظرفیت با نگهبان یکتایی سطح دیتابیس (حداکثر یک رزرو فعال به‌ازای هر درخواست).</summary>
public class CapacityReservationConfiguration : IEntityTypeConfiguration<CapacityReservation>
{
    public void Configure(EntityTypeBuilder<CapacityReservation> b)
    {
        b.Property(x => x.ReasonFa).HasMaxLength(500);
        b.HasIndex(x => x.ClassroomId);
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
            .OnDelete(DeleteBehavior.Restrict);
        // جلوگیری از رزرو تکراری فعال برای یک درخواست (پشتیبان سطح دیتابیس در برابر هم‌زمانی)
        b.HasIndex(x => x.AdmissionRequestId).IsUnique()
            .HasFilter("[Status] = 0 AND [IsDeleted] = 0");
    }
}

/// <summary>Phase 7.1.3 — پیکربندی لیست انتظار با نگهبان یکتایی (حداکثر یک ورود فعال به‌ازای هر درخواست).</summary>
public class AdmissionWaitlistEntryConfiguration : IEntityTypeConfiguration<AdmissionWaitlistEntry>
{
    public void Configure(EntityTypeBuilder<AdmissionWaitlistEntry> b)
    {
        b.Property(x => x.ReasonFa).HasMaxLength(500);
        b.Property(x => x.DecisionNoteFa).HasMaxLength(500);
        b.HasIndex(x => new { x.AcademicYearId, x.GradeLevel, x.Status });
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasIndex(x => x.AdmissionRequestId).IsUnique()
            .HasFilter("[Status] = 0 AND [IsDeleted] = 0");
    }
}