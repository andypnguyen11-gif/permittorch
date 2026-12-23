import type { SocialArea, SocialLead, SocialSourceCount, SocialTrade } from "@permittorch/types";

// Invented posts: no real person, page or post.
const request: SocialLead = {
  id: "sl-1", trade: "ROOFING", kind: "REQUEST", kindLabel: "Asks for a roofer",
  source: "FACEBOOK", sourceLabel: "Facebook", tags: ["Leak or urgent", "Storm or insurance"],
  url: "https://www.facebook.com/groups/1/posts/1000000000000001/",
  message: "Looking for a good roofer in Houston that does insurance claims! Our roof is leaking after the hail.",
  publishedAt: "2026-12-18T15:00:00Z", authorKind: "PERSON", authorLabel: "A personal profile",
  groupName: "Houston Contractors", areaSlug: "greater-houston-tx", place: "Houston", commentsCount: 27, score: 80,
  firstSeenAt: "2026-12-19T08:00:00Z",
  signals: [
    { signalType: "BASE", description: "Baseline for a public post that names a place in this area", weight: 30 },
    { signalType: "ASKS_FOR_CONTRACTOR", description: "The post asks for a roofer", weight: 25 },
    { signalType: "URGENT", description: "The post describes a leak or asks for someone quickly", weight: 15 },
    { signalType: "INSURANCE_CLAIM", description: "The post mentions insurance, hail or storm damage", weight: 5 },
    { signalType: "LOCAL_GROUP", description: "Posted in a public group", weight: 5 },
  ],
};

export const mockSocialLeads: SocialLead[] = [
  request,
  {
    ...request, id: "sl-2", message: "Does anyone know a roofer for a small repair in League City?",
    url: "https://www.facebook.com/groups/1/posts/1000000000000002/", groupName: null,
    areaSlug: "galveston-county-tx", place: "League City", commentsCount: 4, score: 55, tags: [],
    signals: request.signals.slice(0, 2),
  },
  {
    ...request, id: "sl-4", source: "NEXTDOOR", sourceLabel: "Nextdoor", authorLabel: "A neighbor", groupName: null,
    url: "https://nextdoor.com/news_feed/?post=500000001",
    message: "Our closet ceiling is leaking and it is the roof.\nNeed recommendations for a roofing company soon.",
    publishedAt: "2026-12-20T15:00:00Z", place: "Katy", commentsCount: 1, score: 70, tags: ["Leak or urgent"],
    signals: [
      { signalType: "BASE", description: "Baseline for a public post from a neighbor in this area", weight: 30 },
      { signalType: "ASKS_FOR_CONTRACTOR", description: "The post asks for a roofer", weight: 25 },
      { signalType: "URGENT", description: "The post describes a leak or asks for someone quickly", weight: 15 },
    ],
  },
  {
    id: "sl-3", trade: "FIRE", kind: "OPENING", kindLabel: "Announces an opening",
    source: "FACEBOOK", sourceLabel: "Facebook", tags: ["Construction", "Food service"],
    url: "https://www.facebook.com/permalink.php?story_fbid=1000000000000003",
    message: "Construction update from our new Katy location! The bar top is in and the restaurant is opening soon.",
    publishedAt: "2026-12-17T18:00:00Z", authorKind: "PAGE", authorLabel: "Page: Crafthouse Katy", groupName: null,
    areaSlug: "greater-houston-tx", place: "Katy", commentsCount: 5, score: 80, firstSeenAt: "2026-12-19T08:00:00Z",
    signals: [
      { signalType: "BASE", description: "Baseline for a public post that names a place in this area", weight: 30 },
      { signalType: "CONSTRUCTION_UNDERWAY", description: "The post mentions construction, a build-out or permits", weight: 20 },
      { signalType: "OPENING_ANNOUNCED", description: "The post announces an opening or a new location", weight: 15 },
      { signalType: "FOOD_SERVICE", description: "The post mentions a restaurant, bar or kitchen", weight: 15 },
    ],
  },
];

export const mockSocialAreas: Record<SocialTrade, SocialArea[]> = {
  ROOFING: [
    { slug: "greater-houston-tx", name: "Greater Houston", leads: 2 },
    { slug: "galveston-county-tx", name: "Galveston County", leads: 1 },
  ],
  FIRE: [
    { slug: "greater-houston-tx", name: "Greater Houston", leads: 1 },
    { slug: "galveston-county-tx", name: "Galveston County", leads: 0 },
    { slug: "metro-detroit-mi", name: "Metro Detroit", leads: 0 },
  ],
};

export const mockSocialSources: Record<SocialTrade, SocialSourceCount[]> = {
  ROOFING: [
    { source: "FACEBOOK", label: "Facebook", leads: 2 },
    { source: "NEXTDOOR", label: "Nextdoor", leads: 1 },
  ],
  FIRE: [{ source: "FACEBOOK", label: "Facebook", leads: 1 }],
};
