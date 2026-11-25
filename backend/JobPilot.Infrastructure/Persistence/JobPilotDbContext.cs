using JobPilot.Infrastructure.Identity;
using JobPilot.Domain.SearchProfiles;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace JobPilot.Infrastructure.Persistence;

public sealed class JobPilotDbContext(DbContextOptions<JobPilotDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<SearchProfile> SearchProfiles => Set<SearchProfile>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<SearchProfile>(entity =>
        {
            entity.ToTable("SearchProfiles");
            entity.HasKey(profile => profile.Id);
            entity.HasIndex(profile => profile.UserId).IsUnique();
            entity.Property(profile => profile.MinimumSalary).HasPrecision(12, 2);
            entity.Property(profile => profile.MaximumSalary).HasPrecision(12, 2);
            entity.Property(profile => profile.YearsOfExperience).HasPrecision(4, 1);
            entity.Property(profile => profile.SalaryCurrency).HasMaxLength(3).IsRequired();
            entity.Property(profile => profile.FieldOfStudy).HasMaxLength(120);
            entity.Property(profile => profile.IsEnabled).HasDefaultValue(true);
            entity.Property(profile => profile.SalaryCurrency).HasDefaultValue("MYR");
            entity.Property(profile => profile.SalaryPeriod).HasDefaultValue(SalaryPeriod.Monthly);
            entity.HasOne<ApplicationUser>().WithMany().HasForeignKey(profile => profile.UserId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(profile => profile.Keywords).WithOne().HasForeignKey(child => child.SearchProfileId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(profile => profile.Locations).WithOne().HasForeignKey(child => child.SearchProfileId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(profile => profile.Skills).WithOne().HasForeignKey(child => child.SearchProfileId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(profile => profile.EmploymentTypes).WithOne().HasForeignKey(child => child.SearchProfileId).OnDelete(DeleteBehavior.Cascade);
            entity.HasMany(profile => profile.WorkArrangements).WithOne().HasForeignKey(child => child.SearchProfileId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<SearchKeyword>(e => { e.ToTable("SearchKeywords"); e.HasKey(x => x.Id); e.Property(x => x.Keyword).HasMaxLength(100).IsRequired(); e.HasIndex(x => new { x.SearchProfileId, x.Keyword, x.Type }).IsUnique(); });
        builder.Entity<SearchLocation>(e => { e.ToTable("SearchLocations"); e.HasKey(x => x.Id); e.Property(x => x.CountryCode).HasMaxLength(2).IsRequired(); e.Property(x => x.State).HasMaxLength(120); e.Property(x => x.City).HasMaxLength(120); });
        builder.Entity<SearchSkill>(e => { e.ToTable("SearchSkills"); e.HasKey(x => x.Id); e.Property(x => x.SkillName).HasMaxLength(80).IsRequired(); e.HasIndex(x => new { x.SearchProfileId, x.SkillName }).IsUnique(); });
        builder.Entity<SearchEmploymentType>(e => { e.ToTable("SearchEmploymentTypes"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.SearchProfileId, x.Type }).IsUnique(); });
        builder.Entity<SearchWorkArrangement>(e => { e.ToTable("SearchWorkArrangements"); e.HasKey(x => x.Id); e.HasIndex(x => new { x.SearchProfileId, x.Type }).IsUnique(); });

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
