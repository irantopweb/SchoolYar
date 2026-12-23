using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

// ===================== OR-06 TASK 07: اسنپ‌شات کارنامهٔ رسمی =====================
public class ReportCardSnapshotConfiguration : IEntityTypeConfiguration<ReportCardSnapshot>
{
    public void Configure(EntityTypeBuilder<ReportCardSnapshot> b)
    {
        b.ToTable("ReportCardSnapshots");
        b.Property(x => x.StudentName).HasMaxLength(200).IsRequired();
        b.Property(x => x.FileNumber).HasMaxLength(50).IsRequired();
        b.Property(x => x.AcademicYearTitle).HasMaxLength(100).IsRequired();
        b.Property(x => x.ClassName).HasMaxLength(100);
        b.Property(x => x.PolicyNoteFa).HasMaxLength(500);
        b.Property(x => x.CorrectionReasonFa).HasMaxLength(500);
        b.Property(x => x.IssuedByNameFa).HasMaxLength(150);
        b.Property(x => x.IssuedByUserId).HasMaxLength(100);
        b.Property(x => x.Gpa).HasPrecision(5, 2);
        b.Property(x => x.WeightedGpa).HasPrecision(5, 2);
        b.Property(x => x.Status).HasConversion<int>();
        b.Property(x => x.PayloadJson).HasColumnType("nvarchar(max)").IsRequired();
        b.HasIndex(x => new { x.SchoolId, x.StudentId, x.Version });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}
