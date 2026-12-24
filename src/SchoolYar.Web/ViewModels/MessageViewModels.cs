namespace SchoolYar.Web.ViewModels;

public class MessageListRow
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string TypeFa { get; set; } = string.Empty;
    public string? LinkUrl { get; set; }
    /// <summary>OR-07.2.4 TASK 02: لینک اعلان نامعتبر بود (منبع حذف/در دسترس نیست) — نمایش نده، پیام فارسی نشان بده.</summary>
    public bool LinkInvalid { get; set; }
    public string CreatedAtJalali { get; set; } = string.Empty;
    public bool IsRead { get; set; }
}