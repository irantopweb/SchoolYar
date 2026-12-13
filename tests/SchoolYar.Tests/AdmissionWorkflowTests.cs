using SchoolYar.Domain.Entities;

namespace SchoolYar.Tests;

/// <summary>تست ماشین حالت گردش کار پذیرش (قواعد کسب‌وکار خالص).</summary>
public class AdmissionWorkflowTests
{
    private static AdmissionRequest MakeRequest(AdmissionStatus status, string? rejectionReason = null) => new()
    {
        Status = status,
        RejectionReason = rejectionReason,
        NationalId = "0071234567",
        BirthDate = new DateTime(2018, 1, 1),
    };

    [Theory]
    [InlineData(AdmissionStatus.Draft, AdmissionStatus.Submitted, true)]
    [InlineData(AdmissionStatus.Submitted, AdmissionStatus.UnderReview, true)]
    [InlineData(AdmissionStatus.UnderReview, AdmissionStatus.DocumentsVerified, true)]
    [InlineData(AdmissionStatus.DocumentsVerified, AdmissionStatus.Approved, true)]
    [InlineData(AdmissionStatus.Approved, AdmissionStatus.Enrolled, true)]
    [InlineData(AdmissionStatus.Draft, AdmissionStatus.Enrolled, false)] // پرش مجاز نیست
    [InlineData(AdmissionStatus.Enrolled, AdmissionStatus.Draft, false)] // وضعیت پایانی
    [InlineData(AdmissionStatus.Rejected, AdmissionStatus.Submitted, false)] // وضعیت پایانی
    [InlineData(AdmissionStatus.Submitted, AdmissionStatus.Draft, false)] // بازگشت مجاز نیست
    public void CanTransition_EnforcesStateMachine(AdmissionStatus from, AdmissionStatus to, bool expected)
    {
        Assert.Equal(expected, AdmissionWorkflow.CanTransition(from, to));
    }

    [Fact]
    public void ValidateTransition_EnrolledRequiresClassroom()
    {
        var request = MakeRequest(AdmissionStatus.Approved);
        var errors = AdmissionWorkflow.ValidateTransition(request, AdmissionStatus.Enrolled, null);
        Assert.Contains(errors, e => e.Contains("کلاس"));
    }

    [Fact]
    public void ValidateTransition_EnrolledWithClassroomIsValid()
    {
        var request = MakeRequest(AdmissionStatus.Approved);
        var errors = AdmissionWorkflow.ValidateTransition(request, AdmissionStatus.Enrolled, Guid.NewGuid());
        Assert.Empty(errors);
    }

    [Fact]
    public void ValidateTransition_RejectedRequiresReason()
    {
        var request = MakeRequest(AdmissionStatus.UnderReview);
        var errors = AdmissionWorkflow.ValidateTransition(request, AdmissionStatus.Rejected, null);
        Assert.Contains(errors, e => e.Contains("دلیل"));

        var withReason = MakeRequest(AdmissionStatus.UnderReview, "ظرفیت تکمیل است");
        Assert.Empty(AdmissionWorkflow.ValidateTransition(withReason, AdmissionStatus.Rejected, null));
    }

    [Fact]
    public void ValidateTransition_InvalidTransitionReportedInPersian()
    {
        var request = MakeRequest(AdmissionStatus.Draft);
        var errors = AdmissionWorkflow.ValidateTransition(request, AdmissionStatus.Enrolled, Guid.NewGuid());
        Assert.Contains(errors, e => e.Contains("مجاز نیست"));
    }

    [Theory]
    [InlineData(AdmissionStatus.Draft, "پیش‌نویس")]
    [InlineData(AdmissionStatus.Enrolled, "ثبت‌نام نهایی")]
    public void ToFa_TranslatesAllStatuses(AdmissionStatus status, string expected)
    {
        Assert.Equal(expected, AdmissionWorkflow.ToFa(status));
    }
}