// @vitest-environment jsdom
import "./dom-cleanup";
import { beforeAll, describe, expect, it, vi } from "vitest";
import { render, screen, within } from "@testing-library/react";

vi.mock("next/navigation", () => ({
  redirect: (p: string) => { throw new Error(`REDIRECT:${p}`); },
  notFound: () => { throw new Error("NOT_FOUND"); },
  useRouter: () => ({ push: vi.fn(), refresh: vi.fn() }),
}));
vi.mock("@/components/app/get-token", () => ({ getApiToken: async () => "mock-token" }));
vi.mock("@/components/app/use-api-token", () => ({ useApiToken: () => async () => "tok" }));

import * as api from "@/lib/api";
import SocialLeadsPage from "@/app/app/social-leads/page";
import { buildSocialSearch, readSocialQuery } from "@/components/app/social-leads/query";
import { mockAccountMe } from "@/lib/fixtures";

beforeAll(() => vi.stubEnv("NEXT_PUBLIC_API_MOCK", "1"));

describe("readSocialQuery", () => {
  it("keeps what the page offers and drops the rest", () => {
    expect(readSocialQuery({ tab: "fire", kind: "OPENING", days: "14", sort: "score", q: " hood ", page: "2", area: "metro-detroit-mi" }))
      .toEqual({ trade: "FIRE", area: "metro-detroit-mi", kind: "OPENING", source: undefined, days: 14, q: "hood", sort: "SCORE", page: 2 });
    expect(readSocialQuery({ tab: "plumbing", kind: "OPENING", source: "myspace", days: "5", sort: "random", page: "0" }))
      .toEqual({ trade: "ROOFING", area: undefined, kind: undefined, source: undefined, days: undefined, q: undefined, sort: undefined, page: undefined });
    expect(readSocialQuery({ source: "Nextdoor" }).source).toBe("NEXTDOOR");
  });

  it("builds the address of a list", () => {
    expect(buildSocialSearch({ trade: "ROOFING" })).toBe("");
    expect(buildSocialSearch({ trade: "FIRE", kind: "REQUEST", days: 7, sort: "SCORE", page: 3 }))
      .toBe("?tab=fire&kind=REQUEST&days=7&sort=score&page=3");
    expect(buildSocialSearch({ trade: "ROOFING", kind: "OPENING" })).toBe("");
    expect(buildSocialSearch({ trade: "ROOFING", source: "NEXTDOOR", q: "leak" })).toBe("?source=nextdoor&q=leak");
  });
});

describe("Social leads page", () => {
  it("lists roofing requests with the post's words, where it is, and a link to the post", async () => {
    render(await SocialLeadsPage({ searchParams: Promise.resolve({}) }));

    expect(screen.getByRole("heading", { level: 1, name: "Social leads" })).toBeInTheDocument();
    expect(screen.getByRole("link", { name: "Roofing" })).toHaveAttribute("aria-current", "page");
    expect(screen.getByRole("link", { name: "Fire" })).toHaveAttribute("href", "/app/social-leads?tab=fire");
    const list = screen.getAllByRole("list")[0];
    const items = within(list).getAllByRole("listitem").filter((li) => li.parentElement === list);
    expect(items).toHaveLength(3);
    expect(within(items[0]).getByText("Asks for a roofer")).toBeInTheDocument();
    expect(within(items[0]).getByText(/Looking for a good roofer in Houston/)).toBeInTheDocument();
    expect(within(items[0]).getByText(/A personal profile · in Houston Contractors · 27 comments/)).toBeInTheDocument();
    expect(within(items[0]).getByText("Facebook")).toBeInTheDocument();
    expect(within(within(items[0]).getByRole("list", { name: "What the post mentions" })).getAllByRole("listitem").map((li) => li.textContent))
      .toEqual(["Leak or urgent", "Storm or insurance"]);
    expect(within(items[0]).getByRole("link", { name: /Open on Facebook/ }))
      .toHaveAttribute("href", "https://www.facebook.com/groups/1/posts/1000000000000001/");
    expect(within(items[0]).getByText("The post asks for a roofer")).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "Galveston County (1)" })).toBeInTheDocument();
    expect(screen.queryByLabelText("Kind")).not.toBeInTheDocument();
    expect(screen.getByText(/we do not name personal profiles/)).toBeInTheDocument();
  });

  it("shows a Nextdoor post as a neighbor's, with its own link, and offers the source filter", async () => {
    render(await SocialLeadsPage({ searchParams: Promise.resolve({}) }));

    const list = screen.getAllByRole("list")[0];
    const row = within(list).getAllByRole("listitem").filter((li) => li.parentElement === list)[2];
    expect(within(row).getByText("Nextdoor")).toBeInTheDocument();
    expect(within(row).getByText(/A neighbor · 1 comment/)).toBeInTheDocument();
    expect(within(row).getByRole("link", { name: /Open on Nextdoor/ }))
      .toHaveAttribute("href", "https://nextdoor.com/news_feed/?post=500000001");
    expect(within(row).getByText("Baseline for a public post from a neighbor in this area")).toBeInTheDocument();
    expect(within(screen.getByLabelText("Source")).getAllByRole("option").map((o) => o.textContent))
      .toEqual(["Every source", "Facebook (2)", "Nextdoor (1)"]);
    expect(screen.getByText(/a Nextdoor post opens once you are signed in to Nextdoor/)).toBeInTheDocument();
  });

  it("sends the source filter to the API and keeps it in the quick word links", async () => {
    const spy = vi.spyOn(api, "getSocialLeads");
    render(await SocialLeadsPage({ searchParams: Promise.resolve({ source: "nextdoor", q: "leak" }) }));

    expect(spy).toHaveBeenCalledWith(expect.objectContaining({ trade: "ROOFING", source: "NEXTDOOR", q: "leak" }), "mock-token");
    expect(screen.getAllByRole("link", { name: /Open on/ })).toHaveLength(1);
    const words = screen.getByRole("navigation", { name: "Common words" });
    // The word in use is marked and a tap on it clears it; another word replaces it.
    expect(within(words).getByRole("link", { name: "Leak" })).toHaveAttribute("aria-current", "true");
    expect(within(words).getByRole("link", { name: "Leak" })).toHaveAttribute("href", "/app/social-leads?source=nextdoor");
    expect(within(words).getByRole("link", { name: "Hail" })).toHaveAttribute("href", "/app/social-leads?source=nextdoor&q=hail");
    spy.mockRestore();
  });

  it("links the roofing tab to its alert settings", async () => {
    render(await SocialLeadsPage({ searchParams: Promise.resolve({}) }));
    expect(screen.getByRole("link", { name: "Email me new leads" })).toHaveAttribute("href", "/app/alerts#roofing");
  });

  it("offers no source filter and no roofing words on the fire tab, which reads one network", async () => {
    render(await SocialLeadsPage({ searchParams: Promise.resolve({ tab: "fire" }) }));
    expect(screen.queryByRole("link", { name: "Email me new leads" })).not.toBeInTheDocument();
    expect(screen.queryByLabelText("Source")).not.toBeInTheDocument();
    expect(screen.queryByRole("navigation", { name: "Common words" })).not.toBeInTheDocument();
  });

  it("shows openings on the fire tab and sends its filters to the API", async () => {
    const spy = vi.spyOn(api, "getSocialLeads");
    render(await SocialLeadsPage({ searchParams: Promise.resolve({ tab: "fire", kind: "OPENING", days: "14" }) }));

    expect(spy).toHaveBeenCalledWith(expect.objectContaining({ trade: "FIRE", kind: "OPENING", days: 14 }), "mock-token");
    expect(screen.getByText("Announces an opening")).toBeInTheDocument();
    expect(screen.getByText(/Page: Crafthouse Katy/)).toBeInTheDocument();
    expect(screen.getByLabelText("Kind")).toBeInTheDocument();
    spy.mockRestore();
  });

  it("offers the take-down control to staff only", async () => {
    const spy = vi.spyOn(api, "getAccountMe").mockResolvedValue({ ...mockAccountMe, role: "MEMBER" });
    const member = render(await SocialLeadsPage({ searchParams: Promise.resolve({}) }));
    expect(screen.queryByRole("button", { name: "Take down" })).not.toBeInTheDocument();
    member.unmount();

    spy.mockResolvedValue({ ...mockAccountMe, role: "SUPER_ADMIN" });
    render(await SocialLeadsPage({ searchParams: Promise.resolve({}) }));
    expect(screen.getAllByRole("button", { name: "Take down" })).toHaveLength(3);
    spy.mockRestore();
  });

  it("says so when nothing matches", async () => {
    render(await SocialLeadsPage({ searchParams: Promise.resolve({ area: "nowhere" }) }));
    expect(screen.getByText("No posts match these filters")).toBeInTheDocument();
  });
});
