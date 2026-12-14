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

    private static OnboardingApplication CreateApplication() =>
        OnboardingApplication.Register(Guid.NewGuid(), RegisteredAt);
}
