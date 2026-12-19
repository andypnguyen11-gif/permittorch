"use client";
import { useRef, useState } from "react";
import { Check, Tag } from "lucide-react";
import type { RoofOutcome } from "@permittorch/types";
import { clearRoofOutcome, setRoofOutcome } from "@/lib/api";
import { useApiToken } from "@/components/app/use-api-token";
import { reportMutationError } from "@/components/app/sign-out";
import {
  DropdownMenu, DropdownMenuContent, DropdownMenuItem, DropdownMenuTrigger,
} from "@/components/ui/dropdown-menu";
import { cn } from "@/lib/utils";

export const ROOF_OUTCOME_LABELS: Record<RoofOutcome, string> = {
  KNOCKED: "Knocked or mailed",
  APPOINTMENT: "Appointment set",
  SOLD: "Sold the job",
  NOT_INTERESTED: "Not interested",
  ROOF_ALREADY_NEW: "Roof is already new",
};
const OUTCOMES = Object.keys(ROOF_OUTCOME_LABELS) as RoofOutcome[];

/** The user's own note on a home. Optimistic, sent in click order; a failure reverts to the last
 *  value the server confirmed unless a later choice is still on its way. */
export function RoofOutcomeControl({ homeId, outcome, className }: {
  homeId: string; outcome: RoofOutcome | null; className?: string;
}) {
  const getToken = useApiToken();
  const [shown, setShown] = useState<RoofOutcome | null>(outcome);
  const confirmed = useRef<RoofOutcome | null>(outcome);
  const queue = useRef<Promise<void>>(Promise.resolve());
  const latest = useRef(0);

  const choose = (next: RoofOutcome | null) => {
    const request = ++latest.current;
    setShown(next);
    queue.current = queue.current.then(async () => {
      try {
        const token = await getToken();
        if (next === null) await clearRoofOutcome(homeId, token);
        else await setRoofOutcome(homeId, next, token);
        confirmed.current = next;
      } catch (err) {
        if (request === latest.current) {
          setShown(confirmed.current);
          reportMutationError(err, "Could not save your note");
        }
      }
    });
  };

  return (
    <div className={cn("relative z-[1] inline-flex", className)} onClick={(e) => e.stopPropagation()}>
      <DropdownMenu>
        <DropdownMenuTrigger
          aria-label="My note on this home"
          className={cn(
            "inline-flex h-6 items-center gap-1 rounded-full px-2 text-[11px] font-medium whitespace-nowrap outline-none transition-colors focus-visible:ring-3 focus-visible:ring-ring/50",
            shown === null && "border border-dashed border-stone-300 text-stone-500 hover:border-stone-400 hover:text-stone-700",
            (shown === "APPOINTMENT" || shown === "SOLD") && "bg-emerald-50 text-emerald-700 ring-1 ring-inset ring-emerald-200",
            shown !== null && shown !== "APPOINTMENT" && shown !== "SOLD" && "bg-stone-100 text-stone-600 ring-1 ring-inset ring-stone-200",
          )}
        >
          {shown === null ? <><Tag className="size-3" aria-hidden />Note</> : ROOF_OUTCOME_LABELS[shown]}
        </DropdownMenuTrigger>
        <DropdownMenuContent align="start" className="w-48">
          {OUTCOMES.map((o) => (
            <DropdownMenuItem key={o} onClick={() => choose(shown === o ? null : o)}>
              <Check className={cn("size-3.5", shown === o ? "opacity-100" : "opacity-0")} aria-hidden />
              {ROOF_OUTCOME_LABELS[o]}
            </DropdownMenuItem>
          ))}
        </DropdownMenuContent>
      </DropdownMenu>
    </div>
  );
}
