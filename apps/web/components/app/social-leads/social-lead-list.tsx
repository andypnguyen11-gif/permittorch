import { ExternalLink } from "lucide-react";
import type { SocialLead } from "@permittorch/types";
import { ScoreBadge } from "@/components/app/score-badge";
import { EmptyState } from "@/components/app/leads/lead-table";
import { formatRelative } from "@/components/app/format";
import { Badge } from "@/components/ui/badge";
import { TakeDownButton } from "./take-down-button";

/** One row per post. Every label and every reason comes from the API; the post's own words are
 *  shown as written, and the link is the only way to its author. */
export function SocialLeadList({ leads, staff }: { leads: SocialLead[]; staff: boolean }) {
  if (leads.length === 0)
    return <EmptyState title="No posts match these filters"
      description="Posts that name a place in these areas are uncommon. Try a longer window or every area." />;
  return (
    <ul className="divide-y divide-border overflow-hidden rounded-xl border border-border bg-white">
      {leads.map((lead) => (
        <li key={lead.id} className="flex items-start gap-4 p-4">
          <ScoreBadge score={lead.score} />
          <div className="min-w-0 flex-1 space-y-2">
            <div className="flex flex-wrap items-center gap-2">
              <Badge className="bg-orange-50 text-orange-700 ring-1 ring-inset ring-orange-200">{lead.kindLabel}</Badge>
              <span className="text-sm font-semibold text-stone-900">{lead.place}</span>
              <span className="text-xs text-stone-500">
                Posted {formatRelative(lead.publishedAt)} · {lead.authorLabel}
                {lead.groupName ? <> · in {lead.groupName}</> : null}
                {" "}· {lead.commentsCount} {lead.commentsCount === 1 ? "comment" : "comments"}
              </span>
            </div>
            <p className="whitespace-pre-line break-words text-sm text-stone-700 line-clamp-6">{lead.message}</p>
            <details className="text-xs text-stone-500">
              <summary className="cursor-pointer rounded outline-none hover:text-stone-800 focus-visible:ring-3 focus-visible:ring-ring/50">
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
          <div className="flex shrink-0 flex-col items-end gap-2">
            <a href={lead.url} target="_blank" rel="noopener noreferrer nofollow"
              className="inline-flex items-center gap-1 rounded text-sm font-medium text-orange-600 outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50">
              Open post <ExternalLink className="size-3.5" aria-hidden />
            </a>
            {staff && <TakeDownButton leadId={lead.id} />}
          </div>
        </li>
      ))}
    </ul>
  );
}
