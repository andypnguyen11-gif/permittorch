import type { Metadata } from "next";
import { Check } from "lucide-react";
import { getAccountMarkets, getAccountMe, getEmailPreferences, getRoofAlerts, getTextPhone } from "@/lib/api";
import { getApiToken } from "@/components/app/get-token";
import { handleApiError } from "@/components/app/api-errors";
import { DigestForm } from "@/components/app/alerts/digest-form";
import { RoofAlertForm } from "@/components/app/alerts/roof-alert-form";
import { SectionCard } from "@/components/app/section-card";

export const metadata: Metadata = { title: "Alerts" };

const KINDS = [
  { href: "#fire", label: "Fire protection digest",
    description: "Fire permits and early projects in the markets you pick. No roofing in it." },
  { href: "#roofing", label: "Roofing alerts",
    description: "Posts asking for a roofer and homes with an older roof. No fire leads in it." },
];

const CONTENTS = [
  "Early projects: building applications and planning cases found before any fire permit",
  "New fire-protection opportunities in your markets since the last digest",
  "Permits whose record says the fire work is still ahead come first, newest first",
  "A one-line “why this matters” for each lead",
  "A link back to the full lead list",
];

export default async function AlertsPage() {
  const token = await getApiToken();
  const [me, preferences, markets, roofAlerts, phone] = await Promise.all(
    [getAccountMe(token), getEmailPreferences(token), getAccountMarkets(token), getRoofAlerts(token), getTextPhone(token)],
  ).catch((err) => handleApiError(err));
  return (
    <div className="max-w-2xl space-y-6">
      <div className="space-y-1">
        <h1 className="text-2xl font-bold tracking-tight">Alerts</h1>
        <p className="text-sm text-stone-500">
          {me.emailVerified === false
            ? "Choose how often PermitTorch emails you new opportunities. Nothing is sent until you confirm your email address."
            : <>Choose how often PermitTorch emails <span className="font-medium text-stone-700">{me.email}</span> new opportunities.</>}
        </p>
      </div>
      <nav aria-label="Kinds of alert" className="space-y-2">
        <p className="text-sm text-stone-600">
          There are two alerts and they are separate. Have either one without the other: for roofing only, set the
          fire protection digest to Off and switch on roofing alerts.
        </p>
        <ul className="grid gap-2 sm:grid-cols-2">
          {KINDS.map((kind) => (
            <li key={kind.href}>
              <a href={kind.href}
                className="block h-full rounded-lg border border-border bg-white px-3 py-2.5 text-sm hover:border-orange-300 focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
                <span className="block font-medium text-orange-600">{kind.label}</span>
                <span className="block text-stone-500">{kind.description}</span>
              </a>
            </li>
          ))}
        </ul>
      </nav>
      <h2 id="fire" className="scroll-mt-20 text-lg font-semibold tracking-tight">Fire protection digest</h2>
      <DigestForm initialFrequency={preferences.frequency} markets={markets}
        initialMarketSlugs={preferences.marketSlugs} freeAccess={me.freeAccess}
        initialContent={preferences.content ?? "ALL"} />
      <SectionCard title="What’s in the digest">
        <ul className="space-y-2 text-sm text-stone-600">
          {CONTENTS.map((c) => (
            <li key={c} className="flex gap-2"><Check className="mt-0.5 size-4 shrink-0 text-orange-500" aria-hidden />{c}</li>
          ))}
        </ul>
        <p className="mt-4 text-xs text-stone-400">
          {phone.available
            ? "The digest comes by email. Roofing alerts can also come by text message."
            : "Email is the only notification channel for now."}
        </p>
      </SectionCard>
      <div id="roofing" className="scroll-mt-20">
        <SectionCard title="Roofing alerts">
          <p className="mb-4 text-sm text-stone-600">
            {phone.available ? "An email, a text message or both" : "An email"} when new roofing leads are found:
            posts asking for a roofer, and homes newly listed with an older roof. It starts from the moment you
            switch it on.
          </p>
          <RoofAlertForm initial={roofAlerts} phone={phone} />
        </SectionCard>
      </div>
    </div>
  );
}
