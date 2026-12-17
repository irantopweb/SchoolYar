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

// ===================== Phase 2: بازبرنامه‌ریزی اضطراری و رخدادهَا =====================
public class SchoolEventConfiguration : IEntityTypeConfiguration<SchoolEvent>
{
    public void Configure(EntityTypeBuilder<SchoolEvent> b)
    {
        b.ToTable("SchoolEvents");
        b.Property(x => x.ReasonFa).HasMaxLength(1000).IsRequired();
        b.Property(x => x.ScopeJson).HasColumnType("nvarchar(max)");
        b.Property(x => x.NotesFa).HasMaxLength(2000);
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.HasIndex(x => new { x.SchoolId, x.StartAt });
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class RescheduleRunConfiguration : IEntityTypeConfiguration<RescheduleRun>
{
    public void Configure(EntityTypeBuilder<RescheduleRun> b)
    {
        b.ToTable("RescheduleRuns");
        b.Property(x => x.TriggerEventIdsJson).HasColumnType("nvarchar(max)");
        b.Property(x => x.ImpactSummaryJson).HasColumnType("nvarchar(max)");
        b.Property(x => x.ScenariosJson).HasColumnType("nvarchar(max)");
        b.Property(x => x.SelectedScenarioFa).HasMaxLength(100);
        b.Property(x => x.FailureReasonFa).HasMaxLength(2000);
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.HasIndex(x => new { x.SchoolId, x.ValidUntil }); // برای بازگشت خودکار پس از پایان اعتبار
        b.HasOne(x => x.BasePlan).WithMany().HasForeignKey(x => x.BasePlanId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class RescheduleRunEntryConfiguration : IEntityTypeConfiguration<RescheduleRunEntry>
{
    public void Configure(EntityTypeBuilder<RescheduleRunEntry> b)
    {
        b.ToTable("RescheduleRunEntries");
        b.Property(x => x.ScenarioFa).HasMaxLength(100).IsRequired();
        // هر (سناریو، کلاس، روز، زنگ) حداکثر یک زنگ
        b.HasIndex(x => new { x.RunId, x.ScenarioFa, x.ClassroomId, x.DayOfWeek, x.PeriodIndex }).IsUnique();
        b.HasIndex(x => new { x.RunId, x.ScenarioFa });
        b.HasIndex(x => new { x.SchoolId, x.ClassroomId });
        b.HasOne(x => x.Run).WithMany(x => x.Entries).HasForeignKey(x => x.RunId)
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

public class SchoolTimetablePolicyConfiguration : IEntityTypeConfiguration<SchoolTimetablePolicy>
{
    public void Configure(EntityTypeBuilder<SchoolTimetablePolicy> b)
    {
        b.ToTable("SchoolTimetablePolicies");
        b.Property(x => x.BreakPeriodsCsv).HasMaxLength(50);
        b.HasIndex(x => x.SchoolId).IsUnique(); // یک سیاست به‌ازای هر مدرسه
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class PhysicalSpaceConfiguration : IEntityTypeConfiguration<PhysicalSpace>
{
    public void Configure(EntityTypeBuilder<PhysicalSpace> b)
    {
        b.ToTable("PhysicalSpaces");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.HasIndex(x => new { x.SchoolId, x.Type });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}