import type { EarlyProject } from "@permittorch/types";

const base: EarlyProject = {
  id: "ep-1", marketSlug: "detroit-mi", marketName: "Metro Detroit", sourceName: "Detroit building plan reviews",
  kind: "BUILDING_APPLICATION", kindLabel: "Building application", caseType: "CHANGE_OF_USE", caseTypeLabel: "Change of use",
  caseNumber: "BLD2026-00001", title: "Change of use from retail to restaurant with interior build-out",
  description: "Change of use from retail to restaurant with interior build-out",
  stageLabel: "In plan review", status: "Routed for Electronic Review", statusOn: "2026-12-01",
  filedOn: "2026-12-01", meetingOn: null, meetingBody: null, propertyUse: "COMMERCIAL-IMPROVED · RESTAURANT",
  street: "100 Test Ave", city: "Detroit", state: "MI", zip: "48201", parties: [],
  recordUrl: "https://example.gov/record/1", documentUrl: null, portalUrl: "https://example.gov",
  score: 80, reason: "Building application received Dec 1, 2026. Status: Routed for Electronic Review.",
  isNew: true, firstSeenAt: "2026-12-02T06:30:00Z", lastSeenAt: "2026-12-02T06:30:00Z",
  signals: null,
};

export const mockEarlyProjects: EarlyProject[] = [
  base,
  {
    ...base, id: "ep-2", sourceName: "Livonia Planning Commission agendas",
    kind: "PLANNING_CASE", kindLabel: "Planning case", caseType: "SITE_PLAN", caseTypeLabel: "Site plan",
    caseNumber: "Petition 2026-11-08-07", title: "Site plan approval for a four-story, 96-unit apartment building",
    description: "Petition requesting site plan approval to construct a four-story, 96-unit apartment building.",
    stageLabel: "On the Planning Commission agenda for Dec 8, 2026", status: null, statusOn: null, filedOn: null,
    meetingOn: "2026-12-08", meetingBody: "Planning Commission", propertyUse: null,
    street: "19900 Test Road", city: "Livonia", zip: null,
    parties: [{ role: "applicant", name: "Test Applicant" }, { role: "owner", name: "Test Towers LLC" }],
    recordUrl: "https://example.gov/event/1", documentUrl: "https://example.gov/agenda/1.pdf",
    score: 75, reason: "On the Planning Commission agenda for Dec 8, 2026.", isNew: false,
    lookups: [{
      label: "Search the web for Test Applicant", url: "https://www.google.com/search?q=%22Test%20Applicant%22%20Livonia%20MI",
      hint: "A company's or organization's website or business listing usually gives a phone and email.",
    }],
    contacts: [
      { role: "applicant", name: "Test Applicant", reason: "This record names them." },
      { role: "owner", name: "Test Towers LLC", reason: "This record names them." },
    ],
  },
  {
    ...base, id: "ep-3", caseNumber: "BLD2026-00003", title: "Construct new three-story mixed-use building",
    description: "Construct new three-story mixed-use building", street: "300 Test Ave", isNew: false, score: 60,
    parties: [
      { role: "taxpayer", name: "TEST HOLDINGS LLC", sourceUrl: "https://example.gov/parcel/1" },
      { role: "contractor", name: "Test Electric Inc", sourceUrl: "https://example.gov/permit/ELE-1", note: "Electrical Permit ELE2026-00002, issued 2026-10-06", canFindListing: true },
    ],
    contacts: [
      {
        role: "contractor", name: "Test Electric Inc", sourceUrl: "https://example.gov/permit/ELE-1",
        note: "Electrical Permit ELE2026-00002, issued 2026-10-06", canFindListing: true,
        reason: "Named on a trade permit issued at this address, which may be for a different job there. A contractor on site can usually say who is running the work.",
      },
      {
        role: "taxpayer", name: "TEST HOLDINGS LLC", sourceUrl: "https://example.gov/parcel/1",
        reason: "The name on the city's parcel file. It may be a holding company rather than the party behind the project.",
      },
    ],
  },
];

export const mockEarlyProjectSignals = [
  { signalType: "BASE", description: "A project on the public record before any fire-protection permit", weight: 20 },
  { signalType: "CHANGE_OF_USE", description: "The record describes a change of use", weight: 20 },
];
