# Deploying PermitTorch

Production runs on **Railway**. There is one project, `permittorch`, with one environment, `production`, and three services. Secrets are only ever referenced **by name** in this document. Real values live in Railway service variables and in the owner's git-ignored `.env`.

| Service | Source | Public URL | Healthcheck |
| --- | --- | --- | --- |
| `api` | GitHub `andypnguyen11-gif/permittorch` @ `main`, Dockerfile `apps/api/Dockerfile` (repo-root context) | https://api.permittorch.com (Railway domain `api-production-bab7.up.railway.app` stays attached) | `GET /api/health` → `{"status":"ok"}` |
| `web` | same repo @ `main`, Dockerfile `apps/web/Dockerfile` (repo-root context) | https://permittorch.com (`www.permittorch.com` redirects here; Railway domain `web-production-2b8db2.up.railway.app` stays attached) | `GET /` → 200 |
| `Postgres` | Railway PostgreSQL template (volume `postgres-volume`) | private only (`postgres.railway.internal`) | Railway managed |

Service settings are applied through the Railway API or the dashboard. They are not stored as files, because Railway no longer accepts `railway.json` config-as-code:

- **Dockerfile path:** `apps/api/Dockerfile` or `apps/web/Dockerfile`. Root directory stays `/`, because both Dockerfiles need the repo root as build context.
- **Healthcheck:** as in the table above, with a 120 s timeout.
- **Restart policy:** `ON_FAILURE`, 5 retries.
- **Watch patterns (api):** `apps/api/**`, `global.json`.
- **Watch patterns (web):** `apps/web/**`, `packages/**`, `pnpm-lock.yaml`, `package.json`.

## How a deploy works

- **Auto-deploy:** a push to `main` that touches a service's watch patterns rebuilds that service.
- **API boot:** the API migrates the database on boot (`RUN_MIGRATIONS_ON_STARTUP=true`, EF `Migrate()`). It **refuses to start** in any of these cases:
  - `DATABASE_URL` is missing (only `Development` falls back to localhost);
  - any required setting is missing (`FIREBASE_PROJECT_ID`, `STRIPE_*`, `EMAIL_UNSUBSCRIBE_SECRET`, `API_PUBLIC_URL`).
  
  A failed boot fails the healthcheck, so the previous deployment keeps serving.
- **Web build:** the web image **prerenders marketing pages against the live API**. The homepage, `/locations` and the sitemap are ISR pages revalidated hourly, and `generateStaticParams` calls `GET /api/markets` + `GET /api/markets/stats`. The API must therefore be healthy before a web build. If a web build runs during an API outage, it fails, and the old web deployment stays up.
- **`NEXT_PUBLIC_*` values:** these are inlined **at build time**. The Dockerfile declares an `ARG` for each one, and Railway passes matching service variables as build args. Changing one requires a rebuild; Railway redeploys automatically when a variable is set.
- **Missing API URL:** a production build without `NEXT_PUBLIC_API_URL` fails in `next.config.ts`. The only exception is `NEXT_PUBLIC_API_MOCK=1`, which must never be set in production.
- **Containers:** both run as non-root users. The API runs as `app` (uid 1654) under `tini`; web runs as `node`. Each binds Railway's `PORT`: the API uses 8080 and web uses 3000, and both are set explicitly as variables.

## Variables (names only)

**api:**
- `ASPNETCORE_ENVIRONMENT=Production`
- `PORT=8080`
- `DATABASE_URL=${{Postgres.DATABASE_URL}}` (a reference to the private-network URL; the API accepts `postgresql://` URLs)
- `RUN_MIGRATIONS_ON_STARTUP=true`
- `Pipeline__Enabled=true`
- `ForwardedHeaders__ForwardLimit=2` (see below)
- `WEB_ORIGIN=https://permittorch.com` (the API allows this one browser origin, so the app must be used on the apex)
- `API_PUBLIC_URL=https://api.permittorch.com`
- `EMAIL_FROM=leads@permittorch.dev` (placeholder until Resend is set up)
- `FEEDBACK_NOTIFY_EMAIL=support@permittorch.com`: in-app feedback is emailed here (Porkbun forwards it to the owner). Unset, feedback is saved but not emailed, and the API logs a warning. Failed sends retry hourly with the digest job, so `Digests__Enabled=false` pauses those retries too.
- `RAILWAY_DOCKERFILE_PATH=apps/api/Dockerfile`
- Secrets and IDs: `FIREBASE_PROJECT_ID`, `STRIPE_SECRET_KEY`, `STRIPE_WEBHOOK_SECRET`, `STRIPE_PRICE_STARTER`, `STRIPE_PRICE_PRO`, `STRIPE_PRICE_TERRITORY`, `EMAIL_UNSUBSCRIBE_SECRET`, `RESEND_API_KEY` (digest emails are sent through Resend; unset, digests are skipped), `APIFY_TOKEN`, `APIFY_TASK_ID`.
- `Access__FreeForAll=true`: the free pilot (see "Free pilot"). Unset or `false`, access comes from paid subscriptions.
- `STRIPE_MANAGED_PAYMENTS=true`: Checkout Sessions make Stripe the merchant of record (Stripe Managed Payments: Stripe collects and remits sales tax, handles fraud, disputes and receipts, for 3.5% on top of processing). Any other value, or unset, sends a plain checkout. Turn it on only once Managed Payments is enabled for the account in the Dashboard (Settings → Managed Payments).
- `APIFY_PRESPRINKLER_TASK_ID`: the pre-sprinkler task (see "Pre-sprinkler leads (admin only)"). Unset, that ingestion is off.
- `APIFY_ROOFLEADS_TDI_TASK_ID`, `APIFY_ROOFLEADS_HOUSTON_TASK_ID`, `APIFY_ROOFLEADS_HCAD_TASK_ID`: the roof-leads tasks (see "Roof leads"). Each one unset turns that source off.
- `APIFY_SOCIALLEADS_ROOFING_TASK_ID`, `APIFY_SOCIALLEADS_FIRE_TASK_ID`, `APIFY_SOCIALLEADS_NEXTDOOR_ROOFING_TASK_ID`: the social-leads tasks (see "Social leads"). Each one unset turns that task's ingestion off.
- `TWILIO_ACCOUNT_SID`, `TWILIO_AUTH_TOKEN`, `TWILIO_FROM`: text alerts (see "Text alerts"). Any one unset, no text is offered or sent and the Alerts page shows email only. `SMS_TIME_ZONE` (default `America/Chicago`) sets the zone of the 8 am to 8 pm sending window.
- **Deliberately unset:**
  - `SENTRY_DSN`: Sentry stays off until it is set.
  - `SEED_SAMPLE_DATA`, `SEED_E2E_IDENTITIES`, `SUPERADMIN_FIREBASE_UID`, `E2E_*`: sample data and test identities never belong in production. The seeder ignores the two flags in Production anyway and logs a `WARN` naming them.
  - `SEED_SUPERADMIN_FIREBASE_UID`, `SEED_SUPERADMIN_EMAIL`: set only while running the one-time operator seed below, then remove.

**web:**
- `NODE_ENV=production`
- `PORT=3000`
- `NEXT_PUBLIC_API_URL=https://api.permittorch.com` (the **public** API domain, because browsers call it)
- `RAILWAY_DOCKERFILE_PATH=apps/web/Dockerfile`
- Build-time: `NEXT_PUBLIC_FIREBASE_API_KEY`, `NEXT_PUBLIC_FIREBASE_AUTH_DOMAIN`, `NEXT_PUBLIC_FIREBASE_PROJECT_ID`, `NEXT_PUBLIC_FIREBASE_APP_ID`
- Runtime (server): `FIREBASE_PROJECT_ID`, `FIREBASE_CLIENT_EMAIL`, `FIREBASE_PRIVATE_KEY` (single line with `\n` escapes), `AUTH_COOKIE_SIGNATURE_KEY_CURRENT`, `AUTH_COOKIE_SIGNATURE_KEY_PREVIOUS`
- Build-time: `NEXT_PUBLIC_FREE_PILOT=1` while the free pilot runs (see "Free pilot"). Unset, `/pricing` shows the paid plans.
- **Not yet set:** `NEXT_PUBLIC_POSTHOG_KEY` and `NEXT_PUBLIC_SENTRY_DSN`. Analytics and Sentry stay off until they are set.
- **Must be absent:** `NEXT_PUBLIC_API_MOCK`.

**Setting a secret without echoing it.** `railway variable set NAME --stdin --service api` reads the value from stdin. Omit `--skip-deploys` to redeploy right away. Never paste secret values on the command line or into logs. `railway variable list --json/--kv` prints raw values, so do not share its output.

## Stripe

Account **Permit Torch** `acct_1UMrlV72kpazdRcy` (an individual, Texas; created 2026-10-04). The earlier objects on the mobile app's account (`acct_1TuG0M2ObeZMEPuN`) are no longer used.

- **Products and prices** carry lookup keys `permittorch_starter_monthly`, `permittorch_pro_monthly`, `permittorch_territory_monthly` ($49, $129, $249 a month, tax exclusive) and the Managed Payments tax code `txcd_10701400` (Website Information Services, business use). They exist in test mode and in live mode with different ids; the ids go in `STRIPE_PRICE_*`. Live price ids: Starter `price_1UMuqH72kpazdRcy6NWp4GdZ`, Pro `price_1UMuqI72kpazdRcySCtv0jO3`, Territory `price_1UMuqJ72kpazdRcy0eZaCqEh`.
- **Customer portal** (the default configuration in each mode): cancel at period end, update the payment method, name, email and address, see invoices. Plan switching is off, because the API attaches markets to a subscription from the checkout metadata and a portal plan change would carry none.
- **Webhook endpoint:** URL `https://api.permittorch.com/api/webhooks/stripe`, one endpoint per mode. Test mode `we_1UMs1S72kpazdRcyhX8ljhp2`, live mode `we_1UMuqK72kpazdRcy2DBeaKTW`; the signing secrets are in the operator's notes. Events: `checkout.session.completed`, `customer.subscription.updated`, `customer.subscription.deleted`, the three the API handles. It re-fetches the subscription on every subscription event.
- **Signing secret:** stored in `STRIPE_WEBHOOK_SECRET` on `api`. Unsigned or wrongly signed requests return 400.
- **Switching production between modes:** set `STRIPE_SECRET_KEY` (a restricted key of that mode), `STRIPE_WEBHOOK_SECRET` (that mode's endpoint) and the three `STRIPE_PRICE_*` together, in one `railway variable set`, so the API never runs with keys from one mode and prices from the other.
- **Restricted key permissions** for `STRIPE_SECRET_KEY`: Checkout Sessions write, Customers write, Subscriptions read, Customer portal write. Nothing else.

## Free pilot

PermitTorch can be made free for a pilot without touching Stripe or any data. Two variables control it, and they are set together:

| Service | Variable | Pilot on | Effect |
| --- | --- | --- | --- |
| `api` | `Access__FreeForAll` | `true` | Every signed-in user is entitled to every **active** market and to the top plan (Territory), so CSV export and every other plan-gated feature opens. `POST /api/billing/checkout` returns 409 "PermitTorch is free during the pilot; no payment is needed". `/api/account/me` reports `freeAccess: true`, and the app hides every upgrade prompt, locked market card and checkout picker. |
| `web` | `NEXT_PUBLIC_FREE_PILOT` | `1` | `/pricing` shows "Free during the pilot" and its call to action goes to `/signup` instead of a paid plan. It is inlined at build time, so setting it triggers a web rebuild. |

What stays the same: inactive markets stay hidden; pre-sprinkler leads stay SuperAdmin-only; ingestion and scoring are unaffected; Stripe webhooks keep processing; an organization that already pays keeps its subscription and its billing portal, and Stripe keeps billing it until it is cancelled there (the account page points it to the portal). Nothing cancels or pauses those subscriptions automatically.

**Digest emails during the pilot.** Each user picks the markets their digest covers on the Alerts page (stored in `email_preference_markets`). A digest only ever covers picked markets the user is entitled to. During the pilot a user who has picked no market gets no email; a paying user with no pick still gets every market on their plan.

**Turning it off.** Remove `Access__FreeForAll` from `api` (or set it to `false`) and remove `NEXT_PUBLIC_FREE_PILOT` from `web`. Access goes back to the markets on each organization's active or trialing subscription; users without one see the upgrade path and checkout again. No data is deleted either way: subscriptions and digest market picks are kept, and a pick outside the paid markets is simply not mailed.

## Forwarded headers (rate limiting)

Observed 2026-09-27 with a temporary header-echo service behind Railway's edge:

- The edge **drops** any client-sent `X-Forwarded-For`.
- It forwards `X-Forwarded-For: <client ip>, <edge node ip>`, plus `X-Real-IP: <client ip>`.
- The socket peer is an internal `100.64.0.x` address.

With the default `ForwardLimit=1`, the API used the *edge node* IP, so every anonymous visitor shared a few rate-limit buckets. With `ForwardedHeaders__ForwardLimit=2`, verified in production, each real client gets its own bucket:

- 20 unsubscribe GETs succeeded and then returned 429, even with spoofed `X-Forwarded-For` values.
- A request from another IP (the web container) was unaffected.

Re-check this if a CDN or custom proxy is ever placed in front of Railway.

## Redeploying

```bash
railway service redeploy --service api -y        # same image, fresh container (e.g. after a variable change made with --skip-deploys)
git push origin main                             # rebuilds the services whose watch patterns changed
railway up --service web --detach                # emergency: build + deploy the local working tree (respects .gitignore; .dockerignore keeps .env out of the image)
railway deployment list --service api --json     # status: BUILDING → DEPLOYING → SUCCESS / FAILED
railway logs --service api --lines 200           # runtime logs (add --build for build logs)
```

Rollback: in the dashboard, open the service's **Deployments**, pick the previous successful deployment and choose **Redeploy**. Migrations are forward-only, so rolling back across a schema change needs a compensating migration.

## Running the seeder (registry, plus an optional operator SuperAdmin)

The seeder is idempotent and gated per part:

- **Registry** (39 markets, 52 sources): always upserted.
- **Sample permits**: only with `SEED_SAMPLE_DATA=true`, outside Production, and while the database holds no real permits.
- **E2E identities** (E2E SuperAdmin from `SUPERADMIN_FIREBASE_UID`, the entitled/unentitled orgs and the seeded Pro subscription): only with `SEED_E2E_IDENTITIES=true` outside Production.
- **Operator SuperAdmin**: `SEED_SUPERADMIN_FIREBASE_UID` (+ `SEED_SUPERADMIN_EMAIL`), in any environment. It creates that one user (or promotes them if they already signed up) and nothing else: no subscription.

With `ASPNETCORE_ENVIRONMENT=Production` the sample and identity parts refuse even when their flags are set, and log `WARN: SEED_… =true is ignored in Production`. `APIFY_TOKEN` no longer affects seeding. `seed --refresh-samples` is refused in Production.

In production:

1. Run the registry seed **inside the Railway api service only**, so it sees the service's own variables (`ASPNETCORE_ENVIRONMENT=Production`). Never run it from a local shell with a sourced `.env` and a production `DATABASE_URL`: that shell's environment is Development, where the local opt-ins apply.
   ```bash
   railway ssh --service api -- sh -c 'cd /app && dotnet PermitTorch.Api.dll seed'
   # → Seed complete. markets=39 sources=52 permits=<n> opportunities=<n>
   ```
   The output must contain no `WARN: SEED_…` line. If it does, remove that variable from the service.
2. Optional, once the operator has signed up in the web app: make them SuperAdmin by setting `SEED_SUPERADMIN_FIREBASE_UID` (their Firebase uid) and `SEED_SUPERADMIN_EMAIL` on the api service with `--skip-deploys`, run the same command, then delete both variables.
3. Verify: `curl -s https://api.permittorch.com/api/markets` returns 39 markets. Check the database with `railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select count(*) from permits where external_id like \$\$seed-%\$\$"'`, which must return 0.

Seed markets and sources **before** the first boot with `Pipeline__Enabled=true`. Otherwise ingestion could consume an Apify run while the sources table is still empty.

## Reprocessing recorded runs

Use this when a pipeline change must be applied to records that are already stored, for example a new field or a new classification rule. Permits do not keep the raw scraper record, so the only way to refresh them is to ingest the recorded Apify runs again. Upserts are idempotent: no permit or lead is duplicated.

1. Confirm the datasets still exist. Apify keeps unnamed datasets for a limited time, so a run older than the retention period cannot be reprocessed.
2. Save the run history, then remove it so ingestion sees the runs as new:
   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "create table scraper_runs_before_reprocess as select * from scraper_runs" -c "delete from scraper_runs"'
   ```
3. Ingestion takes one run per pass, oldest first. To shorten the wait, set `Ingestion__IntervalMinutes=1` on `api`, and remove it again afterwards.
4. Watch progress: `select count(*) from scraper_runs` climbs back to the original count.
5. When it is done, compare the totals with the saved table, then drop the saved table.

Source freshness never moves backwards during this, because it is taken from the run time and only ever advances. A record that becomes a lead during reprocessing is dated from the run that found it, so it is not shown as new.

Two things look odd while reprocessing runs and settle by themselves. Source health and records-per-run show the values of whichever run was processed last, until the newest run is reached. Public 30-day market counts rise where new kinds of leads appear, which is a true count and not an error.

## Filling record links on stored permits

Each lead links to its own record on the government site. The link comes from the scraper (`source.recordUrl`, build 0.1.16 and later) and is stored per permit, never per source. The lead page words the link by what it opens:

| Stored kind | Link text | Opens |
|---|---|---|
| Page | View original record | The city's own page for the record |
| Rest or Data | View source data for this record | The raw data row for the record |
| No link | View source dataset | The dataset's home page |

A permit stored before build 0.1.16 has no link until the scraper delivers it again. Reprocessing recorded runs does not help here: the old datasets do not hold the link, and the app cannot build it.

To fill the links, scrape again over the wanted window:

1. Deploy the API first, so the new fields are read. Register any new source before the run (see the seeder section): records for a source the app does not know are dropped and counted as failures.
2. Start runs of the `permittorch-daily` task, split by state group, with these input overrides. Pass them as overrides on the run and never save them to the task, or the daily run stops being only-new.
   - `onlyNewRecords: false`.
   - `maxResults` above the expected total for the group. When the cap binds, sources share it equally and the rest of each source is cut. A full 90-day run over all markets returns about 17,100 leads.
   - `lookbackDays` (up to 365) only if leads older than 90 days need links.
   - `includeContactDetails: true`, so the run carries each party's phone and email where the record publishes them. The saved `permittorch-daily` task holds this setting for the daily run; a run started by hand must pass it too, or that run delivers none.

   Start the runs from the task, not from the actor: ingestion only reads runs of the task.
3. Let ingestion take every run that was started. A run marks the leads it delivers as seen, so a run that is never ingested hides those leads from the daily only-new feed.
4. Check the result:
   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select s.jurisdiction, count(*) permits, count(p.record_url) with_link from permits p join sources s on s.id = p.source_id group by 1 order by 1"'
   ```
   Omaha and Tulsa stay at zero: their portals have no link that can be verified. A few Atlanta and Colorado Springs records on a temporary number also have none.

Permits are matched on the scraper's record id, so a second scrape updates the stored permit and never adds a second one. A stored link is kept when a later record arrives without one.

A party's phone, email and licence number arrive the same way and are stored on the participant. A run that carries none leaves the stored ones in place. They are replaced when the same party publishes new ones and dropped when the permit names a different party.

Every lead a run touches is scored again as it is ingested, from the permit's merged fields. A full rescoring pass is only needed for leads the run did not reach.

## Rescoring every lead after a scoring change

The daily rescoring pass only revisits leads with a date inside the last 91 days. After a deploy that changes scoring rules or weights, set `Rescoring__FullPassOnStartup=true` on `api`. The next start rescores every lead once. Remove the variable afterwards, or every restart repeats the full pass.

The contractor-status release needs this pass: it changed two weights and added `contractor_status`, which every existing lead holds as null until the pass reaches it. While the pass runs, the feed shows those leads as not yet assessed and the `excludeContractorStatus` filter leaves them in.

The call-first ordering release needs this pass too. It adds `permits.scope`, `fire_opportunities.standing` and `fire_opportunities.last_activity_on`, which every existing row holds as null until the pass reaches it. The pass also reads each permit's scope from the per-source list in `apps/api/Infrastructure/Apify/source-permit-types.json`, so a later change to that list takes effect at the next full pass. While the pass runs, unscored leads sort after every scored one and the digest keeps them.

Confirm it finished with SQL instead of logs. Every lead has a standing, and the first rows of the feed are building permits whose record says the fire work is still ahead (standing 0):

```bash
railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select standing, count(*) from fire_opportunities group by 1 order by 1"'
```

No row has a null standing when the pass is done. Leads at standing 7 describe no fire-protection work and are hidden from the feed, the digest, the CSV and the public market counts.

The Fort Bend County release needs this pass as well. It marks `tulsa-fire-permits` as never publishing the contractor, so every existing Tulsa lead must move from "no contractor listed" to contractor status 4 (not published) and lose those points. Confirm with:

```bash
railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select o.contractor_status, count(*) from fire_opportunities o join permits p on p.id = o.permit_id join sources s on s.id = p.source_id where s.jurisdiction = \$\$tulsa-fire-permits\$\$ group by 1"'
```

Only status 4 remains when the pass is done.

## Central New Jersey: backfill, then go-live

The `central-new-jersey-nj` market and its one source `nj-ucc-fire-permits` come from the seeder with
`publishes_contractor = false` and `publish_cadence = 1` (monthly). The state publishes one to three
months after the permit date, so once the source is live its recency signals are timed from the day
a permit first appears (`permits.first_seen_at`), not from the permit date. That clock is off until
`sources.recency_from_first_seen_since` is set. The seeder never sets or clears it.

The market is not public: it is in `DevSeeder.NotYetPublicMarketSlugs` and the web app's
`NOT_YET_PUBLIC_MARKET_SLUGS`, and not in the source registry. Remove it from both lists and add it to
the registry JSON and `source-registry.ts` to market it.

Order:

1. Deploy, then run the registry seed (above). The market is empty and cannot be bought until a run
   delivers data.
2. Run the one-time backfill in the scraper project and let ingestion take it in. Check it:
   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select o.contractor_status, o.standing, count(*), max(p.first_seen_at) from permits p join sources s on s.id = p.source_id join fire_opportunities o on o.permit_id = p.id where s.jurisdiction = \$\$nj-ucc-fire-permits\$\$ group by 1, 2"'
   ```
   Every row should have contractor status 4 (not published) and no standing 7 (not fire work).
3. Before the next daily run, set the go-live to a time after the backfill's newest `first_seen_at`:
   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "update sources set recency_from_first_seen_since = now() where jurisdiction = \$\$nj-ucc-fire-permits\$\$"'
   ```
   Backfilled permits keep the permit-date clock; permits first seen after this get the
   first-seen clock at ingestion, and the daily rescoring pass ages them.
4. Add the three counties to the daily task's input in the scraper project.

## Fort Bend County: backfill, then the daily input

The `fort-bend-county-tx` market has two sources, `sugarland-fire-permits` and `missouricity-fire-permits`
(scraper build 0.1.22). Both read a Tyler EnerGov self-service search that never publishes the
contractor, so they come from the seeder with `publishes_contractor = false`, like Tulsa from this
release on. They publish on filing, so the cadence stays daily and `recency_from_first_seen_since`
stays null: there is no go-live step.

The market is not public: it is in `DevSeeder.NotYetPublicMarketSlugs` and the web app's
`NOT_YET_PUBLIC_MARKET_SLUGS`, and not in the source registry. Remove it from both lists and add it to
the registry JSON and `source-registry.ts` to market it.

Both sources are in the `allFireWork` list of `source-permit-types.json`, like Tulsa: every record
is the fire work itself. Without that entry the first backfill hid 12 of 58 Missouri City permits
(hydrants and fixed extinguishing systems) as "not fire work", because their descriptions name no
system the description reader knows. A change to that list takes effect at the next full rescoring
pass (above).

What the records carry: Sugar Land's portal exposes only aboveground sprinkler permits (fire alarm
permits are filed there but are not searchable), so every Sugar Land lead is a sprinkler lead with
no description. Missouri City carries fire alarm, extinguishing, private main and hydrant permits
with descriptions. A permit in Missouri City's extraterritorial jurisdiction arrives through its
source with the record's own city and ZIP (Fresno, 77545) and belongs to this market.

Order:

1. Deploy, then run the registry seed (above).
2. Run the one-time backfill of both cities from 2026-07-01 in the scraper project with
   `onlyNewRecords` on, and let ingestion take it in. Check it:
   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select s.jurisdiction, o.contractor_status, o.standing, count(*) from permits p join sources s on s.id = p.source_id join fire_opportunities o on o.permit_id = p.id where s.jurisdiction in (\$\$sugarland-fire-permits\$\$, \$\$missouricity-fire-permits\$\$) group by 1, 2, 3 order by 1, 2, 3"'
   ```
   Every row should have contractor status 4 (not published) and no standing 7 (not fire work).
3. Add `"Sugar Land, TX"` and `"Missouri City, TX"` to the daily task's `cities` input in the
   scraper project. Nothing else in the input changes.

## Bay Area: backfill, then a second daily task

Scraper build 0.1.25 adds five Bay Area jurisdictions. Each is its own market with one source:

| Market | Source | Portal |
| --- | --- | --- |
| `hayward-ca` | `hayward-fire-permits` | Tyler EnerGov |
| `san-mateo-ca` | `san-mateo-fire-permits` | Tyler EnerGov |
| `fremont-ca` | `fremont-fire-permits` | Accela |
| `menlo-park-ca` | `mpfd-fire-permits` | Accela (Menlo Park Fire Protection District) |
| `santa-clara-ca` | `santa-clara-fire-permits` | Accela |

None of the five portals names a contractor, so all five come from the seeder with
`publishes_contractor = false`, like Tulsa and Fort Bend County: their leads carry contractor
status 4 (not published) and never earn "no contractor listed" points. They publish on filing or
issue, so the cadence is daily and `recency_from_first_seen_since` stays null: there is no go-live
step. No full rescoring pass is needed: these sources have no existing leads.

All five are in `source-permit-types.json` under `allFireWork` because every record is the fire
filing itself: each portal is searched by its fire-system permit types only (sprinkler, suppression,
underground and pump), and fire-alarm types are deliberately not read. Fremont in particular needs
the entry: its descriptions are often only a project name, which names no system the description
reader knows, so without it those leads would be hidden as "not fire work".

Menlo Park is one market, decided 2026-10-13. The district serves Menlo Park, Atherton, East Palo
Alto and part of Redwood City, so a run for Menlo Park returns rows for all four, and every one
arrives through `mpfd-fire-permits` with the record's own city and ZIP and belongs to `menlo-park-ca`.
ZIP 94303 is shared with Palo Alto, which the district does not serve.

What is normal in these records, and not a failed ingest: none of the five portals gives a record
link, so `source.recordUrl` falls back to the portal. Fremont's portal prints street-only addresses,
so every Fremont lead has `city` Fremont and no ZIP. A few Menlo Park rows print the ZIP as the word
`null` and arrive without one.

The five markets are not public: they are in `DevSeeder.NotYetPublicMarketSlugs` and the web app's
`NOT_YET_PUBLIC_MARKET_SLUGS`, and not in the source registry. Remove a market from both lists and
add it to the registry JSON and `source-registry.ts` to market it.

Residential rows, decided 2026-10-13: the scraper holds back the district's two residential
sprinkler types, San Mateo's residential type and Hayward's single-family descriptions unless the
run sets `includeResidential: true`. The first buyer here installs residential systems, so the four
Bay Area cities go on a **new** daily task in the scraper project with `includeResidential: true`.
Do not add them to the existing daily task, and do not turn that flag on there: it would change
every other market's rows.

Order:

1. Deploy, then run the registry seed (above).
2. Run the one-time backfill in the scraper project with `onlyNewRecords` on: Fremont, Hayward,
   San Mateo and Menlo Park from 2026-07-14, with `includeResidential: true`. Santa Clara is
   backfilled with `lookbackDays: 30` instead: its portal caps a search at 40 pages, and a run from
   2026-07-14 hits the cap and withholds rows, while 30 days does not. Let ingestion take it in,
   then check it:
   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select s.jurisdiction, o.contractor_status, o.standing, count(*) from permits p join sources s on s.id = p.source_id join fire_opportunities o on o.permit_id = p.id where s.jurisdiction in (\$\$hayward-fire-permits\$\$, \$\$san-mateo-fire-permits\$\$, \$\$fremont-fire-permits\$\$, \$\$mpfd-fire-permits\$\$, \$\$santa-clara-fire-permits\$\$) group by 1, 2, 3 order by 1, 2, 3"'
   ```
   Every row should have contractor status 4 (not published) and no standing 7 (not fire work).
3. Create the second daily task with `"Fremont, CA"`, `"Hayward, CA"`, `"San Mateo, CA"` and
   `"Menlo Park, CA"` in its `cities` input and `includeResidential: true`. Santa Clara is seeded
   but stays out of the daily input for now; when it is added, give it `lookbackDays: 30`.

## Pre-sprinkler leads (admin only)

Building permits for new homes, ADUs and additions in Fremont, Hayward, San Mateo and Menlo Park
with no fire sprinkler application found at the address yet. Only a `SuperAdmin` (the database role)
sees them, at `/app/admin/pre-sprinkler` (API: `/api/admin/pre-sprinkler`), and only for the markets
in `PreSprinkler:MarketSlugs` (default `fremont-ca`, `hayward-ca`, `san-mateo-ca`, `menlo-park-ca`).
They live in `pre_sprinkler_leads`, `pre_sprinkler_contacts` and `pre_sprinkler_signals` and never
enter `permits`, `fire_opportunities`, digests, market stats or any subscriber read.

- **Actor:** `pre-sprinkler-building-leads`, private, in the scraper project. One dataset item per
  lead; the run's `COVERAGE_REPORT` lists each source with `ok`.
- **Task:** `permittorch-presprinkler-weekly` (Apify task id `9bRJ0Y5JKWk20XojB`), scheduled
  Fridays 13:00 UTC, 90-day lookback, `onlyNewRecords: false`. Every run re-sends each lead still
  open, so a lead an `ok` source stops sending is set `NO_LONGER_LISTED` (hidden by default). A source
  reported failed, or absent from the report, never retires a lead.
- **Variable (api service):** `APIFY_PRESPRINKLER_TASK_ID=9bRJ0Y5JKWk20XojB`. It uses the same
  `APIFY_TOKEN`. While it is unset the pre-sprinkler ingestion does not run. Its runs are recorded in
  `scraper_runs` with `feed = 1` and show as "Pre-sprinkler" on the admin runs page.
- **Weights:** `PreSprinklerScoring` in `appsettings.json` (override with
  `PreSprinklerScoring__Weights__NEW_HOME=…`). Scores are recomputed at ingest and once a day.
  `TRACT_BUILDER` (-20) and `REPEAT_BUILDER` (-15, a contractor on `RepeatBuilderMinPermits` = 3 or more
  stored leads) rank builders who usually have sprinkler subs lower; `NO_CONTRACTOR_ON_RECORD` (+10)
  ranks owner, applicant and architect leads higher. The admin table and the CSV `Builder` column show
  the resulting tag.

Order:

1. Deploy the API (the `AddPreSprinklerLeads` migration runs on startup), then run the registry seed
   (above). It adds the four sources with `feed = 1`: `fremont-building-permits`,
   `hayward-building-permits`, `san-mateo-building-permits`, `menlo-park-building-permits`. They are
   not in `source-permit-types.json`, and fire ingestion refuses their records.
2. Set `APIFY_PRESPRINKLER_TASK_ID=9bRJ0Y5JKWk20XojB` on the api service and redeploy. Runs of the task
   from before this point are ingested oldest first, as with the fire task.
3. After the next run, check it:
   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select s.jurisdiction, l.kind, l.standing, count(*) from pre_sprinkler_leads l join sources s on s.id = l.source_id group by 1, 2, 3 order by 1, 2, 3"'
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select count(*) from permits p join sources s on s.id = p.source_id where s.feed = 1"'
   ```
   The first lists leads per source, kind (0 new home, 1 ADU, 2 addition) and standing (0 open,
   1 sprinkler permit filed, 2 check unavailable, 3 no longer listed). The second must return 0.

## Early projects

**Business phone lookup.** Set `GOOGLE_PLACES_API_KEY` on the api service (a Google Cloud key restricted to Places API (New)) to offer "Find business phone" beside company names. Without it the button is not shown. Each click is one paid Text Search request; `BusinessListings__DailyLimit` (default 30, so at most 930 a month, inside Google's 1,000 free Enterprise requests) caps the day's total. Also set a per-day request quota on the API in Google Cloud as a hard stop, and restrict the key to Places API (New). A person's name is never looked up and nothing is stored.
 (subscribers)

Projects found before any fire-protection permit: Detroit building applications still in plan review
and planning-commission agenda cases from the cities around it. They come from a separate private
Apify actor (`early-project-signals`, repo `early-project-signals-scraper`), are stored in
`early_projects` / `early_project_signals`, and are shown to subscribers at `/app/early-projects` and in
the digest. They never enter the fire-permit tables.

- **Task:** `permittorch-early-projects-daily` (`1spW05SQVw3l8oq4g`), daily at 06:30 UTC.
- **Variable (api service):** `APIFY_EARLY_PROJECTS_TASK_ID=1spW05SQVw3l8oq4g`. It uses the same
  `APIFY_TOKEN`. While it is unset the early-projects ingestion does not run. Its runs are recorded in
  `scraper_runs` with `feed = 2` and show as "Early projects" on the admin runs page.
- **Names:** a party is a name the record itself states. The one exception is role `taxpayer` on
  Detroit building applications: the taxpayer name from the city's parcel file for the application's
  parcel (owner decision, 2026-12-02). It is shown as "Parcel taxpayer", earns no score points, and
  the taxpayer's mailing address is never read.
  Role `contractor` is the same kind of exception: the contractor named on an electrical,
  mechanical, plumbing or fire alarm permit Detroit issued at the parcel in the last year, shown as
  "Trade permit contractor" with the permit that names them. It earns no score points either.
- **State housing projects:** kind `housing_credit`, source `mshda-housing-credit-projects`: Michigan's
  published Low Income Housing Tax Credit applicant and award lists (two rounds a year) for nine
  southeast Michigan counties. Role `contact` is the owner's contact with the phone the list prints
  (owner decision, 2026-12-15). `EarlyProjectHousing` ties a listed project to an open application or
  planning case whose city, street and house number the list prints, and which itself describes
  housing (a stadium permit at the same address is another project): the project is then listed once,
  on that record, which shows the listed contact first. A project left off the award list is hidden.
- **Who to call:** the detail page opens with up to three names in the order to try them: the
  contact on the state's housing list, then a name the record itself states, then the contractor on the newest trade permit, then the parcel
  taxpayer, each with what the record shows about it. A contractor on a fire permit is left out.
  `EarlyProjectContacts` orders them; nothing is looked up.
- **How to reach them:** the detail page lists lookups the subscriber opens themselves (a web search
  for each name, the state business registry, the agenda document, the owner of the address, the
  planning office). `EarlyProjectLookups` builds the links; PermitTorch fetches and stores none of
  what they show, so this is not contact enrichment.
- **Sources:** `DevSeeder.EarlyProjectSourceIds`, all under the `detroit-mi` market with `feed = 2`.
  A record for a source that is not registered is refused, so after adding a source to the scraper,
  add it to the seeder and run the registry seed before its first run is ingested.
- **Weights and windows:** `EarlyProjectScoring` in `appsettings.json` (override with
  `EarlyProjectScoring__Weights__NEW_CONSTRUCTION=…`). Scores are recomputed at ingest and once a day.
  A record about a house or exterior-only work is stored with standing 1 (low relevance) and is not
  listed; one with nothing new for `AgedAfterDays` (270) gets standing 2 and drops off.
- **Parties:** only the applicant and owner names the record itself prints. No lookup anywhere else.

Order: deploy the API (the `AddEarlyProjects` migration runs on startup), run the registry seed, then
set the variable. Check it after the next run:

```bash
railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select s.jurisdiction, p.kind, p.standing, count(*) from early_projects p join sources s on s.id = p.source_id group by 1, 2, 3 order by 1, 2, 3"'
```

Kind: 0 building application, 1 planning case. Standing: 0 open, 1 low relevance, 2 aged.

## Roof leads (homes for roofers)

Homes ranked by roof age, for roofers in Houston and Galveston County, at `/app/roof-leads`. The rows come
from three private actors in the `scrapelabmax` Apify account (repo `roofing-scraper`), which all write one
row shape. They are stored in `roof_properties`, `roof_events`, `roof_lead_signals`, `roof_lead_outcomes` and
`roof_opt_outs`, and never enter the fire tables. Runs are recorded in `scraper_runs` with `feed = 3` and the
task id in `apify_task_id`.

| Source | Actor | Task | Schedule (UTC) | Input |
| --- | --- | --- | --- | --- |
| TDI windstorm certificates | `roofing-tdi-windstorm` | `permittorch-roof-tdi-monthly` (`2EYjgyB3TCLzRlNVM`) | 07:00 on the 1st | `{"zips":["77550"],"refreshDays":90}` |
| City of Houston re-roof permits | `roofing-houston-permits` | `permittorch-roof-houston-weekly` (`o73lbTq06L8ldAtz8`) | Mondays 08:00 | `{"zips":[],"lookbackDays":7}` |
| HCAD year built and roof permits | `roofing-hcad-loader` | `permittorch-roof-hcad-quarterly` (`bAQnqHV5KqHvE0mWC`) | 09:00 on Jan, Apr, Jul, Oct 1 | `{"zips":["77023"]}` |

- **Variables (api service):** the three `APIFY_ROOFLEADS_*_TASK_ID` above, with the same `APIFY_TOKEN`.
- **Never** set `DATABASE_URL` on the roofing actors to PermitTorch's database: the scrapers' own optional
  Postgres writer creates a table also named `roof_events`. PermitTorch reads the Apify datasets only.
- **Which runs:** succeeded, timed-out and aborted runs are all read. A TDI run marks each address checked
  as soon as its rows are written, so a run that hit its timeout still holds rows no later run repeats.
- **Paging:** a run's dataset is read 1,000 rows at a time until exhausted (an HCAD ZIP is about 5,800 rows).
  There is no record cap. The `scraper_runs` row is written after the whole run is stored, so a run stopped
  halfway is read again; the upserts make that harmless.
- **Keys:** a home is keyed by the scrapers' `address_key`; PermitTorch never builds one. A row without it
  (an actor build older than 0.1.4) is refused. An event is upserted on (source, source record id, kind,
  home) and never deleted because a later run left it out: a TDI run only re-checks stale addresses.
- **Merge and score:** `RoofMerge` ports the scraper's merge rules (newest entire re-roof, new build or
  year built dates the roof; a partial re-roof never does). `RoofLeadScoringEngine` scores 0-100 from
  weights in `RoofLeadScoring:Weights`. Every home is rescored daily, because roofs age with the calendar.
- **Markets:** `RoofLeads:Markets` (defaults: `houston-tx` for county HARRIS or city HOUSTON, `galveston-tx`
  for county GALVESTON). A row in no market is not stored. Adding an area is a market entry plus a ZIP in
  the task input.
- **Who sees it:** staff, everyone while `Access__FreeForAll=true`, and the accounts listed in
  `RoofLeads__AllowedEmails` (comma-separated). Checked by the API on every request.
- **More ZIPs:** add them to the task input (`zips`) in Apify. HCAD is about 90 s per ZIP; TDI takes hours per
  ZIP at 1.5 s per request, and a stopped run resumes on the next one.
- **Backfill:** run the Houston task once with `{"zips":[],"dateFrom":"<3 years ago>","dateTo":"<yesterday>"}`
  and a 4 h timeout (done on 2026-12-19).
- **Owner opt-out:** staff open the home and use "Owner opt-out". The address key goes into `roof_opt_outs`
  and the home is deleted; later rows for that key are dropped.

## Social leads (public posts)

Public Facebook and Nextdoor posts that read as leads, at `/app/social-leads`, in two tabs: Roofing (someone asks for a
roofer) and Fire (someone asks for a fire-protection contractor, or a business announces an opening or
construction). Rows come from the owner's `facebook-search-posts-scraper` actor (repo `Facebook Search
Scraper`, Apify account `scrapelabmax`), which reads only what Facebook shows logged-out visitors. They are
stored in `social_leads`, `social_lead_signals` and `social_lead_removals`, and never enter a permit table.
Runs are recorded in `scraper_runs` with `feed = 4` and the task id in `apify_task_id`.

| Trade | Task | Schedule (UTC) | Queries |
| --- | --- | --- | --- |
| Roofing | `permittorch-social-roofing` (`U9YhbGwVXWmjdwO0n`) | 11:00 Mondays and Thursdays | 9, posts of the last 6 days |
| Fire | `permittorch-social-fire` (`lBMgSg2gjn964qmdN`) | 11:30 Mondays | 10, posts of the last 10 days |

- **Variables (api service):** `APIFY_SOCIALLEADS_ROOFING_TASK_ID`, `APIFY_SOCIALLEADS_FIRE_TASK_ID`,
  `APIFY_SOCIALLEADS_NEXTDOOR_ROOFING_TASK_ID`, with the same `APIFY_TOKEN`. The trade and the network of a
  run are those of its task; a row that claims another network is refused.
- **Task input:** `compact: true` (the row shape the API reads), `searchMode: "keyword"`, `sortBy: "recent"`,
  `sliceBy: "none"`, `includePostDetails: false`. Facebook's logged-out search has no location filter, so every
  query carries a place name ("roofer katy", "breaking ground detroit").
- **What is kept:** `SocialPostClassifier` keeps a post only when its own words make it a lead and it (or its
  group's name) names a place of a configured area. Most of what a search returns is contractors advertising
  and is refused: of 458 roofing posts read on 2026-12-19, 2 were kept. Expect a handful of roofing posts a
  week and a few dozen fire posts a month.
- **Areas:** `SocialLeads:Areas` (defaults in `SocialAreas.Defaults`: Greater Houston and Galveston County for
  both trades, Metro Detroit for fire). Adding an area is an area entry plus queries in the task input.
- **People:** a personal profile's name is dropped at the API boundary and never stored; a page's name is
  kept. The lead links to the post. Posts older than `SocialLeads:RetentionDays` (default 60) are deleted on
  every ingestion pass.
- **Take-down:** staff use "Take down" on the row. The post id goes into `social_lead_removals` and the lead
  is deleted; later runs drop that post.
- **Score:** `SocialLeadScoringEngine`, weights in `SocialLeadScoring:Weights`. Age is not scored: the list is
  ordered by post date and limited to a window.
- **Who sees it:** any signed-in user who accepted the terms. Never a public page.
- **Cost (measured 2026-12-19):** about $0.025 per query on the owner's own actor, nearly all of it
  residential proxy traffic, so about $0.15 per roofing run and $0.25 per fire run: about $2.50 a month on
  this schedule. Each query, and each extra run, adds to that; the account's plan is $29 a month and is
  shared with the other feeds.

### Nextdoor (roofing)

Rows come from the owner's private `nextdoor-public-posts` actor (repo `Nextdoor Public Posts Scraper`, GitHub
`nextdoor-public-posts-scraper`, same Apify account). It reads only what Nextdoor shows a logged-out visitor:
no account, no cookies, and never a neighbor's name or initials. Nextdoor's keyword search and neighborhood
feed need a login and are not read.

- **What it reads:** (1) the public business pages of roofers in the task's cities, each of which shows the
  latest neighbor posts that mention the business, and (2) public ask posts listed in Nextdoor's sitemap whose
  headline holds a roofing word. Measured 2026-12-23: 60 roofer pages carried 4 roofing requests from the last
  90 days, and there are about 2,000 such pages around Houston and Galveston; city and neighborhood pages
  carried none in 1,365 posts and are not read.
- **Task:** `permittorch-nextdoor-roofing`, 12:00 UTC Tuesdays and Fridays. Input: `cities` (Nextdoor's
  slugs, `league-city--tx`), `pageWords: ["roof"]`, `maxAgeDays: 60`. The page list is rebuilt from the
  sitemaps every 30 days (497 files, about 6 minutes) and kept in the key-value store
  `nextdoor-public-posts-state`. Each run reads pages never read, pages with a neighbor post in the last 180
  days, and a quarter of the quiet rest.
- **Pace and cost:** Nextdoor throttles each address (429, "wait 3600 seconds"). Through Apify's shared
  datacenter pool (30 addresses on this plan) that came after about 465 pages. The task's first try goes
  through that pool; a refused request is tried again on a residential address (`residentialFallback`, about
  55 KB a page). Measured 2026-12-24: the first full run read 1,832 pages in an hour with none failed, 26 MB
  of residential traffic, $0.32 in all, and delivered 144 neighbor posts of the last 60 days, of which the
  API kept 25 as roofing requests. Later runs read fewer pages. When 30 of the last 40 pages are refused the
  run stops and exits normally; the pages it did not read go first next run.
- **In the API:** a Nextdoor post id is stored as `nd:<number>`. The post's place label ("Katy, TX") decides
  its area; the same `SocialPostClassifier` decides whether it is a lead. The author shows as "A neighbor".
  The link is `nextdoor.com/p/<id>` for an ask post, otherwise `nextdoor.com/news_feed/?post=<number>`, which
  opens once the reader is signed in to Nextdoor.
- **Adding a city:** add its slug to the task's `cities` and its name to an area's `Places`.
- **Not a source:** Google Ads. It shows no one who searched; there is no lead to read. The terms roofers bid
  on there (leak, tarp, hail, wind and storm damage, insurance claim, replacement, estimate) are the words the
  classifier and the score read.
- **Standing:** Nextdoor's robots.txt asks unnamed crawlers to stay out and its terms forbid automated
  collection, as Facebook's do. The owner asked for this feed on 2026-12-23.

## Roofing alerts (email)

A signed-in user switches these on under Alerts, or from the "Email me new leads" link on Roof leads and on
the roofing tab of Social leads. They need no setting of their own: they send through the same Resend key
and hourly sweep as the fire digest, and `Digests:Enabled=false` turns both off.

- The email carries new posts asking for a roofer (where, when and the post's tags, never its text or its
  link, so a post taken down or past its 60 days is gone everywhere) and homes newly listed with a roof
  date 15 or more years back, optionally only in chosen ZIP codes. Homes go only to an account roof leads
  are open to.
- "As soon as found" sends on the first hourly sweep after a run is read, so within about an hour and
  fifteen minutes of the scraper finishing. Daily sends after 12:00 UTC, weekly after Monday 12:00 UTC.
- An alert starts from the moment it is switched on. Each one has its own unsubscribe link, which turns
  off roofing alerts only.
- To see who has them on: `select frequency, posts, homes, zips, last_sent_at from roof_alert_preferences`.
  The api log line is "Roofing alert sent to user".

## Stale-source alert

When an active source stays stale for 12 hours past its window, the API emails
`FEEDBACK_NOTIFY_EMAIL` once, naming the sources and their last successful run. With that variable
unset nothing is sent; the sources are still marked Stale.

## Rotating secrets

Each `railway variable set` below redeploys the service unless you pass `--skip-deploys`.

| Secret | How |
| --- | --- |
| `STRIPE_WEBHOOK_SECRET` | Stripe Dashboard → Developers → Webhooks → the endpoint of the mode in use → **Roll secret**. Choose an overlap window, then set the new value with `--stdin` on `api`. |
| `STRIPE_SECRET_KEY` | Create a new restricted key (Checkout Sessions write, Customers write, Subscriptions read, Customer portal write), set it on `api`, verify checkout, then revoke the old key. |
| `AUTH_COOKIE_SIGNATURE_KEY_*` | Set `PREVIOUS` to the current `CURRENT` value, then set `CURRENT` to a new `openssl rand -base64 48` (both on `web`). Existing sessions stay valid. Drop the old `PREVIOUS` after the session lifetime. |
| `FIREBASE_PRIVATE_KEY` / `FIREBASE_CLIENT_EMAIL` | GCP IAM → service account `firebase-adminsdk-fbsvc@permittorch-app.iam.gserviceaccount.com` → new key. Set it on `web` (one line, `\n`-escaped), confirm login, then delete the old key. |
| `EMAIL_UNSUBSCRIBE_SECRET` | Set a new random value on `api`. **This invalidates the unsubscribe links in already-sent emails**, so rotate only on compromise. |
| `APIFY_TOKEN` | Apify console → Settings → Integrations → new token. Set it on `api`, then revoke the old token. |
| `NEXT_PUBLIC_*` | Public by nature. Changing one rebuilds `web`. |

## Backups

The Railway volume backup schedules on `postgres-volume` are **DAILY** (6-day retention) and **WEEKLY** (27-day retention). A manual "post-deploy baseline" backup was taken at deploy. Restore from Railway → `Postgres` → **Backups**. Postgres is the system's only durable store; Firebase holds authentication only. Point-in-time recovery is disabled; it needs a bucket, and can be enabled with `railway postgres pitr enable` if it is ever needed.

## Smoke test (after every deploy)

```bash
API=https://api.permittorch.com; WEB=https://permittorch.com
curl -s $API/api/health                                                    # {"status":"ok"}
curl -s $API/api/markets | python3 -c 'import json,sys; print(len(json.load(sys.stdin)))'   # 32
for p in / /pricing /locations /login /sitemap.xml; do curl -s -o /dev/null -w "$p %{http_code}\n" $WEB$p; done   # 200s
curl -s $WEB/sitemap.xml | grep -m3 '<loc>'                                # absolute https://permittorch.com/... URLs
curl -s -o /dev/null -w "%{http_code}\n" -H "Origin: $WEB" $API/api/leads  # 401 (+ Access-Control-Allow-Origin: $WEB)
curl -s -o /dev/null -w "%{http_code}\n" "$API/api/email/unsubscribe?token=bad"            # 400 HTML page
curl -s -o /dev/null -w "%{http_code}\n" -X POST -d '{}' $API/api/webhooks/stripe          # 400 (no signature)
curl -s -o /dev/null -w "%{http_code} %{redirect_url}\n" https://www.permittorch.com/pricing   # 308 https://permittorch.com/pricing
```

## Remaining human steps

1. **Firebase console** (https://console.firebase.google.com/project/permittorch-app/authentication):
   - Click **Get started**, then under **Sign-in method** enable **Email/Password** and **Google**.
   - Under **Settings → Authorized domains**, add `permittorch.com` and `www.permittorch.com`.
2. **Stripe:** done 2026-10-04 (see the Stripe section). Still manual: the business description under Settings → Business details, and the Managed Payments terms under Settings → Managed Payments.
3. **Resend:** verify a sending domain, then set `RESEND_API_KEY` and a real `EMAIL_FROM` on `api`.
4. **Sentry and PostHog:** set `SENTRY_DSN` (api) and `NEXT_PUBLIC_SENTRY_DSN` + `NEXT_PUBLIC_POSTHOG_KEY` (web; a web rebuild follows automatically).
5. **Browser smoke pass:** sign up → `/app/leads` locked → `/pricing` → test card `4242 4242 4242 4242` → leads visible. Stripe → Webhooks → the endpoint should show a 200.
## Text alerts

Roofing alerts can also go out as text messages, through Twilio. The code is deployed but dormant until the three Twilio variables are set on `api`: until then `GET /api/text-alerts/phone` answers `available: false` and the Alerts page offers email only.

How it works: a signed-in user enters their own mobile number under Alerts, ticks the consent box and enters the 6-digit code texted to it. The hourly alert sweep then sends one text per user with how many posts and homes are new and a link, only between 8 am and 8 pm Central. A text never carries a post's words, its link or an address. A STOP reply ends texts to that number.

To switch it on:

1. Create a Twilio account and buy a **toll-free** number with SMS (about $2 a month, under 1 cent a text).
2. Submit **toll-free verification** for that number in the Twilio console (Phone Numbers → Regulatory Compliance → Toll-Free Verifications). US carriers block texts from an unverified number. Review takes days to weeks. Answers to give:
   - Use case: account notifications. Opt-in type: web form.
   - Opt-in description: the user signs in, opens Alerts, enters their own number, ticks an unticked consent box and confirms a code sent to the number. The screenshot of that form is published at `https://permittorch.com/text-alerts-opt-in.png`; retake it if the form's wording changes.
   - Terms: `https://permittorch.com/text-terms`. Privacy policy: `https://permittorch.com/privacy`.
   - Sample message: `PermitTorch: 2 new posts asking for a roofer and 3 homes newly listed with an older roof. https://permittorch.com/app/social-leads Reply STOP to stop.`
3. Set on `api`: `TWILIO_ACCOUNT_SID`, `TWILIO_AUTH_TOKEN` and `TWILIO_FROM` (the number as `+18335550100`, or a Messaging Service SID starting `MG`).
4. On the number (or the Messaging Service), set "A message comes in" to webhook `POST https://api.permittorch.com/api/webhooks/twilio/sms`. This is how a STOP or START reply reaches PermitTorch. The request's signature is checked against `TWILIO_AUTH_TOKEN` and `API_PUBLIC_URL`, so both must be right or replies are refused with 403.
5. Before verification is approved, a Twilio trial or unverified number can still text numbers verified in the Twilio console, which is enough to try the flow on your own phone.

Check: `select count(*) filter (where verified_at is not null) as confirmed, count(*) filter (where opted_out_at is not null) as stopped from user_phones`. A sent text logs `Roofing text sent to user {id}`; a failure logs `Roofing text failed` with Twilio's error code and is retried the next hour. Numbers are never logged.

## Custom domain

`permittorch.com` is registered at Porkbun, which also hosts its DNS. Cut over on 2026-09-27.

| Hostname | Railway service | Role |
| --- | --- | --- |
| `permittorch.com` | `web` | The one public web address. Matches `SITE_URL`, so canonical links, the sitemap and Open Graph URLs use it. |
| `www.permittorch.com` | `web` | Redirects every path to the apex with a 308 (`lib/canonical-host.ts`, wired in `next.config.ts`). |
| `api.permittorch.com` | `api` | Public API address, used by browsers, email links and the Stripe webhook. |

- **One web host on purpose.** Session cookies are per hostname and `WEB_ORIGIN` holds a single allowed origin. Signed-in pages therefore work on the apex only. The Railway `web` domain still serves pages, but its browser calls to the API are refused.
- **Railway domains stay attached** as a fallback and for direct health checks.
- **DNS records** live at Porkbun: an ALIAS for the apex, CNAMEs for `www` and `api`, and one `_railway-verify` TXT record per hostname. Railway shows the required values under each service's Networking settings.
- **Mail:** the MX and SPF records belong to Porkbun email forwarding. When Resend is added, merge its include into the existing SPF record. A second SPF record breaks delivery.

## Alternative: web on Vercel

Import the repo at https://vercel.com/new with **Root Directory** `apps/web`. Vercel detects the pnpm workspace. Set the same web variables. Set `WEB_ORIGIN` on `api` to the Vercel domain and add that domain to Firebase authorized domains. `output: "standalone"` is harmless on Vercel.

## Making an account an admin

The admin pages, the removals page among them, need the role SuperAdmin. Roles are stored as numbers: 0 Member, 1 Admin, 2 SuperAdmin. The account must have signed in once, so that its row exists.

1. Look first. The email is the one Firebase has verified; an unverified account is stored under an address ending `@unknown.permittorch.invalid`.

   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "select u.email, u.role, o.name from app_users u join organizations o on o.id = u.organization_id order by u.email"'
   ```

2. Change one account, naming it by its email:

   ```bash
   railway ssh --service Postgres -- sh -c 'psql -U "$PGUSER" -d "$PGDATABASE" -c "update app_users set role = 2 where email = \$\$owner@example.com\$\$ returning email, role"'
   ```

   It must return one row. No row means the email is not the stored one.

3. The account signs out and in again. The sidebar then shows the admin links.
