import type {
  BusinessListings,
  AccountMe,
  AdminSource,
  ContractorStatus,
  DigestContent,
  DigestFrequency,
  EmailPreferences,
  RoofAlertPreferences,
  RoofAlertFrequency,
  TextPhone,
  FeedbackInput,
  FireCategory,
  LeadDetail,
  LeadsResponse,
  Market,
  MarketStats,
  Paged,
  PermitStatus,
  PlanTier,
  PreSprinklerKind,
  PreSprinklerLead,
  PreSprinklerMarket,
  PreSprinklerStanding,
  Removal,
  RemovalKind,
  RemovalPreview,
  RemovalRecord,
  SavedLeadItem,
  SavedLeadStatus, LeadOutcome, LeadOutcomeReport, PermitAgeFilter,
  ScraperRunSummary,
  EarlyProject, EarlyProjectKind, EarlyProjectsResponse,
  NewRoof, RoofConfidence, RoofEventKind, RoofHome, RoofOutcome, RoofOverview,
  SocialLeadKind, SocialLeadsResponse, SocialSort, SocialSource, SocialTrade,
} from "@permittorch/types";
import { resolveApiBaseUrl } from "@/lib/api-base-url";

export class ApiError extends Error {
  constructor(message: string, public readonly status: number) {
    super(message);
    this.name = "ApiError";
  }
}

export interface LeadsQuery {
  market?: string; category?: FireCategory; minScore?: number;
  maxAgeDays?: number; status?: PermitStatus; q?: string;
  /** Leaves out leads whose contractor status is this value; a null status is never excluded. */
  excludeContractorStatus?: ContractorStatus;
  page?: number; pageSize?: number;
}

function isMock(): boolean {
  return process.env.NEXT_PUBLIC_API_MOCK === "1";
}

// Fixtures are owned by WS4 (apps/web/lib/fixtures/). Imported lazily so the
// fixture module is only ever loaded when NEXT_PUBLIC_API_MOCK=1 — marketing
// builds never touch it.
function fixtures() {
  return import("@/lib/fixtures");
}

function buildQuery(params: Record<string, string | number | undefined>): string {
  const search = new URLSearchParams();
  for (const [key, value] of Object.entries(params)) {
    if (value !== undefined && value !== "") search.set(key, String(value));
  }
  const qs = search.toString();
  return qs ? `?${qs}` : "";
}

export async function apiFetch<T>(
  path: string,
  init: RequestInit = {},
  token?: string,
): Promise<T> {
  // Literal process.env references so Next inlines them into the client bundle.
  const base = resolveApiBaseUrl({
    NEXT_PUBLIC_API_URL: process.env.NEXT_PUBLIC_API_URL,
    NODE_ENV: process.env.NODE_ENV,
  });
  const headers = new Headers(init.headers);
  if (token) headers.set("Authorization", `Bearer ${token}`);
  if (init.body !== undefined) headers.set("Content-Type", "application/json");

  const res = await fetch(`${base}${path}`, { ...init, headers });

  if (!res.ok) {
    let message = `API request failed with status ${res.status}`;
    try {
      const body = (await res.json()) as { error?: string };
      if (body.error) message = body.error;
    } catch {
      // Non-JSON error body: keep the generic message.
    }
    throw new ApiError(message, res.status);
  }

  if (res.status === 204) return undefined as T;
  const text = await res.text();
  return (text ? JSON.parse(text) : undefined) as T;
}

export async function getLeads(params: LeadsQuery, token: string): Promise<LeadsResponse> {
  if (isMock()) return (await fixtures()).getLeads(params);
  const qs = buildQuery({
    market: params.market,
    category: params.category,
    minScore: params.minScore,
    maxAgeDays: params.maxAgeDays,
    status: params.status,
    q: params.q,
    excludeContractorStatus: params.excludeContractorStatus,
    page: params.page,
    pageSize: params.pageSize,
  });
  return apiFetch<LeadsResponse>(`/api/leads${qs}`, {}, token);
}

export interface LeadsExport { blob: Blob; truncated: boolean; }

// The export covers every lead the filters match, up to the API's limit, so paging is left
// out. `truncated` is true when the API cut the file at that limit.
export async function exportLeadsCsv(params: LeadsQuery, token: string): Promise<LeadsExport> {
  if (isMock()) return (await fixtures()).exportLeadsCsv(params);
  const qs = buildQuery({
    market: params.market,
    category: params.category,
    minScore: params.minScore,
    maxAgeDays: params.maxAgeDays,
    status: params.status,
    q: params.q,
    excludeContractorStatus: params.excludeContractorStatus,
  });
  const base = resolveApiBaseUrl({
    NEXT_PUBLIC_API_URL: process.env.NEXT_PUBLIC_API_URL,
    NODE_ENV: process.env.NODE_ENV,
  });
  const res = await fetch(`${base}/api/leads/export.csv${qs}`, {
    headers: { Authorization: `Bearer ${token}` },
  });
  if (!res.ok) {
    let message = `API request failed with status ${res.status}`;
    try {
      const body = (await res.json()) as { error?: string };
      if (body.error) message = body.error;
    } catch {
      // Non-JSON error body: keep the generic message.
    }
    throw new ApiError(message, res.status);
  }
  return { blob: await res.blob(), truncated: res.headers.get("X-Truncated") === "true" };
}

export async function getLead(id: string, token: string): Promise<LeadDetail> {
  if (isMock()) return (await fixtures()).getLead(id);
  return apiFetch<LeadDetail>(`/api/leads/${encodeURIComponent(id)}`, {}, token);
}

// Markets bypass the fixtures index: WS3 (marketing) needs mock markets in a
// worktree where lib/fixtures/index.ts is still the WS0 throwing stub, so
// these two functions import WS3-owned lib/fixtures/markets.ts directly.
export async function getMarkets(): Promise<Market[]> {
  if (isMock()) return (await import("@/lib/fixtures/markets")).mockMarkets;
  return apiFetch<Market[]>("/api/markets");
}

export async function getMarketStats(slug: string): Promise<MarketStats> {
  if (isMock()) {
    const stats = (await import("@/lib/fixtures/markets")).mockMarketStats[slug];
    if (!stats) throw new Error(`Unknown market: ${slug}`);
    return stats;
  }
  return apiFetch<MarketStats>(`/api/markets/${encodeURIComponent(slug)}/stats`);
}

/** Stats for every active market in one request (marketing pages need them all). */
export async function getAllMarketStats(): Promise<MarketStats[]> {
  if (isMock()) return Object.values((await import("@/lib/fixtures/markets")).mockMarketStats);
  return apiFetch<MarketStats[]>("/api/markets/stats");
}

export async function getSavedLeads(token: string): Promise<SavedLeadItem[]> {
  if (isMock()) return (await fixtures()).getSavedLeads();
  return apiFetch<SavedLeadItem[]>("/api/saved-leads", {}, token);
}

export async function saveLead(fireOpportunityId: string, token: string): Promise<SavedLeadItem> {
  if (isMock()) return (await fixtures()).saveLead(fireOpportunityId);
  return apiFetch<SavedLeadItem>(
    "/api/saved-leads",
    { method: "POST", body: JSON.stringify({ fireOpportunityId }) },
    token,
  );
}

export async function updateSavedLead(id: string, status: SavedLeadStatus, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).updateSavedLead(id, status);
  return apiFetch<void>(
    `/api/saved-leads/${encodeURIComponent(id)}`,
    { method: "PATCH", body: JSON.stringify({ status }) },
    token,
  );
}

export async function unsaveLead(id: string, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).unsaveLead(id);
  return apiFetch<void>(`/api/saved-leads/${encodeURIComponent(id)}`, { method: "DELETE" }, token);
}

export async function setLeadOutcome(leadId: string, outcome: LeadOutcome, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).setLeadOutcome();
  await apiFetch<unknown>(
    `/api/leads/${encodeURIComponent(leadId)}/outcome`,
    { method: "PUT", body: JSON.stringify({ outcome }) },
    token,
  );
}

export async function clearLeadOutcome(leadId: string, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).clearLeadOutcome();
  return apiFetch<void>(`/api/leads/${encodeURIComponent(leadId)}/outcome`, { method: "DELETE" }, token);
}

export async function getAccountMarkets(token: string): Promise<Market[]> {
  if (isMock()) return (await fixtures()).getAccountMarkets();
  return apiFetch<Market[]>("/api/account/markets", {}, token);
}

export async function getAccountMe(token: string): Promise<AccountMe> {
  if (isMock()) return (await fixtures()).getAccountMe();
  return apiFetch<AccountMe>("/api/account/me", {}, token);
}

export async function getEmailPreferences(token: string): Promise<EmailPreferences> {
  if (isMock()) return (await fixtures()).getEmailPreferences();
  return apiFetch<EmailPreferences>("/api/email-preferences", {}, token);
}

// `marketSlugs` replaces the digest's markets (the API refuses one the user is not
// entitled to); left out, the saved markets stay as they are.
export async function updateEmailPreferences(
  frequency: DigestFrequency, token: string, marketSlugs?: string[], content?: DigestContent,
): Promise<void> {
  if (isMock()) return (await fixtures()).updateEmailPreferences(frequency, marketSlugs);
  return apiFetch<void>(
    "/api/email-preferences",
    // JSON.stringify drops what is undefined: the API then keeps the saved markets or content.
    { method: "PUT", body: JSON.stringify({ frequency, marketSlugs, content }) },
    token,
  );
}

export async function getRoofAlerts(token: string): Promise<RoofAlertPreferences> {
  if (isMock()) return (await fixtures()).getRoofAlerts();
  return apiFetch<RoofAlertPreferences>("/api/roof-alerts", {}, token);
}

export interface RoofAlertUpdate { frequency: RoofAlertFrequency; posts?: boolean; homes?: boolean; zips?: string[]; text?: boolean; }

// What is left out keeps its saved value. The API answers with the alert as it now stands.
export async function updateRoofAlerts(update: RoofAlertUpdate, token: string): Promise<RoofAlertPreferences> {
  if (isMock()) return (await fixtures()).updateRoofAlerts(update);
  return apiFetch<RoofAlertPreferences>("/api/roof-alerts", { method: "PUT", body: JSON.stringify(update) }, token);
}

export async function getTextPhone(token: string): Promise<TextPhone> {
  if (isMock()) return (await fixtures()).getTextPhone();
  return apiFetch<TextPhone>("/api/text-alerts/phone", {}, token);
}

// `consent` is the user ticking the box beside the text-message terms; the API refuses without it
// and texts a 6-digit code to the number.
export async function setTextPhone(phone: string, consent: boolean, token: string): Promise<TextPhone> {
  if (isMock()) return (await fixtures()).setTextPhone(phone);
  return apiFetch<TextPhone>("/api/text-alerts/phone", { method: "PUT", body: JSON.stringify({ phone, consent }) }, token);
}

export async function verifyTextPhone(code: string, token: string): Promise<TextPhone> {
  if (isMock()) return (await fixtures()).verifyTextPhone(code);
  return apiFetch<TextPhone>("/api/text-alerts/phone/verify", { method: "POST", body: JSON.stringify({ code }) }, token);
}

export async function removeTextPhone(token: string): Promise<TextPhone> {
  if (isMock()) return (await fixtures()).removeTextPhone();
  return apiFetch<TextPhone>("/api/text-alerts/phone", { method: "DELETE" }, token);
}

// The API records the agreement only when `version` is the one it holds as current (409 otherwise).
export async function acceptTerms(version: string, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).acceptTerms(version);
  return apiFetch<void>("/api/account/terms", { method: "POST", body: JSON.stringify({ version }) }, token);
}

export async function submitSampleLeadRequest(
  input: { name: string; email: string; company: string; marketSlug: string },
): Promise<void> {
  if (isMock()) return (await fixtures()).submitSampleLeadRequest(input);
  return apiFetch<void>("/api/sample-leads", { method: "POST", body: JSON.stringify(input) });
}

export async function submitFeedback(input: FeedbackInput, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).submitFeedback(input);
  return apiFetch<void>("/api/feedback", { method: "POST", body: JSON.stringify(input) }, token);
}

// Entitlement comes only from the markets attached to the subscription, so
// checkout always carries the market selection (exactly 1 slug for
// STARTER/PRO, 1–5 for TERRITORY — the API validates and returns 400 otherwise).
export async function createCheckout(plan: PlanTier, marketSlugs: string[], token: string): Promise<{ url: string }> {
  if (isMock()) return (await fixtures()).createCheckout(plan, marketSlugs);
  return apiFetch<{ url: string }>(
    "/api/billing/checkout",
    { method: "POST", body: JSON.stringify({ plan, marketSlugs }) },
    token,
  );
}

export async function createBillingPortal(token: string): Promise<{ url: string }> {
  if (isMock()) return (await fixtures()).createBillingPortal();
  return apiFetch<{ url: string }>("/api/billing/portal", { method: "POST" }, token);
}

export async function getAdminSources(token: string): Promise<AdminSource[]> {
  if (isMock()) return (await fixtures()).getAdminSources();
  return apiFetch<AdminSource[]>("/api/admin/sources", {}, token);
}

export async function getAdminRuns(
  params: { sourceId?: string; page?: number },
  token: string,
): Promise<Paged<ScraperRunSummary>> {
  if (isMock()) return (await fixtures()).getAdminRuns(params);
  const qs = buildQuery({ sourceId: params.sourceId, page: params.page });
  return apiFetch<Paged<ScraperRunSummary>>(`/api/admin/scraper-runs${qs}`, {}, token);
}

export async function setSourceActive(id: string, active: boolean, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).setSourceActive(id, active);
  return apiFetch<void>(
    `/api/admin/sources/${encodeURIComponent(id)}/${active ? "enable" : "disable"}`,
    { method: "POST" },
    token,
  );
}

export interface CreateRemovalInput {
  kind: RemovalKind; value?: string; permitId?: string; note?: string; confirmedCount: number;
}

export interface LeadOutcomeReportFilters { marketId?: string; version?: string; permitAge?: PermitAgeFilter; }

export async function getLeadOutcomeReport(token: string, filters: LeadOutcomeReportFilters = {}): Promise<LeadOutcomeReport> {
  if (isMock()) return (await fixtures()).getLeadOutcomeReport();
  const { marketId, version, permitAge } = filters;
  return apiFetch<LeadOutcomeReport>(`/api/admin/lead-outcomes${buildQuery({ marketId, version, permitAge })}`, {}, token);
}

export async function getRemovals(token: string, page = 1): Promise<Paged<Removal>> {
  if (isMock()) return (await fixtures()).getRemovals();
  return apiFetch<Paged<Removal>>(`/api/admin/removals${buildQuery({ page, pageSize: 100 })}`, {}, token);
}

// Counts what a removal would change. Changes nothing.
export async function previewRemoval(kind: RemovalKind, value: string, token: string): Promise<RemovalPreview> {
  if (isMock()) return (await fixtures()).previewRemoval();
  return apiFetch<RemovalPreview>(
    "/api/admin/removals/preview", { method: "POST", body: JSON.stringify({ kind, value }) }, token);
}

export async function searchRemovalRecords(market: string, q: string, token: string): Promise<RemovalRecord[]> {
  if (isMock()) return (await fixtures()).searchRemovalRecords();
  return apiFetch<RemovalRecord[]>(`/api/admin/removals/records${buildQuery({ market, q })}`, {}, token);
}

// `confirmedCount` is the count the admin saw. The API refuses the removal (409
// "count_changed") when it is no longer the number of permits that match.
export async function createRemoval(input: CreateRemovalInput, token: string): Promise<Removal> {
  if (isMock()) return (await fixtures()).createRemoval(input);
  return apiFetch<Removal>("/api/admin/removals", { method: "POST", body: JSON.stringify(input) }, token);
}

export async function undoRemoval(id: string, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).undoRemoval(id);
  return apiFetch<void>(`/api/admin/removals/${encodeURIComponent(id)}`, { method: "DELETE" }, token);
}

/** Filters of the admin pre-sprinkler list and its CSV. With no standing the API serves OPEN only;
 * "ALL" shows every standing. */
export interface PreSprinklerQuery {
  market?: string; kind?: PreSprinklerKind; standing?: PreSprinklerStanding | "ALL";
  filedFrom?: string; filedTo?: string; page?: number; pageSize?: number;
}

function preSprinklerParams(params: PreSprinklerQuery) {
  return {
    market: params.market, kind: params.kind, standing: params.standing,
    filedFrom: params.filedFrom, filedTo: params.filedTo,
  };
}

export async function getPreSprinklerLeads(params: PreSprinklerQuery, token: string): Promise<Paged<PreSprinklerLead>> {
  if (isMock()) return (await fixtures()).getPreSprinklerLeads(params);
  const qs = buildQuery({ ...preSprinklerParams(params), page: params.page, pageSize: params.pageSize });
  return apiFetch<Paged<PreSprinklerLead>>(`/api/admin/pre-sprinkler${qs}`, {}, token);
}

export async function getPreSprinklerMarkets(token: string): Promise<PreSprinklerMarket[]> {
  if (isMock()) return (await fixtures()).getPreSprinklerMarkets();
  return apiFetch<PreSprinklerMarket[]>("/api/admin/pre-sprinkler/markets", {}, token);
}

// Same filters as the list, so the file holds what is on screen (every page of it).
export async function exportPreSprinklerCsv(params: PreSprinklerQuery, token: string): Promise<LeadsExport> {
  if (isMock()) return (await fixtures()).exportPreSprinklerCsv(params);
  const base = resolveApiBaseUrl({
    NEXT_PUBLIC_API_URL: process.env.NEXT_PUBLIC_API_URL,
    NODE_ENV: process.env.NODE_ENV,
  });
  const res = await fetch(`${base}/api/admin/pre-sprinkler/export.csv${buildQuery(preSprinklerParams(params))}`, {
    headers: { Authorization: `Bearer ${token}` },
  });
  if (!res.ok) {
    let message = `API request failed with status ${res.status}`;
    try {
      const body = (await res.json()) as { error?: string };
      if (body.error) message = body.error;
    } catch {
      // Non-JSON error body: keep the generic message.
    }
    throw new ApiError(message, res.status);
  }
  return { blob: await res.blob(), truncated: res.headers.get("X-Truncated") === "true" };
}

/** Filters of the early-projects list. The API serves open projects in entitled markets only. */
export interface EarlyProjectsQuery {
  market?: string; kind?: EarlyProjectKind; city?: string; q?: string; page?: number; pageSize?: number;
}

export async function getEarlyProjects(params: EarlyProjectsQuery, token: string): Promise<EarlyProjectsResponse> {
  if (isMock()) return (await fixtures()).getEarlyProjects(params);
  const qs = buildQuery({
    market: params.market, kind: params.kind, city: params.city, q: params.q,
    page: params.page, pageSize: params.pageSize,
  });
  return apiFetch<EarlyProjectsResponse>(`/api/early-projects${qs}`, {}, token);
}

export async function getBusinessListings(projectId: string, name: string, token: string): Promise<BusinessListings> {
  if (isMock()) return (await fixtures()).getBusinessListings(name);
  return apiFetch<BusinessListings>(
    `/api/early-projects/${encodeURIComponent(projectId)}/business-listings?name=${encodeURIComponent(name)}`, {}, token);
}

export async function getEarlyProject(id: string, token: string): Promise<EarlyProject> {
  if (isMock()) return (await fixtures()).getEarlyProject(id);
  return apiFetch<EarlyProject>(`/api/early-projects/${encodeURIComponent(id)}`, {}, token);
}

// ── Roof leads ──────────────────────────────────────────────────────────────────
/** Filters of the aging-roofs list. The API validates every one again. */
export interface RoofHomesQuery {
  market?: string; zip?: string; minAge?: number; confidence?: RoofConfidence; q?: string;
  page?: number; pageSize?: number;
}

/** Filters of the new-roofs list: roofing work in the last `days` days. */
export interface NewRoofsQuery {
  market?: string; zip?: string; days?: number; kind?: RoofEventKind; q?: string; page?: number; pageSize?: number;
}

const roofHomeParams = (p: RoofHomesQuery) => ({
  market: p.market, zip: p.zip, minAge: p.minAge, confidence: p.confidence, q: p.q,
});
const newRoofParams = (p: NewRoofsQuery) => ({ market: p.market, zip: p.zip, days: p.days, kind: p.kind, q: p.q });

export async function getRoofOverview(token: string): Promise<RoofOverview> {
  if (isMock()) return (await fixtures()).getRoofOverview();
  return apiFetch<RoofOverview>("/api/roof-leads", {}, token);
}

export async function getRoofHomes(params: RoofHomesQuery, token: string): Promise<Paged<RoofHome>> {
  if (isMock()) return (await fixtures()).getRoofHomes(params);
  const qs = buildQuery({ ...roofHomeParams(params), page: params.page, pageSize: params.pageSize });
  return apiFetch<Paged<RoofHome>>(`/api/roof-leads/homes${qs}`, {}, token);
}

export async function getRoofHome(id: string, token: string): Promise<RoofHome> {
  if (isMock()) return (await fixtures()).getRoofHome(id);
  return apiFetch<RoofHome>(`/api/roof-leads/homes/${encodeURIComponent(id)}`, {}, token);
}

export async function getNewRoofs(params: NewRoofsQuery, token: string): Promise<Paged<NewRoof>> {
  if (isMock()) return (await fixtures()).getNewRoofs(params);
  const qs = buildQuery({ ...newRoofParams(params), page: params.page, pageSize: params.pageSize });
  return apiFetch<Paged<NewRoof>>(`/api/roof-leads/new-roofs${qs}`, {}, token);
}

export async function setRoofOutcome(homeId: string, outcome: RoofOutcome, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).setRoofOutcome(homeId, outcome);
  await apiFetch(`/api/roof-leads/homes/${encodeURIComponent(homeId)}/outcome`,
    { method: "PUT", body: JSON.stringify({ outcome }) }, token);
}

export async function clearRoofOutcome(homeId: string, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).clearRoofOutcome(homeId);
  await apiFetch(`/api/roof-leads/homes/${encodeURIComponent(homeId)}/outcome`, { method: "DELETE" }, token);
}

/** Staff only: an owner asked to be left off. The home is deleted and kept off by its address. */
export async function optOutRoofHome(homeId: string, note: string, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).optOutRoofHome(homeId);
  await apiFetch(`/api/admin/roof-leads/homes/${encodeURIComponent(homeId)}/opt-out`,
    { method: "POST", body: JSON.stringify({ note }) }, token);
}

/** Either list as CSV, with the filters on screen (every page of it). */
export async function exportRoofCsv(list: "homes" | "new-roofs", params: RoofHomesQuery & NewRoofsQuery,
  token: string): Promise<LeadsExport> {
  if (isMock()) return (await fixtures()).exportRoofCsv(list);
  const base = resolveApiBaseUrl({
    NEXT_PUBLIC_API_URL: process.env.NEXT_PUBLIC_API_URL,
    NODE_ENV: process.env.NODE_ENV,
  });
  const qs = buildQuery(list === "homes" ? roofHomeParams(params) : newRoofParams(params));
  const res = await fetch(`${base}/api/roof-leads/${list}/export.csv${qs}`, {
    headers: { Authorization: `Bearer ${token}` },
  });
  if (!res.ok) {
    let message = `API request failed with status ${res.status}`;
    try {
      const body = (await res.json()) as { error?: string };
      if (body.error) message = body.error;
    } catch {
      // Non-JSON error body: keep the generic message.
    }
    throw new ApiError(message, res.status);
  }
  return { blob: await res.blob(), truncated: res.headers.get("X-Truncated") === "true" };
}

// ── Social leads ────────────────────────────────────────────────────────────────
/** Filters of the social leads list. The API validates every one again. */
export interface SocialLeadsQuery {
  trade: SocialTrade; area?: string; kind?: SocialLeadKind; source?: SocialSource; days?: number; q?: string;
  sort?: SocialSort;
  page?: number; pageSize?: number;
}

export async function getSocialLeads(params: SocialLeadsQuery, token: string): Promise<SocialLeadsResponse> {
  if (isMock()) return (await fixtures()).getSocialLeads(params);
  const qs = buildQuery({
    trade: params.trade, area: params.area, kind: params.kind, source: params.source, days: params.days, q: params.q,
    sort: params.sort,
    page: params.page, pageSize: params.pageSize,
  });
  return apiFetch<SocialLeadsResponse>(`/api/social-leads${qs}`, {}, token);
}

/** Staff only: someone asked for their post to be taken down. It is deleted and kept off. */
export async function removeSocialLead(id: string, token: string): Promise<void> {
  if (isMock()) return (await fixtures()).removeSocialLead(id);
  await apiFetch(`/api/admin/social-leads/${encodeURIComponent(id)}`, { method: "DELETE", body: JSON.stringify({}) }, token);
}
