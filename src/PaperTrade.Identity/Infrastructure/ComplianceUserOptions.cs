namespace PaperTrade.Identity.Infrastructure;

public sealed class ComplianceUserOptions
{
    public const string SectionName = "Identity:ComplianceUser";

    public string? Email { get; init; }
    public string? Password { get; init; }
}
