import type { EarlyProjectKind } from "@permittorch/types";
import type { EarlyProjectsQuery } from "@/lib/api";

export type SearchParams = Record<string, string | string[] | undefined>;

export const EARLY_PROJECT_KINDS: { value: EarlyProjectKind; label: string }[] = [
  { value: "BUILDING_APPLICATION", label: "Building applications" },
  { value: "PLANNING_CASE", label: "Planning cases" },
  { value: "HOUSING_CREDIT", label: "State housing projects" },
];

const first = (value: string | string[] | undefined) => (Array.isArray(value) ? value[0] : value)?.trim() || undefined;

/** Reads the list's filters from the address bar, dropping anything the page does not offer. The
 *  API validates again; this only keeps a hand-edited link from producing an error page. */
export function readEarlyProjectsQuery(sp: SearchParams): EarlyProjectsQuery {
  const kind = first(sp.kind);
  const page = Number.parseInt(first(sp.page) ?? "", 10);
  return {
    kind: EARLY_PROJECT_KINDS.some((k) => k.value === kind) ? (kind as EarlyProjectKind) : undefined,
    city: first(sp.city)?.slice(0, 100),
    q: first(sp.q)?.slice(0, 200),
    page: Number.isInteger(page) && page > 1 ? page : undefined,
  };
}

export function buildEarlyProjectsSearch(query: EarlyProjectsQuery): string {
  const params = new URLSearchParams();
  if (query.kind) params.set("kind", query.kind);
  if (query.city) params.set("city", query.city);
  if (query.q) params.set("q", query.q);
  if (query.page && query.page > 1) params.set("page", String(query.page));
  const qs = params.toString();
  return qs ? `?${qs}` : "";
}
