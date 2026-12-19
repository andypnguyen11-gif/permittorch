import type { Metadata } from "next";
import Link from "next/link";
import { ArrowLeft, ExternalLink } from "lucide-react";
import { getAccountMe, getRoofHome } from "@/lib/api";
import { getApiToken } from "@/components/app/get-token";
import { handleApiError } from "@/components/app/api-errors";
import { ScoreBadge } from "@/components/app/score-badge";
import { SectionCard } from "@/components/app/section-card";
import { SignalList } from "@/components/app/lead-detail/signal-list";
import { RoofOutcomeControl } from "@/components/app/roof-leads/roof-outcome-control";
import { OptOutButton } from "@/components/app/roof-leads/opt-out-button";
import { placeOf } from "@/components/app/roof-leads/roof-lists";

export const metadata: Metadata = { title: "Home" };

function Field({ label, value }: { label: string; value: string | null | undefined }) {
  if (!value) return null;
  return (
    <div className="space-y-0.5">
      <dt className="text-[11px] font-medium tracking-wider text-stone-400 uppercase">{label}</dt>
      <dd className="text-sm text-stone-800">{value}</dd>
    </div>
  );
}

export default async function RoofHomePage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const token = await getApiToken();
  const [home, me] = await Promise.all([
    getRoofHome(id, token).catch((err) => handleApiError(err, { notFoundOn404: true })),
    getAccountMe(token).catch(() => null),
  ]);
  const events = home.events ?? [];

  return (
    <div className="space-y-6">
      <Link href="/app/roof-leads"
        className="inline-flex items-center gap-1.5 rounded text-sm text-stone-500 outline-none hover:text-stone-900 focus-visible:ring-3 focus-visible:ring-ring/50">
        <ArrowLeft className="size-4" aria-hidden /> All roof leads
      </Link>
      <div className="flex items-start gap-4">
        <ScoreBadge score={home.score} showLabel />
        <div className="min-w-0 space-y-2">
          <h1 className="text-xl font-bold tracking-tight text-stone-900">{placeOf(home)}</h1>
          <p className="text-sm text-stone-600">{home.evidence}</p>
          <RoofOutcomeControl homeId={home.id} outcome={home.myOutcome} />
        </div>
      </div>

      <div className="grid gap-6 lg:grid-cols-[2fr_1fr]">
        <div className="space-y-6">
          <SectionCard title="Roofing records">
            {events.length === 0 ? (
              <p className="text-sm text-stone-500">No roofing record is stored for this home.</p>
            ) : (
              <ul className="divide-y divide-border">
                {events.map((e) => (
                  <li key={e.id} className="flex items-start justify-between gap-3 py-2.5">
                    <div className="space-y-0.5">
                      <p className="text-sm font-medium text-stone-900">{e.description}</p>
                      <p className="text-xs text-stone-500">
                        {[e.kindLabel, e.contractor && `Contractor: ${e.contractor}`, e.buildingType,
                          e.valuation ? `Valuation $${e.valuation.toLocaleString("en-US")}` : null].filter(Boolean).join(" · ")}
                      </p>
                    </div>
                    {e.recordUrl && (
                      <a href={e.recordUrl} target="_blank" rel="noopener noreferrer"
                        className="inline-flex shrink-0 items-center gap-1 rounded text-sm font-medium text-orange-600 outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50">
                        Record <ExternalLink className="size-3.5" aria-hidden />
                      </a>
                    )}
                  </li>
                ))}
              </ul>
            )}
          </SectionCard>
          <SignalList score={home.score} signals={home.signals ?? []} />
        </div>
        <SectionCard title="The home">
          <dl className="space-y-3">
            <Field label="Roof age" value={home.roofAgeYears !== null ? `${home.roofAgeYears} years (from ${home.roofDate})` : "Unknown"} />
            <Field label="Confidence" value={home.confidenceLabel} />
            <Field label="Newer partial re-roof" value={home.roofDate ? home.partialReroofDate : null} />
            <Field label="Last checked" value={home.lastCheckedOn} />
            <Field label="Building" value={home.buildingType} />
            <Field label="County" value={home.county} />
          </dl>
          {me?.role === "SUPER_ADMIN" && <div className="mt-4"><OptOutButton homeId={home.id} /></div>}
        </SectionCard>
      </div>
    </div>
  );
}
