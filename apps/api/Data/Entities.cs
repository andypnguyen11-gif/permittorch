namespace PermitTorch.Api.Data;

// All classes public; Guid PKs generated client-side with Guid.NewGuid().
public class Market
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public string City { get; set; } = null!;
    public string State { get; set; } = null!;
    public string Slug { get; set; } = null!;              // e.g. "houston-tx"
    public bool Active { get; set; }
    public List<Source> Sources { get; set; } = new();
}

public class Source
{
    public Guid Id { get; set; }
    public Guid MarketId { get; set; }
    public Market Market { get; set; } = null!;
    public string Name { get; set; } = null!;
    public string City { get; set; } = null!;
    public string State { get; set; } = null!;
    public string PortalType { get; set; } = null!;        // e.g. "accela", "arcgis", "socrata"
    public string SourceUrl { get; set; } = null!;
    public string Jurisdiction { get; set; } = null!;      // scraper sourceId (records: source.sourceId; COVERAGE_REPORT: sourceStats[].sourceId), e.g. "tulsa-fire-permits"
    public bool Active { get; set; }
    public DateTime? LastSuccessfulRunAt { get; set; }
    public DateTime? LastRecordSeenAt { get; set; }
    public int RecordsLastRun { get; set; }
    public HealthStatus HealthStatus { get; set; }
    // False for a source whose publisher never names the contractor (New Jersey's register): a
    // permit without one then says so instead of "no contractor listed".
    public bool PublishesContractor { get; set; } = true;
    // The source names whoever filed the permit and has no contractor column (Detroit's trade
    // permits). A fire-work permit with a filer is then read as filed, never as "no contractor".
    public bool NamesFilerOnly { get; set; }
    public PublishCadence PublishCadence { get; set; }
    // Newest permit date (issued, else filed) this source has delivered; how a monthly source's
    // freshness is described.
    public DateTime? LatestRecordDate { get; set; }
    // Go-live of the appeared-in-data clock. Permits first seen at or after it are timed from
    // FirstSeenAt; earlier ones (a backfill) keep their permit dates. Null: permit dates only. Set by
    // hand, never by the seeder.
    public DateTime? RecencyFromFirstSeenSince { get; set; }
    // Fire sources feed the subscriber product. PreSprinkler sources feed the admin-only
    // pre-sprinkler leads, EarlyProjects sources the early-project list, and each ingestion
    // refuses the other feeds' records.
    public SourceFeed Feed { get; set; }
}

public class Permit
{
    public Guid Id { get; set; }
    public Guid SourceId { get; set; }
    public Source Source { get; set; } = null!;
    public string ExternalId { get; set; } = null!;        // scraper record id; unique with SourceId
    public string? PermitNumber { get; set; }
    public string? PermitType { get; set; }
    public string? Description { get; set; }
    public PermitStatusKind Status { get; set; }
    public string? RawStatus { get; set; }
    public string? Address { get; set; }
    public string City { get; set; } = null!;
    public string State { get; set; } = null!;
    public string? Zip { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public DateTime? FiledDate { get; set; }
    public DateTime? IssuedDate { get; set; }
    public decimal? EstimatedValue { get; set; }
    public int? SquareFootage { get; set; }
    public string? OwnerName { get; set; }
    public string? ContractorName { get; set; }
    public string? ApplicantName { get; set; }
    public string? RecordType { get; set; }                // scraper: "permit" | "inspection" | "violation"; null = permit
    public string? WorkType { get; set; }                  // scraper: e.g. "new_installation", "repair"
    public DateTime? ExpirationDate { get; set; }
    public DateTime? InspectionDate { get; set; }
    public string? BusinessName { get; set; }
    public string? PropertyType { get; set; }              // scraper: e.g. "school", "restaurant"
    public string SourceUrl { get; set; } = null!;         // the dataset or portal home page, shared by the whole source
    public string? RecordUrl { get; set; }                 // opens this one record; null when the source has no such link
    public RecordLinkKind? RecordUrlKind { get; set; }     // what RecordUrl opens; null exactly when RecordUrl is
    // The record names a contractor whose name was removed on request (see Removal). The
    // score still needs to know a contractor exists, and whether it is a fire-protection firm.
    public bool ContractorWithheld { get; set; }
    public bool ContractorWithheldIsFireTrade { get; set; }
    // Whether this permit is the fire work itself, from the city's own permit type. Null on
    // permits stored before it was known, until the next full rescore resolves it.
    public PermitScope? Scope { get; set; }
    public string Fingerprint { get; set; } = null!;       // sha256 of address|permit_type|filed_date|description
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
    public List<PermitParticipant> Participants { get; set; } = new();
    public FireOpportunity? Opportunity { get; set; }
}

public class PermitParticipant
{
    public Guid Id { get; set; }
    public Guid PermitId { get; set; }
    public ParticipantRole Role { get; set; }
    public string Name { get; set; } = null!;
    // As the permit record publishes them for this party; never looked up anywhere else.
    // They belong to the name above: when the name changes they are replaced, not kept.
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? LicenseNumber { get; set; }
}

/// <summary>A person or a company asked for something to be removed. The import checks
/// every record against these rows, so a removed value never comes back with a scrape.
/// MatchKey is what values are compared by (RemovalKeys); Value is what the admin entered.</summary>
public class Removal
{
    public Guid Id { get; set; }
    public RemovalKind Kind { get; set; }
    public string Value { get; set; } = null!;
    public string MatchKey { get; set; } = null!;
    // A record only: which permit, and what recognises it if it comes back under a new id.
    public Guid? SourceId { get; set; }
    public string? ExternalId { get; set; }
    public string? PermitNumber { get; set; }
    public string? Fingerprint { get; set; }
    public string? Label { get; set; }                     // a record only: city and state
    public string? Note { get; set; }
    public int RecordsAffected { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid? CreatedByUserId { get; set; }
}

public class FireOpportunity
{
    public Guid Id { get; set; }
    public Guid PermitId { get; set; }
    public Permit Permit { get; set; } = null!;
    public FireCategory Category { get; set; }
    public int LeadScore { get; set; }                     // 0–100, computed by PermitTorch ScoringEngine
    public decimal Confidence { get; set; }                // 0–1 classification confidence
    public string Reason { get; set; } = null!;            // "why this matters": one sentence, plus a second when a fire contractor is named
    // Who the permit names as contractor, as the scoring engine read it. Null until a release
    // that knows the status has scored the lead; readers must not treat null as any one value.
    public ContractorStatus? ContractorStatus { get; set; }
    // Where the lead stands in "who to call first" (the feed's first sort key), and the latest
    // filed, issued or inspection date at midnight UTC (its second). Null until a release that
    // knows them has scored the lead.
    public LeadStanding? Standing { get; set; }
    public DateTime? LastActivityOn { get; set; }
    public string? ScoringVersion { get; set; }             // ScoringEngine.Version that produced LeadScore
    public bool CategoryOverridden { get; set; }           // set by admin reclassification; ingestion keeps Category
    public DateTime FirstDetectedAt { get; set; }
    public DateTime LastUpdatedAt { get; set; }
    public List<LeadSignal> Signals { get; set; } = new();
}

public class LeadSignal
{
    public Guid Id { get; set; }
    public Guid FireOpportunityId { get; set; }
    public string SignalType { get; set; } = null!;        // e.g. "NEW_COMMERCIAL_BUILD"
    public string Description { get; set; } = null!;       // human-readable, e.g. "New commercial construction"
    public int Weight { get; set; }                        // signed points contributed
}

public class ScraperRun
{
    public Guid Id { get; set; }
    public Guid? SourceId { get; set; }
    public string ApifyRunId { get; set; } = null!;
    public string Status { get; set; } = null!;            // Apify run status string
    public DateTime StartedAt { get; set; }
    public DateTime? FinishedAt { get; set; }
    public int RecordsImported { get; set; }
    public int DuplicatesSkipped { get; set; }
    public int Classified { get; set; }
    public int Failures { get; set; }
    public double DurationSeconds { get; set; }
    public string? CoverageReportJson { get; set; }        // raw COVERAGE_REPORT payload
    public SourceFeed Feed { get; set; }                   // which Apify task the run came from
    public string? ApifyTaskId { get; set; }               // roof leads: which of the feed's tasks
}

public class Organization
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public List<AppUser> Users { get; set; } = new();
    public Subscription? Subscription { get; set; }
}

public class AppUser
{
    public Guid Id { get; set; }
    public string FirebaseUid { get; set; } = null!;        // Firebase Auth uid (JWT `sub`)
    public string Email { get; set; } = null!;
    public Guid OrganizationId { get; set; }
    public Organization Organization { get; set; } = null!;
    public UserRole Role { get; set; }
    public List<TermsAcceptance> TermsAcceptances { get; set; } = new();
}

/// <summary>A user agreed to one version of the terms. Rows are only ever added, so the
/// record of an earlier version stays when the terms change.</summary>
public class TermsAcceptance
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Version { get; set; } = null!;
    public DateTime AcceptedAt { get; set; }
}

public class Subscription
{
    public Guid Id { get; set; }
    public Guid OrganizationId { get; set; }
    public string StripeCustomerId { get; set; } = null!;
    public string? StripeSubscriptionId { get; set; }
    public PlanTier Plan { get; set; }
    public string Status { get; set; } = null!;            // Stripe status: trialing|active|past_due|canceled
    public DateTime? TrialEndsAt { get; set; }
    public List<SubscriptionMarket> Markets { get; set; } = new();
}

public class SubscriptionMarket
{
    public Guid SubscriptionId { get; set; }
    public Guid MarketId { get; set; }
}

public class SavedLead
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid FireOpportunityId { get; set; }
    public SavedLeadStatus Status { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>One user's own judgment of one lead. ScoreAtTag is the lead's score when the tag was
/// set or last changed, so a later rescore never moves an answer into a different band.</summary>
public class LeadOutcome
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid FireOpportunityId { get; set; }
    public LeadOutcomeKind Outcome { get; set; }
    public int ScoreAtTag { get; set; }
    public string? ScoringVersion { get; set; }             // the lead's ScoringVersion when tagged
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class EmailPreference
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public DigestFrequency Frequency { get; set; }
    /// <summary>Which of the two lists the digest carries: both, early projects only, or fire-permit leads only.</summary>
    public DigestContent Content { get; set; }
    public DateTime? LastSentAt { get; set; }
    /// <summary>The markets the user wants in their digest. Always intersected with the
    /// entitled markets when a digest is built, so a stored choice never widens access.</summary>
    public List<EmailPreferenceMarket> Markets { get; set; } = new();
}

public class EmailPreferenceMarket                         // join: digest market choice
{
    public Guid EmailPreferenceId { get; set; }
    public Guid MarketId { get; set; }
}

/// <summary>A user's roofing alert: an email about new posts asking for a roofer and homes newly
/// listed with an aging roof. Kept apart from the fire digest, which is chosen by market.</summary>
public class RoofAlertPreference
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public RoofAlertFrequency Frequency { get; set; }
    public bool Posts { get; set; }                        // new posts asking for a roofer
    public bool Homes { get; set; }                        // homes newly listed with an aging roof
    /// <summary>Homes only in these ZIP codes; empty means every ZIP on the list.</summary>
    public List<string> Zips { get; set; } = new();
    /// <summary>Leads first seen up to this instant have been covered by an alert.</summary>
    public DateTime? LastSentAt { get; set; }
    /// <summary>Also send a text message, to the user's confirmed mobile number.</summary>
    public bool Text { get; set; }
    /// <summary>Leads first seen up to this instant have been covered by a text.</summary>
    public DateTime? TextLastSentAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A user's own mobile number for text alerts, given by them with their consent and
/// confirmed with a code sent to it. Never a number from a permit record, and never logged.</summary>
public class UserPhone
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public string Phone { get; set; } = null!;             // E.164, US only: +1XXXXXXXXXX
    public DateTime ConsentAt { get; set; }                // when the user agreed to be texted
    public DateTime? VerifiedAt { get; set; }              // null until the code is entered
    public DateTime? OptedOutAt { get; set; }              // replied STOP; cleared by START
    public string? CodeHash { get; set; }                  // SHA-256 of the pending code, never the code
    public DateTime? CodeExpiresAt { get; set; }
    public int CodeAttempts { get; set; }
    public DateTime? CodeWindowStartedAt { get; set; }     // codes are limited per hour
    public int CodesInWindow { get; set; }
    public DateTime UpdatedAt { get; set; }
}

public class SampleLeadRequest                             // marketing lead magnet capture
{
    public Guid Id { get; set; }
    public string Name { get; set; } = null!;
    public string Email { get; set; } = null!;
    public string Company { get; set; } = null!;
    public string MarketSlug { get; set; } = null!;
    public DateTime CreatedAt { get; set; }
    public DateTime? LastSentAt { get; set; }
}

/// <summary>Feedback a signed-in user sent from the app. Saved before the owner is emailed;
/// NotifiedAt stays null until that email succeeds, and the hourly retry picks those rows up.</summary>
public class FeedbackSubmission
{
    public Guid Id { get; set; }
    public DateTime CreatedAt { get; set; }
    public Guid UserId { get; set; }
    public AppUser User { get; set; } = null!;
    public FeedbackType Type { get; set; }
    public string Message { get; set; } = null!;
    public string? PagePath { get; set; }
    public DateTime? NotifiedAt { get; set; }
}

/// <summary>A building permit for a new home, an ADU or an addition with no fire sprinkler
/// application found at its address yet. Admin only: these rows never enter permits,
/// fire_opportunities, digests, market stats or any subscriber read.</summary>
public class PreSprinklerLead
{
    public Guid Id { get; set; }
    public Guid SourceId { get; set; }
    public Source Source { get; set; } = null!;
    public string ExternalId { get; set; } = null!;        // scraper recordId; unique with SourceId
    public string PermitNumber { get; set; } = null!;
    public string? PermitTypeLabel { get; set; }           // the city's own permit type
    public PreSprinklerKind Kind { get; set; }
    public SprinklerRequirement SprinklerRequirement { get; set; }
    public string? Status { get; set; }                    // the city's own status word
    public DateOnly? FiledOn { get; set; }
    public string? Description { get; set; }
    public string? ProjectName { get; set; }
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Zip { get; set; }
    public int? SquareFeet { get; set; }
    public bool SizeKnown { get; set; }
    public decimal? Valuation { get; set; }
    public string? RecordUrl { get; set; }
    public string? PortalUrl { get; set; }
    public SprinklerCheckStatus SprinklerCheckStatus { get; set; }
    public DateOnly? SprinklerCheckedFrom { get; set; }    // fire permits filed since this date were read
    public DateOnly? SprinklerCheckedAt { get; set; }
    public string SprinklerMatches { get; set; } = "[]";   // jsonb: [{ permitNumber, sourceId, filedDate, status }]
    public string Notes { get; set; } = "[]";              // jsonb: short machine-written facts
    public int LeadScore { get; set; }                     // 0-100, PreSprinklerScoringEngine
    public PreSprinklerStanding Standing { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime? ScoredAt { get; set; }
    public Guid? LastRunId { get; set; }                   // scraper_runs.id of the run that last listed it
    public List<PreSprinklerContact> Contacts { get; set; } = new();
    public List<PreSprinklerSignal> Signals { get; set; } = new();
}

/// <summary>A party as the permit record publishes it. Never looked up anywhere else.</summary>
public class PreSprinklerContact
{
    public Guid Id { get; set; }
    public Guid LeadId { get; set; }
    public int Position { get; set; }                      // the scraper's order: contractor, applicant, owner, rest
    public PreSprinklerContactRole Role { get; set; }
    public string? RoleLabel { get; set; }                 // the portal's own label
    public string? Name { get; set; }
    public string? Company { get; set; }
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? LicenseNumber { get; set; }
}

public class PreSprinklerSignal
{
    public Guid Id { get; set; }
    public Guid LeadId { get; set; }
    public string SignalType { get; set; } = null!;
    public string Description { get; set; } = null!;       // never contains a person's name
    public int Weight { get; set; }
}

/// <summary>A construction project found before any fire-protection permit exists for it: a
/// building permit application still in plan review, or a case on a planning body's agenda. Shown
/// to subscribers in its own list; never enters permits or fire_opportunities.</summary>
public class EarlyProject
{
    public Guid Id { get; set; }
    public Guid SourceId { get; set; }
    public Source Source { get; set; } = null!;
    public string ExternalId { get; set; } = null!;        // scraper recordId; unique with SourceId
    public EarlyProjectKind Kind { get; set; }
    public EarlyProjectCaseType CaseType { get; set; }
    public string? CaseNumber { get; set; }
    public string Title { get; set; } = null!;
    public string? Description { get; set; }               // the record's own text
    public string? Status { get; set; }                    // the publisher's own status words
    public DateOnly? StatusOn { get; set; }
    public DateOnly? FiledOn { get; set; }
    public DateOnly? MeetingOn { get; set; }
    public string? MeetingBody { get; set; }
    public string? PropertyUse { get; set; }               // the city's own property class for the parcel
    public string? Street { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? Zip { get; set; }
    public double? Latitude { get; set; }
    public double? Longitude { get; set; }
    public string Parties { get; set; } = "[]";            // jsonb: [{ role, name }] as the record names them
    public string? RecordUrl { get; set; }
    public string? DocumentUrl { get; set; }
    public string? PortalUrl { get; set; }
    public DateOnly? ActivityOn { get; set; }              // latest of filed, status and meeting dates
    public int Score { get; set; }                         // 0-100, EarlyProjectScoringEngine
    public string Reason { get; set; } = "";
    public EarlyProjectStanding Standing { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public DateTime? ScoredAt { get; set; }
    public Guid? LastRunId { get; set; }
    public List<EarlyProjectSignal> Signals { get; set; } = new();
}

public class EarlyProjectSignal
{
    public Guid Id { get; set; }
    public Guid ProjectId { get; set; }
    public string SignalType { get; set; } = null!;
    public string Description { get; set; } = null!;       // never contains a person's name
    public int Weight { get; set; }
}

/// <summary>A home on the roof-leads list, keyed by the scraper's normalized address_key. Its roof
/// date, confidence and score are worked out from its events by RoofMerge and RoofLeadScoringEngine,
/// never taken from a scraper row. Addresses only: no owner, phone or email is ever stored.</summary>
public class RoofProperty
{
    public Guid Id { get; set; }
    public string AddressKey { get; set; } = null!;        // "HOUSENUMBER STREET UNIT|ZIP", from the scraper
    public string MarketSlug { get; set; } = null!;        // RoofLeads:Markets
    public string Address { get; set; } = null!;           // as a source wrote it
    public string? Street { get; set; }                    // the street part of AddressKey, for neighbours
    public string? City { get; set; }
    public string? Zip { get; set; }
    public string? County { get; set; }
    public string? BuildingType { get; set; }
    public RoofEventKind? RoofEvent { get; set; }          // the event that dates the roof; null: no known age
    public DateOnly? RoofDate { get; set; }
    public RoofSource? RoofSource { get; set; }
    public string? RoofSourceRecordId { get; set; }
    public RoofConfidence? Confidence { get; set; }
    public bool RecordsArea { get; set; }                  // any event says roofing work leaves a public record here
    public DateOnly? PartialReroofDate { get; set; }       // a partial re-roof newer than RoofDate (or the only one)
    public DateOnly? LastCheckedOn { get; set; }           // newest "checked, no certificate" lookup
    public DateOnly? LatestWorkOn { get; set; }            // newest entire, partial or new-build event
    public int Score { get; set; }                         // 0-100, RoofLeadScoringEngine
    public DateTime? ScoredAt { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public List<RoofEventRecord> Events { get; set; } = new();
    public List<RoofLeadSignal> Signals { get; set; } = new();
}

/// <summary>One roofing record about a home. Upserted on (source, source record id, kind, home); never
/// deleted because a later run left it out, since a TDI run only re-checks stale addresses.</summary>
public class RoofEventRecord
{
    public Guid Id { get; set; }
    public Guid PropertyId { get; set; }
    public RoofSource Source { get; set; }
    public string SourceRecordId { get; set; } = null!;
    public RoofEventKind Kind { get; set; }
    public DateOnly EventDate { get; set; }
    public string Address { get; set; } = null!;           // this record's own spelling
    public string? BuildingType { get; set; }
    public string? Contractor { get; set; }                // a business name the permit shows
    public decimal? Valuation { get; set; }
    public bool RecordsArea { get; set; }
    public string? RecordUrl { get; set; }
    public DateTime ScrapedAt { get; set; }
    public DateTime FirstSeenAt { get; set; }
}

public class RoofLeadSignal
{
    public Guid Id { get; set; }
    public Guid PropertyId { get; set; }
    public string SignalType { get; set; } = null!;
    public string Description { get; set; } = null!;
    public int Weight { get; set; }
}

/// <summary>A user's own note on a home (knocked, sold, roof already new...). One per user and home.</summary>
public class RoofLeadOutcome
{
    public Guid Id { get; set; }
    public Guid UserId { get; set; }
    public Guid PropertyId { get; set; }
    public RoofOutcomeKind Outcome { get; set; }
    public int ScoreAtTag { get; set; }
    public DateTime CreatedAt { get; set; }
    public DateTime UpdatedAt { get; set; }
}

/// <summary>A home whose owner asked to be left off. Keyed by address_key so it survives
/// re-ingestion: rows for the key are dropped before they are stored.</summary>
public class RoofOptOut
{
    public Guid Id { get; set; }
    public string AddressKey { get; set; } = null!;
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}

/// <summary>A public social post that reads as a lead for one trade: someone asking for a contractor,
/// or a business announcing an opening. A personal author is never named: only pages are. Kept
/// apart from every permit table.</summary>
public class SocialLead
{
    public Guid Id { get; set; }
    public SocialTrade Trade { get; set; }
    public SocialLeadKind Kind { get; set; }
    public SocialSource Source { get; set; }
    public string PostId { get; set; } = null!;            // the network's own post id; "nd:" before a Nextdoor one
    public string Url { get; set; } = null!;
    public string Message { get; set; } = null!;
    public DateTime PublishedAt { get; set; }
    public SocialAuthorKind AuthorKind { get; set; }
    public string? PageName { get; set; }                  // pages only; a person's name is never stored
    public string? GroupName { get; set; }
    public string AreaSlug { get; set; } = null!;
    public string Place { get; set; } = null!;             // the place name found in the post or its group
    public int CommentsCount { get; set; }
    public int ReactionsCount { get; set; }
    public int Score { get; set; }
    public DateTime FirstSeenAt { get; set; }
    public DateTime LastSeenAt { get; set; }
    public List<SocialLeadSignal> Signals { get; set; } = new();
}

public class SocialLeadSignal
{
    public Guid Id { get; set; }
    public Guid SocialLeadId { get; set; }
    public string SignalType { get; set; } = null!;
    public string Description { get; set; } = null!;
    public int Weight { get; set; }
}

/// <summary>A post taken down on request. Keyed by post id so a later run cannot bring it back.</summary>
public class SocialLeadRemoval
{
    public Guid Id { get; set; }
    public string PostId { get; set; } = null!;
    public string? Note { get; set; }
    public DateTime CreatedAt { get; set; }
}
