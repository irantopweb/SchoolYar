using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

// ===================== OR-06 TASK 03: ساعت‌بندی واقعی مدرسه (زنگ‌ها) =====================
public class SchoolBellPeriodConfiguration : IEntityTypeConfiguration<SchoolBellPeriod>
{
    public void Configure(EntityTypeBuilder<SchoolBellPeriod> b)
    {
        b.ToTable("SchoolBellPeriods");
        b.Property(x => x.Title).HasMaxLength(100).IsRequired();
        b.Property(x => x.Kind).HasConversion<int>();
        // ایندکس کمکی برای خواندن الگوی یک مدرسه/سال/روز
        b.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.DayOfWeek, x.OrderIndex });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

// OR-06 TASK 03 (ادامه): استثناهای تاریخ‌محور (تعطیلی / برنامهٔ امتحانات / تغییر موقت)
public class SchoolBellScheduleOverrideConfiguration : IEntityTypeConfiguration<SchoolBellScheduleOverride>
{
    public void Configure(EntityTypeBuilder<SchoolBellScheduleOverride> b)
    {
        b.ToTable("SchoolBellScheduleOverrides");
        b.Property(x => x.Title).HasMaxLength(120).IsRequired();
        b.Property(x => x.Note).HasMaxLength(500);
        b.Property(x => x.Kind).HasConversion<int>();
        b.HasIndex(x => new { x.SchoolId, x.FromDate, x.ToDate });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
