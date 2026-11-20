using JobPilot.Infrastructure.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace JobPilot.Infrastructure.Persistence;

public sealed class JobPilotDbContext(DbContextOptions<JobPilotDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Invitation> Invitations => Set<Invitation>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Invitation>(entity =>
        {
            entity.HasKey(invitation => invitation.Id);
            entity.Property(invitation => invitation.CodeHash).HasMaxLength(64).IsRequired();
            entity.HasIndex(invitation => invitation.CodeHash).IsUnique();
            entity.HasIndex(invitation => new { invitation.ExpiresAt, invitation.RedeemedAt, invitation.IsRevoked });
            entity.Property(invitation => invitation.CreatedAt).IsRequired();
            entity.Property(invitation => invitation.ExpiresAt).IsRequired();
            entity.Property(invitation => invitation.IsRevoked).IsRequired();
            entity.Property(invitation => invitation.RowVersion).IsConcurrencyToken();
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(invitation => invitation.CreatedByUserId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(invitation => invitation.RedeemedByUserId).OnDelete(DeleteBehavior.Restrict);

            // The SQLite provider cannot translate DateTimeOffset ordering or range comparisons, so on SQLite
            // invitation timestamps are stored as UTC ticks (INTEGER). PostgreSQL keeps its native
            // timestamp with time zone mapping. Values read back from SQLite are normalized to offset +00:00.
            if (Database.IsSqlite())
            {
                entity.Property(invitation => invitation.CreatedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(invitation => invitation.ExpiresAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(invitation => invitation.RedeemedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(invitation => invitation.RevokedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
            }
        });
    }

    private static readonly ValueConverter<DateTimeOffset, long> UtcTicksConverter = new(
        value => value.UtcTicks,
        ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
}
