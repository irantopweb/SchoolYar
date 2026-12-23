using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using SchoolYar.Domain.Entities;
using SchoolYar.Domain.Security;

namespace SchoolYar.Infrastructure.Data;

public class SchoolConfiguration : IEntityTypeConfiguration<School>
{
    public void Configure(EntityTypeBuilder<School> b)
    {
        b.ToTable("Schools");
        b.Property(x => x.Name).HasMaxLength(200).IsRequired();
        b.Property(x => x.ShortName).HasMaxLength(50);
        b.Property(x => x.EducationLevels).HasMaxLength(100);
        b.Property(x => x.Phone).HasMaxLength(20);
        b.Property(x => x.Email).HasMaxLength(256);
        b.Property(x => x.Currency).HasMaxLength(20);
        b.Property(x => x.TimeZoneId).HasMaxLength(50);
        b.Property(x => x.PrincipalName).HasMaxLength(120);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.LogoPath).HasMaxLength(300);
        b.HasIndex(x => x.Name).IsUnique();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AcademicYearConfiguration : IEntityTypeConfiguration<AcademicYear>
{
    public void Configure(EntityTypeBuilder<AcademicYear> b)
    {
        b.ToTable("AcademicYears");
        b.Property(x => x.Title).HasMaxLength(20).IsRequired();
        b.HasIndex(x => new { x.SchoolId, x.StartJalaliYear }).IsUnique();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class ClassroomConfiguration : IEntityTypeConfiguration<Classroom>
{
    public void Configure(EntityTypeBuilder<Classroom> b)
    {
        b.ToTable("Classrooms");
        b.Property(x => x.Name).HasMaxLength(50).IsRequired();
        b.HasIndex(x => new { x.SchoolId, x.AcademicYearId, x.Name }).IsUnique();
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class StudentConfiguration : IEntityTypeConfiguration<Student>
{
    public void Configure(EntityTypeBuilder<Student> b)
    {
        b.ToTable("Students");
        b.Property(x => x.FileNumber).HasMaxLength(30).IsRequired();
        b.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
        b.Property(x => x.LastName).HasMaxLength(100).IsRequired();
        b.Property(x => x.NationalId).HasMaxLength(10);
        b.Property(x => x.BirthPlace).HasMaxLength(100);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.PhotoPath).HasMaxLength(300);
        b.HasIndex(x => new { x.SchoolId, x.FileNumber }).IsUnique();
        b.HasIndex(x => x.NationalId);
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class GuardianConfiguration : IEntityTypeConfiguration<Guardian>
{
    public void Configure(EntityTypeBuilder<Guardian> b)
    {
        b.ToTable("Guardians");
        b.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
        b.Property(x => x.LastName).HasMaxLength(100).IsRequired();
        b.Property(x => x.NationalId).HasMaxLength(10);
        b.Property(x => x.Mobile).HasMaxLength(11).IsRequired();
        b.Property(x => x.Occupation).HasMaxLength(100);
        b.Property(x => x.Address).HasMaxLength(500);
        b.Property(x => x.Email).HasMaxLength(256);
        b.HasIndex(x => new { x.SchoolId, x.Mobile });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class StudentGuardianConfiguration : IEntityTypeConfiguration<StudentGuardian>
{
    public void Configure(EntityTypeBuilder<StudentGuardian> b)
    {
        b.ToTable("StudentGuardians");
        b.HasIndex(x => new { x.StudentId, x.GuardianId }).IsUnique();
        b.HasOne(x => x.Student).WithMany(x => x.GuardianLinks).HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Guardian).WithMany(x => x.StudentLinks).HasForeignKey(x => x.GuardianId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class StaffMemberConfiguration : IEntityTypeConfiguration<StaffMember>
{
    public void Configure(EntityTypeBuilder<StaffMember> b)
    {
        b.ToTable("StaffMembers");
        b.Property(x => x.FirstName).HasMaxLength(100).IsRequired();
        b.Property(x => x.LastName).HasMaxLength(100).IsRequired();
        b.Property(x => x.NationalId).HasMaxLength(10);
        b.Property(x => x.Mobile).HasMaxLength(11).IsRequired();
        b.HasIndex(x => new { x.SchoolId, x.Mobile });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AdmissionRequestConfiguration : IEntityTypeConfiguration<AdmissionRequest>
{
    public void Configure(EntityTypeBuilder<AdmissionRequest> b)
    {
        b.ToTable("AdmissionRequests");
        b.Property(x => x.ApplicantFirstName).HasMaxLength(100).IsRequired();
        b.Property(x => x.ApplicantLastName).HasMaxLength(100).IsRequired();
        b.Property(x => x.NationalId).HasMaxLength(10);
        b.Property(x => x.GuardianFullName).HasMaxLength(200).IsRequired();
        b.Property(x => x.GuardianMobile).HasMaxLength(11).IsRequired();
        b.Property(x => x.Notes).HasMaxLength(1000);
        b.Property(x => x.RejectionReason).HasMaxLength(500);
        // Phase 7.1.1 — فیلدهای ویزارد پذیرش (افزایشی؛ بدون تغییر ساختار موجود)
        b.Property(x => x.PreviousSchoolName).HasMaxLength(200);
        b.Property(x => x.HowHeardAboutSchool).HasMaxLength(200);
        b.Property(x => x.InternalNote).HasMaxLength(1000);
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.AssignedClassroom).WithMany().HasForeignKey(x => x.AssignedClassroomId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class AppMessageConfiguration : IEntityTypeConfiguration<AppMessage>
{
    public void Configure(EntityTypeBuilder<AppMessage> b)
    {
        b.ToTable("Messages");
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Body).HasMaxLength(2000).IsRequired();
        b.Property(x => x.LinkUrl).HasMaxLength(500);
        b.Property(x => x.DedupeKey).HasMaxLength(200);
        b.HasIndex(x => new { x.RecipientUserId, x.IsRead });
        // یکتاسازی dedupe به‌ازای هر گیرنده؛ یک رویداد می‌تواند به چند گیرنده پیام بفرستد
        b.HasIndex(x => new { x.RecipientUserId, x.DedupeKey }).IsUnique();
    }
}

public class AuditLogConfiguration : IEntityTypeConfiguration<AuditLog>
{
    public void Configure(EntityTypeBuilder<AuditLog> b)
    {
        b.ToTable("AuditLogs");
        b.Property(x => x.EntityType).HasMaxLength(100).IsRequired();
        b.Property(x => x.EntityId).HasMaxLength(64).IsRequired();
        b.Property(x => x.UserName).HasMaxLength(200);
        b.Property(x => x.ActiveRole).HasMaxLength(50);
        b.Property(x => x.CorrelationId).HasMaxLength(64);
        b.Property(x => x.SummaryFa).HasMaxLength(1000);
        b.HasIndex(x => new { x.EntityType, x.EntityId });
        b.HasIndex(x => x.OccurredAt);
    }
}

public class ErrorLogConfiguration : IEntityTypeConfiguration<ErrorLog>
{
    public void Configure(EntityTypeBuilder<ErrorLog> b)
    {
        b.ToTable("ErrorLogs");
        b.Property(x => x.ExceptionType).HasMaxLength(300).IsRequired();
        b.Property(x => x.Message).HasMaxLength(2000).IsRequired();
        b.Property(x => x.Path).HasMaxLength(500);
        b.Property(x => x.HttpMethod).HasMaxLength(10);
        b.Property(x => x.AppVersion).HasMaxLength(50);
        b.Property(x => x.CorrelationId).HasMaxLength(64);
        b.Property(x => x.ResolutionNote).HasMaxLength(2000);
        b.HasIndex(x => x.ErrorId).IsUnique();
        b.HasIndex(x => x.OccurredAt);
    }
}

public class UserSchoolRoleConfiguration : IEntityTypeConfiguration<UserSchoolRole>
{
    public void Configure(EntityTypeBuilder<UserSchoolRole> b)
    {
        b.ToTable("UserSchoolRoles");
        b.Property(x => x.Role).HasMaxLength(50).IsRequired();
        b.HasIndex(x => new { x.SchoolId, x.UserId, x.Role }).IsUnique();
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class RolePermissionConfiguration : IEntityTypeConfiguration<RolePermission>
{
    public void Configure(EntityTypeBuilder<RolePermission> b)
    {
        b.ToTable("RolePermissions");
        b.Property(x => x.Role).HasMaxLength(50).IsRequired();
        b.Property(x => x.Permission).HasMaxLength(100).IsRequired();
        b.HasIndex(x => new { x.Role, x.Permission }).IsUnique();
    }
}

// ===================== فاز ۲-A: حضور و غیاب =====================
public class AttendanceRecordConfiguration : IEntityTypeConfiguration<AttendanceRecord>
{
    public void Configure(EntityTypeBuilder<AttendanceRecord> b)
    {
        b.ToTable("AttendanceRecords");
        b.Property(x => x.Note).HasMaxLength(500);
        // به‌ازای هر دانش‌آموز حداکثر یک رکورد در هر روز
        b.HasIndex(x => new { x.StudentId, x.Date }).IsUnique();
        b.HasIndex(x => new { x.SchoolId, x.Date });
        b.HasIndex(x => new { x.SchoolId, x.ClassroomId, x.Date });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

/// <summary>OR-06.1 TASK 04: حضور به‌تفکیک هر جلسه/زنگ — جدول مستقل از حضور روزانه.</summary>
public class LessonAttendanceRecordConfiguration : IEntityTypeConfiguration<LessonAttendanceRecord>
{
    public void Configure(EntityTypeBuilder<LessonAttendanceRecord> b)
    {
        b.ToTable("LessonAttendanceRecords");
        b.Property(x => x.Note).HasMaxLength(500);
        // به‌ازای هر دانش‌آموز حداکثر یک رکورد در هر جلسهٔ همان روز
        b.HasIndex(x => new { x.StudentId, x.Date, x.PeriodIndex }).IsUnique();
        b.HasIndex(x => new { x.SchoolId, x.ClassroomId, x.Date });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

// ===================== فاز ۲-A: مالی و شهریه =====================
public class TuitionInvoiceConfiguration : IEntityTypeConfiguration<TuitionInvoice>
{
    public void Configure(EntityTypeBuilder<TuitionInvoice> b)
    {
        b.ToTable("TuitionInvoices");
        b.Property(x => x.TotalAmount).HasPrecision(18, 0);
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasIndex(x => new { x.SchoolId, x.StudentId });
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class InstallmentConfiguration : IEntityTypeConfiguration<Installment>
{
    public void Configure(EntityTypeBuilder<Installment> b)
    {
        b.ToTable("Installments");
        b.Property(x => x.Amount).HasPrecision(18, 0);
        b.HasIndex(x => new { x.InvoiceId, x.Sequence }).IsUnique();
        b.HasIndex(x => new { x.SchoolId, x.DueDate });
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.HasOne(x => x.Invoice).WithMany(x => x.Installments).HasForeignKey(x => x.InvoiceId)
            .OnDelete(DeleteBehavior.Cascade);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> b)
    {
        b.ToTable("Payments");
        b.Property(x => x.Amount).HasPrecision(18, 0);
        b.Property(x => x.Reference).HasMaxLength(100);
        b.Property(x => x.Description).HasMaxLength(500);
        b.HasIndex(x => new { x.SchoolId, x.InvoiceId });
        b.HasIndex(x => new { x.SchoolId, x.PaidAt });
        b.HasOne(x => x.Invoice).WithMany(x => x.Payments).HasForeignKey(x => x.InvoiceId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class ExpenseConfiguration : IEntityTypeConfiguration<Expense>
{
    public void Configure(EntityTypeBuilder<Expense> b)
    {
        b.ToTable("Expenses");
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Amount).HasPrecision(18, 0);
        b.Property(x => x.Description).HasMaxLength(1000);
        b.Property(x => x.ApprovalNote).HasMaxLength(500);
        b.HasIndex(x => new { x.SchoolId, x.Status });
        b.HasIndex(x => new { x.SchoolId, x.Date });
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

// ===================== فاز ۲-A: ارزشیابی و نمرات =====================
public class ExamConfiguration : IEntityTypeConfiguration<Exam>
{
    public void Configure(EntityTypeBuilder<Exam> b)
    {
        b.ToTable("Exams");
        b.Property(x => x.Title).HasMaxLength(200).IsRequired();
        b.Property(x => x.Subject).HasMaxLength(100).IsRequired();
        b.Property(x => x.MaxScore).HasPrecision(6, 2);
        b.HasIndex(x => new { x.SchoolId, x.ClassroomId, x.Date });
        b.HasOne(x => x.Classroom).WithMany().HasForeignKey(x => x.ClassroomId)
            .OnDelete(DeleteBehavior.Restrict);
        b.HasOne(x => x.AcademicYear).WithMany().HasForeignKey(x => x.AcademicYearId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}

public class ScoreConfiguration : IEntityTypeConfiguration<Score>
{
    public void Configure(EntityTypeBuilder<Score> b)
    {
        b.ToTable("Scores");
        b.Property(x => x.ScoreValue).HasPrecision(6, 2);
        b.Property(x => x.Comment).HasMaxLength(500);
        // به‌ازای هر دانش‌آموز حداکثر یک نمره در هر آزمون
        b.HasIndex(x => new { x.ExamId, x.StudentId }).IsUnique();
        b.HasIndex(x => new { x.SchoolId, x.StudentId });
        b.HasOne(x => x.Exam).WithMany(x => x.Scores).HasForeignKey(x => x.ExamId)
            .OnDelete(DeleteBehavior.Cascade);
        b.HasOne(x => x.Student).WithMany().HasForeignKey(x => x.StudentId)
            .OnDelete(DeleteBehavior.Restrict);
        b.Property(x => x.RowVersion).IsRowVersion();
    }
}