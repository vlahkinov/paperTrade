namespace PaperTrade.Identity.Api;

public sealed record UserResponse(Guid Id, string Email, IReadOnlyList<string> Roles);
