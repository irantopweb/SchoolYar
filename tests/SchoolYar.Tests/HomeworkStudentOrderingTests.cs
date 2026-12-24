using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>
/// OR-07.1 TASK 01 — تست‌های متمرکز «مرتب‌سازی اولویت‌دار تکالیف دانش‌آموز» (قواعد خالص):
/// باز-فوری (مهلت گذشته) → باز آینده → انجام‌شده؛ در هر گروه، مهلت نزدیک‌تر اول؛ بدون مهلت آخر.
/// </summary>
public class HomeworkStudentOrderingTests
{
    private static readonly DateTime Now = new(2026, 12, 24, 10, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void NeedsStudentAction_True_ForOpenStatusesOnly_NotLate()
    {
        // OR-07.2 TASK 07: Late = تحویل نهایی با تأخیر (انجام‌شده) — دیگر «در انتظار اقدام» نیست
        Assert.True(HomeworkRules.NeedsStudentAction(SubmissionStatus.NotSubmitted));
        Assert.True(HomeworkRules.NeedsStudentAction(SubmissionStatus.Draft));
        Assert.True(HomeworkRules.NeedsStudentAction(SubmissionStatus.ReturnedForRevision));
        Assert.False(HomeworkRules.NeedsStudentAction(SubmissionStatus.Late));
    }

    [Fact]
    public void NeedsStudentAction_False_ForSubmittedOrDoneStatuses()
    {
        Assert.False(HomeworkRules.NeedsStudentAction(SubmissionStatus.Submitted));
        Assert.False(HomeworkRules.NeedsStudentAction(SubmissionStatus.UnderReview));
        Assert.False(HomeworkRules.NeedsStudentAction(SubmissionStatus.Graded));
        Assert.False(HomeworkRules.NeedsStudentAction(SubmissionStatus.PublishedResult));
    }

    [Fact]
    public void IsSubmittedOrDone_True_ForSubmittedStatuses_IncludingLate()
    {
        // OR-07.2 TASK 07: Late هم «انجام‌شده» است (در بخش «تحویل‌شده/تکمیل‌شده» نمایش داده شود)
        Assert.True(HomeworkRules.IsSubmittedOrDone(SubmissionStatus.Submitted));
        Assert.True(HomeworkRules.IsSubmittedOrDone(SubmissionStatus.Late));
        Assert.True(HomeworkRules.IsSubmittedOrDone(SubmissionStatus.UnderReview));
        Assert.True(HomeworkRules.IsSubmittedOrDone(SubmissionStatus.Graded));
        Assert.True(HomeworkRules.IsSubmittedOrDone(SubmissionStatus.PublishedResult));
        Assert.False(HomeworkRules.IsSubmittedOrDone(SubmissionStatus.NotSubmitted));
    }

    [Fact]
    public void StudentOrderingKey_OverdueOpen_IsHighestPriorityBucketZero()
    {
        var (bucket, _) = HomeworkRules.StudentOrderingKey(SubmissionStatus.NotSubmitted, Now.AddDays(-1), Now);
        Assert.Equal(0, bucket);
    }

    [Fact]
    public void StudentOrderingKey_FutureOpen_IsBucketOne()
    {
        var (bucket, _) = HomeworkRules.StudentOrderingKey(SubmissionStatus.NotSubmitted, Now.AddDays(1), Now);
        Assert.Equal(1, bucket);
    }

    [Fact]
    public void StudentOrderingKey_Submitted_IsBucketTwo()
    {
        var (bucket, _) = HomeworkRules.StudentOrderingKey(SubmissionStatus.Submitted, Now.AddDays(1), Now);
        Assert.Equal(2, bucket);
        var (bucket2, _) = HomeworkRules.StudentOrderingKey(SubmissionStatus.PublishedResult, null, Now);
        Assert.Equal(2, bucket2);
    }

    [Fact]
    public void StudentOrderingKey_NoDueDate_GoesToEndOfItsBucket()
    {
        var (_, keyNoDue) = HomeworkRules.StudentOrderingKey(SubmissionStatus.NotSubmitted, null, Now);
        Assert.Equal(DateTime.MaxValue, keyNoDue);
    }

    [Fact]
    public void SortForStudent_Orders_OverdueOpen_ThenFutureOpen_ThenDone()
    {
        var hwOverdue = Guid.NewGuid();
        var hwFuture = Guid.NewGuid();
        var hwDone = Guid.NewGuid();
        var rows = new (Guid Id, SubmissionStatus Status, DateTime? DueAtUtc)[]
        {
            (hwDone, SubmissionStatus.PublishedResult, Now.AddDays(-2)),
            (hwFuture, SubmissionStatus.NotSubmitted, Now.AddDays(3)),
            (hwOverdue, SubmissionStatus.NotSubmitted, Now.AddDays(-1)),
        };

        var sorted = HomeworkRules.SortForStudent(rows, Now).Select(r => r.Id).ToList();

        Assert.Equal(new[] { hwOverdue, hwFuture, hwDone }, sorted);
    }

    [Fact]
    public void SortForStudent_EarlierDueFirst_WithinSameBucket()
    {
        var hwSoon = Guid.NewGuid();
        var hwLater = Guid.NewGuid();
        var rows = new (Guid Id, SubmissionStatus Status, DateTime? DueAtUtc)[]
        {
            (hwLater, SubmissionStatus.NotSubmitted, Now.AddDays(5)),
            (hwSoon, SubmissionStatus.NotSubmitted, Now.AddDays(1)),
        };
        var sorted = HomeworkRules.SortForStudent(rows, Now).Select(r => r.Id).ToList();
        Assert.Equal(new[] { hwSoon, hwLater }, sorted);
    }

    [Fact]
    public void SortForStudent_LateStatusIsDone_OrdertsWithSubmittedBucket()
    {
        // OR-07.2 TASK 07: Late = انجام‌شده (bucket 2) و دیگر در صف «باز» نیست
        var hwLate = Guid.NewGuid();
        var hwDone = Guid.NewGuid();
        var hwOpen = Guid.NewGuid();
        var rows = new (Guid Id, SubmissionStatus Status, DateTime? DueAtUtc)[]
        {
            (hwDone, SubmissionStatus.Graded, Now.AddDays(10)),
            (hwLate, SubmissionStatus.Late, Now.AddDays(-3)),
            (hwOpen, SubmissionStatus.NotSubmitted, Now.AddDays(1)),
        };
        var sorted = HomeworkRules.SortForStudent(rows, Now).Select(r => r.Id).ToList();
        // باز آینده (bucket 1) قبل از هر دو انجام‌شده (bucket 2)؛ درون bucket 2 ترتیب بر اساس مهلت: Late دیروز قبل از Graded آینده
        Assert.Equal(new[] { hwOpen, hwLate, hwDone }, sorted);
    }

    // ---------- OR-07.1 TASK 01: CanSaveDraft (سیاست یکپارچهٔ پیش‌نویس) ----------

    private static Homework Hw(HomeworkStatus status = HomeworkStatus.Published, bool allowLate = true)
        => new() { Title = "t", Status = status, AllowLateSubmission = allowLate };

    [Theory]
    [InlineData(SubmissionStatus.NotSubmitted, true)]
    [InlineData(SubmissionStatus.Draft, true)]
    [InlineData(SubmissionStatus.ReturnedForRevision, true)]
    [InlineData(SubmissionStatus.Late, false)]      // OR-07.2 TASK 07: Late قفل است
    [InlineData(SubmissionStatus.Submitted, false)]
    [InlineData(SubmissionStatus.UnderReview, false)]
    [InlineData(SubmissionStatus.Graded, false)]
    [InlineData(SubmissionStatus.PublishedResult, false)]
    public void CanSaveDraft_OnlyWhenStudentCanStillAct(SubmissionStatus status, bool expected)
        => Assert.Equal(expected, HomeworkRules.CanSaveDraft(Hw(), status));

    [Fact]
    public void CanSaveDraft_False_WhenHomeworkNotPublishedOrClosed()
    {
        Assert.False(HomeworkRules.CanSaveDraft(Hw(HomeworkStatus.Draft), SubmissionStatus.NotSubmitted));
        Assert.True(HomeworkRules.CanSaveDraft(Hw(HomeworkStatus.Closed), SubmissionStatus.NotSubmitted));
    }

    // ---------- OR-07.1 TASK 01: IsSuspiciousDueDate (ابزار اصلاح تاریخ نامعتبر) ----------

    [Theory]
    [InlineData(null, false)]
    [InlineData("2026-12-31T20:29:00", false)]
    [InlineData("2027-01-15T10:00:00", false)]
    [InlineData("1405-10-03T20:29:00", true)]  // سال شمسی به‌جای میلادی
    [InlineData("0784-07-03T00:00:00", true)]  // سال ناممکن ۰۷۸۴
    [InlineData("1850-01-01T00:00:00", true)]
    [InlineData("2200-01-01T00:00:00", true)]
    public void IsSuspiciousDueDate_FlagsImplausibleYears(string? iso, bool expected)
    {
        DateTime? due = iso is null ? null : DateTime.Parse(iso, System.Globalization.CultureInfo.InvariantCulture);
        Assert.Equal(expected, HomeworkRules.IsSuspiciousDueDate(due));
    }

    [Fact]
    public void SuspiciousDueDateReason_EmptyForValidDate_HasTextForInvalid()
    {
        Assert.Equal("", HomeworkRules.SuspiciousDueDateReason(new DateTime(2026, 12, 31)));
        Assert.Contains("شمسی", HomeworkRules.SuspiciousDueDateReason(new DateTime(1405, 10, 3)));
    }

    // ---------- OR-07.2 TASK 07: قفل پاسخ Submitted و Late ----------

    [Fact]
    public void CanSubmit_Late_IsLocked_EvenWhenAllowLateSubmission()
    {
        // مجاز بودن تحویل اولیه با تأخیر ≠ مجاز بودن ارسال نامحدود پاسخ
        var hw = new Homework { Status = HomeworkStatus.Published, DueAtUtc = DateTime.UtcNow.AddDays(-1),
            AllowLateSubmission = true, AllowResubmission = true };
        Assert.False(HomeworkRules.CanSubmit(hw, SubmissionStatus.Late, DateTime.UtcNow));
        Assert.False(HomeworkRules.CanSubmit(hw, SubmissionStatus.Submitted, DateTime.UtcNow));
        // بازکردن مجدد فقط با ReturnedForRevision صریح معلم
        Assert.True(HomeworkRules.CanSubmit(hw, SubmissionStatus.ReturnedForRevision, DateTime.UtcNow));
        // تحویل اولیه با تأخیر هنوز مجاز است
        Assert.True(HomeworkRules.CanSubmit(hw, SubmissionStatus.NotSubmitted, DateTime.UtcNow));
    }

    [Fact]
    public void ShortCode_IsSixStableCharsFromGuid()
    {
        var id = Guid.Parse("1066b7ce-8d72-4b84-97aa-d0633a71c7d2");
        var code = HomeworkRules.ShortCode(id);
        Assert.Equal(6, code.Length);
        Assert.Equal("1066B7", code);
        Assert.Equal(code, HomeworkRules.ShortCode(id)); // پایدار
    }
}
