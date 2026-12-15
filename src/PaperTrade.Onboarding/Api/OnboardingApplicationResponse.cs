using PaperTrade.Onboarding.Domain;

namespace PaperTrade.Onboarding.Api;

public sealed record OnboardingApplicationResponse(
    Guid Id,
    Guid ClientId,
    KycStatus Status,
    DateTimeOffset RegisteredAt,
    DateTimeOffset LastUpdatedAt,
    string? RejectionReason)
{
    internal static OnboardingApplicationResponse From(OnboardingApplication application) =>
        new(
            application.Id,
            application.ClientId,
            application.Status,
            application.RegisteredAt,
            application.LastUpdatedAt,
            application.RejectionReason);
}
