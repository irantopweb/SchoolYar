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
