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
      .toEqual({ trade: "FIRE", area: "metro-detroit-mi", kind: "OPENING", days: 14, q: "hood", sort: "SCORE", page: 2 });
    expect(readSocialQuery({ tab: "plumbing", kind: "OPENING", days: "5", sort: "random", page: "0" }))
      .toEqual({ trade: "ROOFING", area: undefined, kind: undefined, days: undefined, q: undefined, sort: undefined, page: undefined });
  });

  it("builds the address of a list", () => {
    expect(buildSocialSearch({ trade: "ROOFING" })).toBe("");
    expect(buildSocialSearch({ trade: "FIRE", kind: "REQUEST", days: 7, sort: "SCORE", page: 3 }))
      .toBe("?tab=fire&kind=REQUEST&days=7&sort=score&page=3");
    expect(buildSocialSearch({ trade: "ROOFING", kind: "OPENING" })).toBe("");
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
    expect(items).toHaveLength(2);
    expect(within(items[0]).getByText("Asks for a roofer")).toBeInTheDocument();
    expect(within(items[0]).getByText(/Looking for a good roofer in Houston/)).toBeInTheDocument();
    expect(within(items[0]).getByText(/A personal profile · in Houston Contractors · 27 comments/)).toBeInTheDocument();
    expect(within(items[0]).getByRole("link", { name: /Open post/ }))
      .toHaveAttribute("href", "https://www.facebook.com/groups/1/posts/1000000000000001/");
    expect(within(items[0]).getByText("The post asks for a roofer")).toBeInTheDocument();
    expect(screen.getByRole("option", { name: "Galveston County (1)" })).toBeInTheDocument();
    expect(screen.queryByLabelText("Kind")).not.toBeInTheDocument();
    expect(screen.getByText(/we do not name personal profiles/)).toBeInTheDocument();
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
    expect(screen.getAllByRole("button", { name: "Take down" })).toHaveLength(2);
    spy.mockRestore();
  });

  it("says so when nothing matches", async () => {
    render(await SocialLeadsPage({ searchParams: Promise.resolve({ area: "nowhere" }) }));
    expect(screen.getByText("No posts match these filters")).toBeInTheDocument();
  });
});
