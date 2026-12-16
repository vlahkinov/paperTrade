using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace PaperTrade.Identity.Infrastructure;

public sealed class PaperTradeIdentityDbContext(DbContextOptions<PaperTradeIdentityDbContext> options)
    : IdentityDbContext<PaperTradeUser, IdentityRole<Guid>, Guid>(options)
{
    public const string Schema = "identity";

    private static readonly Guid ComplianceRoleId = new("0193b6f0-0000-7000-8000-000000000001");

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.HasDefaultSchema(Schema);

        builder.Entity<IdentityRole<Guid>>().HasData(new IdentityRole<Guid>
        {
            Id = ComplianceRoleId,
            Name = PaperTradeRoles.Compliance,
            NormalizedName = PaperTradeRoles.Compliance.ToUpperInvariant(),
            ConcurrencyStamp = "b3f2c1d4-5a6e-4f70-8b9c-0d1e2f3a4b5c"
        });
    }
}
