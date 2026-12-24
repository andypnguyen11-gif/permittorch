import type { Metadata } from "next";
import { FilterLink } from "@/components/app/filter-link";
import type { NewRoof, Paged, RoofHome, RoofOverview } from "@permittorch/types";
import { ApiError, getNewRoofs, getRoofHomes, getRoofOverview } from "@/lib/api";
import { getApiToken } from "@/components/app/get-token";
import { handleApiError } from "@/components/app/api-errors";
import {
  CONFIDENCES, DAY_WINDOWS, MIN_AGES, WORK_KINDS, buildRoofSearch, readRoofQuery, type RoofQuery, type SearchParams,
} from "@/components/app/roof-leads/query";
import { NewRoofList, RoofHomeList } from "@/components/app/roof-leads/roof-lists";
import { RoofExportButton } from "@/components/app/roof-leads/roof-export-button";
import { RoofAlertLink } from "@/components/app/alerts/roof-alert-link";
import { formatRelative } from "@/components/app/format";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";

export const metadata: Metadata = { title: "Roof leads" };

const field = "h-9 rounded-lg border border-border bg-white px-2 text-sm outline-none focus-visible:ring-3 focus-visible:ring-ring/50";
const pager = "inline-flex h-8 items-center rounded-lg border border-border bg-white px-3 text-sm text-stone-600 outline-none hover:border-orange-300 hover:text-orange-600 focus-visible:ring-3 focus-visible:ring-ring/50";

/** A page of one of the two lists, or "closed" when roof leads are not open to this account. */
async function load(query: RoofQuery, token: string): Promise<
  | { closed: true }
  | { closed: false; overview: RoofOverview; homes?: Paged<RoofHome>; roofs?: Paged<NewRoof> }
> {
  try {
    const overview = await getRoofOverview(token);
    if (query.tab === "new") return { closed: false, overview, roofs: await getNewRoofs(query, token) };
    return { closed: false, overview, homes: await getRoofHomes(query, token) };
  } catch (err) {
    if (err instanceof ApiError && err.status === 403) return { closed: true };
    return handleApiError(err);
  }
}

export default async function RoofLeadsPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const query = readRoofQuery(await searchParams);
  const res = await load(query, await getApiToken());

  if (res.closed) {
    return (
      <div className="space-y-2">
        <h1 className="text-2xl font-bold tracking-tight">Roof leads</h1>
        <p className="max-w-xl text-sm text-stone-500">
          Roof leads are not open to this account yet. Send feedback from the sidebar to ask for access.
        </p>
      </div>
    );
  }

  const page = (res.homes ?? res.roofs)!;
  const lastPage = Math.max(1, Math.ceil(page.total / Math.max(1, page.pageSize)));
  const market = res.overview.markets.find((m) => m.slug === query.market);
  const zips = market ? market.zips : res.overview.markets.flatMap((m) => m.zips);
  const tab = (t: RoofQuery["tab"]) => `/app/roof-leads${buildRoofSearch({ tab: t, market: query.market, zip: query.zip })}`;

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div className="space-y-1">
          <h1 className="text-2xl font-bold tracking-tight">Roof leads</h1>
          <p className="max-w-2xl text-sm text-stone-500">
            Homes ranked by roof age from public records: windstorm re-roof certificates, City of Houston re-roof
            permits and Harris County appraisal data. Each home says what the record shows and how sure that is.
          </p>
          <p className="text-xs text-stone-500">
            {res.overview.lastUpdatedAt ? `Updated ${formatRelative(res.overview.lastUpdatedAt)}` : "Not updated yet"}
            {res.overview.sources.length > 0 && <> · {res.overview.sources.map((s) => s.label).join(" · ")}</>}
          </p>
        </div>
        <div className="flex flex-wrap items-center gap-3">
          <p className="text-sm text-stone-500">
            <span className="font-semibold text-stone-900 tabular-nums">{page.total.toLocaleString("en-US")}</span>{" "}
            {query.tab === "new" ? (page.total === 1 ? "roofing job" : "roofing jobs") : (page.total === 1 ? "home" : "homes")}
          </p>
          <RoofExportButton query={query} />
          <RoofAlertLink />
        </div>
      </div>

      <nav aria-label="Roof lists" className="flex gap-1 border-b border-border">
        {([["aging", "Aging roofs"], ["new", "New roofs"]] as const).map(([value, label]) => (
          <FilterLink key={value} href={tab(value)} aria-current={query.tab === value ? "page" : undefined}
            className={cn("-mb-px border-b-2 px-3 py-2 text-sm font-medium outline-none focus-visible:ring-3 focus-visible:ring-ring/50",
              query.tab === value ? "border-orange-500 text-orange-600" : "border-transparent text-stone-500 hover:text-stone-900")}>
            {label}
          </FilterLink>
        ))}
      </nav>

      <form method="get" aria-label="Filter roof leads" className="flex flex-wrap items-end gap-3 rounded-xl border border-border bg-white p-3">
        {query.tab === "new" && <input type="hidden" name="tab" value="new" />}
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Area
          <select name="market" defaultValue={query.market ?? ""} className={field}>
            <option value="">Every area</option>
            {res.overview.markets.map((m) => <option key={m.slug} value={m.slug}>{m.name}</option>)}
          </select>
        </label>
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">ZIP
          <select name="zip" defaultValue={query.zip ?? ""} className={field}>
            <option value="">Every ZIP</option>
            {zips.map((z) => <option key={z.zip} value={z.zip}>{z.zip} ({z.homes.toLocaleString("en-US")})</option>)}
          </select>
        </label>
        {query.tab === "aging" ? (
          <>
            <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Roof at least
              <select name="minAge" defaultValue={String(query.minAge ?? 15)} className={field}>
                {MIN_AGES.map((a) => <option key={a} value={a}>{a} years old</option>)}
              </select>
            </label>
            <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Confidence
              <select name="confidence" defaultValue={query.confidence ?? ""} className={field}>
                <option value="">Any</option>
                {CONFIDENCES.map((c) => <option key={c.value} value={c.value}>{c.label}</option>)}
              </select>
            </label>
          </>
        ) : (
          <>
            <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">In the last
              <select name="days" defaultValue={String(query.days ?? 30)} className={field}>
                {DAY_WINDOWS.map((d) => <option key={d} value={d}>{d} days</option>)}
              </select>
            </label>
            <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Work
              <select name="kind" defaultValue={query.kind ?? ""} className={field}>
                <option value="">All roofing work</option>
                {WORK_KINDS.map((k) => <option key={k.value} value={k.value}>{k.label}</option>)}
              </select>
            </label>
          </>
        )}
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Street or address
          <input type="search" name="q" defaultValue={query.q ?? ""} maxLength={200} placeholder="e.g. Pease St" className={`${field} w-52`} />
        </label>
        <Button type="submit" className="h-9 px-4">Apply</Button>
      </form>

      {query.tab === "new" ? <NewRoofList roofs={res.roofs!.items} /> : <RoofHomeList homes={res.homes!.items} />}

      {lastPage > 1 && (
        <nav aria-label="Pages" className="flex items-center justify-between gap-3">
          <p className="text-sm text-stone-500">Page {page.page} of {lastPage}</p>
          <div className="flex gap-2">
            {page.page > 1 && <FilterLink className={pager} href={`/app/roof-leads${buildRoofSearch({ ...query, page: page.page - 1 })}`}>Previous</FilterLink>}
            {page.page < lastPage && <FilterLink className={pager} href={`/app/roof-leads${buildRoofSearch({ ...query, page: page.page + 1 })}`}>Next</FilterLink>}
          </div>
        </nav>
      )}
      <p className="text-xs text-stone-400">
        A missing record does not prove an old roof: outside the windstorm zone and the City of Houston, roofing work
        leaves no public record, so those homes show year built at low confidence.
      </p>
    </div>
  );
}
