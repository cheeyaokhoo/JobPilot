using JobPilot.Domain.Companies;
using JobPilot.Infrastructure.Identity;
using JobPilot.Domain.Jobs;
using JobPilot.Domain.Digests;
using JobPilot.Domain.PersonalJobs;
using JobPilot.Domain.Matching;
using JobPilot.Domain.Commute;
using JobPilot.Domain.SearchProfiles;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace JobPilot.Infrastructure.Persistence;

public sealed class JobPilotDbContext(DbContextOptions<JobPilotDbContext> options)
    : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Company> Companies => Set<Company>();
    public DbSet<JobCompany> JobCompanies => Set<JobCompany>();
    public DbSet<CompanyResearchRun> CompanyResearchRuns => Set<CompanyResearchRun>();
    public DbSet<CompanyResearchReport> CompanyResearchReports => Set<CompanyResearchReport>();
    public DbSet<CompanyResearchSource> CompanyResearchSources => Set<CompanyResearchSource>();
    public DbSet<Invitation> Invitations => Set<Invitation>();
    public DbSet<SearchProfile> SearchProfiles => Set<SearchProfile>();
    public DbSet<Job> Jobs => Set<Job>();
    public DbSet<UserJob> UserJobs => Set<UserJob>();
    public DbSet<JobApplication> JobApplications => Set<JobApplication>();
    public DbSet<JobApplicationStatusHistory> JobApplicationStatusHistory => Set<JobApplicationStatusHistory>();
    public DbSet<JobInterview> JobInterviews => Set<JobInterview>();
    public DbSet<JobSource> JobSources => Set<JobSource>();
    public DbSet<JobSourceListing> JobSourceListings => Set<JobSourceListing>();
    public DbSet<DiscoveryRun> DiscoveryRuns => Set<DiscoveryRun>();
    public DbSet<DiscoveryScheduleSlot> DiscoveryScheduleSlots => Set<DiscoveryScheduleSlot>();
    public DbSet<DigestPreference> DigestPreferences => Set<DigestPreference>();
    public DbSet<DailyDigest> DailyDigests => Set<DailyDigest>();
    public DbSet<DailyDigestRun> DailyDigestRuns => Set<DailyDigestRun>();
    public DbSet<DailyDigestItem> DailyDigestItems => Set<DailyDigestItem>();
    public DbSet<MatchingRun> MatchingRuns => Set<MatchingRun>();
    public DbSet<JobMatchResult> JobMatchResults => Set<JobMatchResult>();
    public DbSet<UserCommuteSettings> UserCommuteSettings => Set<UserCommuteSettings>();
    public DbSet<CompanyLocationResearch> CompanyLocationResearch => Set<CompanyLocationResearch>();
    public DbSet<JobWorkplaceLocation> JobWorkplaceLocations => Set<JobWorkplaceLocation>();
    public DbSet<CommuteResult> CommuteResults => Set<CommuteResult>();
    public DbSet<CommuteRun> CommuteRuns => Set<CommuteRun>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);
        builder.Entity<DiscoveryScheduleSlot>().HasKey(x => x.SlotUtc);
        builder.Entity<Company>().HasIndex(x => x.IdentityKey).IsUnique();
        builder.Entity<JobCompany>().HasKey(x => x.JobId);
        builder.Entity<Job>().HasOne(x => x.CompanyLink).WithOne().HasForeignKey<JobCompany>(x => x.JobId);
        builder.Entity<CompanyResearchReport>().HasKey(x => x.CompanyId);
        builder.Entity<Company>().HasOne(x => x.Report).WithOne().HasForeignKey<CompanyResearchReport>(x => x.CompanyId);
        builder.Entity<CompanyResearchSource>().HasKey(x => new { x.CompanyId, x.EvidenceId });
        builder.Entity<CompanyResearchReport>().HasMany(x => x.Sources).WithOne().HasForeignKey(x => x.CompanyId);
        builder.Entity<CompanyResearchRun>().HasOne<Company>().WithMany().HasForeignKey(x => x.CompanyId);
        builder.Entity<CompanyResearchRun>().HasIndex(x => x.CompanyId).IsUnique().HasFilter("\"FinishedAt\" IS NULL");
        builder.Entity<CompanyResearchRun>().Property(x => x.State).IsConcurrencyToken();
        builder.Entity<UserCommuteSettings>(e =>
        {
            e.HasKey(x => x.UserId);
            e.Property(x => x.Version).IsConcurrencyToken();
            e.HasOne<ApplicationUser>().WithOne().HasForeignKey<UserCommuteSettings>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<CompanyLocationResearch>().HasKey(x => x.Key);
        builder.Entity<JobWorkplaceLocation>(e =>
        {
            e.HasKey(x => x.JobId);
            e.HasOne<Job>().WithOne().HasForeignKey<JobWorkplaceLocation>(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<CommuteResult>(e =>
        {
            e.HasKey(x => new { x.UserId, x.JobId });
            e.HasOne<UserCommuteSettings>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Job>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<CommuteRun>(e =>
        {
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("\"CompletedAt\" IS NULL");
            e.HasIndex(x => new { x.UserId, x.RequestedAt });
            e.HasIndex(x => x.LastAttemptAt);
            e.Property(x => x.Status).IsConcurrencyToken();
        });
        builder.Entity<DigestPreference>(e =>
        {
            e.HasKey(x => x.UserId);
            e.HasOne<ApplicationUser>().WithOne().HasForeignKey<DigestPreference>(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<DailyDigest>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.DigestDate }).IsUnique();
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Items).WithOne().HasForeignKey(x => x.DailyDigestId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<DailyDigestItem>(e =>
        {
            e.HasKey(x => new { x.DailyDigestId, x.JobId });
            e.HasIndex(x => new { x.DailyDigestId, x.Rank }).IsUnique();
            e.HasOne<Job>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<DailyDigestRun>(e =>
        {
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(x => new { x.UserId, x.DigestDate, x.StartedAt });
            e.HasIndex(x => new { x.UserId, x.DigestDate }).IsUnique().HasFilter("\"CompletedAt\" IS NULL");
            e.Property(x => x.Status).IsConcurrencyToken();
        });
        builder.Entity<MatchingRun>(e =>
        {
            // Preserve global reservations even if the account is deleted.
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
            e.HasIndex(x => new { x.UserId, x.RequestedAt });
            e.HasIndex(x => x.UserId).IsUnique().HasFilter("\"CompletedAt\" IS NULL");
            e.HasIndex(x => x.LastAttemptAt);
            e.Property(x => x.Status).IsConcurrencyToken();
        });
        builder.Entity<JobMatchResult>(e =>
        {
            e.ToTable("JobMatchResults", t => t.HasCheckConstraint("CK_Match_Ranges",
                "\"FinalScore\" BETWEEN 0 AND 100 AND \"RankingScore\" BETWEEN 0 AND 100 AND \"EvidenceCoverage\" BETWEEN 0 AND 1"));
            e.HasIndex(x => new { x.UserId, x.JobId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.RankingScore });
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Job>().WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<MatchingRun>().WithMany().HasForeignKey(x => x.RunId).OnDelete(DeleteBehavior.Restrict);
        });
        builder.Entity<UserJob>(e =>
        {
            e.ToTable("UserJobs", t => t.HasCheckConstraint("CK_UserJobs_Flags", "NOT (\"IsSaved\" AND \"IsIgnored\")"));
            e.HasIndex(x => new { x.UserId, x.JobId }).IsUnique();
            e.HasIndex(x => new { x.UserId, x.UpdatedAt });
            e.Property(x => x.PersonalNotes).HasMaxLength(10000);
            e.HasOne<ApplicationUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Job).WithMany().HasForeignKey(x => x.JobId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne(x => x.Application).WithOne().HasForeignKey<JobApplication>(x => x.UserJobId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<JobApplication>(e =>
        {
            e.HasIndex(x => x.UserJobId).IsUnique();
            e.HasMany(x => x.History).WithOne().HasForeignKey(x => x.JobApplicationId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Interviews).WithOne().HasForeignKey(x => x.JobApplicationId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<JobApplicationStatusHistory>().HasIndex(x => new { x.JobApplicationId, x.ChangedAt });
        builder.Entity<JobInterview>(e =>
        {
            e.HasIndex(x => new { x.JobApplicationId, x.Status, x.ScheduledAt });
            e.Property(x => x.LocationOrMeetingLink).HasMaxLength(2000);
            e.Property(x => x.Notes).HasMaxLength(10000);
        });
        foreach (var type in new[] { typeof(UserJob), typeof(JobApplication), typeof(JobApplicationStatusHistory), typeof(JobInterview),
            typeof(DailyDigest), typeof(DailyDigestRun), typeof(MatchingRun), typeof(JobMatchResult) })
        {
            builder.Entity(type).Property<Guid>("Id").ValueGeneratedNever();
            foreach (var property in type.GetProperties().Where(p => p.PropertyType == typeof(DateTime) || p.PropertyType == typeof(DateTime?)))
                builder.Entity(type).Property(property.Name).HasConversion(new ValueConverter<DateTime, DateTime>(
                    value => value, value => DateTime.SpecifyKind(value, DateTimeKind.Utc)));
        }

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

        ConfigureJobs(builder);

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

    private void ConfigureJobs(ModelBuilder builder)
    {
        builder.Entity<Job>(entity =>
        {
            entity.ToTable("Jobs");
            entity.HasKey(job => job.Id);
            entity.Property(job => job.Title).HasMaxLength(300).IsRequired();
            entity.Property(job => job.NormalizedTitle).HasMaxLength(300).IsRequired();
            entity.Property(job => job.CompanyName).HasMaxLength(240).IsRequired();
            entity.Property(job => job.NormalizedCompanyName).HasMaxLength(240).IsRequired();
            entity.Property(job => job.Location).HasMaxLength(240);
            entity.Property(job => job.NormalizedLocation).HasMaxLength(240);
            entity.Property(job => job.SalaryMin).HasPrecision(14, 2);
            entity.Property(job => job.SalaryMax).HasPrecision(14, 2);
            entity.Property(job => job.SalaryCurrency).HasMaxLength(3);
            entity.Property(job => job.Description).HasMaxLength(50000);
            entity.Property(job => job.NormalizedDescription).HasMaxLength(50000);
            entity.Property(job => job.ExperienceLevel).HasMaxLength(100);
            entity.Property(job => job.Category).HasMaxLength(120);
            entity.HasIndex(job => new { job.NormalizedTitle, job.NormalizedCompanyName, job.NormalizedLocation }).HasDatabaseName("IX_Jobs_NormalizedIdentity");
            if (Database.IsSqlite())
            {
                entity.Property(job => job.FirstDiscoveredAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(job => job.LastSeenAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(job => job.CreatedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(job => job.UpdatedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
            }
        });

        builder.Entity<JobSource>(entity =>
        {
            entity.ToTable("JobSources");
            entity.HasKey(source => source.Id);
            entity.Property(source => source.Code).HasMaxLength(40).IsRequired();
            entity.Property(source => source.Name).HasMaxLength(100).IsRequired();
            entity.Property(source => source.BaseUrl).HasMaxLength(300).IsRequired();
            entity.HasIndex(source => source.Code).IsUnique();
            entity.HasData(
                new JobSource { Id = Guid.Parse("f17073f6-41fa-4f7e-8fc0-0e10eb893001"), Code = "jobstreet", Name = "JobStreet", BaseUrl = "https://my.jobstreet.com", IsEnabled = false, CreatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero) },
                new JobSource { Id = Guid.Parse("f17073f6-41fa-4f7e-8fc0-0e10eb893002"), Code = "ricebowl", Name = "Ricebowl", BaseUrl = "https://www.ricebowl.my", IsEnabled = false, CreatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero) },
                new JobSource { Id = Guid.Parse("f17073f6-41fa-4f7e-8fc0-0e10eb893003"), Code = "maukerja", Name = "MauKerja", BaseUrl = "https://www.maukerja.my", IsEnabled = false, CreatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero) },
                new JobSource { Id = Guid.Parse("f17073f6-41fa-4f7e-8fc0-0e10eb893004"), Code = "hiredly", Name = "Hiredly", BaseUrl = "https://my.hiredly.com", IsEnabled = false, CreatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 8, 0, 0, 0, TimeSpan.Zero) },
                new JobSource { Id = Guid.Parse("f17073f6-41fa-4f7e-8fc0-0e10eb893005"), Code = "indeed", Name = "Indeed", BaseUrl = "https://malaysia.indeed.com", IsEnabled = false, CreatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero) },
                new JobSource { Id = Guid.Parse("f17073f6-41fa-4f7e-8fc0-0e10eb893006"), Code = "other", Name = "Other source", BaseUrl = "https://www.google.com", IsEnabled = false, CreatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero) },
                new JobSource { Id = Guid.Parse("f17073f6-41fa-4f7e-8fc0-0e10eb893007"), Code = "google_jobs", Name = "Google Jobs (SerpApi)", BaseUrl = "https://serpapi.com", IsEnabled = false, CreatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero) },
                // Experimental government source; disabled until the probe report is reviewed (Phase 2G).
                new JobSource { Id = Guid.Parse("f17073f6-41fa-4f7e-8fc0-0e10eb893008"), Code = "myfuturejobs", Name = "MYFutureJobs", BaseUrl = "https://candidates.myfuturejobs.gov.my", IsEnabled = false, CreatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero), UpdatedAt = new DateTimeOffset(2026, 12, 12, 0, 0, 0, TimeSpan.Zero) });
            if (Database.IsSqlite())
            {
                entity.Property(source => source.CreatedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(source => source.UpdatedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
            }
        });

        builder.Entity<JobSourceListing>(entity =>
        {
            entity.ToTable("JobSourceListings");
            entity.HasKey(listing => listing.Id);
            entity.Property(listing => listing.ExternalJobId).HasMaxLength(200);
            entity.Property(listing => listing.OriginalUrl).HasMaxLength(2000).IsRequired();
            entity.Property(listing => listing.CanonicalUrl).HasMaxLength(2000);
            entity.Property(listing => listing.OriginalTitle).HasMaxLength(500).IsRequired();
            entity.Property(listing => listing.OriginalCompanyName).HasMaxLength(500).IsRequired();
            entity.Property(listing => listing.OriginalLocation).HasMaxLength(500);
            entity.Property(listing => listing.ContentHash).HasMaxLength(64).IsRequired();
            entity.Property(listing => listing.OriginalDescription).HasMaxLength(50000);
            entity.Property(listing => listing.DiscoveryChannel).HasMaxLength(60);
            entity.Property(listing => listing.DiscoveryChannelJobId).HasMaxLength(200);
            entity.Property(listing => listing.SourcePostedText).HasMaxLength(100);
            entity.Property(listing => listing.SalaryEvidenceJson).HasColumnType(Database.IsSqlite() ? "TEXT" : "text");
            entity.Property(listing => listing.ApplicationUrlsJson).HasColumnType(Database.IsSqlite() ? "TEXT" : "text");
            entity.Property(listing => listing.OriginalSalaryText).HasMaxLength(500);
            entity.Property(listing => listing.DetailContentHash).HasMaxLength(64);
            entity.HasIndex(listing => new { listing.JobSourceId, listing.ExternalJobId }).IsUnique();
            entity.HasIndex(listing => new { listing.JobSourceId, listing.CanonicalUrl }).IsUnique();
            entity.HasIndex(listing => new { listing.DiscoveryChannel, listing.DiscoveryChannelJobId });
            entity.HasOne<Job>().WithMany().HasForeignKey(listing => listing.JobId).OnDelete(DeleteBehavior.Restrict);
            entity.HasOne<JobSource>().WithMany().HasForeignKey(listing => listing.JobSourceId).OnDelete(DeleteBehavior.Restrict);
            if (Database.IsSqlite())
            {
                entity.Property(listing => listing.SourcePublishedAt).HasConversion(new ValueConverter<DateTimeOffset?, long?>(value => value.HasValue ? value.Value.UtcTicks : null, value => value.HasValue ? new DateTimeOffset(value.Value, TimeSpan.Zero) : null)).HasColumnType("INTEGER");
                entity.Property(listing => listing.FirstSeenAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(listing => listing.LastSeenAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(listing => listing.LastUpdatedAt).HasConversion(new ValueConverter<DateTimeOffset?, long?>(value => value.HasValue ? value.Value.UtcTicks : null, value => value.HasValue ? new DateTimeOffset(value.Value, TimeSpan.Zero) : null)).HasColumnType("INTEGER");
                entity.Property(listing => listing.CreatedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(listing => listing.UpdatedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(listing => listing.LastVerifiedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(listing => listing.SourceExpiresAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(listing => listing.DetailEnrichedAt).HasConversion(new ValueConverter<DateTimeOffset?, long?>(value => value.HasValue ? value.Value.UtcTicks : null, value => value.HasValue ? new DateTimeOffset(value.Value, TimeSpan.Zero) : null)).HasColumnType("INTEGER");
            }
        });

        builder.Entity<DiscoveryRun>(entity =>
        {
            entity.ToTable("DiscoveryRuns");
            entity.HasKey(run => run.Id);
            entity.Property(run => run.ErrorSummary).HasMaxLength(2000);
            entity.HasIndex(run => new { run.JobSourceId, run.StartedAt });
            entity.HasOne<JobSource>().WithMany().HasForeignKey(run => run.JobSourceId).OnDelete(DeleteBehavior.Restrict);
            if (Database.IsSqlite())
            {
                entity.Property(run => run.StartedAt).HasConversion(UtcTicksConverter).HasColumnType("INTEGER");
                entity.Property(run => run.CompletedAt).HasConversion(new ValueConverter<DateTimeOffset?, long?>(value => value.HasValue ? value.Value.UtcTicks : null, value => value.HasValue ? new DateTimeOffset(value.Value, TimeSpan.Zero) : null)).HasColumnType("INTEGER");
            }
        });
    }
}
