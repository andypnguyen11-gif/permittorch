import type { Metadata } from "next";
import Link from "next/link";
import { getAccountMe, getSocialLeads } from "@/lib/api";
import { getApiToken } from "@/components/app/get-token";
import { handleApiError } from "@/components/app/api-errors";
import {
  DAY_WINDOWS, KINDS, TRADES, buildSocialSearch, readSocialQuery, type SearchParams,
} from "@/components/app/social-leads/query";
import { SocialLeadList } from "@/components/app/social-leads/social-lead-list";
import { formatRelative } from "@/components/app/format";
import { Button } from "@/components/ui/button";
import { cn } from "@/lib/utils";

export const metadata: Metadata = { title: "Social leads" };

const field = "h-9 rounded-lg border border-border bg-white px-2 text-sm outline-none focus-visible:ring-3 focus-visible:ring-ring/50";
const pager = "inline-flex h-8 items-center rounded-lg border border-border bg-white px-3 text-sm text-stone-600 outline-none hover:border-orange-300 hover:text-orange-600 focus-visible:ring-3 focus-visible:ring-ring/50";

const INTRO = {
  ROOFING: "Public Facebook posts where someone asks for a roofer and names a place in these areas. Contractor advertising is left out.",
  FIRE: "Public Facebook posts where someone asks for a fire-protection contractor, or a business announces an opening or construction, in these areas. Contractor advertising is left out.",
};

export default async function SocialLeadsPage({ searchParams }: { searchParams: Promise<SearchParams> }) {
  const query = readSocialQuery(await searchParams);
  const token = await getApiToken();
  const [res, me] = await Promise.all([
    getSocialLeads(query, token).catch((err) => handleApiError(err)),
    getAccountMe(token).catch(() => null),
  ]);
  const lastPage = Math.max(1, Math.ceil(res.total / Math.max(1, res.pageSize)));

  return (
    <div className="space-y-5">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div className="space-y-1">
          <h1 className="text-2xl font-bold tracking-tight">Social leads</h1>
          <p className="max-w-2xl text-sm text-stone-500">{INTRO[query.trade]}</p>
          <p className="text-xs text-stone-500">
            {res.lastCheckedAt ? `Checked ${formatRelative(res.lastCheckedAt)}` : "Not checked yet"}
          </p>
        </div>
        <p className="text-sm text-stone-500">
          <span className="font-semibold text-stone-900 tabular-nums">{res.total.toLocaleString("en-US")}</span>{" "}
          {res.total === 1 ? "post" : "posts"}
        </p>
      </div>

      <nav aria-label="Trades" className="flex gap-1 border-b border-border">
        {TRADES.map((t) => (
          <Link key={t.value} href={`/app/social-leads${buildSocialSearch({ trade: t.value })}`}
            aria-current={query.trade === t.value ? "page" : undefined}
            className={cn("-mb-px border-b-2 px-3 py-2 text-sm font-medium outline-none focus-visible:ring-3 focus-visible:ring-ring/50",
              query.trade === t.value ? "border-orange-500 text-orange-600" : "border-transparent text-stone-500 hover:text-stone-900")}>
            {t.label}
          </Link>
        ))}
      </nav>

      <form method="get" aria-label="Filter social leads" className="flex flex-wrap items-end gap-3 rounded-xl border border-border bg-white p-3">
        {query.trade === "FIRE" && <input type="hidden" name="tab" value="fire" />}
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Area
          <select name="area" defaultValue={query.area ?? ""} className={field}>
            <option value="">Every area</option>
            {res.areas.map((a) => <option key={a.slug} value={a.slug}>{a.name} ({a.leads})</option>)}
          </select>
        </label>
        {query.trade === "FIRE" && (
          <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Kind
            <select name="kind" defaultValue={query.kind ?? ""} className={field}>
              <option value="">Every kind</option>
              {KINDS.map((k) => <option key={k.value} value={k.value}>{k.label}</option>)}
            </select>
          </label>
        )}
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Posted in the last
          <select name="days" defaultValue={String(query.days ?? 30)} className={field}>
            {DAY_WINDOWS.map((d) => <option key={d} value={d}>{d} days</option>)}
          </select>
        </label>
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Order
          <select name="sort" defaultValue={query.sort === "SCORE" ? "score" : ""} className={field}>
            <option value="">Newest first</option>
            <option value="score">Best score first</option>
          </select>
        </label>
        <label className="flex flex-col gap-1 text-xs font-medium text-stone-600">Words in the post
          <input type="search" name="q" defaultValue={query.q ?? ""} maxLength={200} placeholder="e.g. leak" className={`${field} w-48`} />
        </label>
        <Button type="submit" className="h-9 px-4">Apply</Button>
      </form>

      <SocialLeadList leads={res.items} staff={me?.role === "SUPER_ADMIN"} />

      {lastPage > 1 && (
        <nav aria-label="Pages" className="flex items-center justify-between gap-3">
          <p className="text-sm text-stone-500">Page {res.page} of {lastPage}</p>
          <div className="flex gap-2">
            {res.page > 1 && <Link className={pager} href={`/app/social-leads${buildSocialSearch({ ...query, page: res.page - 1 })}`}>Previous</Link>}
            {res.page < lastPage && <Link className={pager} href={`/app/social-leads${buildSocialSearch({ ...query, page: res.page + 1 })}`}>Next</Link>}
          </div>
        </nav>
      )}
      <p className="text-xs text-stone-400">
        Each row is a public post as its author wrote it; we do not name personal profiles. Open the post to reply there.
        A post says what someone wrote, not that a job exists. Posts are removed after 60 days.
      </p>
    </div>
  );
}
