namespace PaperTrade.Onboarding.Domain;

public sealed class OnboardingApplication
{
    public const int MaxRejectionReasonLength = 500;

    private OnboardingApplication() { }

    private OnboardingApplication(Guid id, Guid clientId, DateTimeOffset registeredAt)
    {
        Id = id;
        ClientId = clientId;
        Status = KycStatus.Registered;
        RegisteredAt = registeredAt;
        LastUpdatedAt = registeredAt;
    }

    public Guid Id { get; private set; }
    public Guid ClientId { get; private set; }
    public KycStatus Status { get; private set; }
    public DateTimeOffset RegisteredAt { get; private set; }
    public DateTimeOffset LastUpdatedAt { get; private set; }
    public string? RejectionReason { get; private set; }

    public uint Version { get; private set; }

    public static OnboardingApplication Register(Guid clientId, DateTimeOffset registeredAt)
    {
        if (clientId == Guid.Empty)
        {
            throw new ArgumentException("Client ID must not be empty.", nameof(clientId));
        }

        return new OnboardingApplication(Guid.NewGuid(), clientId, registeredAt);
    }

    public void SubmitDocuments(DateTimeOffset submittedAt)
    {
        EnsureStatus(KycStatus.Registered);
        Status = KycStatus.DocumentsSubmitted;
        LastUpdatedAt = submittedAt;
    }

    public void Verify(DateTimeOffset verifiedAt)
    {
        EnsureStatus(KycStatus.DocumentsSubmitted);
        Status = KycStatus.Verified;
        LastUpdatedAt = verifiedAt;
    }

    public void Reject(string reason, DateTimeOffset rejectedAt)
    {
        EnsureStatus(KycStatus.DocumentsSubmitted);
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);

        var trimmedReason = reason.Trim();
        if (trimmedReason.Length > MaxRejectionReasonLength)
        {
            throw new ArgumentException(
                $"Rejection reason must be at most {MaxRejectionReasonLength} characters.",
                nameof(reason));
        }

        Status = KycStatus.Rejected;
        RejectionReason = trimmedReason;
        LastUpdatedAt = rejectedAt;
    }

    private void EnsureStatus(KycStatus requiredStatus)
    {
        if (Status != requiredStatus)
        {
            throw new InvalidOperationException(
                $"Cannot transition an onboarding application from {Status}; expected {requiredStatus}.");
        }
    }
}
