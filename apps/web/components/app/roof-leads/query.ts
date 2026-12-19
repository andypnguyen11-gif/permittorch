import type { RoofConfidence, RoofEventKind } from "@permittorch/types";
import type { NewRoofsQuery, RoofHomesQuery } from "@/lib/api";

export type SearchParams = Record<string, string | string[] | undefined>;
export type RoofTab = "aging" | "new";

export interface RoofQuery extends RoofHomesQuery, NewRoofsQuery { tab: RoofTab; }

export const MIN_AGES = [10, 15, 20, 25, 30];
export const DAY_WINDOWS = [7, 30, 90, 365];
export const CONFIDENCES: { value: RoofConfidence; label: string }[] = [
  { value: "HIGH", label: "High" }, { value: "MEDIUM", label: "Medium" }, { value: "LOW", label: "Low" },
];
export const WORK_KINDS: { value: RoofEventKind; label: string }[] = [
  { value: "ENTIRE_REROOF", label: "Entire re-roofs" },
  { value: "PARTIAL_REROOF", label: "Partial re-roofs" },
  { value: "NEW_BUILD", label: "New builds" },
];

const first = (value: string | string[] | undefined) => (Array.isArray(value) ? value[0] : value)?.trim() || undefined;
const int = (value: string | undefined) => {
  const n = Number.parseInt(value ?? "", 10);
  return Number.isInteger(n) ? n : undefined;
};

/** Reads the filters from the address bar, dropping anything the page does not offer. The API
 *  validates again; this only keeps a hand-edited link from producing an error page. */
export function readRoofQuery(sp: SearchParams): RoofQuery {
  const zip = first(sp.zip);
  const confidence = first(sp.confidence);
  const kind = first(sp.kind);
  const minAge = int(first(sp.minAge));
  const days = int(first(sp.days));
  const page = int(first(sp.page));
  return {
    tab: first(sp.tab) === "new" ? "new" : "aging",
    market: first(sp.market)?.slice(0, 100),
    zip: zip && /^\d{5}$/.test(zip) ? zip : undefined,
    minAge: minAge !== undefined && MIN_AGES.includes(minAge) ? minAge : undefined,
    confidence: CONFIDENCES.some((c) => c.value === confidence) ? (confidence as RoofConfidence) : undefined,
    days: days !== undefined && DAY_WINDOWS.includes(days) ? days : undefined,
    kind: WORK_KINDS.some((k) => k.value === kind) ? (kind as RoofEventKind) : undefined,
    q: first(sp.q)?.slice(0, 200),
    page: page !== undefined && page > 1 ? page : undefined,
  };
}

/** The address of a list with these filters. Only the filters of that tab are kept. */
export function buildRoofSearch(query: RoofQuery): string {
  const params = new URLSearchParams();
  if (query.tab === "new") params.set("tab", "new");
  if (query.market) params.set("market", query.market);
  if (query.zip) params.set("zip", query.zip);
  if (query.tab === "aging") {
    if (query.minAge !== undefined) params.set("minAge", String(query.minAge));
    if (query.confidence) params.set("confidence", query.confidence);
  } else {
    if (query.days !== undefined) params.set("days", String(query.days));
    if (query.kind) params.set("kind", query.kind);
  }
  if (query.q) params.set("q", query.q);
  if (query.page && query.page > 1) params.set("page", String(query.page));
  const qs = params.toString();
  return qs ? `?${qs}` : "";
}
