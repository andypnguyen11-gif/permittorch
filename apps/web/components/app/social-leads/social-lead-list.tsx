import { ExternalLink } from "lucide-react";
import type { SocialLead } from "@permittorch/types";
import { ScoreBadge } from "@/components/app/score-badge";
import { EmptyState } from "@/components/app/leads/lead-table";
import { formatRelative } from "@/components/app/format";
import { Badge } from "@/components/ui/badge";
import { cn } from "@/lib/utils";
import { TakeDownButton } from "./take-down-button";

const SOURCE_BADGE: Record<SocialLead["source"], string> = {
  FACEBOOK: "bg-blue-50 text-blue-700 ring-blue-200",
  NEXTDOOR: "bg-emerald-50 text-emerald-700 ring-emerald-200",
};

/** One row per post. Every label and every reason comes from the API; the post's own words are
 *  shown as written, and the link is the only way to its author. On a phone the row stacks and the
 *  link becomes a full-width button. */
export function SocialLeadList({ leads, staff }: { leads: SocialLead[]; staff: boolean }) {
  if (leads.length === 0)
    return <EmptyState title="No posts match these filters"
      description="Posts that ask for a contractor in these areas are uncommon. Try a longer window, every area or every source." />;
  return (
    <ul className="divide-y divide-border overflow-hidden rounded-xl border border-border bg-white">
      {leads.map((lead) => (
        <li key={lead.id} className="flex flex-wrap items-start gap-x-4 gap-y-3 p-4">
          <ScoreBadge score={lead.score} />
          <div className="min-w-0 flex-1 basis-0 space-y-2">
            <div className="flex flex-wrap items-center gap-x-2 gap-y-1.5">
              <Badge className="bg-orange-50 text-orange-700 ring-1 ring-inset ring-orange-200">{lead.kindLabel}</Badge>
              <Badge className={cn("ring-1 ring-inset", SOURCE_BADGE[lead.source])}>{lead.sourceLabel}</Badge>
              <span className="text-sm font-semibold text-stone-900">{lead.place}</span>
            </div>
            <p className="text-xs text-stone-500">
              Posted {formatRelative(lead.publishedAt)} · {lead.authorLabel}
              {lead.groupName ? <> · in {lead.groupName}</> : null}
              {" "}· {lead.commentsCount} {lead.commentsCount === 1 ? "comment" : "comments"}
            </p>
            <p className="whitespace-pre-line break-words text-sm text-stone-700 line-clamp-6">{lead.message}</p>
            {lead.tags.length > 0 && (
              <ul aria-label="What the post mentions" className="flex flex-wrap gap-1.5">
                {lead.tags.map((tag) => (
                  <li key={tag} className="rounded-full bg-stone-100 px-2 py-0.5 text-xs font-medium text-stone-600">{tag}</li>
                ))}
              </ul>
            )}
            <details className="text-xs text-stone-500">
              <summary className="inline-flex min-h-8 cursor-pointer items-center rounded outline-none hover:text-stone-800 focus-visible:ring-3 focus-visible:ring-ring/50">
                Why this score
              </summary>
              <ul className="mt-1 space-y-0.5">
                {lead.signals.map((s) => (
                  <li key={s.signalType} className="flex justify-between gap-4">
                    <span>{s.description}</span>
                    <span className="font-semibold tabular-nums text-stone-700">{s.weight > 0 ? `+${s.weight}` : s.weight}</span>
                  </li>
                ))}
              </ul>
            </details>
          </div>
          <div className="flex w-full shrink-0 items-center justify-between gap-3 sm:w-auto sm:flex-col sm:items-end sm:gap-2">
            <a href={lead.url} target="_blank" rel="noopener noreferrer nofollow"
              className="inline-flex h-10 flex-1 items-center justify-center gap-1.5 rounded-lg border border-orange-200 bg-orange-50 px-4 text-sm font-medium text-orange-700 outline-none hover:bg-orange-100 focus-visible:ring-3 focus-visible:ring-ring/50 sm:h-auto sm:flex-none sm:border-0 sm:bg-transparent sm:p-0 sm:text-orange-600 sm:hover:bg-transparent sm:hover:underline">
              Open on {lead.sourceLabel} <ExternalLink className="size-3.5" aria-hidden />
            </a>
            {staff && <TakeDownButton leadId={lead.id} />}
          </div>
        </li>
      ))}
    </ul>
  );
}
