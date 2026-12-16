import type { Metadata } from "next";
import Link from "next/link";
import { ArrowLeft, ExternalLink, MapPin, Phone } from "lucide-react";
import { getEarlyProject } from "@/lib/api";
import { getApiToken } from "@/components/app/get-token";
import { handleApiError } from "@/components/app/api-errors";
import { ScoreBadge } from "@/components/app/score-badge";
import { SectionCard } from "@/components/app/section-card";
import { SignalList } from "@/components/app/lead-detail/signal-list";
import { BusinessListingLookup } from "@/components/app/early-projects/business-listing";
import { partyRoleLabel, partySourceLabel, placeLine } from "@/components/app/early-projects/project-list";
import { formatDate, formatRelative } from "@/components/app/format";
import { Badge } from "@/components/ui/badge";

export const metadata: Metadata = { title: "Early project" };

const link = "inline-flex items-center gap-1 rounded text-sm font-medium text-orange-600 outline-none hover:underline focus-visible:ring-3 focus-visible:ring-ring/50";

function Field({ label, value }: { label: string; value: string | null }) {
  if (!value) return null;
  return (
    <div className="space-y-0.5">
      <dt className="text-[11px] font-medium tracking-wider text-stone-400 uppercase">{label}</dt>
      <dd className="text-sm text-stone-800">{value}</dd>
    </div>
  );
}

function RecordLink({ href, label }: { href: string | null; label: string }) {
  if (!href) return null;
  return (
    <a href={href} target="_blank" rel="noopener noreferrer" className={link}>
      {label} <ExternalLink className="size-3.5" aria-hidden />
    </a>
  );
}

export default async function EarlyProjectPage({ params }: { params: Promise<{ id: string }> }) {
  const { id } = await params;
  const token = await getApiToken();
  const project = await getEarlyProject(id, token).catch((err) => handleApiError(err, { notFoundOn404: true }));
  const place = [placeLine(project), project.zip].filter(Boolean).join(" ");
  const contacts = project.contacts ?? [];
  // A company's listing is offered once, beside the name where it is first shown.
  const offered = new Set(contacts.filter((contact) => contact.canFindListing).map((contact) => contact.name));

  return (
    <div className="space-y-6">
      <Link href="/app/early-projects"
        className="inline-flex items-center gap-1.5 rounded text-sm text-stone-500 outline-none hover:text-stone-900 focus-visible:ring-3 focus-visible:ring-ring/50">
        <ArrowLeft className="size-4" aria-hidden /> All early projects
      </Link>
      <div className="flex items-start gap-4">
        <ScoreBadge score={project.score} showLabel />
        <div className="min-w-0 space-y-2">
          <div className="flex flex-wrap items-center gap-2">
            <Badge className="bg-orange-50 text-orange-700 ring-1 ring-inset ring-orange-200">{project.stageLabel}</Badge>
            <Badge className="bg-stone-100 text-stone-600 ring-1 ring-inset ring-stone-200">{project.caseTypeLabel}</Badge>
          </div>
          <h1 className="text-xl font-bold tracking-tight text-stone-900">{project.title}</h1>
          {place && (
            <p className="flex items-center gap-1 text-sm text-stone-600">
              <MapPin className="size-4 shrink-0 text-stone-400" aria-hidden />{place}
            </p>
          )}
          <p className="text-sm text-stone-600">{project.reason}</p>
        </div>
      </div>
      <div className="grid gap-6 lg:grid-cols-3">
        <div className="space-y-6 lg:col-span-2">
          <SectionCard title="Who to call">
            {contacts.length === 0 ? (
              <p className="text-sm text-stone-500">This record names no one to call.</p>
            ) : (
              <ol className="space-y-4">
                {contacts.map((contact) => (
                  <li key={`${contact.role}:${contact.name}`} className="text-sm">
                    <span className="flex flex-wrap items-baseline justify-between gap-x-4">
                      <span className="font-medium text-stone-900">{contact.name}</span>
                      <RecordLink href={contact.sourceUrl ?? null} label={partySourceLabel(contact.role)} />
                    </span>
                    {contact.phone && (
                      <a href={`tel:${contact.phone.replace(/[^\d+]/g, "")}`} className={link}>
                        <Phone className="size-3.5" aria-hidden />{contact.phone}
                      </a>
                    )}
                    <span className="block text-xs text-stone-500">{[partyRoleLabel(contact.role), contact.note].filter(Boolean).join(" · ")}</span>
                    <span className="mt-0.5 block text-xs text-stone-600">{contact.reason}</span>
                    {contact.canFindListing && <BusinessListingLookup projectId={project.id} name={contact.name} />}
                  </li>
                ))}
              </ol>
            )}
          </SectionCard>
          {project.lookups && project.lookups.length > 0 && (
            <SectionCard title="How to reach them">
              <ul className="space-y-3">
                {project.lookups.map((lookup) => (
                  <li key={`${lookup.label}:${lookup.url}`} className="text-sm">
                    <RecordLink href={lookup.url} label={lookup.label} />
                    <p className="mt-0.5 text-xs text-stone-500">{lookup.hint}</p>
                  </li>
                ))}
              </ul>
              <p className="mt-3 text-xs text-stone-500">These open public lookups in a new tab. PermitTorch does not check or store what they show.</p>
            </SectionCard>
          )}
          <SectionCard title="What the record says">
            {project.description && <p className="mb-4 text-sm whitespace-pre-line text-stone-700">{project.description}</p>}
            <dl className="grid grid-cols-2 gap-4 sm:grid-cols-3">
              <Field label="Record" value={project.kindLabel} />
              <Field label="Case or application" value={project.caseNumber} />
              <Field label="Status" value={project.status} />
              <Field label="Status date" value={project.statusOn && formatDate(project.statusOn)} />
              <Field label="Received" value={project.filedOn && formatDate(project.filedOn)} />
              <Field label="Meeting" value={project.meetingOn && formatDate(project.meetingOn)} />
              <Field label="Meeting of" value={project.meetingBody} />
              <Field label="Property use" value={project.propertyUse} />
              <Field label="Source" value={project.sourceName} />
            </dl>
            <div className="mt-4 flex flex-wrap gap-4">
              <RecordLink href={project.recordUrl}
                label={project.kind === "BUILDING_APPLICATION" ? "Open the city's data for this application" : "Open the public record"} />
              <RecordLink href={project.documentUrl} label="Open the agenda document" />
              {!project.recordUrl && !project.documentUrl && <RecordLink href={project.portalUrl} label="Open the source" />}
            </div>
          </SectionCard>
          <SectionCard title="Names">
            {project.parties.length === 0 ? (
              <p className="text-sm text-stone-500">This record names no applicant or owner.</p>
            ) : (
              <ul className="space-y-2">
                {project.parties.map((party) => (
                  <li key={`${party.role}:${party.name}:${party.note ?? ""}`} className="flex items-baseline justify-between gap-4 text-sm">
                    <span>
                      <span className="font-medium text-stone-900">{party.name}</span>
                      {party.note && <span className="block text-xs text-stone-500">{party.note}</span>}
                      {party.canFindListing && !offered.has(party.name) && <BusinessListingLookup projectId={project.id} name={party.name} />}
                    </span>
                    <span className="flex shrink-0 items-baseline gap-3 text-stone-500">
                      {partyRoleLabel(party.role)}
                      <RecordLink href={party.sourceUrl ?? null} label={partySourceLabel(party.role)} />
                    </span>
                  </li>
                ))}
              </ul>
            )}
            {project.parties.some((party) => party.role === "taxpayer") && (
              <p className="mt-3 text-xs text-stone-500">
                The parcel taxpayer is the name on the city&apos;s parcel file for this address. The application itself names no one, and the taxpayer may not be the party behind the project.
              </p>
            )}
            {project.parties.some((party) => party.role === "contractor") && (
              <p className="mt-3 text-xs text-stone-500">
                A trade permit contractor is named on an electrical, mechanical, plumbing or fire alarm permit issued at this address in the last year. That permit may be for a different job at the address.
              </p>
            )}
            <p className="mt-3 text-xs text-stone-500">Names are shown as the public record prints them. A phone is shown only where a public record prints one; for a company, a business phone can be looked up from its public listing.</p>
          </SectionCard>
        </div>
        <div className="space-y-6">
          <SignalList score={project.score} signals={project.signals ?? []} />
          <p className="text-xs text-stone-500">First seen {formatRelative(project.firstSeenAt)} · last seen in the source {formatRelative(project.lastSeenAt)}</p>
        </div>
      </div>
    </div>
  );
}
