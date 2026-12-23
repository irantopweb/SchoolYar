using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>
/// OR-06.2 TASK 01 — تست‌های متمرکز سیاست واحد دسترسی تکلیف (قواعد خالص):
/// تدریس واقعی جفت (درس، کلاس) یا تفویض صریح مؤثر؛ مالکیت/سازنده به‌تنهایی مجوز نیست.
/// هم‌راستا با EducationAccessService.CanManageHomeworkAsync / AccessibleHomeworkIdsAsync.
/// </summary>
public class HomeworkAccessRulesTests
{
    private static readonly Guid TeacherStaff = Guid.NewGuid();
    private static readonly Guid OtherTeacher = Guid.NewGuid();
    private static readonly Guid MathSubject = Guid.NewGuid();
    private static readonly Guid EnglishSubject = Guid.NewGuid();
    private static readonly Guid ClassroomA = Guid.NewGuid();
    private static readonly Guid ClassroomB = Guid.NewGuid();
    private static readonly Guid HomeworkId = Guid.NewGuid();
    private static readonly DateTime Now = new(2026, 12, 23, 20, 0, 0, DateTimeKind.Utc);

    private static HomeworkGradingDelegation Deleg(Guid delegateStaffId, Guid homeworkId, bool active = true,
        DateTime? expiresAtUtc = null, bool isDeleted = false)
        => new()
        {
            HomeworkId = homeworkId, DelegateStaffId = delegateStaffId, IsActive = active,
            ExpiresAtUtc = expiresAtUtc, IsDeleted = isDeleted, ReasonFa = "جانشینی موقت",
        };

    // ---------- تدریس واقعی جفت (درس، کلاس) ----------

    [Fact]
    public void TeacherCanManage_True_WhenTaughtPairMatchesSubjectAndClass()
    {
        var pairs = new (Guid, Guid)[] { (MathSubject, ClassroomA) };
        Assert.True(HomeworkAccessRules.TeacherCanManageHomework(
            MathSubject, [ClassroomA], pairs, [], TeacherStaff, Now));
    }

    [Fact]
    public void TeacherCanManage_False_WhenSubjectMatchesButClassIsDifferent()
    {
        var pairs = new (Guid, Guid)[] { (MathSubject, ClassroomB) };
        Assert.False(HomeworkAccessRules.TeacherCanManageHomework(
            MathSubject, [ClassroomA], pairs, [], TeacherStaff, Now));
    }

    [Fact]
    public void TeacherCanManage_False_WhenTeacherOnlyTeachesAnotherSubjectInSameClassroom()
    {
        // ریشهٔ ایراد TASK 01: حضور معلم در کلاس کافی نیست؛ باید «درس» تکلیف را تدریس کند.
        var pairs = new (Guid, Guid)[] { (MathSubject, ClassroomA) };
        Assert.False(HomeworkAccessRules.TeacherCanManageHomework(
            EnglishSubject, [ClassroomA], pairs, [], TeacherStaff, Now));
    }

    [Fact]
    public void TeacherCanManage_False_WhenNoTeachingPairsAndNoDelegation()
        => Assert.False(HomeworkAccessRules.TeacherCanManageHomework(
            EnglishSubject, [ClassroomA], [], [], TeacherStaff, Now));

    // ---------- قواعد کمکی ----------

    [Fact]
    public void IsTaughtByTeacher_False_WhenEmptyPairs()
        => Assert.False(HomeworkAccessRules.IsTaughtByTeacher(MathSubject, [ClassroomA], []));

    [Fact]
    public void IsTaughtByTeacher_True_WhenOnePairMatchesAmongMany()
    {
        var pairs = new (Guid, Guid)[] { (EnglishSubject, ClassroomA), (MathSubject, ClassroomA), (MathSubject, ClassroomB) };
        Assert.True(HomeworkAccessRules.IsTaughtByTeacher(MathSubject, [ClassroomB], pairs));
    }

    // ---------- تفویض صریح تصحیح ----------

    [Fact]
    public void TeacherCanManage_True_WhenEffectiveDelegationExistsEvenWithoutTaughtPair()
    {
        var delegations = new[] { Deleg(TeacherStaff, HomeworkId) };
        Assert.True(HomeworkAccessRules.TeacherCanManageHomework(
            EnglishSubject, [ClassroomA], [], delegations, TeacherStaff, Now));
    }

    [Fact]
    public void TeacherCanManage_False_WhenDelegationBelongsToAnotherTeacher()
    {
        var delegations = new[] { Deleg(OtherTeacher, HomeworkId) };
        Assert.False(HomeworkAccessRules.TeacherCanManageHomework(
            EnglishSubject, [ClassroomA], [], delegations, TeacherStaff, Now));
    }

    [Fact]
    public void TeacherCanManage_False_WhenDelegationIsInactive()
    {
        var delegations = new[] { Deleg(TeacherStaff, HomeworkId, active: false) };
        Assert.False(HomeworkAccessRules.TeacherCanManageHomework(
            EnglishSubject, [ClassroomA], [], delegations, TeacherStaff, Now));
    }

    [Fact]
    public void TeacherCanManage_False_WhenDelegationExpired()
    {
        var delegations = new[] { Deleg(TeacherStaff, HomeworkId, expiresAtUtc: Now.AddMinutes(-1)) };
        Assert.False(HomeworkAccessRules.TeacherCanManageHomework(
            EnglishSubject, [ClassroomA], [], delegations, TeacherStaff, Now));
    }

    [Fact]
    public void TeacherCanManage_True_WhenDelegationHasFutureExpiry()
    {
        var delegations = new[] { Deleg(TeacherStaff, HomeworkId, expiresAtUtc: Now.AddDays(1)) };
        Assert.True(HomeworkAccessRules.TeacherCanManageHomework(
            EnglishSubject, [ClassroomA], [], delegations, TeacherStaff, Now));
    }

    [Fact]
    public void TeacherCanManage_False_WhenDelegationSoftDeleted()
    {
        var delegations = new[] { Deleg(TeacherStaff, HomeworkId, isDeleted: true) };
        Assert.False(HomeworkAccessRules.TeacherCanManageHomework(
            EnglishSubject, [ClassroomA], [], delegations, TeacherStaff, Now));
    }

    [Fact]
    public void IsEffective_False_WhenExpiresAtEqualsNow()
    {
        var d = Deleg(TeacherStaff, HomeworkId, expiresAtUtc: Now);
        Assert.False(HomeworkAccessRules.IsEffective(d, Now)); // مرز دقیق: منقضی محسوب می‌شود
    }

    // ---------- فهرست دسترسی (فهرست‌ها/شمارنده‌ها) ----------

    [Fact]
    public void AccessibleHomeworkIds_IncludesTaughtAndDelegatedOnly()
    {
        var hwMath = Guid.NewGuid();
        var hwEnglish = Guid.NewGuid();
        var hwUnrelated = Guid.NewGuid();

        var homeworks = new (Guid, Guid, string)[]
        {
            (hwMath, MathSubject, ClassroomA.ToString()),
            (hwEnglish, EnglishSubject, ClassroomA.ToString()),
            (hwUnrelated, EnglishSubject, ClassroomB.ToString()),
        };
        var pairs = new (Guid, Guid)[] { (MathSubject, ClassroomA) }; // معلم فقط ریاضی هفتم الف را تدریس می‌کند
        var delegations = new[] { Deleg(TeacherStaff, hwEnglish) };

        var ids = HomeworkAccessRules.AccessibleHomeworkIds(homeworks, pairs, delegations, TeacherStaff, Now);

        Assert.Contains(hwMath, ids);       // تدریس واقعی جفت
        Assert.Contains(hwEnglish, ids);    // تفویض مؤثر
        Assert.DoesNotContain(hwUnrelated, ids); // نه تدریس، نه تفویض
    }

    [Fact]
    public void AccessibleHomeworkIds_ExcludesDelegationOfAnotherTeacher()
    {
        var hw = Guid.NewGuid();
        var homeworks = new (Guid, Guid, string)[] { (hw, EnglishSubject, ClassroomA.ToString()) };
        var delegations = new[] { Deleg(OtherTeacher, hw) };

        var ids = HomeworkAccessRules.AccessibleHomeworkIds(homeworks, [], delegations, TeacherStaff, Now);
        Assert.Empty(ids);
    }

    [Fact]
    public void AccessibleHomeworkIds_WithEmptyHomeworkList_IsEmpty()
        => Assert.Empty(HomeworkAccessRules.AccessibleHomeworkIds([], [], [], TeacherStaff, Now));

    // ---------- SplitIds ----------

    [Fact]
    public void SplitIds_HandlesCommasWhitespaceAndInvalidGuids()
    {
        var a = Guid.NewGuid();
        var b = Guid.NewGuid();
        var csv = $" {a} ,, not-a-guid ,{b}, {a} ";
        var ids = HomeworkAccessRules.SplitIds(csv);
        Assert.Equal(2, ids.Count);
        Assert.Contains(a, ids);
        Assert.Contains(b, ids);
    }

    [Fact]
    public void SplitIds_NullOrWhitespace_IsEmpty()
    {
        Assert.Empty(HomeworkAccessRules.SplitIds(null));
        Assert.Empty(HomeworkAccessRules.SplitIds("   "));
    }
}
