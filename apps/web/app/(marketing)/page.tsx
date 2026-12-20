import Link from "next/link";
import type { Metadata } from "next";
import { getMarketsWithData } from "@/lib/marketing/markets-with-data";
import { buildMetadata, jsonLd } from "@/lib/seo";
import { organizationJsonLd, websiteJsonLd } from "@/lib/marketing/structured-data";
import { buttonVariants } from "@/components/ui/button";
import { cn } from "@/lib/utils";
import { ICON_ACCENT, ctaClasses } from "@/components/marketing/cta";
import { HeroLeadPreview } from "@/components/marketing/hero-lead-preview";
import { SampleLeadsForm } from "@/components/marketing/sample-leads-form";
import { HOW_IT_WORKS_STEPS } from "@/components/marketing/how-it-works-steps";
import { SAMPLE_LEADS_PROMISE } from "@/components/marketing/sample-leads-copy";

export const metadata: Metadata = buildMetadata({
  title: "PermitTorch — Fire Protection Leads From Public Permit Data",
  absoluteTitle: true,
  description:
    "PermitTorch monitors public permit and inspection records and finds fire-protection opportunities, plus roof leads and public requests for contractors in select areas.",
  path: "/",
});

// Freshness guardrail: re-render hourly so market lists never go stale.
export const revalidate = 3600;

const VALUE_BULLETS = [
  {
    title: "Built for the trade you work in",
    body: "Fire contractors get sprinkler, alarm, suppression, kitchen systems, and inspections, with no plumbing or fence permits in the way. Roofers get their own list.",
  },
  {
    title: "Every score is explained",
    body: "A 95 is a 95 for reasons you can read: a classified fire-protection permit, new commercial build, sprinkler scope detected, filed this week.",
  },
  {
    title: "Freshness you can check",
    body: "Every lead shows when its source was last updated. We never dress up stale data as current.",
  },
  {
    title: "Straight to the record",
    body: "Each lead links to the official government permit page, so you can verify before you drive across town.",
  },
];

// Each of these is live only in the areas it names: say so, never imply every market.
const MORE_LEADS = [
  {
    title: "Roof leads",
    where: "Houston and Galveston County",
    body: "Homes ranked by roof age from public records: re-roof certificates, roofing permits and appraisal data. Each home says what the record shows and how sure that is.",
  },
  {
    title: "People asking for a contractor",
    where: "Greater Houston, Galveston County and Metro Detroit",
    body: "Public community posts where someone asks for a roofer or a fire-protection contractor, or a business announces an opening. Contractor advertising is filtered out.",
  },
  {
    title: "Early projects",
    where: "Metro Detroit",
    body: "Building applications still in plan review and cases on planning agendas, read from public records before any fire-protection permit exists.",
  },
];

export default async function HomePage() {
  const markets = (await getMarketsWithData()).map((e) => e.market);
  return (
    <>
      {/* Hero */}
      <section className="mx-auto grid max-w-6xl items-center gap-12 px-4 pb-20 pt-20 sm:px-6 md:grid-cols-2 md:pt-24">
        <div className="text-center md:text-left">
          <h1 className="text-4xl font-bold tracking-tight sm:text-5xl lg:text-6xl">
            Find the permits worth chasing<span aria-hidden="true" className={ICON_ACCENT}>.</span>
          </h1>
          <p className="mt-6 text-lg leading-relaxed text-neutral-600">
            PermitTorch monitors public permit and inspection records and identifies
            fire-protection opportunities before they disappear into another spreadsheet.
            Now with roof leads and public requests for contractors in select areas.
          </p>
          <div className="mt-10 flex flex-col items-center gap-3 sm:flex-row sm:justify-center md:justify-start">
            <Link href="/signup" className={ctaClasses("hero")}>
              Find Leads in Your Market
            </Link>
            <Link href="#sample-leads"
              className={cn(buttonVariants({ size: "lg", variant: "outline" }), "h-11 px-6 text-base font-semibold")}>
              See Sample Leads
            </Link>
          </div>
        </div>
        <HeroLeadPreview />
      </section>

      {/* How it works strip */}
      <section aria-labelledby="home-how-heading" className="border-y border-neutral-200 bg-neutral-50">
        <h2 id="home-how-heading" className="pt-14 text-center text-2xl font-bold tracking-tight">
          How PermitTorch works
        </h2>
        <ol className="mx-auto grid max-w-6xl gap-8 px-4 py-12 sm:px-6 md:grid-cols-4">
          {HOW_IT_WORKS_STEPS.map((s) => (
            <li key={s.step}>
              <div aria-hidden="true" className="flex h-9 w-9 items-center justify-center rounded-full bg-orange-100 text-sm font-bold text-orange-700">
                {s.step}
              </div>
              <h3 className="mt-4 text-base font-semibold">{s.title}</h3>
              <p className="mt-2 text-sm leading-relaxed text-neutral-600">{s.summary}</p>
            </li>
          ))}
        </ol>
        <div className="pb-12 text-center">
          <Link href="/how-it-works" className="text-sm font-medium text-orange-700 hover:text-orange-800">
            See how scoring works →
          </Link>
        </div>
      </section>

      {/* Value bullets (social-proof-free) */}
      <section className="mx-auto max-w-6xl px-4 py-20 sm:px-6">
        <h2 className="text-center text-3xl font-bold tracking-tight">
          Why contractors use PermitTorch
        </h2>
        <div className="mt-12 grid gap-6 sm:grid-cols-2">
          {VALUE_BULLETS.map((b) => (
            <div key={b.title} className="rounded-xl border border-neutral-200 p-6">
              <h3 className="font-semibold">{b.title}</h3>
              <p className="mt-2 text-sm leading-relaxed text-neutral-600">{b.body}</p>
            </div>
          ))}
        </div>
      </section>

      {/* Beyond fire permits */}
      <section aria-labelledby="home-more-heading" className="border-t border-neutral-200 bg-neutral-50">
        <div className="mx-auto max-w-6xl px-4 py-20 sm:px-6">
          <h2 id="home-more-heading" className="text-center text-3xl font-bold tracking-tight">
            More than fire permits
          </h2>
          <p className="mx-auto mt-4 max-w-2xl text-center text-neutral-600">
            Three more lists, each in the areas where we have real data.
          </p>
          <div className="mt-12 grid gap-6 md:grid-cols-3">
            {MORE_LEADS.map((m) => (
              <div key={m.title} className="rounded-xl border border-neutral-200 bg-white p-6">
                <h3 className="font-semibold">{m.title}</h3>
                <p className="mt-1 text-xs font-medium uppercase tracking-wide text-orange-700">{m.where}</p>
                <p className="mt-3 text-sm leading-relaxed text-neutral-600">{m.body}</p>
              </div>
            ))}
          </div>
        </div>
      </section>

      {/* Lead magnet */}
      <section id="sample-leads" className="scroll-mt-20 border-y border-orange-100 bg-orange-50">
        <div className="mx-auto max-w-3xl px-4 py-20 sm:px-6">
          <h2 className="text-center text-3xl font-bold tracking-tight">
            See this week&apos;s hottest fire protection opportunities in your market
          </h2>
          <p className="mx-auto mt-4 max-w-xl text-center text-neutral-600">
            Tell us where you work and we&apos;ll email you {SAMPLE_LEADS_PROMISE}. Free — see
            the product before you sign up.
          </p>
          <div className="mt-10">
            <SampleLeadsForm markets={markets} />
          </div>
        </div>
      </section>

      {/* Closing CTA */}
      <section className="mx-auto max-w-6xl px-4 py-20 text-center sm:px-6">
        <h2 className="text-3xl font-bold tracking-tight">Get new opportunities every morning.</h2>
        <p className="mx-auto mt-4 max-w-xl text-neutral-600">
          Your competitors are refreshing permit portals by hand — or not looking at all.
          Be the first call on the jobs worth winning.
        </p>
        <Link href="/signup"
          className={ctaClasses("lg", "mt-8")}>
          Start Free
        </Link>
      </section>

      <script type="application/ld+json" dangerouslySetInnerHTML={jsonLd(organizationJsonLd())} />
      <script type="application/ld+json" dangerouslySetInnerHTML={jsonLd(websiteJsonLd())} />
    </>
  );
}
