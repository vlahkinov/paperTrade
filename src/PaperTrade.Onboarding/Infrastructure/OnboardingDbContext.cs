using Microsoft.EntityFrameworkCore;
using PaperTrade.Onboarding.Domain;

namespace PaperTrade.Onboarding.Infrastructure;

public sealed class OnboardingDbContext(DbContextOptions<OnboardingDbContext> options) : DbContext(options)
{
    public DbSet<OnboardingApplication> Applications => Set<OnboardingApplication>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        var application = modelBuilder.Entity<OnboardingApplication>();

        application.ToTable("applications", "onboarding");
        application.HasKey(x => x.Id);
        application.Property(x => x.Id).HasColumnName("id");
        application.Property(x => x.ClientId).HasColumnName("client_id").IsRequired();
        application.HasIndex(x => x.ClientId).IsUnique();
        application.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsRequired();
        application.Property(x => x.RegisteredAt).HasColumnName("registered_at").IsRequired();
        application.Property(x => x.LastUpdatedAt).HasColumnName("last_updated_at").IsRequired();
        application.Property(x => x.RejectionReason).HasColumnName("rejection_reason")
            .HasMaxLength(OnboardingApplication.MaxRejectionReasonLength);
        application.Property(x => x.Version).IsRowVersion();
    }
}
