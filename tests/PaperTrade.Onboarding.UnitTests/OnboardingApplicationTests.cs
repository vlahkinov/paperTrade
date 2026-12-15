using PaperTrade.Onboarding.Domain;

namespace PaperTrade.Onboarding.UnitTests;

public sealed class OnboardingApplicationTests
{
    private static readonly DateTimeOffset RegisteredAt =
        new(2026, 12, 14, 10, 0, 0, TimeSpan.Zero);

    [Fact]
    public void Register_starts_in_registered_state()
    {
        var clientId = Guid.NewGuid();

        var application = OnboardingApplication.Register(clientId, RegisteredAt);

        Assert.NotEqual(Guid.Empty, application.Id);
        Assert.Equal(clientId, application.ClientId);
        Assert.Equal(KycStatus.Registered, application.Status);
        Assert.Equal(RegisteredAt, application.LastUpdatedAt);
    }

    [Fact]
    public void Documents_can_be_submitted_after_registration()
    {
        var application = CreateApplication();
        var submittedAt = RegisteredAt.AddMinutes(5);

        application.SubmitDocuments(submittedAt);

        Assert.Equal(KycStatus.DocumentsSubmitted, application.Status);
        Assert.Equal(submittedAt, application.LastUpdatedAt);
    }

    [Fact]
    public void Verification_is_rejected_before_documents_are_submitted()
    {
        var application = CreateApplication();

        Assert.Throws<InvalidOperationException>(() => application.Verify(RegisteredAt.AddMinutes(5)));
    }

    [Fact]
    public void Rejection_requires_a_reason()
    {
        var application = CreateApplication();
        application.SubmitDocuments(RegisteredAt.AddMinutes(5));

        Assert.Throws<ArgumentException>(() => application.Reject(" ", RegisteredAt.AddMinutes(10)));
    }

    [Fact]
    public void Verified_application_is_terminal()
    {
        var application = CreateApplication();
        application.SubmitDocuments(RegisteredAt.AddMinutes(5));
        application.Verify(RegisteredAt.AddMinutes(10));

        Assert.Throws<InvalidOperationException>(() => application.Reject("Invalid document", RegisteredAt.AddMinutes(15)));
    }

    [Fact]
    public void Register_requires_a_client_id()
    {
        Assert.Throws<ArgumentException>(() => OnboardingApplication.Register(Guid.Empty, RegisteredAt));
    }

    [Fact]
    public void Documents_cannot_be_submitted_twice()
    {
        var application = CreateApplication();
        application.SubmitDocuments(RegisteredAt.AddMinutes(5));

        Assert.Throws<InvalidOperationException>(() => application.SubmitDocuments(RegisteredAt.AddMinutes(10)));
    }

    [Fact]
    public void Submitted_application_can_be_verified()
    {
        var application = CreateSubmittedApplication();
        var verifiedAt = RegisteredAt.AddMinutes(10);

        application.Verify(verifiedAt);

        Assert.Equal(KycStatus.Verified, application.Status);
        Assert.Equal(verifiedAt, application.LastUpdatedAt);
        Assert.Null(application.RejectionReason);
    }

    [Fact]
    public void Submitted_application_can_be_rejected_with_a_trimmed_reason()
    {
        var application = CreateSubmittedApplication();
        var rejectedAt = RegisteredAt.AddMinutes(10);

        application.Reject("  Document expired  ", rejectedAt);

        Assert.Equal(KycStatus.Rejected, application.Status);
        Assert.Equal("Document expired", application.RejectionReason);
        Assert.Equal(rejectedAt, application.LastUpdatedAt);
    }

    [Fact]
    public void Rejection_is_refused_before_documents_are_submitted()
    {
        var application = CreateApplication();

        Assert.Throws<InvalidOperationException>(() => application.Reject("Document expired", RegisteredAt.AddMinutes(5)));
    }

    [Fact]
    public void Rejection_reason_longer_than_the_limit_is_refused()
    {
        var application = CreateSubmittedApplication();
        var reason = new string('x', OnboardingApplication.MaxRejectionReasonLength + 1);

        Assert.Throws<ArgumentException>(() => application.Reject(reason, RegisteredAt.AddMinutes(10)));
        Assert.Equal(KycStatus.DocumentsSubmitted, application.Status);
    }

    [Fact]
    public void Rejected_application_is_terminal()
    {
        var application = CreateSubmittedApplication();
        application.Reject("Document expired", RegisteredAt.AddMinutes(10));

        Assert.Throws<InvalidOperationException>(() => application.Verify(RegisteredAt.AddMinutes(15)));
    }

    private static OnboardingApplication CreateSubmittedApplication()
    {
        var application = CreateApplication();
        application.SubmitDocuments(RegisteredAt.AddMinutes(5));
        return application;
    }

    private static OnboardingApplication CreateApplication() =>
        OnboardingApplication.Register(Guid.NewGuid(), RegisteredAt);
}
