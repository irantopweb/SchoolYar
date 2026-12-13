namespace SchoolYar.Domain.Common;

/// <summary>
/// پایه موجودیت‌های قابل ممیزی با حذف منطقی و کنترل هم‌زمانی خوش‌بینانه.
/// </summary>
public abstract class AuditableEntity : ISoftDeletable
{
    public Guid Id { get; set; } = Guid.NewGuid();

    public DateTime CreatedAt { get; set; }
    public Guid? CreatedBy { get; set; }
    public DateTime? UpdatedAt { get; set; }
    public Guid? UpdatedBy { get; set; }
    public bool IsDeleted { get; set; }
    public DateTime? DeletedAt { get; set; }
    public Guid? DeletedBy { get; set; }

    /// <summary>توکن هم‌زمانی خوش‌بینانه (rowversion در SQL Server).</summary>
    public byte[]? RowVersion { get; set; }
}

public interface ISoftDeletable
{
    bool IsDeleted { get; set; }
    DateTime? DeletedAt { get; set; }
    Guid? DeletedBy { get; set; }
}