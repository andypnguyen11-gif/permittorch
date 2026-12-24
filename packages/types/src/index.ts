export type FireCategory = "FIRE_SPRINKLER" | "FIRE_ALARM" | "FIRE_SUPPRESSION"
  | "KITCHEN_SUPPRESSION" | "FIRE_INSPECTION" | "VIOLATION_CORRECTION" | "GENERAL_FIRE_PROTECTION";
export type PermitStatus = "NEW" | "ACTIVE" | "INSPECTION" | "FAILED" | "CLOSED" | "UNKNOWN";
export type PlanTier = "STARTER" | "PRO" | "TERRITORY";
export type DigestFrequency = "NONE" | "DAILY" | "WEEKLY";
export type SavedLeadStatus = "SAVED" | "CONTACTED";
/** A user's own judgment of a lead, used to check the score against what contractors find. */
export type LeadOutcome = "WORTH_CONTACTING" | "ALREADY_AWARDED" | "WRONG_TRADE" | "TOO_LATE";
export type HealthStatus = "HEALTHY" | "WARNING" | "STALE" | "FAILED" | "DISABLED";
/** Who the permit names as contractor. FIRE_CONTRACTOR_NAMED: a fire-protection firm, so the
 *  work is most likely awarded. OTHER_CONTRACTOR_NAMED: usually the GC; the fire sub is not
 *  visible yet. NOT_APPLICABLE: an inspection or violation, which never names one. */
/** NOT_PUBLISHED: the source never publishes the contractor, so the record cannot say.
 *  FILER_NAMED: a fire-work permit from a source that names only whoever filed it, and it names one. */
export type ContractorStatus = "NOT_APPLICABLE" | "NO_CONTRACTOR_LISTED"
  | "OTHER_CONTRACTOR_NAMED" | "FIRE_CONTRACTOR_NAMED" | "NOT_PUBLISHED" | "FILER_NAMED";
export type PublishCadence = "DAILY" | "MONTHLY";

export interface Paged<T> { items: T[]; total: number; page: number; pageSize: number; }
/** `lastUpdatedAt` is the latest run of the daily sources in view (ISO). A monthly source is
 *  described by the newest permit it holds instead, one entry per market. Optional because the
 *  web app can deploy ahead of the API. */
export interface Freshness { lastUpdatedAt: string | null; monthlyData?: MonthlyData[]; }
export interface MonthlyData { marketName: string; dataThrough: string; }

export interface LeadSummary {
  id: string; score: number; title: string;
  address: string | null; city: string; state: string;
  category: FireCategory; permitType: string | null; status: PermitStatus;
  filedDate: string | null; estimatedValue: number | null;
  /** Shown when the source publishes no filing date. Optional: the web app can deploy ahead of the API. */
  issuedDate?: string | null;
  reason: string; isNew: boolean;   // isNew = firstDetectedAt < 72h ago
  /** Null until a release that knows the status has scored the lead. */
  contractorStatus: ContractorStatus | null;
  /** When PermitTorch first saw the permit; null when the source has no go-live cutoff or the
   *  permit came in a backfill, because then the date means nothing. */
  firstSeenAt: string | null;
  /** The signed-in user's own tag. Never anyone else's. */
  myOutcome: LeadOutcome | null;
}
export interface LeadsResponse extends Paged<LeadSummary> { freshness: Freshness; }

/** What a record link opens: the city's own page, or the raw data row (REST, DATA). */
export type RecordLinkKind = "PAGE" | "REST" | "DATA";
export interface LeadSignal { signalType: string; description: string; weight: number; }
export interface LeadDetail extends LeadSummary {
  confidence: number; firstDetectedAt: string; lastUpdatedAt: string;
  permit: {
    permitNumber: string | null; description: string | null; zip: string | null;
    issuedDate: string | null; squareFootage: number | null;
    ownerName: string | null; contractorName: string | null;
    rawStatus: string | null; recordType: string | null; workType: string | null;
    expirationDate: string | null; inspectionDate: string | null;
    businessName: string | null; propertyType: string | null;
  };
  /** `phone`, `email` and `licenseNumber` are the party's own, as the permit record itself
   *  publishes them. Null when the record has none. */
  participants: {
    role: string; name: string;
    phone: string | null; email: string | null; licenseNumber: string | null;
  }[];
  signals: LeadSignal[];
  /** `url` is the dataset's home page, the same for every record of a source. `recordUrl`
   *  opens this one record and is null when the source has no such link. */
  source: {
    name: string; url: string; lastCheckedAt: string | null;
    recordUrl: string | null; recordUrlKind: RecordLinkKind | null;
    /** A monthly source carries `dataThrough`, the newest permit date it holds. */
    cadence?: PublishCadence; dataThrough?: string | null;
  };
}

export interface Market { id: string; name: string; city: string; state: string; slug: string; }
export interface MarketStats {
  slug: string; totalLast30Days: number;
  byCategory: Record<FireCategory, number>; lastUpdatedAt: string | null;
}
/** One ten-point score band of the admin lead tags report. `worthContactingShare` is null below
 *  `minAnswersPerBand` answers. */
export interface OutcomeBand {
  low: number; high: number;
  worthContacting: number; alreadyAwarded: number; wrongTrade: number; tooLate: number;
  total: number; worthContactingShare: number | null;
}
/** How old the permit was when it was tagged, from its issue date or else its filing date. */
export type PermitAgeFilter = "ALL" | "RECENT" | "OLDER";
/** A scoring version names the rules and weights behind a score; "unversioned" is tags made before versions existed. */
export interface OutcomeVersion { version: string; answers: number; }
export interface LeadOutcomeReport {
  bands: OutcomeBand[]; minAnswersPerBand: number;
  /** The scoring version these bands count, and the one scoring leads right now. */
  version: string; currentVersion: string;
  /** Every version with answers, within the market filter. */
  versions: OutcomeVersion[];
  permitAge: PermitAgeFilter;
}

export interface SavedLeadItem { id: string; status: SavedLeadStatus; createdAt: string; lead: LeadSummary; }
export interface AccountMe {
  /** Internal user id (analytics-safe; never the Firebase uid). */
  id: string;
  email: string; role: "MEMBER" | "ADMIN" | "SUPER_ADMIN";
  organizationName: string; plan: PlanTier | null; digestFrequency: DigestFrequency;
  /** A Stripe subscription still exists (incl. unpaid/paused/incomplete): use the billing portal, not checkout. */
  hasLiveSubscription: boolean;
  /** False while the account has no verified email on file: no digest can reach it. */
  emailVerified?: boolean;
  /** False until the user agrees to the current terms. The API serves no leads before that. */
  termsAccepted: boolean;
  /** PermitTorch is free during the pilot: every active market and feature, no upgrade or checkout. */
  freeAccess: boolean;
}
/** The digest settings: how often, and which of the user's markets it covers. */
/** Which lists the digest carries. */
export type DigestContent = "ALL" | "EARLY_PROJECTS" | "FIRE_LEADS";
export interface EmailPreferences { frequency: DigestFrequency; marketSlugs: string[]; content?: DigestContent; }
/** How often the roofing alert email goes out. AS_FOUND: within about an hour of a new lead. */
export type RoofAlertFrequency = "NONE" | "AS_FOUND" | "DAILY" | "WEEKLY";
/** A user's roofing alert. `zips` narrows the homes; empty means every ZIP on the list.
 *  `homesAvailable` is false where roof leads are not open to the account.
 *  `text`: the same leads also go to the user's confirmed mobile number as a text message. */
export interface RoofAlertPreferences {
  frequency: RoofAlertFrequency; posts: boolean; homes: boolean; zips: string[]; homesAvailable: boolean;
  text?: boolean;
}
/** A user's own mobile number for text alerts. `available` is false until text messages are
 *  switched on for the deployment. `phone` is masked, `from` is the number texts come from. */
export interface TextPhone {
  available: boolean; phone: string | null; verified: boolean; optedOut: boolean; from: string | null;
}
/** Which product a source or run feeds: fire permits, or the admin-only pre-sprinkler leads. */
export type SourceFeed = "FIRE" | "PRE_SPRINKLER" | "EARLY_PROJECTS" | "ROOF_LEADS" | "SOCIAL_LEADS";
export interface AdminSource {
  id: string; name: string; city: string; state: string; active: boolean;
  healthStatus: HealthStatus; lastSuccessfulRunAt: string | null; recordsLastRun: number;
  feed: SourceFeed;
}

export type RemovalKind = "PHONE" | "EMAIL" | "NAME" | "RECORD";
/** Something a person asked to have removed. `label` is set for a record only: its city and state. */
export interface Removal {
  id: string; kind: RemovalKind; value: string; label: string | null; note: string | null;
  recordsAffected: number; createdAt: string;
}
export interface RemovalPreview {
  permits: number;
  cities: { city: string; state: string; permits: number }[];
}
/** A permit the admin may pick to remove. It carries no name and no contact detail. */
export interface RemovalRecord {
  permitId: string; permitNumber: string | null; address: string | null;
  city: string; state: string; filedDate: string | null;
}
export interface ScraperRunSummary {
  id: string; apifyRunId: string; status: string; startedAt: string; finishedAt: string | null;
  recordsImported: number; duplicatesSkipped: number; failures: number; durationSeconds: number;
  feed: SourceFeed;
}

// Admin-only pre-sprinkler leads: building permits for new homes, ADUs and additions with no fire
// sprinkler application found at the address yet. The labels come from the API.
export type PreSprinklerKind = "NEW_HOME" | "ADU" | "ADDITION";
export type SprinklerRequirement = "REQUIRED" | "CONDITIONAL";
export type SprinklerCheckStatus = "NONE_FOUND" | "FOUND" | "UNAVAILABLE";
export type PreSprinklerStanding = "OPEN" | "SPRINKLER_FILED" | "CHECK_UNAVAILABLE" | "NO_LONGER_LISTED";
export type PreSprinklerContactRole = "CONTRACTOR" | "APPLICANT" | "OWNER" | "ARCHITECT" | "ENGINEER" | "OTHER";
/** A party as the permit record publishes it. */
export interface PreSprinklerContact {
  role: PreSprinklerContactRole; roleLabel: string | null; name: string | null; company: string | null;
  phone: string | null; email: string | null; licenseNumber: string | null;
}
export interface SprinklerMatch {
  permitNumber: string | null; sourceId: string | null; filedDate: string | null; status: string | null;
}
export interface PreSprinklerSignal { signalType: string; description: string; weight: number; }
export interface PreSprinklerLead {
  id: string; marketSlug: string; marketName: string; sourceId: string;
  permitNumber: string; permitTypeLabel: string | null;
  kind: PreSprinklerKind; kindLabel: string;
  sprinklerRequirement: SprinklerRequirement; requirementLabel: string;
  status: string | null; filedOn: string | null; description: string | null; projectName: string | null;
  street: string | null; city: string | null; state: string | null; zip: string | null;
  squareFeet: number | null; sizeKnown: boolean; valuation: number | null;
  recordUrl: string | null; portalUrl: string | null;
  sprinklerCheckStatus: SprinklerCheckStatus; sprinklerLabel: string; sprinklerTooltip: string | null;
  sprinklerMatches: SprinklerMatch[]; sprinklerCheckedFrom: string | null; sprinklerCheckedAt: string | null;
  notes: string[]; score: number; standing: PreSprinklerStanding; standingLabel: string;
  firstSeenAt: string; lastSeenAt: string;
  contacts: PreSprinklerContact[];
  /** Detail only. */
  signals?: PreSprinklerSignal[] | null;
  /** Why the lead ranks as it does by who is on the record (tract or repeat builder, or no contractor). */
  builderTag?: string | null;
}
export interface PreSprinklerMarket { slug: string; name: string; }

/** A project found before any fire-protection permit: a building application still in plan review,
 *  or a case on a planning body's agenda. Labels and the stage line come from the API. */
export type EarlyProjectKind = "BUILDING_APPLICATION" | "PLANNING_CASE" | "HOUSING_CREDIT";
/** A name the public record itself states. A phone, where a record prints one, comes with `contacts`. */
// role: applicant | owner | other as the record names them; taxpayer = the city parcel file's taxpayer for the address.
// contact = the owner's contact on the state's housing tax credit list.
// contractor = named on a trade permit issued at the address; note says which permit.
// sourceUrl: the parcel or permit record that states a taxpayer's or contractor's name.
export interface EarlyProjectParty {
  role: string; name: string; sourceUrl?: string | null; note?: string | null;
  /** The name reads as a company and its public business listing can be asked for. Never true for a person. */
  canFindListing?: boolean;
}
/** A public business listing matching a company name on a project. It may be a different business. */
export interface BusinessListing { name: string; address: string | null; phone: string | null; website: string | null; mapsUrl: string | null; }
export interface BusinessListings { searchedFor: string; listings: BusinessListing[]; }
export interface EarlyProject {
  id: string; marketSlug: string; marketName: string; sourceName: string;
  kind: EarlyProjectKind; kindLabel: string; caseType: string; caseTypeLabel: string;
  caseNumber: string | null; title: string; description: string | null; stageLabel: string;
  status: string | null; statusOn: string | null; filedOn: string | null;
  meetingOn: string | null; meetingBody: string | null; propertyUse: string | null;
  street: string | null; city: string | null; state: string | null; zip: string | null;
  parties: EarlyProjectParty[];
  recordUrl: string | null; documentUrl: string | null; portalUrl: string | null;
  score: number; reason: string; isNew: boolean; firstSeenAt: string; lastSeenAt: string;
  /** Only on the detail response. */
  signals: LeadSignal[] | null;
  /** Only on the detail response: places the subscriber can look for a contact themselves. */
  lookups?: EarlyProjectLookup[] | null;
  /** Only on the detail response: the names on the project in the order to try them. */
  contacts?: EarlyProjectContact[] | null;
}
/** A name on the project and what the record shows about it. The order is the API's. */
export interface EarlyProjectContact {
  role: string; name: string; reason: string; sourceUrl?: string | null; note?: string | null;
  /** The name reads as a company and its public business listing can be asked for. Never true for a person. */
  canFindListing?: boolean;
  /** The phone the state's housing list prints for its contact. */
  phone?: string | null;
}
export interface EarlyProjectLookup { label: string; url: string; hint: string; }
export interface EarlyProjectCity { city: string; state: string | null; count: number; }
/** `lastCheckedAt`: the latest successful read of any early-project source in view (ISO). */
export interface EarlyProjectsResponse extends Paged<EarlyProject> {
  cities: EarlyProjectCity[]; lastCheckedAt: string | null;
}

/** Wire values of the API's FeedbackType (POST /api/feedback). */
export type FeedbackType = "IDEA" | "PROBLEM" | "DATA_REQUEST" | "OTHER";
/** The sender is always the signed-in account; the body never names a user. */
export interface FeedbackInput { type: FeedbackType; message: string; pagePath: string | null; }

// ── Roof leads (homes for roofers) ──────────────────────────────────────────────
export type RoofEventKind = "ENTIRE_REROOF" | "PARTIAL_REROOF" | "NEW_BUILD" | "YEAR_BUILT" | "CHECKED";
export type RoofConfidence = "HIGH" | "MEDIUM" | "LOW";
export type RoofSource = "TDI_WINDSTORM" | "HOUSTON_SOLD_PERMITS" | "HCAD" | "HCAD_PERMITS";
export type RoofOutcome = "KNOCKED" | "APPOINTMENT" | "SOLD" | "NOT_INTERESTED" | "ROOF_ALREADY_NEW";

export interface RoofEvent {
  id: string; source: RoofSource; sourceLabel: string; kind: RoofEventKind; kindLabel: string;
  eventDate: string; description: string; sourceRecordId: string; contractor: string | null;
  valuation: number | null; buildingType: string | null; recordUrl: string | null; firstSeenAt: string;
}

export interface RoofSignal { signalType: string; description: string; weight: number; }

export interface RoofHome {
  id: string; marketSlug: string; address: string; city: string | null; zip: string | null; county: string | null;
  buildingType: string | null; roofDate: string | null; roofAgeYears: number | null; roofEvent: RoofEventKind | null;
  confidence: RoofConfidence | null; confidenceLabel: string; evidence: string; recordsArea: boolean;
  partialReroofDate: string | null; lastCheckedOn: string | null; latestWorkOn: string | null;
  score: number; myOutcome: RoofOutcome | null; myOutcomeLabel: string | null; firstSeenAt: string;
  events?: RoofEvent[] | null; signals?: RoofSignal[] | null;
}

export interface NewRoof {
  eventId: string; homeId: string; address: string; city: string | null; zip: string | null;
  kind: RoofEventKind; kindLabel: string; eventDate: string; source: RoofSource; sourceLabel: string;
  sourceRecordId: string; description: string; contractor: string | null; valuation: number | null;
  recordUrl: string | null; firstSeenAt: string;
}

export interface RoofZip { zip: string; homes: number; }
export interface RoofMarket { slug: string; name: string; homes: number; zips: RoofZip[]; }
export interface RoofSourceFreshness { source: RoofSource; label: string; newestRecordOn: string | null; lastUpdatedAt: string | null; }
export interface RoofOverview { markets: RoofMarket[]; sources: RoofSourceFreshness[]; lastUpdatedAt: string | null; }

// ── Social leads (public posts that read as leads) ──────────────────────────────
export type SocialTrade = "ROOFING" | "FIRE";
export type SocialLeadKind = "REQUEST" | "OPENING";
export type SocialSort = "NEWEST" | "SCORE";
/** The network a post was read on, always as a logged-out visitor sees it. */
export type SocialSource = "FACEBOOK" | "NEXTDOOR";

export interface SocialSignal { signalType: string; description: string; weight: number; }

/** A personal author is never named: authorLabel says only what kind of author posted. */
export interface SocialLead {
  id: string; trade: SocialTrade; kind: SocialLeadKind; kindLabel: string;
  source: SocialSource; sourceLabel: string; tags: string[]; url: string; message: string;
  publishedAt: string; authorKind: "PERSON" | "PAGE"; authorLabel: string; groupName: string | null;
  areaSlug: string; place: string; commentsCount: number; score: number; firstSeenAt: string;
  signals: SocialSignal[];
}

export interface SocialArea { slug: string; name: string; leads: number; }

export interface SocialSourceCount { source: SocialSource; label: string; leads: number; }

export interface SocialLeadsResponse extends Paged<SocialLead> {
  areas: SocialArea[]; sources: SocialSourceCount[]; lastCheckedAt: string | null;
}
