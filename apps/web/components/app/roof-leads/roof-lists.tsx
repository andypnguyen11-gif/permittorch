import Link from "next/link";
import { ExternalLink } from "lucide-react";
import type { NewRoof, RoofHome } from "@permittorch/types";
import { ScoreBadge } from "@/components/app/score-badge";
import { EmptyState } from "@/components/app/leads/lead-table";
import { Badge } from "@/components/ui/badge";
import { RoofOutcomeControl } from "./roof-outcome-control";

const CONFIDENCE_CLASS: Record<string, string> = {
  HIGH: "bg-emerald-50 text-emerald-700 ring-emerald-200",
  MEDIUM: "bg-amber-50 text-amber-700 ring-amber-200",
  LOW: "bg-stone-100 text-stone-600 ring-stone-200",
};
const CONFIDENCE_WORD: Record<string, string> = { HIGH: "High", MEDIUM: "Medium", LOW: "Low" };

export const placeOf = (h: { address: string; city: string | null; zip: string | null }) =>
  [h.address, [h.city, h.zip].filter(Boolean).join(" ")].filter(Boolean).join(", ");

/** Aging roofs: one row per home, best score first. Every phrase comes from the API. */
export function RoofHomeList({ homes }: { homes: RoofHome[] }) {
  if (homes.length === 0)
    return <EmptyState title="No homes match these filters" description="Try a lower roof age or another ZIP." />;
  return (
    <ul className="divide-y divide-border overflow-hidden rounded-xl border border-border bg-white">
      {homes.map((home) => (
        <li key={home.id} className="flex items-start gap-4 p-4">
          <ScoreBadge score={home.score} />
          <div className="min-w-0 flex-1 space-y-1">
            <div className="flex flex-wrap items-center gap-2">
              <Link href={`/app/roof-leads/${home.id}`}
                className="rounded text-sm font-semibold text-stone-900 outline-none hover:text-orange-600 focus-visible:ring-3 focus-visible:ring-ring/50">
                {placeOf(home)}
              </Link>
              {home.confidence && (
                <Badge className={`ring-1 ring-inset ${CONFIDENCE_CLASS[home.confidence]}`} title={home.confidenceLabel}>
                  {CONFIDENCE_WORD[home.confidence]} confidence
                </Badge>
              )}
            </div>
            <p className="text-sm text-stone-600">{home.evidence}</p>
          </div>
          <div className="flex shrink-0 flex-col items-end gap-2">
            {home.roofAgeYears !== null && (
              <p className="text-right text-sm"><span className="text-lg font-bold tabular-nums text-stone-900">{home.roofAgeYears}</span>
                <span className="text-stone-500"> yrs</span></p>
            )}
            <RoofOutcomeControl homeId={home.id} outcome={home.myOutcome} />
          </div>
        </li>
      ))}
    </ul>
  );
}

/** New roofs: recent roofing work, newest first, for knocking the neighbours and watching who is working. */
export function NewRoofList({ roofs }: { roofs: NewRoof[] }) {
  if (roofs.length === 0)
    return <EmptyState title="No roofing work in this window" description="Try a longer window or another ZIP." />;
  return (
    <ul className="divide-y divide-border overflow-hidden rounded-xl border border-border bg-white">
      {roofs.map((roof) => (
        <li key={roof.eventId} className="flex items-start gap-4 p-4">
          <div className="w-24 shrink-0 text-sm font-semibold tabular-nums text-stone-900">{roof.eventDate}</div>
          <div className="min-w-0 flex-1 space-y-1">
            <div className="flex flex-wrap items-center gap-2">
              <Link href={`/app/roof-leads/${roof.homeId}`}
                className="rounded text-sm font-semibold text-stone-900 outline-none hover:text-orange-600 focus-visible:ring-3 focus-visible:ring-ring/50">
                {placeOf(roof)}
              </Link>
              <Badge className="bg-orange-50 text-orange-700 ring-1 ring-inset ring-orange-200">{roof.kindLabel}</Badge>
            </div>
            <p className="text-sm text-stone-600">
              {roof.contractor ? <>Contractor on the permit: <span className="font-medium text-stone-800">{roof.contractor}</span> · </> : null}
              {roof.description}
            </p>
          </div>
          {roof.recordUrl && (
            <a href={roof.recordUrl} target="_blank" rel="noopener noreferrer"
              className="inline-flex shrink-0 items-center gap-1 rounded text-sm font-medium text-orange-600 outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50">
              Record <ExternalLink className="size-3.5" aria-hidden />
            </a>
          )}
        </li>
      ))}
    </ul>
  );
}
