using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;

namespace SchoolYar.Infrastructure.Data;

/// <summary>Phase 7.1.2 — پیکربندی سرپرستان درخواست پذیرش و یادداشت‌های کارشناس.</summary>
public class AdmissionGuardianConfiguration : IEntityTypeConfiguration<AdmissionGuardian>
{
    public void Configure(EntityTypeBuilder<AdmissionGuardian> b)
    {
        b.Property(x => x.FullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.Mobile).HasMaxLength(20).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(500);
        b.HasIndex(x => x.AdmissionRequestId);
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Guardian).WithMany().HasForeignKey(x => x.GuardianId)
            .OnDelete(DeleteBehavior.SetNull);
    }
}

/// <summary>Phase 7.1.2 — پیکربندی یادداشت‌های پذیرش.</summary>
public class AdmissionNoteConfiguration : IEntityTypeConfiguration<AdmissionNote>
{
    public void Configure(EntityTypeBuilder<AdmissionNote> b)
    {
        b.Property(x => x.Text).IsRequired();
        b.HasIndex(x => x.AdmissionRequestId);
        b.HasOne(x => x.AdmissionRequest).WithMany().HasForeignKey(x => x.AdmissionRequestId)
            .OnDelete(DeleteBehavior.Restrict);
    }
}