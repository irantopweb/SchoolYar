using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

// ===================== مأموریت هوشمند برنامه‌ریزی: برنامه‌های تولیدشده و ورودی‌ها =====================
public class TimetablePlanConfiguration : IEntityTypeConfiguration<TimetablePlan>
{
    public void Configure(EntityTypeBuilder<TimetablePlan> b)
    {
        b.ToTable("TimetablePlans");
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.ProfileNameFa).HasMaxLength(100);
        b.Property(x => x.FailureReasonFa).HasMaxLength(2000);
        // JSONهای بزرگ (تفکیک نرم/یادداشت‌ها/گزارش امکان‌پذیری) — nvarchar(max)
        b.Property(x => x.SoftBreakdownJson).HasColumnType("nvarchar(max)");
        b.Property(x => x.SolverNotesJson).HasColumnType("nvarchar(max)");
        b.Property(x => x.ValidationViolationsJson).HasColumnType("nvarchar(max)");
        b.Property(x => x.FeasibilityReportJson).HasColumnType("nvarchar(max)");
        b.Property(x => x.WeightsJson).HasColumnType("nvarchar(max)");
        b.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.Status });
        b.HasIndex(x => x.GroupId);
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class TimetablePlanEntryConfiguration : IEntityTypeConfiguration<TimetablePlanEntry>
{
    public void Configure(EntityTypeBuilder<TimetablePlanEntry> b)
    {
        b.ToTable("TimetablePlanEntries");
        // هر (برنامه، کلاس، روز، زنگ) حداکثر یک زنگ — گارد دیتابیزی against تداخل
        b.HasIndex(x => new { x.PlanId, x.ClassroomId, x.DayOfWeek, x.PeriodIndex }).IsUnique();
        b.HasIndex(x => new { x.PlanId, x.TeacherStaffId, x.DayOfWeek, x.PeriodIndex });
        b.HasIndex(x => new { x.SchoolId, x.ClassroomId });
        b.HasOne(x => x.Plan).WithMany(x => x.Entries).HasForeignKey(x => x.PlanId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.TeacherStaff).WithMany().HasForeignKey(x => x.TeacherStaffId)
            .OnDelete(DeleteBehavior.SetNull);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class TeacherQualificationConfiguration : IEntityTypeConfiguration<TeacherQualification>
{
    public void Configure(EntityTypeBuilder<TeacherQualification> b)
    {
        b.ToTable("TeacherQualifications");
        b.HasIndex(x => new { x.StaffMemberId, x.SubjectId }).IsUnique();
        b.HasOne(x => x.StaffMember).WithMany().HasForeignKey(x => x.StaffMemberId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class TeacherAvailabilityConfiguration : IEntityTypeConfiguration<TeacherAvailability>
{
    public void Configure(EntityTypeBuilder<TeacherAvailability> b)
    {
        b.ToTable("TeacherAvailabilities");
        b.HasIndex(x => new { x.StaffMemberId, x.DayOfWeek, x.PeriodIndex }).IsUnique();
        b.HasOne(x => x.StaffMember).WithMany().HasForeignKey(x => x.StaffMemberId)
            .OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class TeacherPreferenceConfiguration : IEntityTypeConfiguration<TeacherPreference>
{
    public void Configure(EntityTypeBuilder<TeacherPreference> b)
    {
        b.ToTable("TeacherPreferences");
        b.Property(x => x.Weight).HasPrecision(6, 2);
        b.HasIndex(x => new { x.StaffMemberId, x.SubjectId }).IsUnique();
        b.HasOne(x => x.StaffMember).WithMany().HasForeignKey(x => x.StaffMemberId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}