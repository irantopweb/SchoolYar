using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

// ===== Phase 7.1.5.1.1 — پیکربندی EF تنظیمات مالی و تعرفه‌های شهریه =====
// رفتار FKها: Restrict (مطابق قرارداد موجود EntityConfigurations.cs) — از Cascade Delete غیرضروری
// و خطای SQL Server Multiple Cascade Paths (1785) پرهیز می‌شود. حذف رکوردها همیشه نرم است.

public class SchoolFinancialSettingsConfiguration : IEntityTypeConfiguration<SchoolFinancialSettings>
{
    public void Configure(EntityTypeBuilder<SchoolFinancialSettings> b)
    {
        b.ToTable("SchoolFinancialSettings");
        b.Property(x => x.BaseCurrencyFa).HasMaxLength(20);
        b.Property(x => x.FamilyNotesFa).HasMaxLength(1000);
        b.Property(x => x.MinEnrollPrepayment).HasPrecision(18, 2);
        b.Property(x => x.MaxEnrollDebt).HasPrecision(18, 2);
        b.HasIndex(x => x.SchoolId);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class TuitionTariffConfiguration : IEntityTypeConfiguration<TuitionTariff>
{
    public void Configure(EntityTypeBuilder<TuitionTariff> b)
    {
        b.ToTable("TuitionTariffs");
        b.Property(x => x.TitleFa).IsRequired().HasMaxLength(200);
        b.Property(x => x.DescriptionFa).HasMaxLength(1000);
        b.Property(x => x.Amount).HasPrecision(18, 2);
        b.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.GradeLevel });
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}