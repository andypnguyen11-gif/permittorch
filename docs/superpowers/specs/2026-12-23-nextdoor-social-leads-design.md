# Nextdoor posts in Social leads

Date: 2026-12-23. Asked for by the owner: more roofing leads for the pilot roofers, from Nextdoor and
"Google Ads", matched on words like roof leak, roof replacement, storm damage, shingle.

## What was measured first

All readings were taken logged out, the only way this project reads a social network.

| Surface | Logged out? | Roofing requests found |
| --- | --- | --- |
| Nextdoor keyword search, neighborhood feed | No, login wall | not read |
| City and neighborhood pages (176 pages, 1,365 posts, Houston and Galveston) | Yes | 0 |
| Business pages of roofers (`/pages/<slug>/`): show the neighbors' posts that mention the business | Yes | 4 in the last 90 days on 60 pages; about 2,000 such pages around Houston and Galveston |
| Ask posts listed in Nextdoor's sitemap (`/ask-neighbors/...`, about 16,600 nationwide) | Yes | about 1 a week in these areas, hours old |
| Google Ads | n/a | Google shows nobody who searched. There is no lead to read. |

So: Nextdoor business pages and ask posts are the source. An honest estimate is 20 to 50 roofing requests
a month around Houston and Galveston, fewer in winter. Google Ads is used the only way it can be: the
search terms roofers bid on (leak, emergency, tarp, hail, wind and storm damage, insurance claim,
replacement, estimate, quote) are the words the classifier and the score read.

Nextdoor's robots.txt asks unnamed crawlers to stay out and its terms forbid automated collection. That is
the same position as the Facebook feed the owner chose on 2026-12-19; it is recorded here, not decided here.

## Design

**Scraper** (`nextdoor-public-posts-scraper`, private, actor `nextdoor-public-posts`): finds roofer business
pages for a list of cities in Nextdoor's sitemaps, reads them through rotating proxies (Nextdoor allows
about 50 pages an hour per address), and reads matching ask posts. Rows have the Facebook actor's compact
shape plus `source` and `place`. A neighbor's initials are never read.

**API** (`Features/SocialLeads`): a third task setting, `APIFY_SOCIALLEADS_NEXTDOOR_ROOFING_TASK_ID`. Each
task now carries a trade and a source. `SocialLead.Source` (Facebook, Nextdoor) is stored; a Nextdoor post id
is stored as `nd:<number>` so the two networks can never collide. The post's place label ("Katy, TX")
decides the area before the post's words do. The same classifier decides what is a lead, with three
changes that apply to both sources:

- more ways of asking ("who knows someone", "needing a quote", "any roofers available");
- praise is not a request ("I highly recommend X Roofing", "did a great job");
- more Houston and Galveston suburbs.

Score: the same engine. New words feed the existing signals (tarp, ceiling stain, wind damage, missing
shingles); one new signal, `ASKS_FOR_QUOTE` (+5).

**Web** (`/app/social-leads`): a source filter and a source badge on each row, quick word links (Leak,
Storm or hail, Replacement, Insurance, Quote), rows that stack on a phone with a full-width "Open on
Nextdoor" button, and the reasons for the score shown as chips. A Nextdoor author is "A neighbor".

Unchanged: signed-in users only, no personal name stored or shown, 60-day deletion, take-down by post id,
never joined to a permit, parcel or home.

## Testing

Scraper: Vitest over invented pages (parser, plan, run). API: xUnit for the row boundary, classifier,
score, ingestion per source and the source filter. Web: Vitest for the page and query. Then a production
check: a run of the task, the rows in `social_leads`, the page in a browser at phone width.
