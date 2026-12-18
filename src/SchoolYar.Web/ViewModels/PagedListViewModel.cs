namespace SchoolYar.Web.ViewModels;

/// <summary>فهرست صفحه‌بندی‌شده با پارامترهای حفظ‌شده برای ناوبری (بند 07.07).</summary>
public class PagedListViewModel<T>
{
    public required IReadOnlyList<T> Items { get; init; }
    public int TotalCount { get; init; }
    public int Page { get; init; } = 1;
    public int PageSize { get; init; } = 25;
    public int TotalPages => PageSize <= 0 ? 1 : (int)Math.Ceiling(TotalCount / (double)PageSize);
    public bool HasPrevious => Page > 1;
    public bool HasNext => Page < TotalPages;

    public static readonly int[] AllowedPageSizes = [10, 25, 50, 100];
}

/// <summary>پارامترهای مشترک فهرست‌ها: جستجو، فیلتر، مرتب‌سازی، صفحه‌بندی.</summary>
public class ListQueryParameters
{
    public string? Search { get; set; }
    public string SortBy { get; set; } = string.Empty;
    public bool SortDescending { get; set; }
    public int Page { get; set; } = 1;
    public int PageSize { get; set; } = 25;
    public string? Status { get; set; }
    // فیلترهای Phase 6 (فهرست دانش‌آموزان) — اختیاری و قابل حفظ در ناوبری.
    public string? YearId { get; set; }
    public string? Grade { get; set; }
    public string? ClassroomId { get; set; }
    public string? Gender { get; set; }
    public string? FileComplete { get; set; }

    public Dictionary<string, string?> ToRouteValues()
    {
        var dict = new Dictionary<string, string?>();
        if (!string.IsNullOrWhiteSpace(Search)) dict["search"] = Search;
        if (!string.IsNullOrWhiteSpace(SortBy)) dict["sortBy"] = SortBy;
        if (SortDescending) dict["sortDesc"] = "1";
        if (Page > 1) dict["page"] = Page.ToString();
        if (PageSize != 25) dict["pageSize"] = PageSize.ToString();
        if (!string.IsNullOrWhiteSpace(Status)) dict["status"] = Status;
        if (!string.IsNullOrWhiteSpace(YearId)) dict["yearId"] = YearId;
        if (!string.IsNullOrWhiteSpace(Grade)) dict["grade"] = Grade;
        if (!string.IsNullOrWhiteSpace(ClassroomId)) dict["classroomId"] = ClassroomId;
        if (!string.IsNullOrWhiteSpace(Gender)) dict["gender"] = Gender;
        if (!string.IsNullOrWhiteSpace(FileComplete)) dict["fileComplete"] = FileComplete;
        return dict;
    }
}