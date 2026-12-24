namespace PermitTorch.Api.Data;

public enum HealthStatus { Healthy, Warning, Stale, Failed, Disabled }
public enum FireCategory { FireSprinkler, FireAlarm, FireSuppression, KitchenSuppression, FireInspection, ViolationCorrection, GeneralFireProtection }
public enum ParticipantRole { Owner, Applicant, Contractor, GeneralContractor }
public enum UserRole { Member, Admin, SuperAdmin }          // SuperAdmin = PermitTorch staff
public enum PlanTier { Starter, Pro, Territory }
public enum SavedLeadStatus { Saved, Contacted }
// A user's own judgment of a lead, for checking the score against what contractors find.
public enum LeadOutcomeKind { WorthContacting, AlreadyAwarded, WrongTrade, TooLate }
public enum DigestFrequency { None, Daily, Weekly }
// What a digest carries. Stored as an int: append only.
public enum DigestContent { All, EarlyProjects, FireLeads }
// How often a roofing alert email goes out. AsFound: on the first hourly sweep after new leads
// arrive. Stored as an int: append only.
public enum RoofAlertFrequency { None, AsFound, Daily, Weekly }
public enum RemovalKind { Phone, Email, Name, Record }
public enum PermitStatusKind { New, Active, Inspection, Failed, Closed, Unknown }
// Who the record names as contractor, read from the permit itself. FireContractorNamed means the
// fire work on this permit is most likely awarded; OtherContractorNamed (usually the GC) means
// the fire sub is not visible yet. NotApplicable: an inspection or violation with no name, which
// says nothing. Stored null on leads not yet scored by a release that knows the status.
// NotPublished: the source never publishes the contractor, so the record cannot say either way.
// FilerNamed: a fire-work permit from a source whose only named party is whoever filed it (Detroit's
// trade permits), and it names one. The record has no contractor column, so it cannot say "no
// contractor"; a permit somebody filed for the fire work itself is not an open job either.
// Stored as an integer: only ever append.
public enum ContractorStatus { NotApplicable, NoContractorListed, OtherContractorNamed, FireContractorNamed, NotPublished, FilerNamed }
// How often a source's publisher adds records. A monthly source is described by the newest
// record it holds, never by how recently the scraper ran.
public enum PublishCadence { Daily, Monthly }
// What a permit's record link opens: the city's own page for the record, the ArcGIS attribute
// listing for the row, or the open-data API's answer for the row.
public enum RecordLinkKind { Page, Rest, Data }
// Whether the permit itself is the fire work (a sprinkler, alarm or suppression permit, whose
// named contractor does that work) or a building permit that only mentions it. Resolved from the
// city's own permit type by the provider; null on permits stored before it was known.
public enum PermitScope { FireWorkPermit, BuildingPermit }
// Where a lead stands in "who should a contractor call first today", best first. The feed sorts on
// it before freshness. Building permits whose record says the fire work is still ahead lead; a
// permit that is the fire work itself ranks below them, as it is normally pulled by the installer.
// NotFireWork: the record describes no fire-protection work, and the lead is hidden.
public enum LeadStanding
{
    FireWorkAhead, FireWorkMentioned, FireWorkPermitNoContractor, InspectionOrViolation,
    FireWorkPermitContractorNamed, FireFirmNamed, Closed, NotFireWork,
}
// Which product a source or a scraper run feeds. Fire sources feed permits and fire_opportunities;
// PreSprinkler sources feed the admin-only pre_sprinkler_* tables, and nothing else. EarlyProjects
// sources feed early_projects: projects found before any fire-protection permit, shown to subscribers
// in their own list. Stored as an integer: only ever append.
public enum SourceFeed { Fire, PreSprinkler, EarlyProjects, RoofLeads, SocialLeads }

// What an early project record is: a building permit application the city is still reviewing, or a
// case on a planning body's agenda, or a project on the state's housing tax credit lists.
// Stored as an integer: only ever append.
public enum EarlyProjectKind { BuildingApplication, PlanningCase, HousingCredit }
// What the record asks for, as the scraper read it from the record's own words.
public enum EarlyProjectCaseType
{
    SitePlan, SpecialLandUse, Rezoning, PlannedDevelopment, SubdivisionCondo, Variance,
    NewConstruction, Addition, Alteration, ChangeOfUse, Other, AffordableHousing,
}
// Open projects are listed. LowRelevance: the record describes work that rarely involves a fire
// system (a house, a re-roof, a sign). Aged: nothing has happened on it for a long time.
// ListedElsewhere: a state housing project with an open application or planning case at its address;
// that record is listed and carries its contact, so the project appears once.
public enum EarlyProjectStanding { Open, LowRelevance, Aged, ListedElsewhere }

// What a pre-sprinkler building permit is for, as the scraper classified it from the city's record.
public enum PreSprinklerKind { NewHome, Adu, Addition }
// California requires a residential sprinkler system in every new one- or two-family home; an ADU
// or addition needs one only under the city's own rule.
public enum SprinklerRequirement { Required, Conditional }
// The scraper's look for a fire sprinkler application at the lead's address. Unavailable: the
// city's fire permits could not be read, which is never the same as finding none.
public enum SprinklerCheckStatus { NoneFound, Found, Unavailable }
// Where a pre-sprinkler lead stands. Open is the default view. NoLongerListed: a run whose source
// reported ok did not list it (issued, closed or aged out of the window).
public enum PreSprinklerStanding { Open, SprinklerFiled, CheckUnavailable, NoLongerListed }
public enum PreSprinklerContactRole { Contractor, Applicant, Owner, Architect, Engineer, Other }
public enum FeedbackType { Idea, Problem, DataRequest, Other }

// Roof leads (homes, for roofers). What a roofing record says happened at a home. Checked: a source
// was searched for the address on that date and held no roofing record; never roof work.
// Stored as integers: only ever append.
public enum RoofEventKind { EntireReroof, PartialReroof, NewBuild, YearBuilt, Checked }
public enum RoofConfidence { High, Medium, Low }
// Which public record a roof event came from.
public enum RoofSource { TdiWindstorm, HoustonSoldPermits, Hcad, HcadPermits }
// A roofer's own note on a home, for checking the list against what they find at the door.
public enum RoofOutcomeKind { Knocked, Appointment, Sold, NotInterested, RoofAlreadyNew }

// Social leads: public social posts read for one trade. Stored as integers: only ever append.
public enum SocialTrade { Roofing, Fire }
// What the post itself says. Request: its author asks for a contractor of the trade. Opening: a
// business says it is opening, building or moving into a place. Never what either implies.
public enum SocialLeadKind { Request, Opening }
// Who posted: a personal profile (never named here) or a page (a business or organisation).
public enum SocialAuthorKind { Person, Page }

/// <summary>The network a social post was read on, always as a logged-out visitor.</summary>
public enum SocialSource { Facebook, Nextdoor }
