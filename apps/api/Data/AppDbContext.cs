using Microsoft.EntityFrameworkCore;

namespace PermitTorch.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<Market> Markets => Set<Market>();
    public DbSet<Source> Sources => Set<Source>();
    public DbSet<Permit> Permits => Set<Permit>();
    public DbSet<PermitParticipant> PermitParticipants => Set<PermitParticipant>();
    public DbSet<FireOpportunity> FireOpportunities => Set<FireOpportunity>();
    public DbSet<LeadSignal> LeadSignals => Set<LeadSignal>();
    public DbSet<ScraperRun> ScraperRuns => Set<ScraperRun>();
    public DbSet<Organization> Organizations => Set<Organization>();
    public DbSet<AppUser> AppUsers => Set<AppUser>();
    public DbSet<TermsAcceptance> TermsAcceptances => Set<TermsAcceptance>();
    public DbSet<Subscription> Subscriptions => Set<Subscription>();
    public DbSet<SubscriptionMarket> SubscriptionMarkets => Set<SubscriptionMarket>();
    public DbSet<SavedLead> SavedLeads => Set<SavedLead>();
    public DbSet<LeadOutcome> LeadOutcomes => Set<LeadOutcome>();
    public DbSet<EmailPreference> EmailPreferences => Set<EmailPreference>();
    public DbSet<EmailPreferenceMarket> EmailPreferenceMarkets => Set<EmailPreferenceMarket>();
    public DbSet<SampleLeadRequest> SampleLeadRequests => Set<SampleLeadRequest>();
    public DbSet<FeedbackSubmission> FeedbackSubmissions => Set<FeedbackSubmission>();
    public DbSet<Removal> Removals => Set<Removal>();
    public DbSet<PreSprinklerLead> PreSprinklerLeads => Set<PreSprinklerLead>();
    public DbSet<PreSprinklerContact> PreSprinklerContacts => Set<PreSprinklerContact>();
    public DbSet<PreSprinklerSignal> PreSprinklerSignals => Set<PreSprinklerSignal>();
    public DbSet<EarlyProject> EarlyProjects => Set<EarlyProject>();
    public DbSet<EarlyProjectSignal> EarlyProjectSignals => Set<EarlyProjectSignal>();
    public DbSet<RoofProperty> RoofProperties => Set<RoofProperty>();
    public DbSet<RoofEventRecord> RoofEvents => Set<RoofEventRecord>();
    public DbSet<RoofLeadSignal> RoofLeadSignals => Set<RoofLeadSignal>();
    public DbSet<RoofLeadOutcome> RoofLeadOutcomes => Set<RoofLeadOutcome>();
    public DbSet<RoofOptOut> RoofOptOuts => Set<RoofOptOut>();
    public DbSet<RoofAlertPreference> RoofAlertPreferences => Set<RoofAlertPreference>();
    public DbSet<UserPhone> UserPhones => Set<UserPhone>();
    public DbSet<SocialLead> SocialLeads => Set<SocialLead>();
    public DbSet<SocialLeadSignal> SocialLeadSignals => Set<SocialLeadSignal>();
    public DbSet<SocialLeadRemoval> SocialLeadRemovals => Set<SocialLeadRemoval>();

    public const int SocialLead_MessageMax = 2000;

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        // Applied here (not per call site) so snake_case table/column naming
        // can never be forgotten regardless of how the context is constructed.
        optionsBuilder.UseSnakeCaseNamingConvention();
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Market>(e =>
        {
            e.HasIndex(m => m.Slug).IsUnique();
            e.HasMany(m => m.Sources).WithOne(s => s.Market).HasForeignKey(s => s.MarketId);
        });

        modelBuilder.Entity<Source>(e =>
        {
            e.HasIndex(s => s.Jurisdiction).IsUnique();
        });

        modelBuilder.Entity<Permit>(e =>
        {
            e.HasIndex(p => new { p.SourceId, p.ExternalId }).IsUnique();
            e.HasIndex(p => p.Fingerprint);
            e.HasOne(p => p.Source).WithMany().HasForeignKey(p => p.SourceId);
            e.HasMany(p => p.Participants).WithOne().HasForeignKey(pp => pp.PermitId);
        });

        modelBuilder.Entity<FireOpportunity>(e =>
        {
            e.HasOne(o => o.Permit).WithOne(p => p.Opportunity)
                .HasForeignKey<FireOpportunity>(o => o.PermitId);
            e.Property(o => o.ScoringVersion).HasMaxLength(32);
            e.HasMany(o => o.Signals).WithOne().HasForeignKey(s => s.FireOpportunityId);
            e.Property(o => o.CategoryOverridden).HasDefaultValue(false);
            // ContractorStatus is deliberately not indexed: the feed only excludes a status
            // ("IS NULL OR <> x"), which a b-tree cannot serve. Add one with an inclusion filter.
        });

        modelBuilder.Entity<ScraperRun>(e =>
        {
            e.HasOne<Source>().WithMany().HasForeignKey(r => r.SourceId);
            e.HasIndex(r => r.ApifyRunId).IsUnique();
        });

        modelBuilder.Entity<Organization>(e =>
        {
            e.HasMany(o => o.Users).WithOne(u => u.Organization).HasForeignKey(u => u.OrganizationId);
            e.HasOne(o => o.Subscription).WithOne()
                .HasForeignKey<Subscription>(s => s.OrganizationId);
        });

        modelBuilder.Entity<AppUser>(e =>
        {
            e.HasIndex(u => u.FirebaseUid).IsUnique();
            e.HasMany(u => u.TermsAcceptances).WithOne().HasForeignKey(a => a.UserId);
        });

        modelBuilder.Entity<TermsAcceptance>(e =>
        {
            e.HasIndex(a => new { a.UserId, a.Version }).IsUnique();
        });

        modelBuilder.Entity<SubscriptionMarket>(e =>
        {
            e.HasKey(sm => new { sm.SubscriptionId, sm.MarketId });
            e.HasOne<Subscription>().WithMany(s => s.Markets).HasForeignKey(sm => sm.SubscriptionId);
            e.HasOne<Market>().WithMany().HasForeignKey(sm => sm.MarketId);
        });

        modelBuilder.Entity<SavedLead>(e =>
        {
            e.HasIndex(sl => new { sl.UserId, sl.FireOpportunityId }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(sl => sl.UserId);
            e.HasOne<FireOpportunity>().WithMany().HasForeignKey(sl => sl.FireOpportunityId);
        });

        modelBuilder.Entity<LeadOutcome>(e =>
        {
            e.HasIndex(x => new { x.UserId, x.FireOpportunityId }).IsUnique();
            e.HasIndex(x => x.FireOpportunityId);   // the admin report joins tags to leads
            e.Property(x => x.ScoringVersion).HasMaxLength(32);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<FireOpportunity>().WithMany().HasForeignKey(x => x.FireOpportunityId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<EmailPreference>(e =>
        {
            e.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId);
            e.HasIndex(p => p.UserId).IsUnique();
        });

        modelBuilder.Entity<RoofAlertPreference>(e =>
        {
            e.ToTable("roof_alert_preferences");
            e.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => p.UserId).IsUnique();
        });

        modelBuilder.Entity<UserPhone>(e =>
        {
            e.ToTable("user_phones");
            e.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(p => p.UserId).IsUnique();
            e.HasIndex(p => p.Phone);                      // a STOP reply is matched by number
            e.Property(p => p.Phone).HasMaxLength(16);
            e.Property(p => p.CodeHash).HasMaxLength(64);
        });

        modelBuilder.Entity<EmailPreferenceMarket>(e =>
        {
            e.HasKey(pm => new { pm.EmailPreferenceId, pm.MarketId });
            e.HasOne<EmailPreference>().WithMany(p => p.Markets)
                .HasForeignKey(pm => pm.EmailPreferenceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<Market>().WithMany().HasForeignKey(pm => pm.MarketId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SampleLeadRequest>(e =>
        {
            e.HasIndex(r => new { r.Email, r.MarketSlug }).IsUnique();
        });

        modelBuilder.Entity<FeedbackSubmission>(e =>
        {
            e.ToTable("feedback");
            e.Property(f => f.Message).HasMaxLength(5000);
            e.Property(f => f.PagePath).HasMaxLength(500);
            e.HasOne(f => f.User).WithMany().HasForeignKey(f => f.UserId).OnDelete(DeleteBehavior.Cascade);
            // The hourly retry looks only for rows whose email has not gone out yet.
            e.HasIndex(f => f.CreatedAt).HasFilter("notified_at IS NULL");
        });

        modelBuilder.Entity<Removal>(e =>
        {
            e.HasIndex(r => new { r.Kind, r.MatchKey }).IsUnique();
            e.Property(r => r.Note).HasMaxLength(500);
        });

        modelBuilder.Entity<Permit>(e =>
        {
            e.Property(p => p.ContractorWithheld).HasDefaultValue(false);
            e.Property(p => p.ContractorWithheldIsFireTrade).HasDefaultValue(false);
        });

        modelBuilder.Entity<PreSprinklerLead>(e =>
        {
            e.HasIndex(l => new { l.SourceId, l.ExternalId }).IsUnique();
            e.HasOne(l => l.Source).WithMany().HasForeignKey(l => l.SourceId);
            e.HasOne<ScraperRun>().WithMany().HasForeignKey(l => l.LastRunId);
            e.HasMany(l => l.Contacts).WithOne().HasForeignKey(c => c.LeadId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(l => l.Signals).WithOne().HasForeignKey(s => s.LeadId).OnDelete(DeleteBehavior.Cascade);
            e.Property(l => l.SprinklerMatches).HasColumnType("jsonb");
            e.Property(l => l.Notes).HasColumnType("jsonb");
        });

        modelBuilder.Entity<EarlyProject>(e =>
        {
            e.HasIndex(p => new { p.SourceId, p.ExternalId }).IsUnique();
            e.HasIndex(p => new { p.Standing, p.Score });
            e.HasOne(p => p.Source).WithMany().HasForeignKey(p => p.SourceId);
            e.HasOne<ScraperRun>().WithMany().HasForeignKey(p => p.LastRunId);
            e.HasMany(p => p.Signals).WithOne().HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.Property(p => p.Parties).HasColumnType("jsonb");
        });

        modelBuilder.Entity<ScraperRun>(e => e.Property(r => r.ApifyTaskId).HasMaxLength(64));

        modelBuilder.Entity<SocialLead>(e =>
        {
            e.ToTable("social_leads");
            e.HasIndex(x => x.PostId).IsUnique();
            e.HasIndex(x => new { x.Trade, x.PublishedAt });
            e.Property(x => x.PostId).HasMaxLength(64);
            e.Property(x => x.Url).HasMaxLength(500);
            e.Property(x => x.Message).HasMaxLength(SocialLead_MessageMax);
            e.Property(x => x.PageName).HasMaxLength(200);
            e.Property(x => x.GroupName).HasMaxLength(200);
            e.Property(x => x.AreaSlug).HasMaxLength(100);
            e.Property(x => x.Place).HasMaxLength(100);
            e.HasMany(x => x.Signals).WithOne().HasForeignKey(s => s.SocialLeadId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<SocialLeadSignal>(e =>
        {
            e.ToTable("social_lead_signals");
            e.HasIndex(x => x.SocialLeadId);
        });

        modelBuilder.Entity<SocialLeadRemoval>(e =>
        {
            e.ToTable("social_lead_removals");
            e.HasIndex(x => x.PostId).IsUnique();
            e.Property(x => x.PostId).HasMaxLength(64);
            e.Property(x => x.Note).HasMaxLength(500);
        });

        modelBuilder.Entity<RoofProperty>(e =>
        {
            e.ToTable("roof_properties");
            e.HasIndex(p => p.AddressKey).IsUnique();
            e.HasIndex(p => new { p.MarketSlug, p.Zip, p.Score });
            e.HasIndex(p => new { p.Zip, p.Street });
            e.Property(p => p.AddressKey).HasMaxLength(300);
            e.Property(p => p.MarketSlug).HasMaxLength(100);
            e.Property(p => p.Address).HasMaxLength(200);
            e.Property(p => p.Street).HasMaxLength(200);
            e.Property(p => p.City).HasMaxLength(80);
            e.Property(p => p.Zip).HasMaxLength(5);
            e.Property(p => p.County).HasMaxLength(80);
            e.Property(p => p.BuildingType).HasMaxLength(80);
            e.Property(p => p.RoofSourceRecordId).HasMaxLength(100);
            e.HasMany(p => p.Events).WithOne().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(p => p.Signals).WithOne().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RoofEventRecord>(e =>
        {
            e.ToTable("roof_events");
            e.HasIndex(x => new { x.Source, x.SourceRecordId, x.Kind, x.PropertyId }).IsUnique();
            e.HasIndex(x => new { x.Kind, x.EventDate });
            e.HasIndex(x => x.PropertyId);
            e.Property(x => x.SourceRecordId).HasMaxLength(100);
            e.Property(x => x.Address).HasMaxLength(200);
            e.Property(x => x.BuildingType).HasMaxLength(80);
            e.Property(x => x.Contractor).HasMaxLength(200);
            e.Property(x => x.RecordUrl).HasMaxLength(500);
        });

        modelBuilder.Entity<RoofLeadSignal>(e =>
        {
            e.ToTable("roof_lead_signals");
            e.HasIndex(x => x.PropertyId);
        });

        modelBuilder.Entity<RoofLeadOutcome>(e =>
        {
            e.ToTable("roof_lead_outcomes");
            e.HasIndex(x => new { x.UserId, x.PropertyId }).IsUnique();
            e.HasIndex(x => x.PropertyId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne<RoofProperty>().WithMany().HasForeignKey(x => x.PropertyId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<RoofOptOut>(e =>
        {
            e.ToTable("roof_opt_outs");
            e.HasIndex(x => x.AddressKey).IsUnique();
            e.Property(x => x.AddressKey).HasMaxLength(300);
            e.Property(x => x.Note).HasMaxLength(500);
        });

    }
}
