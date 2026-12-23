import type { SocialLeadKind, SocialSort, SocialSource, SocialTrade } from "@permittorch/types";
import type { SocialLeadsQuery } from "@/lib/api";

export type SearchParams = Record<string, string | string[] | undefined>;

export const TRADES: { value: SocialTrade; tab: string; label: string }[] = [
  { value: "ROOFING", tab: "roofing", label: "Roofing" },
  { value: "FIRE", tab: "fire", label: "Fire" },
];
export const DAY_WINDOWS = [7, 14, 30, 60];
export const KINDS: { value: SocialLeadKind; label: string }[] = [
  { value: "REQUEST", label: "Requests for a contractor" },
  { value: "OPENING", label: "Openings and construction" },
];

export const SOURCES: { value: SocialSource; param: string }[] = [
  { value: "FACEBOOK", param: "facebook" },
  { value: "NEXTDOOR", param: "nextdoor" },
];
/** One-tap searches on the roofing tab: the words homeowners use when they need a roofer. */
export const QUICK_WORDS: { label: string; q: string }[] = [
  { label: "Leak", q: "leak" },
  { label: "Storm", q: "storm" },
  { label: "Hail", q: "hail" },
  { label: "Replacement", q: "replace" },
  { label: "Shingles", q: "shingle" },
  { label: "Insurance", q: "insurance" },
  { label: "Quote", q: "quote" },
];

const first = (value: string | string[] | undefined) => (Array.isArray(value) ? value[0] : value)?.trim() || undefined;

/** Reads the filters from the address bar, dropping anything the page does not offer. The API
 *  validates again; this only keeps a hand-edited link from producing an error page. */
export function readSocialQuery(sp: SearchParams): SocialLeadsQuery {
  const trade: SocialTrade = first(sp.tab) === "fire" ? "FIRE" : "ROOFING";
  const kind = first(sp.kind);
  const days = Number.parseInt(first(sp.days) ?? "", 10);
  const page = Number.parseInt(first(sp.page) ?? "", 10);
  return {
    trade,
    area: first(sp.area)?.slice(0, 100),
    // Only the fire tab has two kinds of post.
    kind: trade === "FIRE" && KINDS.some((k) => k.value === kind) ? (kind as SocialLeadKind) : undefined,
    source: SOURCES.find((s) => s.param === first(sp.source)?.toLowerCase())?.value,
    days: DAY_WINDOWS.includes(days) ? days : undefined,
    q: first(sp.q)?.slice(0, 200),
    sort: first(sp.sort) === "score" ? ("SCORE" as SocialSort) : undefined,
    page: Number.isInteger(page) && page > 1 ? page : undefined,
  };
}

/** The address of the list with these filters. */
export function buildSocialSearch(query: SocialLeadsQuery): string {
  const params = new URLSearchParams();
  if (query.trade === "FIRE") params.set("tab", "fire");
  if (query.area) params.set("area", query.area);
  if (query.kind && query.trade === "FIRE") params.set("kind", query.kind);
  const source = SOURCES.find((s) => s.value === query.source);
  if (source) params.set("source", source.param);
  if (query.days !== undefined) params.set("days", String(query.days));
  if (query.q) params.set("q", query.q);
  if (query.sort === "SCORE") params.set("sort", "score");
  if (query.page && query.page > 1) params.set("page", String(query.page));
  const qs = params.toString();
  return qs ? `?${qs}` : "";
}
