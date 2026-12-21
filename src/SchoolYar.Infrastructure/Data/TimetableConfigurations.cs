using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

// ===================== فاز ۳: برنامه هفتگی و دروس =====================
public class SubjectConfiguration : IEntityTypeConfiguration<Subject>
{
    public void Configure(EntityTypeBuilder<Subject> b)
    {
        b.ToTable("Subjects");
        b.Property(x => x.Name).HasMaxLength(100).IsRequired();
        b.Property(x => x.Code).HasMaxLength(30);
        // OR-05 TASK A05: ضریب درس در معدل وزنی — پیش‌فرض ۱ برای دادهٔ موجود و دروس جدید
        b.Property(x => x.Coefficient).HasPrecision(6, 2).HasDefaultValue(1m);
        b.HasIndex(x => new { x.SchoolId, x.Name }).IsUnique();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class ScheduleSlotConfiguration : IEntityTypeConfiguration<ScheduleSlot>
{
    public void Configure(EntityTypeBuilder<ScheduleSlot> b)
    {
        b.ToTable("ScheduleSlots");
        b.Property(x => x.Room).HasMaxLength(50);
        // ایندکس‌های کمکی برای جستجوی برنامه کلاس/معلم (یکگانگی منطقی در لایه کنترل)
        b.HasIndex(x => new { x.SchoolId, x.ClassroomId, x.DayOfWeek, x.PeriodIndex });
        b.HasIndex(x => new { x.SchoolId, x.TeacherStaffId, x.DayOfWeek, x.PeriodIndex });
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Subject).WithMany().HasForeignKey(x => x.SubjectId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.TeacherStaff).WithMany().HasForeignKey(x => x.TeacherStaffId)
            .OnDelete(DeleteBehavior.SetNull);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}