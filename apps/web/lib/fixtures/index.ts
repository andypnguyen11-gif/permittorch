// FIXTURE CONTRACT: lib/api.ts (frozen) calls these by name in mock mode.
// Signatures mirror lib/api.ts with token parameters dropped. Do NOT add,
// remove, or rename these functions. Bodies are thin adapters over the
// mock* fixture internals below.
// NOTE: getMarkets/getMarketStats are intentionally ABSENT — lib/api.ts's
// mock branch imports mockMarkets/mockMarketStats from ./markets (WS3-owned).
import type {
  BusinessListings,
  AccountMe, AdminSource, DigestFrequency, EarlyProject, EarlyProjectsResponse, EmailPreferences, FeedbackInput, LeadDetail, LeadsResponse,
  Market, Paged, PlanTier, PreSprinklerLead, PreSprinklerMarket, Removal, RemovalPreview, RemovalRecord,
  SavedLeadItem, SavedLeadStatus, ScraperRunSummary, LeadOutcomeReport,
  NewRoof, RoofAlertPreferences, TextPhone, RoofHome, RoofOutcome, RoofOverview, SocialLeadsResponse,
} from "@permittorch/types";
import {
  ApiError, type CreateRemovalInput, type EarlyProjectsQuery, type LeadsExport, type LeadsQuery, type PreSprinklerQuery,
  type NewRoofsQuery, type RoofAlertUpdate, type RoofHomesQuery, type SocialLeadsQuery,
} from "@/lib/api";
import { mockLeads, mockLeadsResponse, mockLeadDetail } from "./leads";
import { mockSavedLeads } from "./saved";
import { mockAccountForRole, mockAccountMarkets, mockAccountMe } from "./account";
import {
  mockAdminSources, mockAdminRuns, mockRemovals, mockRemovalPreview, mockRemovalRecords,
  mockPreSprinklerLeads, mockPreSprinklerMarkets,
} from "./admin";

import { mockEarlyProjects, mockEarlyProjectSignals } from "./early-projects";
import { mockNewRoofs, mockRoofHomeDetail, mockRoofHomes, mockRoofOverview } from "./roof-leads";
import { mockSocialAreas, mockSocialLeads, mockSocialSources } from "./social-leads";

// In-memory saved-leads state so optimistic UI flows work in mock dev.
const savedState: SavedLeadItem[] = [...mockSavedLeads];

export async function getLeads(params: LeadsQuery): Promise<LeadsResponse> { return mockLeadsResponse(params); }
export async function getLead(id: string): Promise<LeadDetail> { return mockLeadDetail(id); }
// A stand-in for the API's file: the matching fixture leads, all pages, in three columns.
export async function exportLeadsCsv(params: LeadsQuery): Promise<LeadsExport> {
  const { items } = mockLeadsResponse({ ...params, page: 1, pageSize: mockLeads.length });
  const quote = (value: string) => `"${value.replace(/"/g, '""')}"`;
  const lines = ["Score,Address,City", ...items.map((l) => `${l.score},${quote(l.address ?? "")},${quote(l.city)}`)];
  return { blob: new Blob([lines.join("\r\n") + "\r\n"], { type: "text/csv" }), truncated: false };
}
export async function getSavedLeads(): Promise<SavedLeadItem[]> { return [...savedState]; }
export async function saveLead(fireOpportunityId: string): Promise<SavedLeadItem> {
  const lead = mockLeads.find((l) => l.id === fireOpportunityId);
  if (!lead) throw new ApiError("Lead not found", 404);
  const existing = savedState.find((s) => s.lead.id === fireOpportunityId);
  if (existing) return existing;
  const item: SavedLeadItem = {
    id: `saved-${fireOpportunityId}`,
    status: "SAVED",
    createdAt: new Date().toISOString(),
    lead,
  };
  savedState.unshift(item);
  return item;
}
// Unknown ids mirror the API: 404 (PATCH/DELETE /api/saved-leads/{id}).
export async function updateSavedLead(id: string, status: SavedLeadStatus): Promise<void> {
  const idx = savedState.findIndex((s) => s.id === id);
  if (idx < 0) throw new ApiError("Saved lead not found", 404);
  savedState[idx] = { ...savedState[idx], status };
}
export async function unsaveLead(id: string): Promise<void> {
  const idx = savedState.findIndex((s) => s.id === id);
  if (idx < 0) throw new ApiError("Saved lead not found", 404);
  savedState.splice(idx, 1);
}
export async function setLeadOutcome(): Promise<void> { /* mock no-op */ }
export async function clearLeadOutcome(): Promise<void> { /* mock no-op */ }
export async function getLeadOutcomeReport(): Promise<LeadOutcomeReport> {
  return {
    minAnswersPerBand: 10, version: "r1-000000", currentVersion: "r1-000000", versions: [], permitAge: "ALL",
    bands: [9, 8, 7, 6, 5, 4, 3, 2, 1, 0].map((b) => ({
      low: b * 10, high: b === 9 ? 100 : b * 10 + 9,
      worthContacting: 0, alreadyAwarded: 0, wrongTrade: 0, tooLate: 0, total: 0, worthContactingShare: null,
    })),
  };
}
export async function getAccountMarkets(): Promise<Market[]> { return [...mockAccountMarkets]; }
export async function getAccountMe(): Promise<AccountMe> { return mockAccountForRole(); }
export async function getEmailPreferences(): Promise<EmailPreferences> {
  return { frequency: mockAccountMe.digestFrequency, marketSlugs: [mockAccountMarkets[0].slug] };
}
export async function updateEmailPreferences(_frequency: DigestFrequency, _marketSlugs?: string[]): Promise<void> { /* mock no-op */ }
export async function getRoofAlerts(): Promise<RoofAlertPreferences> {
  return { frequency: "NONE", posts: true, homes: true, zips: [], homesAvailable: true };
}
export async function updateRoofAlerts(update: RoofAlertUpdate): Promise<RoofAlertPreferences> {
  return { posts: true, homes: true, zips: [], homesAvailable: true, ...update };
}
const mockPhone = (phone: string | null, verified: boolean): TextPhone =>
  ({ available: true, phone, verified, optedOut: false, from: "(833) 555-0100" });
export async function getTextPhone(): Promise<TextPhone> { return mockPhone(null, false); }
export async function setTextPhone(phone: string): Promise<TextPhone> {
  return mockPhone(`(•••) •••-${phone.replace(/\D/g, "").slice(-4)}`, false);
}
export async function verifyTextPhone(_code: string): Promise<TextPhone> { return mockPhone("(•••) •••-0142", true); }
export async function removeTextPhone(): Promise<TextPhone> { return mockPhone(null, false); }
export async function acceptTerms(_version: string): Promise<void> { /* mock no-op */ }
// Mock mode accepts the sample-lead form as a no-op success.
export async function submitFeedback(_input: FeedbackInput): Promise<void> {}

export async function submitSampleLeadRequest(_input: { name: string; email: string; company: string; marketSlug: string }): Promise<void> {}
export async function createCheckout(_plan: PlanTier, _marketSlugs: string[]): Promise<{ url: string }> { return { url: "#" }; }
export async function createBillingPortal(): Promise<{ url: string }> { return { url: "#" }; }
export async function getAdminSources(): Promise<AdminSource[]> { return mockAdminSources; }
export async function getAdminRuns(params: { sourceId?: string; page?: number }): Promise<Paged<ScraperRunSummary>> { return mockAdminRuns(params); }
export async function setSourceActive(id: string, active: boolean): Promise<void> {
  const src = mockAdminSources.find((s) => s.id === id);
  if (src) src.active = active;
}
export async function getRemovals(): Promise<Paged<Removal>> {
  return { items: mockRemovals, total: mockRemovals.length, page: 1, pageSize: 25 };
}
export async function previewRemoval(): Promise<RemovalPreview> { return mockRemovalPreview; }
export async function searchRemovalRecords(): Promise<RemovalRecord[]> { return mockRemovalRecords; }
export async function createRemoval(input: CreateRemovalInput): Promise<Removal> {
  return { id: "rem-new", kind: input.kind, value: input.value ?? "BLD-2026-0117", label: null,
    note: input.note ?? null, recordsAffected: input.confirmedCount, createdAt: new Date().toISOString() };
}
export async function undoRemoval(_id: string): Promise<void> { /* mock no-op */ }
// Mirrors the API's filters closely enough for mock dev: standing defaults to OPEN, "ALL" shows every one.
function preSprinklerMatches(params: PreSprinklerQuery): PreSprinklerLead[] {
  const standing = params.standing ?? "OPEN";
  return mockPreSprinklerLeads
    .filter((l) => standing === "ALL" || l.standing === standing)
    .filter((l) => !params.market || l.marketSlug === params.market)
    .filter((l) => !params.kind || l.kind === params.kind)
    .filter((l) => !params.filedFrom || (l.filedOn !== null && l.filedOn >= params.filedFrom))
    .filter((l) => !params.filedTo || (l.filedOn !== null && l.filedOn <= params.filedTo))
    .sort((a, b) => b.score - a.score);
}
export async function getPreSprinklerLeads(params: PreSprinklerQuery): Promise<Paged<PreSprinklerLead>> {
  const items = preSprinklerMatches(params);
  return { items, total: items.length, page: 1, pageSize: 100 };
}
export async function getPreSprinklerMarkets(): Promise<PreSprinklerMarket[]> { return mockPreSprinklerMarkets; }
export async function exportPreSprinklerCsv(params: PreSprinklerQuery): Promise<LeadsExport> {
  const quote = (value: string) => `"${value.replace(/"/g, '""')}"`;
  const lines = ["City,Address,Building permit #",
    ...preSprinklerMatches(params).map((l) => `${quote(l.city ?? "")},${quote(l.street ?? "")},${quote(l.permitNumber)}`)];
  return { blob: new Blob([lines.join("\r\n") + "\r\n"], { type: "text/csv" }), truncated: false };
}

export async function getEarlyProjects(params: EarlyProjectsQuery): Promise<EarlyProjectsResponse> {
  const text = params.q?.toLowerCase();
  const cities = new Map<string, number>();
  const inScope = mockEarlyProjects.filter((p) => (!params.market || p.marketSlug === params.market)
    && (!params.kind || p.kind === params.kind)
    && (!text || `${p.title} ${p.street ?? ""} ${p.caseNumber ?? ""}`.toLowerCase().includes(text)));
  for (const p of inScope) if (p.city) cities.set(p.city, (cities.get(p.city) ?? 0) + 1);
  const items = inScope.filter((p) => !params.city || p.city?.toLowerCase() === params.city.toLowerCase());
  return {
    items, total: items.length, page: 1, pageSize: 50,
    cities: [...cities].map(([city, count]) => ({ city, state: "MI", count })),
    lastCheckedAt: "2026-12-02T06:30:00Z",
  };
}
export async function getBusinessListings(name: string): Promise<BusinessListings> {
  return {
    searchedFor: name,
    listings: [{ name: "M&M Electric", address: "1200 Example Ave, Detroit, MI 48201", phone: "(313) 555-0100", website: "https://example.com", mapsUrl: "https://maps.google.com/?q=M%26M+Electric" }],
  };
}

export async function getEarlyProject(id: string): Promise<EarlyProject> {
  const project = mockEarlyProjects.find((p) => p.id === id);
  if (!project) throw new ApiError("Not found", 404);
  return { ...project, signals: mockEarlyProjectSignals };
}

export async function getRoofOverview(): Promise<RoofOverview> { return mockRoofOverview; }

export async function getRoofHomes(params: RoofHomesQuery): Promise<Paged<RoofHome>> {
  const items = mockRoofHomes.filter((h) => (!params.zip || h.zip === params.zip)
    && (h.roofAgeYears ?? -1) >= (params.minAge ?? 15));
  return { items, total: items.length, page: 1, pageSize: 50 };
}

export async function getRoofHome(id: string): Promise<RoofHome> {
  if (id !== mockRoofHomeDetail.id && !mockRoofHomes.some((h) => h.id === id)) throw new ApiError("Not found", 404);
  return { ...mockRoofHomeDetail, ...mockRoofHomes.find((h) => h.id === id), events: mockRoofHomeDetail.events, signals: mockRoofHomeDetail.signals };
}

export async function getNewRoofs(params: NewRoofsQuery): Promise<Paged<NewRoof>> {
  const items = mockNewRoofs.filter((r) => !params.kind || r.kind === params.kind);
  return { items, total: items.length, page: 1, pageSize: 50 };
}

export async function setRoofOutcome(homeId: string, outcome: RoofOutcome): Promise<void> { void homeId; void outcome; }
export async function clearRoofOutcome(homeId: string): Promise<void> { void homeId; }
export async function optOutRoofHome(homeId: string): Promise<void> { void homeId; }

export async function exportRoofCsv(list: "homes" | "new-roofs"): Promise<LeadsExport> {
  const text = list === "homes" ? "Address,City,ZIP\r\n5127 PEASE ST,HOUSTON,77023\r\n" : "Date,Address\r\n2026-12-17,2529 RUSK ST\r\n";
  return { blob: new Blob([text], { type: "text/csv" }), truncated: false };
}

export async function getSocialLeads(params: SocialLeadsQuery): Promise<SocialLeadsResponse> {
  const items = mockSocialLeads.filter((l) => l.trade === params.trade
    && (!params.area || l.areaSlug === params.area) && (!params.kind || l.kind === params.kind)
    && (!params.source || l.source === params.source)
    && (!params.q || l.message.toLowerCase().includes(params.q.toLowerCase())));
  return {
    items, total: items.length, page: 1, pageSize: 25,
    areas: mockSocialAreas[params.trade], sources: mockSocialSources[params.trade], lastCheckedAt: "2026-12-19T08:00:00Z",
  };
}
export async function removeSocialLead(id: string): Promise<void> { void id; }

// Internal fixture exports for app tests.
export { mockSocialAreas, mockSocialLeads, mockSocialSources } from "./social-leads";
export { mockEarlyProjects, mockHousingProject } from "./early-projects";
export { mockNewRoofs, mockRoofHomeDetail, mockRoofHomes, mockRoofOverview } from "./roof-leads";
export { mockLeads, mockLeadDetails, mockLeadsResponse, mockLeadDetail } from "./leads";
export { mockSavedLeads } from "./saved";
export { mockAccountMe, mockAccountMarkets } from "./account";
export {
  mockAdminSources, mockAdminRuns, mockRemovals, mockRemovalPreview, mockRemovalRecords,
  mockPreSprinklerLeads, mockPreSprinklerMarkets,
} from "./admin";
export { mockMarkets, mockMarketStats } from "./markets";
