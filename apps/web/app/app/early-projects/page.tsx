import type { Metadata } from "next";
import Link from "next/link";
import { getEarlyProjects } from "@/lib/api";
import { getApiToken } from "@/components/app/get-token";
import { handleApiError } from "@/components/app/api-errors";
import {
  EARLY_PROJECT_KINDS, buildEarlyProjectsSearch, readEarlyProjectsQuery, type SearchParams,
} from "@/components/app/early-projects/query";
import { EarlyProjectList } from "@/components/app/early-projects/project-list";
import { formatRelative } from "@/components/app/format";
import { Button } from "@/components/ui/button";

export const metadata: Metadata = { title: "Early projects" };

const field = "h-9 rounded-lg border border-border bg-white px-2 text-sm outline-none focus-visible:ring-3 focus-visible:ring-ring/50";
const pager = "inline-flex h-8 items-center rounded-lg border border-border bg-white px-3 text-sm text-stone-600 outline-none hover:border-orange-300 hover:text-orange-600 focus-visible:ring-3 focus-visible:ring-ring/50";

export default async function EarlyProjectsPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const query = readEarlyProjectsQuery(await searchParams);
  const token = await getApiToken();
  const res = await getEarlyProjects(query, token).catch((err) => handleApiError(err));
  const lastPage = Math.max(1, Math.ceil(res.total / Math.max(1, res.pageSize)));

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div className="space-y-1">
          <h1 className="text-2xl font-bold tracking-tight">Early projects</h1>
          <p className="max-w-2xl text-sm text-stone-500">
            Building applications still in plan review, cases on planning agendas and projects on the state&apos;s housing tax credit lists, read from public records before any fire-protection permit exists.
          </p>
          {res.lastCheckedAt && <p className="text-xs text-stone-500">Sources checked {formatRelative(res.lastCheckedAt)}</p>}
        </div>
        <p className="text-sm text-stone-500">
          <span className="font-semibold text-stone-900 tabular-nums">{res.total}</span>{" "}
          {res.total === 1 ? "project" : "projects"}
        </p>
      </div>
      <form method="get" aria-label="Filter early projects" className="flex flex-wrap items-end gap-3 rounded-xl border border-border bg-white p-3">
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Search
          <input type="search" name="q" defaultValue={query.q ?? ""} maxLength={200} placeholder="Address, project or case number" className={`${field} w-64`} />
        </label>
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">City
          <select name="city" defaultValue={query.city ?? ""} className={field}>
            <option value="">Every city</option>
            {res.cities.map((c) => <option key={c.city} value={c.city}>{c.city} ({c.count})</option>)}
          </select>
        </label>
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Kind
          <select name="kind" defaultValue={query.kind ?? ""} className={field}>
            <option value="">Every kind</option>
            {EARLY_PROJECT_KINDS.map((k) => <option key={k.value} value={k.value}>{k.label}</option>)}
          </select>
        </label>
        <Button type="submit" className="h-9 px-4">Apply</Button>
      </form>
      <EarlyProjectList projects={res.items} />
      {lastPage > 1 && (
        <nav aria-label="Pages" className="flex items-center justify-between gap-3">
          <p className="text-sm text-stone-500">Page {res.page} of {lastPage}</p>
          <div className="flex gap-2">
            {res.page > 1 && <Link className={pager} href={`/app/early-projects${buildEarlyProjectsSearch({ ...query, page: res.page - 1 })}`}>Previous</Link>}
            {res.page < lastPage && <Link className={pager} href={`/app/early-projects${buildEarlyProjectsSearch({ ...query, page: res.page + 1 })}`}>Next</Link>}
          </div>
        </nav>
      )}
    </div>
  );
}
