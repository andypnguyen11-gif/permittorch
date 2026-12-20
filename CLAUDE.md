# CLAUDE.md — PermitTorch

Guidance for Claude Code when working in this repository.

## Project

PermitTorch is a lead-intelligence SaaS for fire-protection contractors. It ingests public permit data (via an Apify scraper in a **separate repo**), then normalizes, deduplicates, classifies, and scores it into explainable sales leads.

Read these before making significant changes:

- [Prd.md](Prd.md) — product requirements (source of truth for scope)
- [Architecture.md](Architecture.md) — system design, data pipeline, security model
- [Tasks.md](Tasks.md) — phased task breakdown
- [UI Mockup.png](UI%20Mockup.png) — visual style reference for the dashboard (light theme, orange brand accents, sidebar nav, score-badged lead table, right-rail source health/digest/activity panels). **Style reference only — the data shown in it is illustrative, not accurate.**

**Stack:** Next.js + TypeScript (web, Railway) · ASP.NET Core / C# (API, Railway) · PostgreSQL (Railway) · Firebase Auth (auth) · Stripe (billing) · Resend (email) · Tailwind + shadcn/ui.

## Git Rules

- **Never reference PR numbers or task IDs in commit messages.** Describe the change itself (e.g., `Add deduplication fingerprint fallback`, not `Complete task 3.2` or `PR #14: dedupe`).
- **Do not add Claude as a co-author or contributor.** No `Co-Authored-By` trailers or "Generated with Claude" lines in commits or PR descriptions.
- Commit messages: imperative mood, concise subject line, body only when the why isn't obvious.

## Testing — Required for Every PR

Every PR must include tests covering its change. No test-less PRs.

- **API (C#):** xUnit. Unit tests for domain logic (scoring, classification, deduplication are the highest-value targets — they are the product). Integration tests for API endpoints, including authorization.
- **Web (TypeScript):** Vitest for unit/component tests.
- **E2E:** Playwright for critical flows (signup → subscribe → view leads; filtering; saved leads).
- A bug fix must include a regression test that fails without the fix.

## Engineering Principles

Build with **scalability, maintainability, and security** in mind — in the specific ways below, not as slogans.

### Scalability

- Adding a new city/market must require only configuration and a new source — never application rework (PRD Goal 5).
- Keep the pipeline stages (normalize → dedupe → classify → score) independent and provider-agnostic.
- Do NOT introduce heavy infrastructure preemptively: no Redis, Elasticsearch, Kafka, microservices, or Kubernetes during MVP. PostgreSQL + indexes first; escalate only on measured need (Architecture.md §9).

### Maintainability

- **Modular monolith with vertical slices.** API features live in `Features/<FeatureName>/`, not generic Controllers/Services/Repositories folders.
- Keep domain logic in the API. The Next.js app renders and calls the API — it holds no business rules.
- All Apify-specific code stays behind `IPermitSourceProvider` in `Infrastructure/`. Raw scraper structures must never leak into domain code or the frontend.
- Lead scoring is deterministic and rule-based; weights live in configuration. Never route the primary score through an LLM.
- The scraper's emitted `leadScore` is a raw input signal at most. The canonical, explainable 0–100 score is always computed by the API's scoring engine (Architecture.md §6.1) — never surface the scraper's score directly to users.
- Every score must remain explainable — each point traces to a persisted `LeadSignal`.

### Security

- Authorization is always server-side. Market entitlements are enforced in API queries; never rely on hiding UI elements.
- EF Core parameterized queries only — never string-concatenated SQL.
- Verify Stripe webhook signatures before processing any event.
- Validate all user input (filters, search, pagination) at the API boundary.
- Secrets live in environment variables only — never committed, never logged.
- Admin endpoints require role-based checks.

## Product Guardrails

- Data freshness is a feature: never present stale data as current; surface "Updated N ago" honestly.
- No duplicate leads may reach users — dedupe on `source_id + external_id` with fingerprint fallback.
- A fire permit that already names a fire-protection contractor is usually an awarded job, not a lead. The score penalises it heavily and the lead carries a `ContractorStatus`; never tune the engine back toward ranking such permits first.
- A social post says what someone wrote: "asks for a roofer", never "needs a new roof"; "announces an opening", never "needs a fire system". Contractor advertising is never a lead.
- Say what the record shows, never what it implies: "a fire-protection contractor is on this permit", not "job awarded"; "no contractor listed", not "job unassigned". A null status means not yet assessed, never any one value.
- SEO pages are only generated for markets with real data — no thin programmatic pages.
- Respect the MVP non-goals (PRD §5, §64): no CRM, no mobile app, no customer-facing API, no contact enrichment, no AI chatbot.
- Contact details come only from the permit record itself (owner decision, 2026-09-28): a party's phone, email and licence number as the government record publishes them, shown to signed-in subscribers only and never on a public page. Never look a party up anywhere else. One exception (owner decision, 2026-12-02): an early project may carry the taxpayer name from the city's own public parcel file for its parcel, always labelled "parcel taxpayer" and never as the applicant or owner; name only, no mailing address, subscribers only. On the same terms an early project may carry the contractor named on a trade permit the same city issued at its parcel, always labelled "trade permit contractor" with the permit that names them. A company named on an early project (never a person) may have its public business listing looked up when a subscriber asks (owner decision, 2026-12-02): shown as a listing that may be a different business, never stored. An early project may also carry the owner's contact name and phone as Michigan's published housing tax credit lists (MSHDA) print them (owner decision, 2026-12-15), always labelled as that list's contact, with the list linked: on the listed project, and on an application or planning case whose address the list prints. Subscribers only. People-search sites are not a source. Public social posts are a lead list of their own (owner decision, 2026-12-19): a post where someone asks for a roofer or a fire-protection contractor, or a business announces an opening, read only as a logged-out visitor sees it, shown to signed-in users with a link to the post. A personal profile is never named or stored, never looked up, and never joined to a permit, a parcel or a home; a post is deleted after 60 days and taken down on request.
