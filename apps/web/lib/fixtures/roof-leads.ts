import type { NewRoof, RoofHome, RoofOverview } from "@permittorch/types";

const home: RoofHome = {
  id: "rh-1", marketSlug: "houston-tx", address: "5127 PEASE ST", city: "HOUSTON", zip: "77023", county: "HARRIS",
  buildingType: "Single Family", roofDate: "2006-05-05", roofAgeYears: 20, roofEvent: "ENTIRE_REROOF",
  confidence: "HIGH", confidenceLabel: "High: a dated re-roof certificate or roofing permit",
  evidence: "Roofing permit 2006-05-05 (HCAD permit record 061-1028209-0121320090021)", recordsArea: true,
  partialReroofDate: null, lastCheckedOn: null, latestWorkOn: "2006-05-05", score: 75, myOutcome: null,
  myOutcomeLabel: null, firstSeenAt: "2026-12-19T06:00:00Z", events: null, signals: null,
};

export const mockRoofHomes: RoofHome[] = [
  home,
  {
    ...home, id: "rh-2", address: "5131 PEASE ST", roofDate: "1938-01-01", roofAgeYears: 88, roofEvent: "YEAR_BUILT",
    confidence: "MEDIUM", confidenceLabel: "Medium: a new-build date, or year built where roofing work is recorded",
    evidence: "Year built 1938, no later roofing record (HCAD)", latestWorkOn: null, score: 65,
    myOutcome: "KNOCKED", myOutcomeLabel: "Knocked or mailed",
  },
];

export const mockRoofHomeDetail: RoofHome = {
  ...home,
  events: [{
    id: "re-1", source: "HCAD_PERMITS", sourceLabel: "HCAD permit record", kind: "ENTIRE_REROOF",
    kindLabel: "Entire re-roof", eventDate: "2006-05-05",
    description: "Roofing permit 2006-05-05 (HCAD permit record 061-1028209-0121320090021)",
    sourceRecordId: "061-1028209-0121320090021", contractor: null, valuation: null, buildingType: "Single Family",
    recordUrl: null, firstSeenAt: "2026-12-19T06:00:00Z",
  }],
  signals: [
    { signalType: "ROOF_AGE_20_PLUS", description: "Roof dated 2006-05-05: 20 years old", weight: 40 },
    { signalType: "BASE", description: "Baseline for a home with a public roofing or building record", weight: 20 },
    { signalType: "DOCUMENTED_DATE", description: "The roof date is a dated re-roof record", weight: 15 },
  ],
};

export const mockNewRoofs: NewRoof[] = [{
  eventId: "re-2", homeId: "rh-3", address: "2529 RUSK ST", city: "HOUSTON", zip: "77003", kind: "ENTIRE_REROOF",
  kindLabel: "Entire re-roof", eventDate: "2026-12-17", source: "HOUSTON_SOLD_PERMITS", sourceLabel: "Houston permit",
  sourceRecordId: "26111519", description: "Roofing permit 2026-12-17 (Houston permit 26111519)",
  contractor: "APOLLO ROOFING", valuation: null, recordUrl: null, firstSeenAt: "2026-12-19T06:00:00Z",
}];

export const mockRoofOverview: RoofOverview = {
  markets: [
    { slug: "houston-tx", name: "Houston & Harris County", homes: 5800, zips: [{ zip: "77023", homes: 5800 }] },
    { slug: "galveston-tx", name: "Galveston County", homes: 0, zips: [] },
  ],
  sources: [{ source: "HCAD", label: "Harris County Appraisal District (year built)", newestRecordOn: null, lastUpdatedAt: "2026-12-19T06:00:00Z" }],
  lastUpdatedAt: "2026-12-19T06:00:00Z",
};
