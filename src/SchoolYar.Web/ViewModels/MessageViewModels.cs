namespace SchoolYar.Web.ViewModels;

public class MessageListRow
{
    public Guid Id { get; set; }
    public string Title { get; set; } = string.Empty;
    public string Body { get; set; } = string.Empty;
    public string TypeFa { get; set; } = string.Empty;
    public string? LinkUrl { get; set; }
    public string CreatedAtJalali { get; set; } = string.Empty;
    public bool IsRead { get; set; }
}