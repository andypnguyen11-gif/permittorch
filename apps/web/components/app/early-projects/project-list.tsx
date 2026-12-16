import Link from "next/link";
import { MapPin } from "lucide-react";
import type { EarlyProject } from "@permittorch/types";
import { ScoreBadge } from "@/components/app/score-badge";
import { Badge } from "@/components/ui/badge";

export const partyRoleLabel = (role: string): string =>
  role === "applicant" ? "Applicant" : role === "owner" ? "Owner" : role === "taxpayer" ? "Parcel taxpayer" : role === "contractor" ? "Trade permit contractor" : role === "contact" ? "Owner's contact" : "Named";

/** What opening a name's source shows. */
export const partySourceLabel = (role: string): string =>
  role === "contractor" ? "Open the permit" : role === "contact" ? "Open the state's list" : "Open the parcel record";

export function placeLine(project: Pick<EarlyProject, "street" | "city" | "state">): string {
  return [project.street, project.city, project.state].filter(Boolean).join(", ");
}

/** One card per project. Everything shown is what the public record states: the stage line and
 *  labels come from the API, and a party is a name printed on the record. */
export function EarlyProjectList({ projects }: { projects: EarlyProject[] }) {
  if (projects.length === 0) {
    return (
      <p className="rounded-xl border border-dashed border-border bg-white p-8 text-center text-sm text-stone-500">
        No early projects match these filters.
      </p>
    );
  }
  return (
    <ul className="space-y-3">
      {projects.map((project) => (
        <li key={project.id} className="rounded-xl border border-border bg-white p-4 shadow-xs">
          <div className="flex items-start gap-4">
            <ScoreBadge score={project.score} />
            <div className="min-w-0 flex-1 space-y-1.5">
              <div className="flex flex-wrap items-center gap-2">
                <Badge className="bg-orange-50 text-orange-700 ring-1 ring-inset ring-orange-200">{project.stageLabel}</Badge>
                <Badge className="bg-stone-100 text-stone-600 ring-1 ring-inset ring-stone-200">{project.caseTypeLabel}</Badge>
                {project.isNew && <Badge className="bg-green-50 text-green-700 ring-1 ring-inset ring-green-200">New</Badge>}
              </div>
              <Link href={`/app/early-projects/${project.id}`}
                className="block rounded text-sm font-semibold text-stone-900 outline-none hover:text-orange-600 focus-visible:ring-3 focus-visible:ring-ring/50">
                <span className="line-clamp-2">{project.title}</span>
              </Link>
              {placeLine(project) && (
                <p className="flex items-center gap-1 text-sm text-stone-600">
                  <MapPin className="size-3.5 shrink-0 text-stone-400" aria-hidden />{placeLine(project)}
                </p>
              )}
              {project.parties.length > 0 && (
                <p className="text-sm text-stone-600">
                  {project.parties.slice(0, 3).map((party) => `${partyRoleLabel(party.role)}: ${party.name}`).join(" · ")}
                </p>
              )}
              <p className="text-xs text-stone-500">
                {[project.sourceName, project.caseNumber].filter(Boolean).join(" · ")}
              </p>
            </div>
          </div>
        </li>
      ))}
    </ul>
  );
}
