using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Nafas.Domain.Entities;
using Nafas.Infrastructure.Identity;

namespace Nafas.Infrastructure.Data;

public class NafasDbContext : IdentityDbContext<ApplicationUser>
{
    public NafasDbContext(DbContextOptions<NafasDbContext> options) : base(options) { }

    public DbSet<AnalysisRecord> Analyses => Set<AnalysisRecord>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<ApplicationUser>(e =>
        {
            e.Property(u => u.DisplayName).HasMaxLength(120);
        });

        builder.Entity<AnalysisRecord>(e =>
        {
            e.ToTable("Analyses");
            e.HasKey(a => a.Id);
            e.Property(a => a.PublicCode).HasMaxLength(16).IsRequired();
            e.HasIndex(a => a.PublicCode).IsUnique();
            e.Property(a => a.UserId).HasMaxLength(450).IsRequired();
            e.HasIndex(a => new { a.UserId, a.CreatedAtUtc });
            e.Property(a => a.Verdict).HasConversion<int>();
            e.Property(a => a.ModelVersion).HasMaxLength(64);
            e.Property(a => a.OriginalPath).HasMaxLength(260).IsRequired();
            e.Property(a => a.HeatmapPath).HasMaxLength(260).IsRequired();
            e.Property(a => a.HeatmapContentType).HasMaxLength(32);

            // Lesion localization: nullable, so every record created before the upgrade stays valid.
            e.Property(a => a.LocalizationStatus).HasMaxLength(32);
            e.Property(a => a.LocalizationJson);
            e.Property(a => a.LocalizedPath).HasMaxLength(260);
            e.Property(a => a.DetectorVersion).HasMaxLength(64);

            // Deleting a user removes their records (files are cleaned by the app on explicit delete).
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(a => a.UserId).OnDelete(DeleteBehavior.Cascade);
        });
    }
}
